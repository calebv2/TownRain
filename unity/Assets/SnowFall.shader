Shader "TownRain/SnowFall"
{
    // Falling snow simulated in the vertex shader. Each flake is a camera-facing quad whose
    // position wraps inside a box around the viewer, so the CPU only updates a few uniforms.
    // _SnowMap holds the highest surface above each 0.5 m cell; flakes below it are hidden.
    Properties
    {
        _SnowMap ("Top surface heights", 2D) = "black" {}
        _SnowTint ("Tint", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "DisableBatching"="True" }
        Cull Off ZWrite Off ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile __ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON UNITY_SINGLE_PASS_STEREO
            #include "UnityCG.cginc"

            sampler2D _SnowMap;
            float4 _SnowMapRect;   // origin x, origin z, 1/size, base height
            float4 _SnowCenter;    // viewer head position
            float4 _SnowBox;       // width, height, depth below head, flake size
            float4 _SnowDrift;     // accumulated wind (xz) and fall distance (y)
            float4 _SnowFade;      // horizontal fade start, fade end, density, has map
            fixed4 _SnowTint;

            struct Input
            {
                float4 vertex : POSITION;    // random seed inside the unit box
                float3 normal : NORMAL;      // sway amplitude, sway rate, spare
                fixed4 color : COLOR;        // size, fall speed, phase, density threshold
                float2 uv : TEXCOORD0;       // quad corner
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Output
            {
                float4 pos : SV_POSITION;
                float3 corner : TEXCOORD0;   // xy quad corner, z alpha
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Output vert(Input v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Output o;
                UNITY_INITIALIZE_OUTPUT(Output, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float4 r = v.color;
                float3 size = float3(_SnowBox.x, _SnowBox.y, _SnowBox.x);
                float3 p = v.vertex.xyz * size;
                p.y -= _SnowDrift.y * lerp(0.65, 1.35, r.g);
                p.xz += _SnowDrift.xz * lerp(0.8, 1.2, r.b);
                float phase = r.b * 6.2832;
                float t = _Time.y;
                p.x += sin(t * v.normal.y + phase) * v.normal.x;
                p.z += cos(t * v.normal.y * 0.83 + phase * 1.7) * v.normal.x;

                float3 low = _SnowCenter.xyz - float3(size.x * 0.5, _SnowBox.z, size.z * 0.5);
                float3 world = low + frac((p - low) / size) * size;
                float3 inside = world - low;

                float reach = length(world.xz - _SnowCenter.xz);
                float alpha = lerp(0.62, 1.0, r.r);
                alpha *= 1 - smoothstep(_SnowFade.x, _SnowFade.y, reach);
                alpha *= smoothstep(0, 2.5, inside.y) * smoothstep(0, 2.5, size.y - inside.y);
                alpha *= saturate((_SnowFade.z - r.a) * 10);
                alpha *= _SnowFade.w;

                float3 eye = world - _WorldSpaceCameraPos;
                float distance = length(eye);
                alpha *= smoothstep(0.3, 0.9, distance);

                float2 uv = (world.xz - _SnowMapRect.xy) * _SnowMapRect.z;
                if (all(uv > 0) && all(uv < 1))
                {
                    float4 h = tex2Dlod(_SnowMap, float4(uv, 0, 0));
                    float top = _SnowMapRect.w + (h.r * 65280.0 + h.g * 255.0) / 256.0;
                    alpha *= saturate((world.y - top) * 8 + 0.5);
                }

                if (alpha < 0.004)
                {
                    // Push hidden flakes outside the clip volume so they cost no pixels.
                    o.pos = float4(2, 2, 2, 1);
                    return o;
                }

                // Never smaller than about one and a half pixels, which keeps distant flakes from shimmering.
                float flake = max(_SnowBox.w * lerp(0.55, 1.45, r.r * r.r), distance * 0.0019);
                float3 right = UNITY_MATRIX_V[0].xyz;
                float3 up = UNITY_MATRIX_V[1].xyz;
                world += (v.uv.x * right + v.uv.y * up) * flake * 0.5;
                o.pos = mul(UNITY_MATRIX_VP, float4(world, 1));
                o.corner = float3(v.uv, alpha * _SnowTint.a);
                return o;
            }

            fixed4 frag(Output i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float soft = saturate(1 - dot(i.corner.xy, i.corner.xy));
                soft *= soft;
                return fixed4(_SnowTint.rgb * (0.86 + 0.14 * soft), soft * i.corner.z);
            }
            ENDCG
        }
    }
    Fallback Off
}

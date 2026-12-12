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
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile __ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON UNITY_SINGLE_PASS_STEREO
            #pragma multi_compile _ TOWNRAIN_STEREO
            // HLSLPROGRAM (not CGPROGRAM): CGPROGRAM includes HLSLSupport before this define, which left
            // UNITY_STEREO_INSTANCING_ENABLED off and drew everything into the left eye only.
            // ATT never switches bundled shaders to their single-pass instanced version, so TownRain
            // turns this keyword on for headset cameras and the shader enables stereo instancing itself.
            #if defined(TOWNRAIN_STEREO) && !defined(STEREO_INSTANCING_ON)
            #define STEREO_INSTANCING_ON 1
            #endif
            #include "UnityCG.cginc"

            sampler2D _SnowMap;
            float4 _SnowMapRect;   // origin x, origin z, 1/size, base height
            float4 _SnowCenter;    // viewer head position
            float4 _SnowBox;       // width, height, depth below head, flake size
            float4 _SnowDrift;     // accumulated wind (xz) and fall distance (y)
            float4 _SnowFade;      // horizontal fade start, fade end, density, has map
            float4 _SnowLanding;   // average fall speed, seconds a landing spot lasts
            float4 _SnowMap_TexelSize;

            float MapHeight(float2 uv)
            {
                float4 h = tex2Dlod(_SnowMap, float4(uv, 0, 0));
                return _SnowMapRect.w + (h.r * 65280.0 + h.g * 255.0) / 256.0;
            }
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
                float speed = lerp(0.65, 1.35, r.g);
                p.y -= _SnowDrift.y * speed;
                p.xz += _SnowDrift.xz * lerp(0.8, 1.2, r.b);
                float phase = r.b * 6.2832;
                float t = _Time.y;
                p.x += sin(t * v.normal.y + phase) * v.normal.x;
                p.z += cos(t * v.normal.y * 0.83 + phase * 1.7) * v.normal.x;

                float3 low = _SnowCenter.xyz - float3(size.x * 0.5, _SnowBox.z, size.z * 0.5);
                float3 world = low + frac((p - low) / size) * size;
                float3 inside = world - low;

                float reach = length(world.xz - _SnowCenter.xz);
                float alpha = lerp(0.6, 0.95, r.r);
                alpha *= 1 - smoothstep(_SnowFade.x, _SnowFade.y, reach);
                alpha *= smoothstep(0, 2.5, inside.y) * smoothstep(0, 2.5, size.y - inside.y);
                alpha *= saturate((_SnowFade.z - r.a) * 10);
                alpha *= _SnowFade.w;

                // A flake that has passed below the highest surface has landed. For a short while it
                // stays as a flat spot on that surface, then fades; after that it is hidden until it wraps.
                bool landed = false;
                float3 spotRight = float3(1, 0, 0), spotUp = float3(0, 0, 1);
                float2 uv = (world.xz - _SnowMapRect.xy) * _SnowMapRect.z;
                if (all(uv > 0) && all(uv < 1))
                {
                    float top = MapHeight(uv);
                    float below = top - world.y;
                    if (below > 0)
                    {
                        float seconds = below / max(0.01, _SnowLanding.x * speed);
                        // Interpolate the four nearest cells so spots follow slopes instead of 0.5 m steps.
                        float2 cell = uv * _SnowMap_TexelSize.zw - 0.5;
                        float2 cellBase = floor(cell), f = cell - cellBase;
                        float2 texel = _SnowMap_TexelSize.xy;
                        float2 corner = (cellBase + 0.5) * texel;
                        float h00 = MapHeight(corner), h10 = MapHeight(corner + float2(texel.x, 0));
                        float h01 = MapHeight(corner + float2(0, texel.y)), h11 = MapHeight(corner + texel);
                        float rough = max(max(h00, h10), max(h01, h11)) - min(min(h00, h10), min(h01, h11));
                        float ground = lerp(lerp(h00, h10, f.x), lerp(h01, h11, f.x), f.y);
                        // Skip roof edges and walls, where the cells disagree, and spots that would float.
                        if (seconds < _SnowLanding.y && rough < 0.45 && abs(ground - top) < 0.3)
                        {
                            landed = true;
                            float cellSize = 1.0 / (_SnowMapRect.z * _SnowMap_TexelSize.z);
                            float3 slopeX = float3(cellSize, lerp(h10 - h00, h11 - h01, f.y), 0);
                            float3 slopeZ = float3(0, lerp(h01 - h00, h11 - h10, f.x), cellSize);
                            spotRight = normalize(slopeX);
                            spotUp = normalize(slopeZ);
                            float3 normal = normalize(cross(spotUp, spotRight));
                            world.y = ground;
                            world += normal * 0.03;
                            float life = seconds / _SnowLanding.y;
                            alpha *= (1 - life) * (1 - life) * 0.85;
                        }
                        else alpha = 0;
                    }
                    else alpha *= saturate(-below * 8 + 0.5);
                }

                float3 eye = world - _WorldSpaceCameraPos;
                float distance = length(eye);
                alpha *= smoothstep(0.3, 0.9, distance);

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
                if (landed)
                {
                    // Lie flat on the surface and spread a little as the flake settles.
                    right = spotRight; up = spotUp;
                    flake *= 1.5;
                }
                world += (v.uv.x * right + v.uv.y * up) * flake * 0.5;
                o.pos = mul(UNITY_MATRIX_VP, float4(world, 1));
                o.corner = float3(v.uv, alpha * _SnowTint.a);
                return o;
            }

            fixed4 frag(Output i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                // A broad soft disc: a squared falloff left only a tiny bright core that vanished in a headset.
                float soft = saturate(1.15 - dot(i.corner.xy, i.corner.xy));
                soft = soft * (2 - soft);
                return fixed4(_SnowTint.rgb * (0.86 + 0.14 * soft), soft * i.corner.z);
            }
            ENDHLSL
        }
    }
    Fallback Off
}

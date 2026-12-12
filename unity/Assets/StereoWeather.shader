Shader "TownRain/StereoWeather"
{
    Properties { _MainTex ("Surface", 2D) = "white" {} _Pond ("Pond ice",Float)=0 _Ice ("Frozen fraction",Float)=0 _Water ("Puddle", Float) = 0 _Lightning ("Cloud lightning", Float) = 0 _LightningDir ("Strike direction", Vector) = (0,1,0,0) _CloudFront ("Cloud arrival", Float) = 0 _Sky ("Sky depth", Float) = 0 _Storm ("Storm overlay", Float) = 0 _Tint ("Tint", Color) = (1,1,1,1) _Bolt ("Lightning glow", Float) = 0 _Scroll ("UV scroll per second", Vector) = (0,0,0,0) [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Source blend", Float) = 5 [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Destination blend", Float) = 10 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "DisableBatching"="True" }
        Cull Off ZWrite Off ZTest LEqual
        Blend [_SrcBlend] [_DstBlend]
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
            sampler2D _MainTex;
            float4 _PondBounds;
            float _Ice, _Pond;
            float _Sky, _Storm, _Water, _CloudFront, _Lightning, _Bolt;
            float4 _Scroll;
            float4 _LightningDir;
            fixed4 _Tint;
            struct Input { float4 vertex:POSITION; fixed4 color:COLOR; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Output { float4 pos:SV_POSITION; fixed4 color:COLOR; float2 uv:TEXCOORD0; float3 world:TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            Output vert(Input v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Output o;
                UNITY_INITIALIZE_OUTPUT(Output,o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                if (_Sky > 0.5)
                {
                    #if defined(UNITY_REVERSED_Z)
                        o.pos.z = o.pos.w * 0.000001;
                    #else
                        o.pos.z = o.pos.w * 0.999999;
                    #endif
                }
                // The storm overlay is one triangle given directly in clip space that covers each eye's whole view,
                // just inside the near plane. No world shape exists that another camera could see from outside.
                if (_Storm > 0.5)
                    o.pos = float4(v.vertex.xy, UNITY_NEAR_CLIP_VALUE * 0.9999, 1);
                o.color = v.color * _Tint;
                o.uv = v.uv;
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }
            fixed4 frag(Output i):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                if (_Sky > 0.5)
                {
                    float3 ray = normalize(i.world - _WorldSpaceCameraPos);
                    float patch = smoothstep(0.81, 0.99, dot(ray, _LightningDir.xyz));
                    return fixed4(i.color.rgb + _Lightning * patch * float3(0.37,0.39,0.43),
                        i.color.a * smoothstep(i.uv.x, i.uv.x + 0.10, _CloudFront));
                }
                if (_Pond > 0.5)
                {
                    float2 uv = (i.world.xz-_PondBounds.xy)*_PondBounds.zw;
                    float2 shore = tex2D(_MainTex,uv).rg;
                    float edge = min(min(uv.x,uv.y),min(1-uv.x,1-uv.y));
                    float threshold = min(shore.r, saturate(edge*4))*.86 + .025*sin(dot(i.world.xz,float2(.63,.41)));
                    float mask = smoothstep(threshold-.018,threshold+.018,_Ice)*smoothstep(0,.03,_Ice)*shore.g;
                    float2 a = mul(float2x2(.84,.54,-.54,.84),i.world.xz)*.29;
                    a.y += .18*abs(frac(a.x*.7)-.5);
                    float crack = abs(frac(a.y+.24*abs(frac(a.x)-.5))-.5);
                    float crackTint = 1-smoothstep(.004,.008+fwidth(crack),crack);
                    return fixed4(lerp(float3(.36,.55,.65),float3(.70,.82,.85),crackTint),mask*.84);
                }
                if (_Bolt > 0.5)
                {
                    // LineRenderer v runs across the strip: bright core, soft glowing edges.
                    float across = saturate(1 - abs(i.uv.y * 2 - 1));
                    return fixed4(i.color.rgb, i.color.a * across * across);
                }
                fixed4 surface = i.color * tex2D(_MainTex,i.uv + _Scroll.xy * _Time.y);
                if (_Water > 0.5)
                {
                    float3 look = normalize(_WorldSpaceCameraPos - i.world);
                    float glancing = pow(1.0 - saturate(look.y), 2.0);
                    float glint = smoothstep(0.79, 0.97, sin(dot(i.world.xz,float2(9,17)) +
                        1.6*sin(i.world.x*6 + _Time.y*0.7) + _Time.y*0.9));
                    glint *= 1-saturate(_Ice);
                    surface.rgb += glancing * float3(0.13,0.18,0.22) +
                        glint * (0.02 + 0.07*glancing) * float3(0.6,0.8,0.9);
                }
                if (_Water > .5 && _Ice > 0)
                {
                    float rim = saturate(1-length(i.uv-.5)*2);
                    float frozen = smoothstep(rim-.08,rim+.08,_Ice)*smoothstep(0,.05,_Ice);
                    surface.rgb=lerp(surface.rgb,float3(.55,.72,.78),frozen);
                    surface.a=lerp(surface.a,min(1,surface.a*1.7),frozen);
                }
                return surface;
            }
            ENDHLSL
        }
    }
}

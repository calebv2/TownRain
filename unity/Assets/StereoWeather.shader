Shader "TownRain/StereoWeather"
{
    Properties { _MainTex ("Surface", 2D) = "white" {} _Water ("Puddle", Float) = 0 _Lightning ("Cloud lightning", Float) = 0 _LightningDir ("Strike direction", Vector) = (0,1,0,0) _CloudFront ("Cloud arrival", Float) = 0 _Sky ("Sky depth", Float) = 0 _Storm ("Storm overlay", Float) = 0 _Tint ("Tint", Color) = (1,1,1,1) }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "DisableBatching"="True" }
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
            sampler2D _MainTex;
            float _Sky, _Storm, _Water, _CloudFront, _Lightning;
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
                if (_Storm > 0.5)
                    o.pos.z = o.pos.w * UNITY_NEAR_CLIP_VALUE;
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
                fixed4 surface = i.color * tex2D(_MainTex,i.uv);
                if (_Water > 0.5)
                {
                    float3 look = normalize(_WorldSpaceCameraPos - i.world);
                    float glancing = pow(1.0 - saturate(look.y), 2.0);
                    float glint = smoothstep(0.79, 0.97, sin(dot(i.world.xz,float2(9,17)) +
                        1.6*sin(i.world.x*6 + _Time.y*0.7) + _Time.y*0.9));
                    surface.rgb += glancing * float3(0.13,0.18,0.22) +
                        glint * (0.02 + 0.07*glancing) * float3(0.6,0.8,0.9);
                }
                return surface;
            }
            ENDCG
        }
    }
}

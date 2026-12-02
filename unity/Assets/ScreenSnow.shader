Shader "TownRain/ScreenSnow"
{
    SubShader
    {
        Tags { "RenderType"="Transparent" }
        Pass
        {
            Cull Back ZTest LEqual ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile __ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON UNITY_SINGLE_PASS_STEREO
            #include "UnityCG.cginc"
            float4 _SnowLight, _Tint;
            struct Input { float4 vertex:POSITION; float3 normal:NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Output
            {
                float4 pos:SV_POSITION;
                float3 world:TEXCOORD0;
                float3 normal:TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Output vert(Input input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Output output;
                UNITY_INITIALIZE_OUTPUT(Output,output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.pos=UnityObjectToClipPos(input.vertex);
                output.world=mul(unity_ObjectToWorld,input.vertex).xyz;
                output.normal=UnityObjectToWorldNormal(input.normal);
                return output;
            }
            fixed4 frag(Output input):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float3 world=input.world;
                float3 normal=normalize(input.normal);
                if(normal.y<=0.51)discard;
                float broad=0.45+0.18*sin(world.x*0.29+world.z*0.19)+0.11*sin(world.z*0.67-world.x*0.36);
                float fill=smoothstep(broad-0.18,broad+0.24,_Tint.a)*smoothstep(0,0.28,_Tint.a);
                float slope=smoothstep(0.51,0.83,normal.y);
                float opacity=0.79*fill*slope;
                clip(opacity-0.003);
                float light=0.67+0.31*saturate(dot(normal,normalize(_SnowLight.xyz)));
                return fixed4(_Tint.rgb*light,opacity);
            }
            ENDCG
        }
    }
}

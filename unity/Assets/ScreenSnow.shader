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
            float4 _SnowLight, _Tint, _SnowNearRect;
            struct Input { float4 vertex:POSITION; float3 normal:NORMAL; fixed4 tint:COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Output
            {
                float4 pos:SV_POSITION;
                float3 world:TEXCOORD0;
                float3 normal:TEXCOORD1;
                float edge:TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Output vert(Input input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Output output;
                UNITY_INITIALIZE_OUTPUT(Output,output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.edge=input.tint.a;
                output.pos=UnityObjectToClipPos(input.vertex);
                output.world=mul(unity_ObjectToWorld,input.vertex).xyz;
                output.normal=UnityObjectToWorldNormal(input.normal);
                return output;
            }
            float grain(float2 p)
            {
                float2 cell=floor(p), f=frac(p);
                f=f*f*(3-2*f);
                float4 h=frac(sin(dot(cell,float2(27.21,75.17))+float4(0,27.21,75.17,102.38))*4375.83);
                return lerp(lerp(h.x,h.y,f.x),lerp(h.z,h.w,f.x),f.y);
            }
            fixed4 frag(Output input):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float3 world=input.world;
                if (all(world.xz>=_SnowNearRect.xy) && all(world.xz<_SnowNearRect.zw)) discard;
                float3 normal=normalize(input.normal);
                float drift=grain(world.xz*.31);
                float detail=grain(world.xz*2.4);
                float fill=smoothstep(.08+.27*drift,.62+.27*drift,_Tint.a);
                float slope=smoothstep(.38,.88,normal.y+.08*(drift-.5));
                float edge=smoothstep(.04,.86,input.edge+.15*(detail-.5));
                float opacity=(.45+.21*drift+.07*detail)*fill*slope*edge;
                clip(opacity-.003);
                float light=.74+.24*saturate(dot(normal,normalize(_SnowLight.xyz)));
                return fixed4(_Tint.rgb*light*(.91+.10*detail),opacity);
            }
            ENDCG
        }
    }
}

Shader "TownRain/ScreenSnow"
{
    Properties { _SnowHeights("Snow exposure",2D)="black"{} }
    SubShader
    {
        Tags { "RenderType"="Transparent" }
        Pass
        {
            Cull Off ZTest Always ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile __ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON UNITY_SINGLE_PASS_STEREO
            #include "UnityCG.cginc"
            UNITY_DECLARE_SCREENSPACE_TEXTURE(_CameraDepthTexture);
            sampler2D _SnowHeights;
            float4 _SnowGrid, _SnowLight, _Tint;
            float4x4 _SnowInverseLeft, _SnowInverseRight;
            struct Input { float4 vertex:POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Output
            {
                float4 pos:SV_POSITION;
                float2 ndc:TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Output vert(Input input)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                Output output;
                UNITY_INITIALIZE_OUTPUT(Output,output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.pos=float4(input.vertex.xy,0.5,1);
                output.ndc=input.vertex.xy;
                return output;
            }
            fixed4 frag(Output input):SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv=input.ndc*0.5+0.5;
                #if UNITY_UV_STARTS_AT_TOP
                    uv.y=1-uv.y;
                #endif
                #if defined(UNITY_SINGLE_PASS_STEREO) && !defined(UNITY_STEREO_INSTANCING_ENABLED) && !defined(UNITY_STEREO_MULTIVIEW_ENABLED)
                    uv=UnityStereoTransformScreenSpaceTex(uv);
                #endif
                float depth=UNITY_SAMPLE_SCREENSPACE_TEXTURE(_CameraDepthTexture,uv).r;
                #if defined(UNITY_REVERSED_Z)
                    if(depth<=0.000001) discard;
                #else
                    if(depth>=0.999999) discard;
                    depth=lerp(UNITY_NEAR_CLIP_VALUE,1,depth);
                #endif
                float4 clipPosition=float4(input.ndc,depth,1);
                float4 worldH=mul(_SnowInverseLeft,clipPosition);
                #if defined(UNITY_SINGLE_PASS_STEREO) || defined(UNITY_STEREO_INSTANCING_ENABLED) || defined(UNITY_STEREO_MULTIVIEW_ENABLED)
                    if(unity_StereoEyeIndex!=0)worldH=mul(_SnowInverseRight,clipPosition);
                #endif
                float3 world=worldH.xyz/worldH.w;
                float3 face=cross(ddy(world),ddx(world));
                float3 normal=normalize(face);
                if(dot(normal,_WorldSpaceCameraPos-world)<0)normal=-normal;
                if(normal.y<=0.51)discard;
                float2 grid=(world.xz-_SnowGrid.xy)/_SnowGrid.z;
                float edge=min(min(grid.x,grid.y),min(_SnowGrid.w-1-grid.x,_SnowGrid.w-1-grid.y));
                if(edge<=0)discard;
                float2 baseCell=floor(grid);
                float exposed=0;
                [unroll] for(int z=0;z<2;z++)
                [unroll] for(int x=0;x<2;x++)
                {
                    float2 cell=baseCell+float2(x,z);
                    float2 horizontal=(cell-grid)*_SnowGrid.z;
                    float target=world.y-dot(horizontal,normal.xz)/max(0.52,normal.y);
                    float2 sample=tex2D(_SnowHeights,(cell+0.5)/_SnowGrid.w).rg;
                    float match=1-smoothstep(0.23,0.64,abs(sample.x-target));
                    float2 weight=1-abs(cell-grid);
                    exposed+=match*sample.y*weight.x*weight.y;
                }
                float broad=0.45+0.18*sin(world.x*0.29+world.z*0.19)+0.11*sin(world.z*0.67-world.x*0.36);
                float fill=smoothstep(broad-0.18,broad+0.24,_Tint.a)*smoothstep(0,0.28,_Tint.a);
                float slope=smoothstep(0.51,0.83,normal.y);
                float opacity=0.79*fill*slope*smoothstep(0.13,0.83,exposed)*smoothstep(0,6,edge);
                clip(opacity-0.003);
                float light=0.67+0.31*saturate(dot(normal,normalize(_SnowLight.xyz)));
                return fixed4(_Tint.rgb*light,opacity);
            }
            ENDCG
        }
    }
}

Shader "Hidden/TownRain/NativeStormBlend126"
{
    Properties
    {
        _ClearDay ("Outdoor sky", Cube) = "black" {}
        _RainBanks ("Cloud cover", Cube) = "black" {}
        _Amount ("Coverage", Float) = 0
        _Face ("Face", Float) = 0
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            samplerCUBE _ClearDay;
            samplerCUBE _RainBanks;
            float _Amount, _Face;
            float4 frag(v2f_img v) : SV_Target
            {
                float2 uv=v.uv*2-1;
                // The D3D11 blit target is copied to a cube face as raw rows.
                // Its Y coordinate runs in the opposite direction to sampling.
                float x=uv.x, y=-uv.y;
                float3 ray=_Face<0.5 ? float3(1,y,-x) :
                           _Face<1.5 ? float3(-1,y,x) :
                           _Face<2.5 ? float3(x,1,-y) :
                           _Face<3.5 ? float3(x,-1,y) :
                           _Face<4.5 ? float3(x,y,1) : float3(-x,y,-1);
                float4 clear=texCUBElod(_ClearDay,float4(ray,0));
                float bank=texCUBElod(_RainBanks,float4(ray,0)).r;
                // Only red is cloud shape. Retain the native alternative star channel.
                clear.r=lerp(clear.r,bank,saturate(_Amount));
                return clear;
            }
            ENDCG
        }
    }
    Fallback Off
}

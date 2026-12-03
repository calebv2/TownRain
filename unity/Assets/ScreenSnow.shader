Shader "TownRain/ScreenSnow"
{
    Properties
    {
        _Coverage ("Accumulation", Range(0,1)) = 1
        _Opacity ("Coating opacity", Range(0,1)) = 1
        _Flake ("Falling flake", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off
        ZWrite Off
        CGPROGRAM
        #pragma target 3.5
        #pragma surface surf Lambert alpha:fade fullforwardshadows exclude_path:deferred
        #pragma multi_compile_instancing
        struct Input
        {
            float3 worldPos;
            float3 worldNormal;
            fixed4 color : COLOR;
        };
        float4 _SnowNearRect;
        half _Coverage, _Opacity, _Flake;
            float grain(float2 p)
            {
                float2 cell=floor(p), f=frac(p);
                f=f*f*(3-2*f);
                float4 h=frac(sin(dot(cell,float2(27.21,75.17))+float4(0,27.21,75.17,102.38))*4375.83);
                return lerp(lerp(h.x,h.y,f.x),lerp(h.z,h.w,f.x),f.y);
            }
        void surf(Input i, inout SurfaceOutput o)
        {
            if (_Flake > .5)
            {
                o.Albedo = i.color.rgb;
                o.Alpha = i.color.a;
                return;
            }
            float3 world=i.worldPos;
            if (all(world.xz>=_SnowNearRect.xy) && all(world.xz<_SnowNearRect.zw)) discard;
            float drift=grain(world.xz*.31);
            float detail=grain(world.xz*2.4);
            float fill=smoothstep(.08+.27*drift,.62+.27*drift,_Coverage);
            float slope=smoothstep(.38,.88,normalize(i.worldNormal).y+.08*(drift-.5));
            float edge=smoothstep(.04,.86,i.color.a+.15*(detail-.5));
            o.Alpha=(.45+.21*drift+.07*detail)*fill*slope*edge*_Opacity;
            clip(o.Alpha-.003);
            o.Albedo=half3(.86,.89,.93)*(.91+.10*detail);
        }
        ENDCG
    }
    Fallback Off
}

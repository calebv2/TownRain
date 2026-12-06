Shader "TownRain/ScreenSnow"
{
    Properties
    {
        _Coverage ("Accumulation", Range(0,1)) = 1
        _Opacity ("Coating opacity", Range(0,1)) = 1
        _Flake ("Falling flake", Float) = 0
        _Brightness ("Brightness", Range(0,2)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Cull Off
        ZWrite Off
        CGPROGRAM
        #pragma target 3.5
        #pragma surface surf Lambert alpha:fade exclude_path:deferred vertex:vert
        #pragma multi_compile_instancing
        struct Input
        {
            float3 snowPos;
            float3 worldNormal;
            float3 viewDir;
            fixed4 color : COLOR;
        };
        float4 _SnowNearRect;
        half _Coverage, _Opacity, _Flake, _Brightness;

        // Far tiles are sampled every 4 to 12 m and sink under convex ground between samples.
        // Sliding a vertex along its own view ray keeps it at the same spot on screen but brings it
        // in front of the terrain, so distant snow shows without floating sheets or a visible edge.
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            float3 world = mul(unity_ObjectToWorld, v.vertex).xyz;
            o.snowPos = world;
            if (_Flake > .5) return;
            float3 toCamera = _WorldSpaceCameraPos - world;
            float distance = length(toCamera);
            float pull = min(max(distance - 24, 0) * .025, 6);
            world += toCamera / max(distance, .001) * pull;
            v.vertex.xyz = mul(unity_WorldToObject, float4(world, 1)).xyz;
        }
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
                o.Albedo = i.color.rgb * .82 * _Brightness;
                o.Alpha = i.color.a;
                return;
            }
            float3 world=i.snowPos;
            if (all(world.xz>=_SnowNearRect.xy) && all(world.xz<_SnowNearRect.zw)) discard;
            float drift=grain(world.xz*.31);
            float detail=grain(world.xz*2.4);
            float fill=smoothstep(.08+.27*drift,.62+.27*drift,_Coverage);
            float slope=smoothstep(.38,.88,normalize(i.worldNormal).y+.08*(drift-.5));
            float edge=smoothstep(.04,.86,i.color.a+.15*(detail-.5));
            // Thin snow stays patchy and lets the ground show; a settled layer on open, level ground
            // becomes a solid white blanket instead of a translucent film.
            float depth=fill*slope;
            float cover=lerp(.42+.16*drift,.92,smoothstep(.45,1,depth));
            o.Alpha=saturate(cover+.05*(detail-.5))*depth*edge*_Opacity;
            clip(o.Alpha-.003);
            // Thin cover and shaded hollows read slightly blue-grey; deep, sunlit snow is brighter.
            // Kept below pure white: a near-opaque white blanket under full sun is blinding in a headset.
            half3 thin=half3(.60,.65,.72), deep=half3(.74,.77,.81);
            o.Albedo=lerp(thin,deep,saturate(depth*.8+.25*detail))*(.95+.06*detail)*_Brightness;
            // Sparse glints that move with the viewpoint, only close up and in daylight to avoid shimmer.
            float close=1-smoothstep(3,11,length(_WorldSpaceCameraPos-world));
            float glint=step(.93,grain(world.xz*23+normalize(i.viewDir).xz*2.7));
            o.Emission=glint*close*depth*saturate((_Opacity-.72)/.28)*.10*_Brightness;
        }
        ENDCG
    }
    Fallback Off
}

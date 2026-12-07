// Two-sided PBR shader for foliage cards, grass, curtains and thin cloth.
// Back faces get a flipped normal; optional alpha cutout and gentle wind sway.
Shader "SilentHall/TwoSided"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _MainTex ("Albedo (A = mask)", 2D) = "white" {}
        _Cutoff ("Alpha Cutoff", Range(0,1)) = 0.5
        [Normal] _BumpMap ("Normal", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Float) = 1
        _MetallicGlossMap ("Metal(R) AO(G) Smooth(A)", 2D) = "white" {}
        _Metallic ("Metallic Scale", Range(0,1)) = 0
        _Smoothness ("Smoothness Scale", Range(0,1)) = 0.4
        _OcclusionStrength ("Occlusion Strength", Range(0,1)) = 1
        _Translucency ("Back-light Translucency", Range(0,1)) = 0.25
        _WindStrength ("Wind Strength", Range(0,0.3)) = 0.0
        _WindSpeed ("Wind Speed", Float) = 1.3
        _WindHeight ("Wind Reference Height (m)", Float) = 4
        [Toggle(_ALPHATEST_ON)] _AlphaTest ("Alpha Test", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        LOD 300
        Cull Off
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert alphatest:_Cutoff
        #pragma target 3.5
        #pragma multi_compile_instancing

        sampler2D _MainTex, _BumpMap, _MetallicGlossMap;
        fixed4 _Color;
        half _BumpScale, _Metallic, _Smoothness, _OcclusionStrength, _Translucency, _WindStrength, _WindSpeed, _WindHeight;

        struct Input
        {
            float2 uv_MainTex;
            float facing : VFACE;
        };

        void vert (inout appdata_full v)
        {
            if (_WindStrength > 0)
            {
                float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                float h = saturate(v.vertex.y / max(0.05, _WindHeight));
                float t = _Time.y * _WindSpeed + dot(wp.xz, float2(0.11, 0.07));
                float sway = sin(t) * 0.6 + sin(t * 2.3 + 1.7) * 0.25 + sin(t * 5.1) * 0.08;
                float3 offs = float3(sway, 0, sway * 0.55) * _WindStrength * h * h;
                v.vertex.xyz += mul((float3x3)unity_WorldToObject, offs);
            }
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            fixed4 ms = tex2D(_MetallicGlossMap, IN.uv_MainTex);
            half3 n = UnpackScaleNormal(tex2D(_BumpMap, IN.uv_MainTex), _BumpScale);
            if (IN.facing < 0)
                n.z = -n.z;
            o.Normal = n;
            o.Albedo = c.rgb;
            o.Alpha = c.a;
            o.Metallic = ms.r * _Metallic;
            o.Smoothness = ms.a * _Smoothness;
            o.Occlusion = lerp(1, ms.g, _OcclusionStrength);
            o.Emission = c.rgb * _Translucency * 0.08 * unity_AmbientSky.rgb;
        }
        ENDCG
    }
    FallBack "Legacy Shaders/Transparent/Cutout/VertexLit"
}

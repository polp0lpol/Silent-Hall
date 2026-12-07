Shader "Hidden/SilentHall/CameraGrade"
{
    Properties
    {
        _MainTex ("Source", 2D) = "white" {}
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _Params;          // exposure, contrast, saturation, vignette
            float4 _ShadowTint;
            float4 _HighlightTint;
            float _Grain;
            float _TimeSeed;

            float hash(float2 p)
            {
                return frac(sin(dot(p, float2(12.9898, 78.233)) + _TimeSeed) * 43758.5453);
            }

            fixed4 frag(v2f_img i) : SV_Target
            {
                fixed4 src = tex2D(_MainTex, i.uv);
                float3 c = src.rgb * _Params.x;
                // contrast around mid grey
                c = (c - 0.5) * _Params.y + 0.5;
                float l = dot(saturate(c), float3(0.299, 0.587, 0.114));
                c = lerp(l.xxx, c, _Params.z);
                // split toning
                float3 tint = lerp(_ShadowTint.rgb, _HighlightTint.rgb, smoothstep(0.15, 0.75, l));
                c *= tint;
                // vignette
                float2 d = i.uv - 0.5;
                float v = 1.0 - _Params.w * smoothstep(0.25, 0.85, dot(d, d) * 2.2);
                c *= v;
                // film grain (very light)
                c += (hash(i.uv * _ScreenParams.xy) - 0.5) * _Grain;
                return fixed4(saturate(c), src.a);
            }
            ENDCG
        }
    }
    Fallback Off
}

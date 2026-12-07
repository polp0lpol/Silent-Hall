// World-space triplanar PBR surface shader for architectural surfaces (floors, walls, ceilings)
// that are scaled per room: texel density stays constant regardless of mesh UVs or object scale.
Shader "SilentHall/TriplanarPBR"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _MainTex ("Albedo", 2D) = "white" {}
        [Normal] _BumpMap ("Normal (OpenGL)", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Float) = 1
        _RoughnessMap ("Roughness (R)", 2D) = "white" {}
        _OcclusionMap ("Occlusion (R)", 2D) = "white" {}
        _OcclusionStrength ("Occlusion Strength", Range(0,1)) = 0.8
        _Smoothness ("Smoothness Scale", Range(0,1)) = 0.6
        _Metallic ("Metallic", Range(0,1)) = 0
        _TileSize ("Tile Size (metres)", Float) = 1.5
        _BlendSharpness ("Blend Sharpness", Range(1,32)) = 12
        _Rotate90 ("Rotate Floor Mapping 90deg", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 300
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.5

        sampler2D _MainTex, _BumpMap, _RoughnessMap, _OcclusionMap;
        fixed4 _Color;
        half _BumpScale, _OcclusionStrength, _Smoothness, _Metallic, _TileSize, _BlendSharpness, _Rotate90;

        struct Input
        {
            float3 worldPos;
            float3 worldNormal;
            INTERNAL_DATA
        };

        half3 UnpackN(float2 uv)
        {
            return UnpackScaleNormal(tex2D(_BumpMap, uv), _BumpScale);
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            float3 wn = WorldNormalVector(IN, float3(0, 0, 1));
            float3 w = pow(abs(wn), _BlendSharpness);
            w /= (w.x + w.y + w.z + 1e-5);

            float3 p = IN.worldPos / max(0.01, _TileSize);
            float2 uvX = p.zy;
            float2 uvY = (_Rotate90 > 0.5) ? p.zx : p.xz;
            float2 uvZ = p.xy;

            fixed4 cx = tex2D(_MainTex, uvX);
            fixed4 cy = tex2D(_MainTex, uvY);
            fixed4 cz = tex2D(_MainTex, uvZ);
            fixed4 col = cx * w.x + cy * w.y + cz * w.z;

            half rx = tex2D(_RoughnessMap, uvX).r;
            half ry = tex2D(_RoughnessMap, uvY).r;
            half rz = tex2D(_RoughnessMap, uvZ).r;
            half rough = rx * w.x + ry * w.y + rz * w.z;

            half ax = tex2D(_OcclusionMap, uvX).r;
            half ay = tex2D(_OcclusionMap, uvY).r;
            half az = tex2D(_OcclusionMap, uvZ).r;
            half ao = ax * w.x + ay * w.y + az * w.z;

            // whiteout-blended tangent normals -> world space
            half3 tnX = UnpackN(uvX);
            half3 tnY = UnpackN(uvY);
            half3 tnZ = UnpackN(uvZ);
            float3 axisSign = sign(wn);
            tnX = half3(tnX.xy + wn.zy, abs(tnX.z) * wn.x);
            tnY = half3(tnY.xy + wn.xz, abs(tnY.z) * wn.y);
            tnZ = half3(tnZ.xy + wn.xy, abs(tnZ.z) * wn.z);
            float3 nWorld = normalize(tnX.zyx * w.x + tnY.xzy * w.y + tnZ.xyz * w.z);

            // world -> tangent space for the surface output
            float3 t2wX = WorldNormalVector(IN, float3(1, 0, 0));
            float3 t2wY = WorldNormalVector(IN, float3(0, 1, 0));
            float3 t2wZ = WorldNormalVector(IN, float3(0, 0, 1));
            float3x3 w2t = float3x3(t2wX, t2wY, t2wZ);
            o.Normal = normalize(mul(w2t, nWorld));

            o.Albedo = col.rgb * _Color.rgb;
            o.Metallic = _Metallic;
            o.Smoothness = saturate((1.0 - rough) * _Smoothness);
            o.Occlusion = lerp(1.0, ao, _OcclusionStrength);
        }
        ENDCG
    }
    FallBack "Standard"
}

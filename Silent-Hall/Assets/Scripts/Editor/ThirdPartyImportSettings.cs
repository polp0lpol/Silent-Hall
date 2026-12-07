using System.Linq;
using UnityEditor;
using UnityEngine;

namespace SilentHall.EditorTools
{
    /// <summary>
    /// Import rules for everything under Assets/ThirdParty: texture types / colour space / size caps,
    /// model import flags (no cameras, lights, animation), lightmap UVs for architecture and LOD transitions.
    /// </summary>
    public class ThirdPartyImportSettings : AssetPostprocessor
    {
        public const string Root = "Assets/ThirdParty/";

        // Models that are lightmapped (architecture and large flat pieces). Everything else uses light probes.
        static readonly string[] k_LightmappedModels =
        {
            "/AbandonedMansion/", "/ClassicWalls/", "/MansionHallwayKit/", "/WoodenStairs/", "/Fireplace/", "/TabrizCarpet/"
        };

        static bool IsThirdParty(string path) => path.StartsWith(Root);

        void OnPreprocessTexture()
        {
            if (!IsThirdParty(assetPath)) return;
            var ti = (TextureImporter)assetImporter;
            string lower = assetPath.ToLowerInvariant();
            string file = System.IO.Path.GetFileNameWithoutExtension(lower);
            bool isNormal = file.EndsWith("_normal_n") || file.Contains("normalgl") || file.EndsWith("_nor_gl") || file.EndsWith("_normal");
            bool isData = file.EndsWith("_ms") || file.Contains("roughness") || file.Contains("ambientocclusion");
            bool isAcg = lower.Contains("/ambientcg/");

            ti.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = !(isNormal || isData);
            ti.mipmapEnabled = true;
            ti.streamingMipmaps = true;
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.anisoLevel = isAcg ? 4 : 2;
            ti.maxTextureSize = isAcg ? 1024 : 2048;
            ti.textureCompression = TextureImporterCompression.Compressed;
            ti.crunchedCompression = false;
            if (lower.EndsWith(".jpg") || lower.EndsWith(".jpeg") || isNormal)
                ti.alphaSource = TextureImporterAlphaSource.None;
            else if (!isData)
            {
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.alphaIsTransparency = true;
            }
        }

        void OnPreprocessModel()
        {
            if (!IsThirdParty(assetPath)) return;
            var mi = (ModelImporter)assetImporter;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importVisibility = false;
            mi.importAnimation = false;
            mi.importBlendShapes = false;
            mi.importConstraints = false;
            mi.animationType = ModelImporterAnimationType.None;
            mi.isReadable = false;
            mi.meshCompression = ModelImporterMeshCompression.Off;
            mi.importNormals = ModelImporterNormals.Import;
            mi.importTangents = ModelImporterTangents.CalculateMikk;
            mi.useFileScale = true;
            mi.globalScale = 1f;
            mi.addCollider = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
            bool lightmapped = k_LightmappedModels.Any(k => assetPath.Contains(k));
            mi.generateSecondaryUV = lightmapped;
            if (lightmapped)
            {
                mi.secondaryUVHardAngle = 88f;
                mi.secondaryUVPackMargin = 8f;
                mi.secondaryUVAngleDistortion = 12f;
                mi.secondaryUVAreaDistortion = 18f;
            }
        }

        void OnPostprocessModel(GameObject root)
        {
            if (!IsThirdParty(assetPath)) return;
            string p = assetPath;
            bool vegetation = p.Contains("/FirTrees/") || p.Contains("/DeadFirs/") || p.Contains("/LilacBushes/");
            bool building = p.Contains("/AbandonedMansion/");
            foreach (var group in root.GetComponentsInChildren<LODGroup>(true))
            {
                var lods = group.GetLODs();
                if (lods.Length < 2) continue;
                float[] h;
                if (building) h = new[] { 0.45f, 0.18f, 0.01f };
                else if (vegetation) h = new[] { 0.32f, 0.12f, 0.035f, 0.006f };
                else h = new[] { 0.22f, 0.08f, 0.015f, 0.005f };
                for (int i = 0; i < lods.Length; i++)
                {
                    float v = i < h.Length ? h[i] : h[h.Length - 1] * 0.5f;
                    if (i == lods.Length - 1) v = Mathf.Min(v, vegetation ? 0.006f : building ? 0.01f : 0.012f);
                    if (i > 0) v = Mathf.Min(v, lods[i - 1].screenRelativeTransitionHeight * 0.8f);
                    lods[i].screenRelativeTransitionHeight = v;
                }
                group.SetLODs(lods);
                group.fadeMode = LODFadeMode.None;
            }
        }
    }
}

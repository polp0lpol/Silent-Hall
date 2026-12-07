using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SilentHall.EditorTools
{
    /// <summary>
    /// Builds PBR materials for the converted third-party models from the per-asset materials.json written by the
    /// conversion pipeline, then remaps the FBX material slots to them (so nothing is left white or pink).
    /// </summary>
    public static class ThirdPartyMaterialBuilder
    {
        [Serializable]
        class MatDef
        {
            public string name;
            public string alphaMode;
            public float cutoff;
            public bool doubleSided;
            public float transmission;
            public float[] color;
            public float metallic;
            public float smoothness;
            public float[] emission;
            public float normalScale;
            public string albedo;
            public string normal;
            public string ms;
            public bool hasAO;
            public string emissionMap;
        }

        [Serializable]
        class AssetDef
        {
            public string asset;
            public MatDef[] materials;
            public string[] fbx;
        }

        enum Kind { Opaque, Cutout, Transparent, Foliage, TwoSidedOpaque, Additive }

        static Kind Decide(MatDef m)
        {
            string n = m.name.ToLowerInvariant();
            if (n.Contains("flame") || n.EndsWith("_fire")) return Kind.Additive;
            if (Regex.IsMatch(n, "brunch|branch|grass|billboard|leaf|leaves|fern_02|foliage")) return Kind.Foliage;
            if (n.Contains("glass") || n.Contains("lense") || n.EndsWith("_gl") || n.Contains("wine_bottles_01_wine_") || n.Contains("rustywalllamp"))
                return Kind.Transparent;
            if (Regex.IsMatch(n, "curtains_cloth|blanket|papers_material")) return Kind.TwoSidedOpaque;
            if (m.alphaMode == "MASK") return Kind.Cutout;
            return Kind.Opaque;
        }

        static Color Gamma(float[] c, float alpha = -1)
        {
            var col = new Color(c[0], c[1], c[2], c.Length > 3 ? c[3] : 1f).gamma;
            if (alpha >= 0) col.a = alpha;
            return col;
        }

        static Texture2D Tex(string dir, string rel) =>
            string.IsNullOrEmpty(rel) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "/" + rel);

        public static void SetupStandardMode(Material mat, int mode)
        {
            mat.SetFloat("_Mode", mode);
            switch (mode)
            {
                case 0:
                    mat.SetOverrideTag("RenderType", "");
                    mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
                    mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
                    mat.SetInt("_ZWrite", 1);
                    mat.DisableKeyword("_ALPHATEST_ON");
                    mat.DisableKeyword("_ALPHABLEND_ON");
                    mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                    mat.renderQueue = -1;
                    break;
                case 1:
                    mat.SetOverrideTag("RenderType", "TransparentCutout");
                    mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
                    mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.Zero);
                    mat.SetInt("_ZWrite", 1);
                    mat.EnableKeyword("_ALPHATEST_ON");
                    mat.DisableKeyword("_ALPHABLEND_ON");
                    mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                    mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
                    break;
                case 2:
                    mat.SetOverrideTag("RenderType", "Transparent");
                    mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    mat.SetInt("_ZWrite", 0);
                    mat.DisableKeyword("_ALPHATEST_ON");
                    mat.EnableKeyword("_ALPHABLEND_ON");
                    mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                    mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                    break;
                case 3:
                    mat.SetOverrideTag("RenderType", "Transparent");
                    mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.One);
                    mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    mat.SetInt("_ZWrite", 0);
                    mat.DisableKeyword("_ALPHATEST_ON");
                    mat.DisableKeyword("_ALPHABLEND_ON");
                    mat.EnableKeyword("_ALPHAPREMULTIPLY_ON");
                    mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
                    break;
            }
        }

        static float WindStrength(string assetName, string matName)
        {
            string n = (assetName + "_" + matName).ToLowerInvariant();
            if (n.Contains("grass")) return 0.07f;
            if (n.Contains("lilac")) return 0.06f;
            if (n.Contains("fern")) return 0.05f;
            if (n.Contains("fir") || n.Contains("christmas")) return 0.12f;
            return 0f;
        }

        static float WindHeight(string assetName, string matName)
        {
            string n = (assetName + "_" + matName).ToLowerInvariant();
            if (n.Contains("grass")) return 0.6f;
            if (n.Contains("lilac")) return 3f;
            if (n.Contains("fern")) return 0.8f;
            return 12f;
        }

        static Material BuildMaterial(string dir, AssetDef asset, MatDef m, Material existing)
        {
            Kind kind = Decide(m);
            Shader shader;
            switch (kind)
            {
                case Kind.Foliage:
                case Kind.TwoSidedOpaque:
                    shader = Shader.Find("SilentHall/TwoSided");
                    break;
                case Kind.Additive:
                    shader = Shader.Find("Legacy Shaders/Particles/Additive") ?? Shader.Find("Standard");
                    break;
                default:
                    shader = Shader.Find("Standard");
                    break;
            }

            var mat = existing != null ? existing : new Material(shader);
            if (mat.shader != shader) mat.shader = shader;
            mat.shaderKeywords = Array.Empty<string>();
            mat.enableInstancing = true;

            var albedo = Tex(dir, m.albedo);
            var normal = Tex(dir, m.normal);
            var ms = Tex(dir, m.ms);
            var emis = Tex(dir, m.emissionMap);

            if (shader.name == "SilentHall/TwoSided")
            {
                mat.SetColor("_Color", Gamma(m.color, 1f));
                mat.SetTexture("_MainTex", albedo);
                mat.SetTexture("_BumpMap", normal);
                mat.SetFloat("_BumpScale", normal != null ? Mathf.Clamp(m.normalScale, 0.2f, 2f) : 0f);
                mat.SetTexture("_MetallicGlossMap", ms);
                mat.SetFloat("_Metallic", ms != null ? 1f : (m.metallic > 0.5f ? m.metallic : 0f));
                mat.SetFloat("_Smoothness", ms != null ? 0.8f : Mathf.Clamp01(m.smoothness));
                mat.SetFloat("_OcclusionStrength", m.hasAO ? 1f : 0f);
                bool foliage = kind == Kind.Foliage;
                mat.SetFloat("_Cutoff", foliage ? 0.45f : 0f);
                mat.SetFloat("_AlphaTest", foliage ? 1f : 0f);
                mat.SetFloat("_Translucency", foliage ? 0.35f : 0.1f);
                mat.SetFloat("_WindStrength", foliage ? WindStrength(asset.asset, m.name) : 0f);
                mat.SetFloat("_WindHeight", WindHeight(asset.asset, m.name));
                mat.SetFloat("_WindSpeed", 1.2f);
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
                return mat;
            }

            if (kind == Kind.Additive && shader.name.Contains("Particles"))
            {
                mat.SetTexture("_MainTex", albedo);
                mat.SetColor("_TintColor", new Color(0.5f, 0.42f, 0.32f, 0.5f));
                return mat;
            }

            // Standard
            mat.SetTexture("_MainTex", albedo);
            if (normal != null)
            {
                mat.SetTexture("_BumpMap", normal);
                mat.SetFloat("_BumpScale", Mathf.Clamp(m.normalScale, 0.2f, 2f));
                mat.EnableKeyword("_NORMALMAP");
            }

            if (kind == Kind.Transparent)
            {
                bool texAlpha = albedo != null && m.albedo.EndsWith(".png");
                float a = texAlpha ? 1f : (m.name.ToLowerInvariant().Contains("wine_bottles_01_wine_") ? 0.85f : Mathf.Min(m.color[3], 0.3f));
                mat.SetColor("_Color", Gamma(m.color, a));
                mat.SetFloat("_Metallic", 0f);
                mat.SetFloat("_Glossiness", 0.92f);
                SetupStandardMode(mat, 3);
            }
            else
            {
                mat.SetColor("_Color", Gamma(m.color, 1f));
                if (ms != null)
                {
                    mat.SetTexture("_MetallicGlossMap", ms);
                    mat.EnableKeyword("_METALLICGLOSSMAP");
                    mat.SetFloat("_GlossMapScale", 1f);
                    mat.SetFloat("_SmoothnessTextureChannel", 0f);
                    if (m.hasAO)
                    {
                        mat.SetTexture("_OcclusionMap", ms);
                        mat.SetFloat("_OcclusionStrength", 1f);
                    }
                }
                else
                {
                    mat.SetFloat("_Metallic", m.metallic >= 0.5f ? m.metallic : 0f);
                    mat.SetFloat("_Glossiness", Mathf.Clamp01(m.smoothness));
                }

                if (kind == Kind.Cutout)
                {
                    mat.SetFloat("_Cutoff", Mathf.Clamp(m.cutoff, 0.05f, 0.95f));
                    SetupStandardMode(mat, 1);
                }
                else SetupStandardMode(mat, 0);
            }

            bool hasEmission = emis != null || (m.emission != null && m.emission.Length >= 3 && m.emission.Max() > 0.001f);
            if (hasEmission && kind != Kind.Transparent)
            {
                mat.EnableKeyword("_EMISSION");
                var ec = m.emission != null && m.emission.Length >= 3 ? new Color(m.emission[0], m.emission[1], m.emission[2]).gamma : Color.white;
                if (ec.maxColorComponent < 0.01f) ec = Color.white;
                mat.SetColor("_EmissionColor", ec);
                if (emis != null) mat.SetTexture("_EmissionMap", emis);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }
            else
            {
                mat.SetColor("_EmissionColor", Color.black);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            }
            return mat;
        }

        public static string BuildAll()
        {
            var report = new StringBuilder();
            var jsonFiles = Directory.GetFiles(ThirdPartyImportSettings.Root, "materials.json", SearchOption.AllDirectories)
                .Select(p => p.Replace('\\', '/')).OrderBy(p => p).ToList();
            var modelsToReimport = new List<string>();
            int matCount = 0;

            AssetDatabase.StartAssetEditing();
            var pending = new List<(string dir, AssetDef def)>();
            try
            {
                foreach (var jf in jsonFiles)
                {
                    string dir = Path.GetDirectoryName(jf).Replace('\\', '/');
                    var def = JsonUtility.FromJson<AssetDef>(File.ReadAllText(jf));
                    pending.Add((dir, def));
                    string matDir = dir + "/Materials";
                    if (!AssetDatabase.IsValidFolder(matDir))
                        AssetDatabase.CreateFolder(dir, "Materials");
                }
            }
            finally
            {
                AssetDatabase.StopAssetEditing();
            }

            foreach (var (dir, def) in pending)
            {
                string matDir = dir + "/Materials";
                var byName = new Dictionary<string, Material>();
                foreach (var m in def.materials)
                {
                    string path = matDir + "/" + m.name + ".mat";
                    var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
                    var mat = BuildMaterial(dir, def, m, existing);
                    if (existing == null) AssetDatabase.CreateAsset(mat, path);
                    else EditorUtility.SetDirty(mat);
                    byName[m.name] = mat;
                    matCount++;
                }

                foreach (var fbx in def.fbx ?? Array.Empty<string>())
                {
                    string mp = dir + "/" + fbx;
                    var mi = AssetImporter.GetAtPath(mp) as ModelImporter;
                    if (mi == null)
                    {
                        report.AppendLine("MISSING MODEL " + mp);
                        continue;
                    }
                    foreach (var kv in byName)
                        mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
                    EditorUtility.SetDirty(mi);
                    mi.SaveAndReimport();
                    modelsToReimport.Add(mp);
                }
            }
            AssetDatabase.SaveAssets();

            // Verify: every renderer slot of every converted model must use one of our materials.
            int bad = 0;
            foreach (var mp in modelsToReimport)
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(mp);
                if (go == null) { report.AppendLine("NOLOAD " + mp); bad++; continue; }
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                foreach (var sm in r.sharedMaterials)
                {
                    string ap = sm != null ? AssetDatabase.GetAssetPath(sm) : "<null>";
                    if (sm == null || ap.IndexOf("/materials/", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        report.AppendLine($"UNMAPPED {mp} :: {r.name} -> {(sm != null ? sm.name : "null")} ({ap})");
                        bad++;
                    }
                }
            }
            report.Insert(0, $"Materials built: {matCount}, models remapped: {modelsToReimport.Count}, unmapped slots: {bad}\n");
            return report.ToString();
        }

        [MenuItem("Silent Hall/Assets/Rebuild Third-Party Materials")]
        static void Menu() => Debug.Log(BuildAll());
    }
}

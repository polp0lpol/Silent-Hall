using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace SilentHall.EditorTools
{
    /// <summary>
    /// Builds the playable Game scene (forest path, manor grounds, manor exterior and interior) entirely from
    /// imported third-party / project assets. Shared helpers live in this file.
    /// </summary>
    public static partial class ManorBuilder
    {
        public const string TP = "Assets/ThirdParty/";
        public const string MaterialsDir = "Assets/Materials";
        public const string GeneratedDir = "Assets/Models/Generated";

        static readonly Dictionary<string, GameObject> s_Prefabs = new Dictionary<string, GameObject>();
        static readonly Dictionary<string, Bounds> s_Bounds = new Dictionary<string, Bounds>();
        static readonly HashSet<string> s_Used = new HashSet<string>();

        // ---------------------------------------------------------------- assets

        public static GameObject Prefab(string rel)
        {
            if (s_Prefabs.TryGetValue(rel, out var go)) return go;
            string path = rel.StartsWith("Assets/") ? rel : TP + rel;
            go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (go == null) throw new System.Exception("Missing model: " + path);
            s_Prefabs[rel] = go;
            s_Used.Add(path);
            return go;
        }

        /// <summary>Renderer bounds of a model in its own root space (unrotated, unscaled).</summary>
        public static Bounds LocalBounds(string rel)
        {
            if (s_Bounds.TryGetValue(rel, out var b)) return b;
            var go = Prefab(rel);
            bool init = false;
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                var mb = mf.sharedMesh.bounds;
                var m = go.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                var c = m.MultiplyPoint3x4(mb.center);
                var e = mb.extents;
                var ax = new Vector3(Mathf.Abs(m.m00), Mathf.Abs(m.m10), Mathf.Abs(m.m20)) * e.x;
                var ay = new Vector3(Mathf.Abs(m.m01), Mathf.Abs(m.m11), Mathf.Abs(m.m21)) * e.y;
                var az = new Vector3(Mathf.Abs(m.m02), Mathf.Abs(m.m12), Mathf.Abs(m.m22)) * e.z;
                var wb = new Bounds(c, 2f * (ax + ay + az));
                if (!init) { b = wb; init = true; } else b.Encapsulate(wb);
            }
            s_Bounds[rel] = b;
            return b;
        }

        public static GameObject Spawn(string rel, Transform parent, Vector3 pos, float yaw = 0f, Vector3? scale = null, string name = null)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(Prefab(rel), parent);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = scale ?? Vector3.one;
            if (name != null) go.name = name;
            return go;
        }

        public static GameObject Group(string name, Transform parent = null)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            return go;
        }

        // ---------------------------------------------------------------- static flags / GI

        public enum StaticKind { Architecture, Prop, SmallProp, Vegetation, None }

        public static void MakeStatic(GameObject go, StaticKind kind, float lightmapScale = 1f)
        {
            StaticEditorFlags f = 0;
            switch (kind)
            {
                case StaticKind.Architecture:
                    f = StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic |
                        StaticEditorFlags.BatchingStatic | StaticEditorFlags.ReflectionProbeStatic;
                    break;
                case StaticKind.Prop:
                    f = StaticEditorFlags.ContributeGI | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.BatchingStatic |
                        StaticEditorFlags.ReflectionProbeStatic;
                    break;
                case StaticKind.SmallProp:
                    f = StaticEditorFlags.OccludeeStatic | StaticEditorFlags.BatchingStatic;
                    break;
                case StaticKind.Vegetation:
                    // instanced (not static-batched) so GPU instancing can draw repeated trees in few calls
                    f = StaticEditorFlags.ContributeGI | StaticEditorFlags.OccludeeStatic;
                    break;
            }
            foreach (var t in go.GetComponentsInChildren<Transform>(true))
            {
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, f);
                var mr = t.GetComponent<MeshRenderer>();
                if (mr == null) continue;
                bool lowerLod = t.name.Contains("_LOD") && !t.name.EndsWith("_LOD0");
                if (kind == StaticKind.Architecture && !lowerLod)
                {
                    mr.receiveGI = ReceiveGI.Lightmaps;
                    var so = new SerializedObject(mr);
                    var p = so.FindProperty("m_ScaleInLightmap");
                    if (p != null) { p.floatValue = lightmapScale; so.ApplyModifiedPropertiesWithoutUndo(); }
                }
                else
                {
                    mr.receiveGI = ReceiveGI.LightProbes;
                    mr.lightProbeUsage = LightProbeUsage.BlendProbes;
                }
                mr.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
                if (kind == StaticKind.SmallProp)
                    mr.shadowCastingMode = ShadowCastingMode.On;
            }
        }

        /// <summary>
        /// Lightmap both sides of the materials under go. The lightmapper drops a texel (bakes it black) when more than 10%
        /// of its rays hit back faces; the single-sided exterior shell and the door frames are seen from behind from inside
        /// the rooms, which blacked out the walls and ceilings around them.
        /// </summary>
        public static int DoubleSidedGI(GameObject go)
        {
            int n = 0;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                    if (m != null && !m.doubleSidedGI)
                    {
                        m.doubleSidedGI = true;
                        EditorUtility.SetDirty(m);
                        n++;
                    }
            return n;
        }

        public static void NoShadows(GameObject go)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                r.shadowCastingMode = ShadowCastingMode.Off;
        }

        // ---------------------------------------------------------------- colliders

        public static BoxCollider Box(Transform parent, string name, Vector3 center, Vector3 size, float yaw = 0f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            var bc = go.AddComponent<BoxCollider>();
            bc.size = size;
            return bc;
        }

        public static BoxCollider BoxRot(Transform parent, string name, Vector3 center, Vector3 size, Quaternion rot)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = center;
            go.transform.rotation = rot;
            var bc = go.AddComponent<BoxCollider>();
            bc.size = size;
            return bc;
        }

        /// <summary>Box collider around an instance's renderers (in its own rotated frame).</summary>
        public static BoxCollider FitBox(GameObject go, float shrink = 1f, float minY = -1f)
        {
            var bc = go.AddComponent<BoxCollider>();
            bool init = false;
            Bounds b = default;
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.sharedMesh == null) continue;
                if (mf.name.Contains("_LOD") && !mf.name.EndsWith("_LOD0")) continue;
                var m = go.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix;
                var mb = mf.sharedMesh.bounds;
                var c = m.MultiplyPoint3x4(mb.center);
                var e = mb.extents;
                var ax = new Vector3(Mathf.Abs(m.m00), Mathf.Abs(m.m10), Mathf.Abs(m.m20)) * e.x;
                var ay = new Vector3(Mathf.Abs(m.m01), Mathf.Abs(m.m11), Mathf.Abs(m.m21)) * e.y;
                var az = new Vector3(Mathf.Abs(m.m02), Mathf.Abs(m.m12), Mathf.Abs(m.m22)) * e.z;
                var wb = new Bounds(c, 2f * (ax + ay + az));
                if (!init) { b = wb; init = true; } else b.Encapsulate(wb);
            }
            var size = b.size;
            size.x *= shrink; size.z *= shrink;
            bc.center = b.center;
            bc.size = size;
            if (minY >= 0f && b.min.y < minY)
            {
                float top = b.max.y;
                bc.center = new Vector3(b.center.x, (top + minY) * 0.5f, b.center.z);
                bc.size = new Vector3(size.x, top - minY, size.z);
            }
            return bc;
        }

        // ---------------------------------------------------------------- materials

        static Texture2D T(string path) => AssetDatabase.LoadAssetAtPath<Texture2D>(path);

        static void EnsureDir(string dir)
        {
            if (AssetDatabase.IsValidFolder(dir)) return;
            string parent = Path.GetDirectoryName(dir).Replace('\\', '/');
            EnsureDir(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(dir));
        }

        static Material SaveMat(Material m, string name)
        {
            EnsureDir(MaterialsDir);
            string path = MaterialsDir + "/" + name + ".mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                existing.shader = m.shader;
                existing.CopyPropertiesFromMaterial(m);
                existing.shaderKeywords = m.shaderKeywords;
                existing.enableInstancing = m.enableInstancing;
                existing.renderQueue = m.renderQueue;
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(m);
                return existing;
            }
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        /// <summary>World-space triplanar PBR material (walls / floors that are scaled per room).</summary>
        public static Material Triplanar(string name, string albedo, string normal, string rough, string ao, Color tint,
            float tile, float smooth = 0.55f, float bump = 1f, bool rotate = false)
        {
            var m = new Material(Shader.Find("SilentHall/TriplanarPBR"));
            m.SetTexture("_MainTex", T(albedo));
            if (normal != null) m.SetTexture("_BumpMap", T(normal));
            if (rough != null) m.SetTexture("_RoughnessMap", T(rough));
            if (ao != null) m.SetTexture("_OcclusionMap", T(ao));
            m.SetColor("_Color", tint);
            m.SetFloat("_TileSize", tile);
            m.SetFloat("_Smoothness", smooth);
            m.SetFloat("_BumpScale", bump);
            m.SetFloat("_OcclusionStrength", ao != null ? 0.8f : 0f);
            m.SetFloat("_Rotate90", rotate ? 1f : 0f);
            m.enableInstancing = true;
            return SaveMat(m, name);
        }

        static string Acg(string id, string map) => $"{TP}ambientCG/{id}/{id}_1K-JPG_{map}.jpg";
        static string UserTex(string id, string map) => $"Assets/Textures/{id}/{id}_1K-JPG_{map}.jpg";

        /// <summary>Normal / data maps of the project's own texture sets must be imported as such.</summary>
        static void FixUserTextureImport()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Textures" }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                var ti = AssetImporter.GetAtPath(p) as TextureImporter;
                if (ti == null) continue;
                string f = Path.GetFileNameWithoutExtension(p).ToLowerInvariant();
                bool changed = false;
                if (f.Contains("normalgl") && ti.textureType != TextureImporterType.NormalMap)
                {
                    ti.textureType = TextureImporterType.NormalMap;
                    changed = true;
                }
                if ((f.Contains("roughness") || f.Contains("ambientocclusion") || f.Contains("displacement") || f.Contains("metalness")) && ti.sRGBTexture)
                {
                    ti.sRGBTexture = false;
                    changed = true;
                }
                if (changed) ti.SaveAndReimport();
            }
        }

        static T Load<T>(string path) where T : Object
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            if (a == null) throw new System.Exception("Missing asset " + path);
            return a;
        }

        static AudioClip Clip(string file) => Load<AudioClip>("Assets/Sounds/" + file);

        // ---------------------------------------------------------------- deterministic random

        static System.Random s_Rng = new System.Random(1887);
        static float Rnd(float a, float b) => a + (float)s_Rng.NextDouble() * (b - a);
        static int RndI(int a, int bExclusive) => s_Rng.Next(a, bExclusive);
        static T Pick<T>(IList<T> list) => list[s_Rng.Next(list.Count)];
    }
}

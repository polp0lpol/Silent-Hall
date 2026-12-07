using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SilentHall.EditorTools
{
    /// <summary>
    /// Off-screen renders for checking assets and scenes from the command line (batch mode with a graphics device).
    /// </summary>
    public static class PreviewRenderer
    {
        public static void RenderCamera(Camera cam, int w, int h, string file)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var prev = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            var active = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = active;
            cam.targetTexture = prev;
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllBytes(file, tex.EncodeToJPG(88));
            UnityEngine.Object.DestroyImmediate(tex);
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
        }

        static Bounds WorldBounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>Renders each model listed (asset paths) from four sides into outDir.</summary>
        public static void RenderModels(IEnumerable<string> paths, string outDir)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.58f, 0.62f);
            RenderSettings.ambientEquatorColor = new Color(0.4f, 0.4f, 0.42f);
            RenderSettings.ambientGroundColor = new Color(0.25f, 0.24f, 0.23f);
            var lgo = new GameObject("Key");
            var l = lgo.AddComponent<Light>();
            l.type = LightType.Directional;
            l.intensity = 1.1f;
            l.shadows = LightShadows.Soft;
            lgo.transform.rotation = Quaternion.Euler(40, 30, 0);
            var cgo = new GameObject("Cam");
            var cam = cgo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.33f, 0.36f, 0.4f);
            cam.fieldOfView = 35;
            foreach (var p in paths)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                if (prefab == null) { Debug.LogWarning("No model " + p); continue; }
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                var b = WorldBounds(inst);
                float r = b.extents.magnitude;
                float dist = r / Mathf.Sin(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.05f;
                cam.nearClipPlane = Mathf.Max(0.01f, dist - r * 2f);
                cam.farClipPlane = dist + r * 2f;
                string name = Path.GetFileNameWithoutExtension(p);
                var dirs = new (string tag, Vector3 dir)[]
                {
                    ("front", new Vector3(0.25f, 0.2f, 1f)), ("back", new Vector3(-0.25f, 0.2f, -1f)),
                    ("side", new Vector3(1f, 0.25f, 0.15f)), ("below", new Vector3(0.2f, -1f, 0.35f))
                };
                foreach (var (tag, dir) in dirs)
                {
                    cgo.transform.position = b.center + dir.normalized * dist;
                    cgo.transform.LookAt(b.center);
                    RenderCamera(cam, 512, 512, Path.Combine(outDir, name + "_" + tag + ".jpg"));
                }
                UnityEngine.Object.DestroyImmediate(inst);
            }
        }

        /// <summary>Optional light moved to every viewpoint before rendering (diagnostics).</summary>
        public static Light FollowLight;

        /// <summary>Renders the open scene from named viewpoints: "x,y,z|yaw,pitch|name;..."</summary>
        public static void RenderViews(string spec, string outDir, int w = 960, int h = 540)
        {
            var cgo = new GameObject("PreviewCam");
            var cam = cgo.AddComponent<Camera>();
            var main = Camera.main;
            if (main != null)
            {
                cam.CopyFrom(main);
                foreach (var comp in main.GetComponents<MonoBehaviour>())
                {
                    if (comp.GetType().Name == "CameraGrade")
                    {
                        var g = cgo.AddComponent(comp.GetType());
                        EditorUtility.CopySerialized(comp, g);
                    }
                }
            }
            cam.fieldOfView = 70;
            cam.targetDisplay = 0;
            foreach (var item in spec.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = item.Split('|');
                var p = parts[0].Split(',');
                var a = parts[1].Split(',');
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                float x = float.Parse(p[0], inv), z = float.Parse(p[2], inv);
                float y;
                if (p[1].StartsWith("g"))
                {
                    // height above the ground / floor under the point
                    float ground = 0f;
                    if (Physics.Raycast(new Vector3(x, 300f, z), Vector3.down, out RaycastHit hit, 600f, ~0, QueryTriggerInteraction.Ignore))
                        ground = hit.point.y;
                    else if (Terrain.activeTerrain != null)
                        ground = Terrain.activeTerrain.SampleHeight(new Vector3(x, 0f, z)) + Terrain.activeTerrain.transform.position.y;
                    y = ground + float.Parse(p[1].Substring(1), inv);
                }
                else y = float.Parse(p[1], inv);
                cgo.transform.position = new Vector3(x, y, z);
                if (FollowLight != null) FollowLight.transform.position = cgo.transform.position;
                cgo.transform.rotation = Quaternion.Euler(float.Parse(a[1], System.Globalization.CultureInfo.InvariantCulture),
                    float.Parse(a[0], System.Globalization.CultureInfo.InvariantCulture), 0);
                RenderCamera(cam, w, h, Path.Combine(outDir, parts[2] + ".jpg"));
            }
            UnityEngine.Object.DestroyImmediate(cgo);
        }
    }
}

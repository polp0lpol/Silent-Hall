using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace SilentHall.EditorTools
{
    /// <summary>Entry points for running the project's editor tooling from the command line (-executeMethod).</summary>
    public static class BatchTasks
    {
        static string ReportPath()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-shReport");
            if (i >= 0 && i + 1 < args.Length) return args[i + 1];
            return Path.Combine(Directory.GetCurrentDirectory(), "Logs", "silenthall_report.txt");
        }

        public static void Write(string text)
        {
            string p = ReportPath();
            Directory.CreateDirectory(Path.GetDirectoryName(p));
            File.WriteAllText(p, text, Encoding.UTF8);
            Debug.Log("[SilentHall] report written to " + p);
        }

        public static string Arg(string name, string def = null)
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : def;
        }

        public static void PreviewModels()
        {
            var list = Arg("-shArgs").Split(';').Where(s => s.Length > 0)
                .Select(s => s.StartsWith("Assets/") ? s : "Assets/ThirdParty/" + s).ToList();
            PreviewRenderer.RenderModels(list, Arg("-shOut"));
        }

        public static void ImportSetup()
        {
            var sb = new StringBuilder();
            sb.AppendLine(ThirdPartyMaterialBuilder.BuildAll());
            sb.AppendLine(DumpModels());
            Write(sb.ToString());
        }

        public static string DumpModels()
        {
            var sb = new StringBuilder();
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { "Assets/ThirdParty" }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(p);
                if (go == null) continue;
                var rs = go.GetComponentsInChildren<Renderer>(true);
                Bounds b = default;
                bool init = false;
                long tris = 0;
                foreach (var r in rs)
                {
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null)
                    {
                        var mb = mf.sharedMesh.bounds;
                        // transform mesh bounds into the model root's space
                        var m = go.transform.worldToLocalMatrix * r.transform.localToWorldMatrix;
                        var c = m.MultiplyPoint3x4(mb.center);
                        var e = mb.extents;
                        var ax = new Vector3(Mathf.Abs(m.m00), Mathf.Abs(m.m10), Mathf.Abs(m.m20)) * e.x;
                        var ay = new Vector3(Mathf.Abs(m.m01), Mathf.Abs(m.m11), Mathf.Abs(m.m21)) * e.y;
                        var az = new Vector3(Mathf.Abs(m.m02), Mathf.Abs(m.m12), Mathf.Abs(m.m22)) * e.z;
                        var wb = new Bounds(c, 2f * (ax + ay + az));
                        if (!init) { b = wb; init = true; } else b.Encapsulate(wb);
                        if (r.name.Contains("_LOD") && !r.name.EndsWith("_LOD0")) continue;
                        for (int sm = 0; sm < mf.sharedMesh.subMeshCount; sm++) tris += mf.sharedMesh.GetIndexCount(sm) / 3;
                    }
                }
                var lod = go.GetComponentsInChildren<LODGroup>(true);
                sb.Append($"MODEL {p} children={go.transform.childCount} renderers={rs.Length} lodGroups={lod.Length} tris(LOD0)={tris} ");
                sb.AppendLine($"center={b.center.ToString("F2")} size={b.size.ToString("F2")}");
                foreach (Transform t in go.transform)
                {
                    sb.AppendLine($"   - {t.name} pos={t.localPosition.ToString("F3")} rot={t.localEulerAngles.ToString("F1")} scale={t.localScale.ToString("F3")}");
                }
            }
            return sb.ToString();
        }

        internal static void Guarded(Func<string> task)
        {
            try
            {
                Write(task());
            }
            catch (Exception e)
            {
                Write("FAILED: " + e);
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        public static void BuildScene() => Guarded(ManorBuilder.Build);

        public static void BakeScene() => Guarded(ManorBuilder.Bake);

        public static void BuildAndBake() => Guarded(() => ManorBuilder.Build() + "\n" + ManorBuilder.Bake());

        public static void RunTests() => Guarded(ManorBuilder.RunSceneTests);

        /// <summary>Applies the forest path layout (terrain, trees, grass, props, walls, spawn) to the saved Game scene.</summary>
        public static void UpdateForest() => Guarded(ManorBuilder.UpdateForest);

        public static void UpdateRoof() => Guarded(ManorBuilder.UpdateRoof);

        /// <summary>Night look (moon, sky, ambient, fog, bounce, camera grade) on the saved Game scene, then rebake.</summary>
        public static void ApplyNightLighting() => Guarded(ManorBuilder.ApplyNightLighting);

        public static void ImageStats() => Guarded(ManorBuilder.ImageStats);

        public static void AddFlashlight() => Guarded(ManorBuilder.AddFlashlight);

        public static void FixDoorCases() => Guarded(ManorBuilder.FixDoorCases);

        public static void DarkenHouse() => Guarded(ManorBuilder.DarkenHouse);

        /// <summary>Windows player build of the scenes in the build settings into -shOut (outside the project);
        /// <c>-shFrameTiming 1</c> turns on Frame Timing Stats for that build.</summary>
        public static void BuildPlayer()
        {
            Guarded(() =>
            {
                string dir = Arg("-shOut");
                var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
                var opts = new BuildPlayerOptions
                {
                    scenes = scenes,
                    locationPathName = Path.Combine(dir, "SilentHall.exe"),
                    target = BuildTarget.StandaloneWindows64,
                    options = BuildOptions.None
                };
                // -shFrameTiming: CPU/GPU frame times for Diagnostics.PerfProbe, for this build only
                bool timing = PlayerSettings.enableFrameTimingStats;
                if (Arg("-shFrameTiming") != null) PlayerSettings.enableFrameTimingStats = true;
                UnityEditor.Build.Reporting.BuildReport report;
                try { report = BuildPipeline.BuildPlayer(opts); }
                finally { PlayerSettings.enableFrameTimingStats = timing; }
                var s = report.summary;
                var sb = new StringBuilder();
                sb.AppendLine($"Build {s.result}: {string.Join(", ", scenes)} -> {s.outputPath}");
                sb.AppendLine($"size {s.totalSize / (1024 * 1024)} MB, time {s.totalTime.TotalSeconds:0} s, errors {s.totalErrors}, warnings {s.totalWarnings}");
                foreach (var step in report.steps)
                    foreach (var m in step.messages)
                        if (m.type == LogType.Error || m.type == LogType.Exception || m.type == LogType.Warning)
                            sb.AppendLine($"  [{m.type}] {m.content.Split('\n')[0]}");
                if (s.result != UnityEditor.Build.Reporting.BuildResult.Succeeded) throw new Exception(sb.ToString());
                return sb.ToString();
            });
        }

        /// <summary>Prints transform and renderer bounds of the scene objects whose names contain any of -shArgs (';'-separated).</summary>
        public static void InspectScene()
        {
            Guarded(() =>
            {
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene(ManorBuilder.GameScenePath);
                var keys = Arg("-shArgs", "").Split(';').Where(s => s.Length > 0).ToArray();
                var sb = new StringBuilder();
                foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (!keys.Any(k => t.name.Contains(k))) continue;
                    var rs = t.GetComponentsInChildren<Renderer>(true);
                    string bounds = "";
                    if (rs.Length > 0)
                    {
                        var b = rs[0].bounds;
                        foreach (var r in rs) b.Encapsulate(r.bounds);
                        bounds = $" bounds min={b.min.ToString("F3")} max={b.max.ToString("F3")}";
                    }
                    var mats = string.Join(",", rs.SelectMany(r => r.sharedMaterials).Where(m => m != null).Select(m => m.name + "(" + m.shader.name + ")").Distinct());
                    sb.AppendLine($"{t.name} pos={t.position.ToString("F3")} rot={t.eulerAngles.ToString("F1")} scale={t.lossyScale.ToString("F2")}{bounds} mats={mats} active={t.gameObject.activeInHierarchy} layer={t.gameObject.layer}");
                    foreach (var r in rs)
                    {
                        var mf = r.GetComponent<MeshFilter>();
                        sb.AppendLine($"   r {r.name} enabled={r.enabled} shadow={r.shadowCastingMode} mesh={(mf != null && mf.sharedMesh != null ? mf.sharedMesh.name + " v" + mf.sharedMesh.vertexCount + " b" + mf.sharedMesh.bounds : "none")} lmIndex={r.lightmapIndex} probes={r.lightProbeUsage}");
                    }
                }
                return sb.ToString();
            });
        }

        /// <summary>
        /// Targeted fixes of the saved Game scene (QA 2026-12-07) without rebuilding it, so hand edits survive.
        /// Each object is moved only while it still sits where the manor builder put it; anything moved by hand is
        /// reported and left alone. The same values are in ManorBuilder.Furnish for future rebuilds.
        /// </summary>
        public static void ApplySceneFixes()
        {
            Guarded(() =>
            {
                var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(ManorBuilder.GameScenePath);
                var sb = new StringBuilder();
                var all = UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                int moved = 0;
                foreach (var (name, from, to) in new[]
                {
                    // living room: side table + lamp blocked the way from the hall door (0.6 m gap) -> north end of the sofa
                    ("Living_side_table_01", new Vector3(5.3f, 0.95f, -2.35f), new Vector3(5.42f, 0.95f, 0.06f)),
                    ("Living_side_table_01_vintage_oil_lamp", new Vector3(5.3f, 1.503f, -2.35f), new Vector3(5.42f, 1.503f, 0.06f)),
                    ("Living_side_table_01_vintage_oil_lamp_Light", new Vector3(5.3f, 1.953f, -2.35f), new Vector3(5.42f, 1.953f, 0.06f)),
                    // dining room: chairs tucked in, head chair moved off the kitchen door approach
                    ("Dining_dining_chair_02", new Vector3(-5.85f, 0.95f, -2.15f), new Vector3(-5.85f, 0.95f, -2.05f)),
                    ("Dining_dining_chair_02", new Vector3(-7.05f, 0.95f, -2.15f), new Vector3(-7.05f, 0.95f, -2.05f)),
                    ("Dining_dining_chair_02", new Vector3(-5.85f, 0.95f, -0.15f), new Vector3(-5.85f, 0.95f, -0.25f)),
                    ("Dining_dining_chair_02", new Vector3(-7.05f, 0.95f, -0.15f), new Vector3(-7.05f, 0.95f, -0.25f)),
                    ("Dining_dining_chair_02", new Vector3(-7.85f, 0.95f, -1.15f), new Vector3(-7.72f, 0.95f, -1.15f)),
                })
                {
                    var t = all.FirstOrDefault(x => x.name == name && (x.position - from).sqrMagnitude < 0.0004f);
                    if (t == null)
                    {
                        bool done = all.Any(x => x.name == name && (x.position - to).sqrMagnitude < 0.0004f);
                        sb.AppendLine($"{(done ? "already" : "SKIPPED (not at builder position, hand-edited?)")}: {name} {from} -> {to}");
                        continue;
                    }
                    Undo.RecordObject(t, "QA fix");
                    t.position = to;
                    moved++;
                    sb.AppendLine($"moved {name} {from} -> {to}");
                }
                // dining room: the wall drawer in the south-west corner closed every way to the kitchen door
                // -> smaller, on the front wall west of the window (with its jug and candle holders)
                foreach (var (name, from, to, yaw, scale) in new[]
                {
                    ("Dining_vintage_wooden_drawer_01", new Vector3(-8.15f, 0.95f, -2.757f), new Vector3(-8.33f, 0.95f, 0.558f), 180f, 0.6f),
                    ("Dining_vintage_wooden_drawer_01_jug_01", new Vector3(-7.9f, 1.77f, -2.757f), new Vector3(-8.53f, 1.604f, 0.53f), 180f, 0.85f),
                    ("Dining_vintage_wooden_drawer_01_brass_candleholders", new Vector3(-8.35f, 1.77f, -2.757f), new Vector3(-8.13f, 1.604f, 0.53f), 180f, 0.45f),
                })
                {
                    var t = all.FirstOrDefault(x => x.name == name && (x.position - from).sqrMagnitude < 0.0004f);
                    if (t == null)
                    {
                        bool done = all.Any(x => x.name == name && (x.position - to).sqrMagnitude < 0.0004f);
                        sb.AppendLine($"{(done ? "already" : "SKIPPED (not at builder position, hand-edited?)")}: {name} {from} -> {to}");
                        continue;
                    }
                    Undo.RecordObject(t, "QA fix");
                    t.position = to;
                    t.rotation = Quaternion.Euler(0f, yaw, 0f);
                    t.localScale = Vector3.one * scale;
                    moved++;
                    sb.AppendLine($"moved {name} {from} -> {to}, yaw {yaw}, scale {scale}");
                }
                // entrance / hall / stairwell lights (see ManorBuilder.EntranceLightBoost)
                foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    foreach (var b in ManorBuilder.EntranceLightBoost)
                    {
                        if (l.name != b.name) continue;
                        if (Mathf.Abs(l.intensity - b.intensity) < 0.001f && Mathf.Abs(l.range - b.range) < 0.001f) { sb.AppendLine($"already: {l.name} at {l.transform.position}"); continue; }
                        if (Mathf.Abs(l.intensity - b.oldIntensity) > 0.001f) { sb.AppendLine($"SKIPPED (hand-tuned, intensity {l.intensity}): {l.name} at {l.transform.position}"); continue; }
                        Undo.RecordObject(l, "QA light");
                        sb.AppendLine($"light {l.name} at {l.transform.position}: intensity {l.intensity} -> {b.intensity}, range {l.range} -> {b.range}");
                        l.intensity = b.intensity;
                        l.range = b.range;
                        moved++;
                    }
                if (!all.Any(x => x != null && x.name == ManorBuilder.LandingFillName))
                {
                    var parent = all.FirstOrDefault(x => x != null && x.name == "Stairwell_Chandelier_Light")?.parent;
                    var go = new GameObject(ManorBuilder.LandingFillName);
                    go.transform.SetParent(parent, false);
                    go.transform.position = ManorBuilder.LandingFillPos;
                    var l = go.AddComponent<Light>();
                    l.type = LightType.Point;
                    l.range = ManorBuilder.LandingFillRange;
                    l.intensity = ManorBuilder.LandingFillIntensity;
                    l.color = new Color(1f, 0.74f, 0.5f);
                    l.lightmapBakeType = LightmapBakeType.Baked;
                    l.shadows = LightShadows.Soft;
                    l.shadowRadius = 0.12f;
                    moved++;
                    sb.AppendLine($"added {go.name} at {go.transform.position} under {parent?.name}");
                }
                // wall panels: the ClassicWallPanel's finished face is its local -Z side at the pivot (relief into +Z); the
                // builder had it backwards, so each room looked through the backs of its own panels at the neighbour's
                // panels. The backs are culled on screen but block baked light -> black partitions, swapped wallpapers.
                // Turn every panel still in the builder's pose round onto the wall surface (see ManorBuilder.PanelRun).
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                var pier = all.FirstOrDefault(x => x != null && x.name == "PierCollider")?.GetComponent<BoxCollider>();
                int turned = 0;
                foreach (var t in all.Where(x => x != null && (x.name == "Panel" || x.name == "PierPanel")))
                {
                    string group = t.parent != null ? t.parent.name : "";
                    string state;
                    if (Mathf.Abs(t.localScale.z - 0.5f) > 0.01f || Mathf.Abs(Mathf.DeltaAngle(t.eulerAngles.y, Mathf.Round(t.eulerAngles.y / 90f) * 90f)) > 0.5f)
                        state = "skip";
                    else if (t.name == "Panel" && group.StartsWith("Partition_"))
                    {
                        bool alongX = group[10] == 'Z';
                        float line = float.Parse(group.Substring(11, group.LastIndexOf('_') - 11).Replace(',', '.'), inv);
                        float off = Mathf.Abs((alongX ? t.position.z : t.position.x) - line);
                        state = off < 0.02f ? "builder" : Mathf.Abs(off - ManorBuilder.PartitionHalf) < 0.02f ? "already" : "skip";
                    }
                    else if (t.name == "PierPanel" && pier != null)
                    {
                        var b = pier.bounds;
                        bool inside = t.position.x > b.min.x + 0.1f && t.position.x < b.max.x - 0.1f && t.position.z > b.min.z + 0.1f && t.position.z < b.max.z - 0.1f;
                        bool onSurface = Mathf.Abs(Mathf.Abs(t.position.x) - b.max.x) < 0.02f || Mathf.Abs(t.position.z - b.max.z) < 0.02f;
                        state = inside ? "builder" : onSurface ? "already" : "skip";
                    }
                    else state = "skip";
                    if (state == "builder")
                    {
                        Undo.RecordObject(t, "QA panel");
                        t.position += t.forward * ManorBuilder.PartitionHalf;
                        t.Rotate(0f, 180f, 0f, Space.World);
                        turned++;
                    }
                    else if (state == "skip")
                        sb.AppendLine($"SKIPPED panel (not in builder pose, hand-edited?): {group}/{t.name} at {t.position.ToString("F3")} yaw {t.eulerAngles.y:0}");
                }
                sb.AppendLine($"wall panels turned onto the wall surface: {turned}");
                moved += turned;
                // lightmap resolution of the relief modules (see ManorBuilder.PanelLightmapScale)
                int rescaled = 0;
                foreach (var mr in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    var mesh = mr.GetComponent<MeshFilter>()?.sharedMesh;
                    string path = mesh != null ? AssetDatabase.GetAssetPath(mesh) : "";
                    float oldScale, newScale;
                    if (path.EndsWith("ClassicWalls/ClassicWallPanel.fbx") && (mr.name == "Panel" || mr.name == "PierPanel")
                        || path.EndsWith("ClassicWalls/ClassicDoor.fbx") && mr.name == "Frame")
                    { oldScale = ManorBuilder.OldPanelLightmapScale; newScale = ManorBuilder.PanelLightmapScale; }
                    else if (path.EndsWith("ClassicWalls/ClassicCeiling.fbx"))
                    { oldScale = ManorBuilder.OldCeilingLightmapScale; newScale = ManorBuilder.CeilingLightmapScale; }
                    else continue;
                    var so = new SerializedObject(mr);
                    var prop = so.FindProperty("m_ScaleInLightmap");
                    if (Mathf.Abs(prop.floatValue - newScale) < 0.001f) continue;
                    if (Mathf.Abs(prop.floatValue - oldScale) > 0.001f) { sb.AppendLine($"SKIPPED lightmap scale (hand-tuned {prop.floatValue}): {mr.transform.parent?.name}/{mr.name}"); continue; }
                    prop.floatValue = newScale;
                    so.ApplyModifiedProperties();
                    rescaled++;
                }
                sb.AppendLine($"relief modules given a higher lightmap scale: {rescaled}");
                moved += rescaled;
                // double-sided GI on the exterior shell and the door frames (see ManorBuilder.DoubleSidedGI)
                int twoSided = 0;
                foreach (var t in all.Where(x => x != null && (x.name == "Mansion" && x.GetComponentsInChildren<MeshFilter>().Any(f => AssetDatabase.GetAssetPath(f.sharedMesh).EndsWith("AbandonedMansion/Mansion.fbx"))
                                                               || x.name == "Frame" && x.GetComponent<MeshFilter>() != null && AssetDatabase.GetAssetPath(x.GetComponent<MeshFilter>().sharedMesh).EndsWith("ClassicWalls/ClassicDoor.fbx"))))
                {
                    var mats = t.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m != null && !m.doubleSidedGI).Distinct().ToList();
                    if (mats.Count > 0) sb.AppendLine($"double-sided GI on {string.Join(", ", mats.Select(m => AssetDatabase.GetAssetPath(m)))} ({t.name})");
                    twoSided += ManorBuilder.DoubleSidedGI(t.gameObject);
                }
                if (twoSided > 0) AssetDatabase.SaveAssets();
                sb.AppendLine($"materials switched to double-sided GI: {twoSided}");
                moved += twoSided;
                sb.AppendLine($"{moved} object(s) moved");
                if (moved > 0)
                {
                    UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(scene);
                    UnityEditor.SceneManagement.EditorSceneManager.SaveScene(scene);
                }
                return sb.ToString();
            });
        }

        /// <summary>
        /// Dependency audit: everything under the folders in -shArgs (';'-separated, default Assets/ThirdParty) that is not
        /// used by the build scenes, prefabs, Resources, or named in the manor builder's source (it loads models by path).
        /// Also re-checks both scenes for missing scripts / references / materials.
        /// </summary>
        public static void AssetAudit()
        {
            Guarded(() =>
            {
                var sb = new StringBuilder();
                var roots = new System.Collections.Generic.List<string>();
                roots.AddRange(EditorBuildSettings.scenes.Select(s => s.path));
                roots.AddRange(AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }).Select(AssetDatabase.GUIDToAssetPath).Where(p => !p.StartsWith("Assets/ThirdParty/")));
                roots.AddRange(AssetDatabase.GetAllAssetPaths().Where(p => p.Contains("/Resources/") && !AssetDatabase.IsValidFolder(p)));
                var used = new System.Collections.Generic.HashSet<string>(AssetDatabase.GetDependencies(roots.ToArray(), true));
                // assets the builder loads by path (its source names them relative to Assets/ThirdParty/)
                string src = string.Join("\n", Directory.GetFiles("Assets/Scripts/Editor", "*.cs").Select(File.ReadAllText));
                foreach (var p in AssetDatabase.GetAllAssetPaths().Where(p => p.StartsWith("Assets/ThirdParty/")))
                {
                    string rel = p.Substring("Assets/ThirdParty/".Length);
                    string name = Path.GetFileNameWithoutExtension(p);
                    bool named = src.Contains("\"" + rel + "\"") || (rel.StartsWith("PolyHaven/") && src.Contains("Ph(\"" + name + "\")"));
                    if (named) foreach (var d in AssetDatabase.GetDependencies(p, true)) used.Add(d);
                }
                foreach (var folder in Arg("-shArgs", "Assets/ThirdParty").Split(';').Where(s => s.Length > 0))
                {
                    var files = AssetDatabase.GetAllAssetPaths().Where(p => p.StartsWith(folder + "/") && !AssetDatabase.IsValidFolder(p)).OrderBy(p => p).ToList();
                    var unused = files.Where(p => !used.Contains(p)).ToList();
                    long bytes = unused.Sum(p => new FileInfo(p).Length);
                    sb.AppendLine($"{folder}: {files.Count} assets, {files.Count - unused.Count} used, {unused.Count} unused ({bytes / 1024} KB)");
                    foreach (var p in unused) sb.AppendLine("   UNUSED " + p);
                }
                // scene health
                foreach (var scenePath in EditorBuildSettings.scenes.Select(s => s.path))
                {
                    var scene = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(scenePath);
                    int ms = 0, mr = 0, nm = 0, bad = 0;
                    foreach (var root in scene.GetRootGameObjects())
                        foreach (var t in root.GetComponentsInChildren<Transform>(true))
                        {
                            ms += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
                            foreach (var comp in t.GetComponents<Component>())
                            {
                                if (comp == null) continue;
                                var it = new SerializedObject(comp).GetIterator();
                                while (it.Next(true))
                                    if (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceValue == null && it.objectReferenceInstanceIDValue != 0)
                                    { mr++; if (mr < 10) sb.AppendLine($"   missing ref {scenePath}: {t.name}.{comp.GetType().Name}.{it.propertyPath}"); }
                            }
                            var r = t.GetComponent<Renderer>();
                            if (r == null) continue;
                            foreach (var m in r.sharedMaterials)
                            {
                                if (m == null) { nm++; continue; }
                                if (m.shader == null || !m.shader.isSupported || m.shader.name.Contains("InternalError")) bad++;
                            }
                        }
                    sb.AppendLine($"{scenePath}: missing scripts={ms}, missing references={mr}, null materials={nm}, broken shaders={bad}");
                }
                return sb.ToString();
            });
        }

        /// <summary>Dumps render settings, the game camera and the lights near the points in -shArgs ("x,z;x,z", radius 9 m).</summary>
        public static void LightingReport()
        {
            Guarded(() =>
            {
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene(ManorBuilder.GameScenePath);
                var sb = new StringBuilder();
                sb.AppendLine($"ambient mode={RenderSettings.ambientMode} sky={RenderSettings.ambientSkyColor} equator={RenderSettings.ambientEquatorColor} ground={RenderSettings.ambientGroundColor} intensity={RenderSettings.ambientIntensity}");
                sb.AppendLine($"fog={RenderSettings.fog} {RenderSettings.fogMode} color={RenderSettings.fogColor} density={RenderSettings.fogDensity}; reflection intensity={RenderSettings.reflectionIntensity}; skybox={RenderSettings.skybox?.name}");
                sb.AppendLine($"lightmaps={LightmapSettings.lightmaps.Length} mode={LightmapSettings.lightmapsMode}; lighting settings={Lightmapping.lightingSettings?.name} bake mode={Lightmapping.lightingSettings?.mixedBakeMode} indirect={Lightmapping.lightingSettings?.indirectScale} albedoBoost={Lightmapping.lightingSettings?.albedoBoost}");
                var cam = Camera.main;
                if (cam != null)
                {
                    sb.AppendLine($"camera {cam.name} fov={cam.fieldOfView} near={cam.nearClipPlane} far={cam.farClipPlane} hdr={cam.allowHDR} msaa={cam.allowMSAA} occlusion={cam.useOcclusionCulling} path={cam.renderingPath} localPos={cam.transform.localPosition}");
                    foreach (var mb in cam.GetComponents<MonoBehaviour>())
                        sb.AppendLine("   " + mb.GetType().Name + " " + EditorJsonUtility.ToJson(mb));
                }
                var pts = Arg("-shArgs", "").Split(';').Where(s => s.Length > 0)
                    .Select(s => s.Split(',')).Select(a => new Vector2(float.Parse(a[0], System.Globalization.CultureInfo.InvariantCulture), float.Parse(a[1], System.Globalization.CultureInfo.InvariantCulture))).ToArray();
                foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Include, FindObjectsSortMode.None).OrderBy(l => l.name))
                {
                    var p = l.transform.position;
                    bool near = l.type == LightType.Directional || pts.Length == 0 || pts.Any(q => Vector2.Distance(q, new Vector2(p.x, p.z)) < 9f);
                    if (!near) continue;
                    sb.AppendLine($"{l.name} {l.type} {l.lightmapBakeType} pos={p.ToString("F2")} int={l.intensity} range={l.range} color={l.color} bounce={l.bounceIntensity} shadows={l.shadows} mode={l.renderMode} enabled={l.enabled && l.gameObject.activeInHierarchy}");
                }
                return sb.ToString();
            });
        }

        /// <summary>
        /// Raycasts from the rays in -shArgs ("x,y,z|dx,dy,dz;...") and reports the lightmap state of the renderer hit
        /// (static flags, receive GI, lightmap index/scale-offset, scale in lightmap, UV2) and the baked texel there.
        /// </summary>
        static readonly System.Collections.Generic.Dictionary<int, Texture2D> s_LightmapCopies = new System.Collections.Generic.Dictionary<int, Texture2D>();

        public static void SurfaceReport()
        {
            Guarded(() =>
            {
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene(ManorBuilder.GameScenePath);
                Physics.SyncTransforms();
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                Vector3 V(string s) { var a = s.Split(','); return new Vector3(float.Parse(a[0], inv), float.Parse(a[1], inv), float.Parse(a[2], inv)); }
                var sb = new StringBuilder();
                var maps = LightmapSettings.lightmaps;
                sb.AppendLine($"lightmaps: {string.Join(", ", maps.Select(m => m.lightmapColor != null ? m.lightmapColor.name + " " + m.lightmapColor.width + "x" + m.lightmapColor.height : "null"))}");
                // temporary mesh colliders on layer 31 so the ray hits the visible surfaces (scene is not saved)
                foreach (var rr in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    var mf = rr.GetComponent<MeshFilter>();
                    if (mf == null || mf.sharedMesh == null || rr.GetComponent<LODGroup>() != null) continue;
                    var go = new GameObject("QA_RayProxy") { layer = 31 };
                    go.transform.SetParent(rr.transform, false);
                    go.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
                }
                Physics.SyncTransforms();
                Physics.queriesHitBackfaces = true;   // the lightmapper's rays see back faces too
                foreach (var terrain in Terrain.activeTerrains)
                {
                    var td = terrain.terrainData;
                    sb.AppendLine($"terrain {terrain.name} at {terrain.transform.position} size={td.size} static={(GameObjectUtility.GetStaticEditorFlags(terrain.gameObject) & StaticEditorFlags.ContributeGI) != 0} holesRes={td.holesResolution} castShadows={terrain.shadowCastingMode}");
                    foreach (var q in new[] { new Vector3(1.75f, 0f, 0.14f), new Vector3(0f, 0f, -1.5f), new Vector3(0f, 0f, -5f), new Vector3(-6f, 0f, -1f), new Vector3(6f, 0f, -4f), new Vector3(0f, 0f, 4f) })
                    {
                        float hgt = terrain.SampleHeight(q) + terrain.transform.position.y;
                        var local = q - terrain.transform.position;
                        int hx = Mathf.Clamp(Mathf.RoundToInt(local.x / td.size.x * td.holesResolution), 0, td.holesResolution - 1);
                        int hz = Mathf.Clamp(Mathf.RoundToInt(local.z / td.size.z * td.holesResolution), 0, td.holesResolution - 1);
                        bool solid = td.GetHoles(hx, hz, 1, 1)[0, 0];
                        sb.AppendLine($"   terrain height at ({q.x}, {q.z}) = {hgt:0.00}, surface {(solid ? "solid" : "HOLE")}");
                    }
                }
                if (Arg("-shDumpLightmaps") != null)
                {
                    // PNG previews of the baked lightmaps (needs graphics: run without -nographics)
                    string dir = Arg("-shDumpLightmaps");
                    Directory.CreateDirectory(dir);
                    for (int i = 0; i < maps.Length; i++)
                    {
                        var src = maps[i].lightmapColor;
                        if (src == null) continue;
                        var rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                        Graphics.Blit(src, rt);
                        var prev = RenderTexture.active;
                        RenderTexture.active = rt;
                        var tex = new Texture2D(src.width, src.height, TextureFormat.RGB24, false);
                        tex.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0);
                        tex.Apply();
                        RenderTexture.active = prev;
                        RenderTexture.ReleaseTemporary(rt);
                        s_LightmapCopies[i] = tex;
                        var px = tex.GetPixels();
                        float mean = px.Average(c => c.grayscale), lit = px.Count(c => c.grayscale > 0.05f) / (float)px.Length;
                        sb.AppendLine($"lightmap {i} {AssetDatabase.GetAssetPath(src)} format={src.graphicsFormat} mean={mean:0.000} texels>0.05: {lit:P0}");
                        File.WriteAllBytes(Path.Combine(dir, $"lightmap-{i}.png"), tex.EncodeToPNG());
                    }
                }
                if (Arg("-shLights") != null)
                    foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Where(l => l.name.Contains(Arg("-shLights"))))
                    {
                        var p = l.transform.position;
                        sb.AppendLine($"light {l.name} at {p.ToString("F2")} bake={l.lightmapBakeType} baked={l.bakingOutput.isBaked} type={l.bakingOutput.lightmapBakeType} shadows={l.shadows} radius={l.shadowRadius} cull={l.cullingMask}");
                        foreach (var rr in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                                     .Where(x => x.bounds.SqrDistance(p) < 0.09f && x.bounds.size.magnitude < 3f && x.gameObject.layer != 31))
                            sb.AppendLine($"   near {rr.name} (parent {rr.transform.parent?.name}) static={(GameObjectUtility.GetStaticEditorFlags(rr.gameObject) & StaticEditorFlags.ContributeGI) != 0} shadows={rr.shadowCastingMode} enabled={rr.enabled} bounds={rr.bounds.center.ToString("F2")}/{rr.bounds.size.ToString("F2")} mats={string.Join("/", rr.sharedMaterials.Select(m => m != null ? m.name + ":" + m.shader.name + ":" + m.GetTag("RenderType", false) : "null"))}");
                    }
                // hemisphere test like the lightmapper's texel validity check: share of rays from a surface point whose first
                // hit (static GI geometry only, LOD0 only) is a back face, and which objects those back faces belong to
                bool GiHit(RaycastHit h)
                {
                    var r = h.collider.transform.parent.GetComponent<MeshRenderer>();
                    if ((GameObjectUtility.GetStaticEditorFlags(r.gameObject) & StaticEditorFlags.ContributeGI) == 0 || r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off) return false;
                    var lg = r.GetComponentInParent<LODGroup>();
                    if (lg != null) { var lods = lg.GetLODs(); if (lods.Length > 0 && !lods[0].renderers.Contains(r)) return false; }
                    return true;
                }
                if (Arg("-shHemi") != null)
                    foreach (var pt in Arg("-shHemi").Split(';').Where(s => s.Length > 0))
                    {
                        var parts = pt.Split('|');
                        Vector3 o = V(parts[0]), n = V(parts[1]).normalized;
                        var rnd = new System.Random(1);
                        int total = 0, back = 0, miss = 0;
                        var who = new System.Collections.Generic.Dictionary<string, int>();
                        var t1 = Vector3.Cross(n, Mathf.Abs(n.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                        var t2 = Vector3.Cross(n, t1);
                        for (int k = 0; k < 400; k++)
                        {
                            double u1 = rnd.NextDouble(), u2 = rnd.NextDouble();
                            float rr = Mathf.Sqrt((float)u1), phi = (float)(2 * Math.PI * u2);
                            var d = (t1 * (rr * Mathf.Cos(phi)) + t2 * (rr * Mathf.Sin(phi)) + n * Mathf.Sqrt(Mathf.Max(0f, 1f - (float)u1))).normalized;
                            var first = Physics.RaycastAll(o + n * 0.01f, d, 40f, 1 << 31, QueryTriggerInteraction.Collide).Where(GiHit).OrderBy(h => h.distance).Cast<RaycastHit?>().FirstOrDefault();
                            total++;
                            if (first == null) { miss++; continue; }
                            var h0 = first.Value;
                            var hr = h0.collider.transform.parent.GetComponent<MeshRenderer>();
                            if (Vector3.Dot(h0.normal, d) > 0f && !hr.sharedMaterials.Any(m => m != null && m.doubleSidedGI))
                            {
                                back++;
                                var r = h0.collider.transform.parent;
                                string key = (r.parent != null ? r.parent.name + "/" : "") + r.name;
                                who[key] = who.TryGetValue(key, out var c) ? c + 1 : 1;
                            }
                        }
                        sb.AppendLine($"hemisphere at {o.ToString("F2")} n={n.ToString("F2")}: back faces {back}/{total} ({back / (float)total:P0}), sky/miss {miss}");
                        foreach (var kv in who.OrderByDescending(kv => kv.Value).Take(8))
                            sb.AppendLine($"   {kv.Value,4} {kv.Key}");
                    }
                foreach (var ray in Arg("-shArgs", "").Split(';').Where(s => s.Length > 0))
                {
                    var parts = ray.Split('|');
                    Vector3 o = V(parts[0]), d = V(parts[1]).normalized;
                    sb.AppendLine($"ray {o.ToString("F2")} -> {d.ToString("F2")}");
                    foreach (var hit in Physics.RaycastAll(o, d, 12f, 1 << 31, QueryTriggerInteraction.Collide).OrderBy(h => h.distance).Take(4))
                    {
                        var rr = hit.collider.transform.parent.GetComponent<MeshRenderer>();
                        var mesh = rr.GetComponent<MeshFilter>().sharedMesh;
                        var so = new SerializedObject(rr);
                        float scale = so.FindProperty("m_ScaleInLightmap")?.floatValue ?? -1f;
                        var flags = GameObjectUtility.GetStaticEditorFlags(rr.gameObject);
                        bool lod = rr.GetComponentInParent<LODGroup>() != null;
                        string face = Vector3.Dot(hit.normal, d) > 0f ? "BACKFACE " : "";
                        sb.AppendLine($"   {face}hit {rr.name} at {hit.point.ToString("F2")} d={hit.distance:0.00} normal={hit.normal.ToString("F2")} [{AssetDatabase.GetAssetPath(mesh)} : {mesh.name}] mats={string.Join("/", rr.sharedMaterials.Select(m => m != null ? m.name : "null"))}");
                        sb.AppendLine($"      parent={rr.transform.parent?.name} static={(flags & StaticEditorFlags.ContributeGI) != 0} receiveGI={rr.receiveGI} lmIndex={rr.lightmapIndex} lmST={rr.lightmapScaleOffset.ToString("F4")} scaleInLM={scale} uv2={(mesh.uv2 != null && mesh.uv2.Length > 0)} lod={lod} lossyScale={rr.transform.lossyScale.ToString("F2")} lmUV={hit.textureCoord2.ToString("F3")} shadows={rr.shadowCastingMode}");
                        if (s_LightmapCopies.TryGetValue(rr.lightmapIndex, out var lmTex) && hit.distance > 0.1f)
                        {
                            // the renderer's own rectangle of the lightmap, and the texel at the hit
                            var st = rr.lightmapScaleOffset;
                            int x0 = Mathf.FloorToInt(st.z * lmTex.width), y0 = Mathf.FloorToInt(st.w * lmTex.height);
                            int w = Mathf.Max(1, Mathf.CeilToInt(st.x * lmTex.width)), h = Mathf.Max(1, Mathf.CeilToInt(st.y * lmTex.height));
                            var crop = new Texture2D(w, h, TextureFormat.RGB24, false);
                            crop.SetPixels(lmTex.GetPixels(x0, y0, Mathf.Min(w, lmTex.width - x0), Mathf.Min(h, lmTex.height - y0)).Concat(new Color[Math.Max(0, w * h - Mathf.Min(w, lmTex.width - x0) * Mathf.Min(h, lmTex.height - y0))]).Take(w * h).ToArray());
                            crop.Apply();
                            var lmuv = new Vector2(hit.textureCoord2.x * st.x + st.z, hit.textureCoord2.y * st.y + st.w);
                            var texel = lmTex.GetPixelBilinear(lmuv.x, lmuv.y);
                            string f = Path.Combine(Arg("-shDumpLightmaps"), $"crop_{rr.name}_{rr.transform.position.x:0.00}_{rr.transform.position.z:0.00}.png");
                            File.WriteAllBytes(f, crop.EncodeToPNG());
                            sb.AppendLine($"      lightmap texel at hit: {texel} ({w}x{h} texel rect -> {Path.GetFileName(f)})");
                        }
                        sb.AppendLine($"      pos={rr.transform.position.ToString("F3")} yaw={rr.transform.eulerAngles.y:0} meshBounds c={mesh.bounds.center.ToString("F3")} size={mesh.bounds.size.ToString("F3")} localHit={rr.transform.InverseTransformPoint(hit.point).ToString("F3")} localN={rr.transform.InverseTransformDirection(hit.normal).ToString("F2")}");
                    }
                }
                return sb.ToString();
            });
        }

        /// <summary>
        /// Draws the lightmap UVs (uv2) of the meshes in the model files in -shArgs (';'-separated) into PNGs in -shOut and
        /// reports how much of the UV area is covered more than once (overlapping islands bake garbage).
        /// Colour: red = faces looking to local -Z (the finished side), green = +Z, blue = sideways/up/down.
        /// </summary>
        public static void UvReport()
        {
            Guarded(() =>
            {
                var sb = new StringBuilder();
                string dir = Arg("-shOut");
                Directory.CreateDirectory(dir);
                const int N = 512;
                foreach (var path in Arg("-shArgs", "").Split(';').Where(s => s.Length > 0))
                    foreach (var mesh in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>())
                    {
                        var uv = new System.Collections.Generic.List<Vector2>();
                        mesh.GetUVs(1, uv);
                        if (uv.Count == 0) { sb.AppendLine($"{path} : {mesh.name}: no uv2"); continue; }
                        var v = mesh.vertices;
                        var tris = mesh.triangles;
                        var count = new int[N * N];
                        var col = new Color32[N * N];
                        float area3d = 0f, areaUv = 0f;
                        for (int t = 0; t < tris.Length; t += 3)
                        {
                            Vector3 a = v[tris[t]], b = v[tris[t + 1]], c = v[tris[t + 2]];
                            var n = Vector3.Cross(b - a, c - a);
                            area3d += n.magnitude * 0.5f;
                            n.Normalize();
                            var color = n.z < -0.7f ? new Color32(255, 60, 60, 255) : n.z > 0.7f ? new Color32(60, 255, 60, 255) : new Color32(70, 110, 255, 255);
                            Vector2 p0 = uv[tris[t]] * N, p1 = uv[tris[t + 1]] * N, p2 = uv[tris[t + 2]] * N;
                            areaUv += Mathf.Abs((p1.x - p0.x) * (p2.y - p0.y) - (p2.x - p0.x) * (p1.y - p0.y)) * 0.5f / (N * N);
                            int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(p0.x, Mathf.Min(p1.x, p2.x)))), x1 = Mathf.Min(N - 1, Mathf.CeilToInt(Mathf.Max(p0.x, Mathf.Max(p1.x, p2.x))));
                            int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(p0.y, Mathf.Min(p1.y, p2.y)))), y1 = Mathf.Min(N - 1, Mathf.CeilToInt(Mathf.Max(p0.y, Mathf.Max(p1.y, p2.y))));
                            float E(Vector2 p, Vector2 q, Vector2 r) => (q.x - p.x) * (r.y - p.y) - (q.y - p.y) * (r.x - p.x);
                            float area = E(p0, p1, p2);
                            if (Mathf.Abs(area) < 1e-6f) continue;
                            for (int y = y0; y <= y1; y++)
                                for (int x = x0; x <= x1; x++)
                                {
                                    var q = new Vector2(x + 0.5f, y + 0.5f);
                                    float w0 = E(p1, p2, q) / area, w1 = E(p2, p0, q) / area, w2 = E(p0, p1, q) / area;
                                    if (w0 < 0 || w1 < 0 || w2 < 0) continue;
                                    count[y * N + x]++;
                                    col[y * N + x] = color;
                                }
                        }
                        int covered = count.Count(k => k > 0), multi = count.Count(k => k > 1);
                        for (int i = 0; i < col.Length; i++) if (count[i] > 1) col[i] = new Color32(255, 255, 255, 255);
                        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false);
                        tex.SetPixels32(col);
                        tex.Apply();
                        string file = Path.Combine(dir, Path.GetFileNameWithoutExtension(path) + "_" + mesh.name + "_uv2.png");
                        File.WriteAllBytes(file, tex.EncodeToPNG());
                        sb.AppendLine($"{path} : {mesh.name}: verts={mesh.vertexCount} tris={tris.Length / 3} 3D area={area3d:0.00} m2, uv2 area used={areaUv:P0}, covered texels={covered} ({covered / (float)(N * N):P0}), covered more than once={multi} ({(covered > 0 ? multi / (float)covered : 0f):P1}) -> {file}");
                    }
                return sb.ToString();
            });
        }

        /// <summary>Opens the Game scene and renders the viewpoints given in -shArgs into -shOut.</summary>
        public static void RenderScene()
        {
            Guarded(() =>
            {
                UnityEditor.SceneManagement.EditorSceneManager.OpenScene(ManorBuilder.GameScenePath);
                if (Arg("-shRealtime") == "1")
                {
                    // preview before baking: show baked-only lights in realtime (scene is not saved)
                    foreach (var l in UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                        if (l.lightmapBakeType == LightmapBakeType.Baked) { l.lightmapBakeType = LightmapBakeType.Realtime; l.shadows = LightShadows.None; }
                }
                if (Arg("-shStdWalls") == "1")
                {
                    // diagnostic: draw triplanar architecture with plain Standard copies (scene is not saved)
                    var copies = new System.Collections.Generic.Dictionary<Material, Material>();
                    foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                    {
                        var mats = r.sharedMaterials;
                        bool changed = false;
                        for (int i = 0; i < mats.Length; i++)
                        {
                            if (mats[i] == null || mats[i].shader.name != "SilentHall/TriplanarPBR") continue;
                            if (!copies.TryGetValue(mats[i], out var c))
                            {
                                c = new Material(Shader.Find("Standard")) { color = mats[i].GetColor("_Color") };
                                c.mainTexture = mats[i].GetTexture("_MainTex");
                                copies[mats[i]] = c;
                            }
                            mats[i] = c;
                            changed = true;
                        }
                        if (changed) r.sharedMaterials = mats;
                    }
                }
                if (Arg("-shWhite") == "1")
                {
                    // diagnostic: every opaque surface plain white, so the frame shows the baked lighting itself (scene is not saved)
                    var white = new Material(Shader.Find("Standard")) { color = Color.white };
                    white.SetFloat("_Glossiness", 0f);
                    foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                    {
                        if (r is ParticleSystemRenderer) continue;
                        var mats = r.sharedMaterials;
                        for (int i = 0; i < mats.Length; i++) mats[i] = white;
                        r.sharedMaterials = mats;
                    }
                }
                if (Arg("-shProbeLight") == "1")
                {
                    // diagnostic: a bright realtime light that follows the preview camera (scene is not saved)
                    var go = new GameObject("QA_ProbeLight");
                    var l = go.AddComponent<Light>();
                    l.type = LightType.Point; l.range = 12f; l.intensity = 3f; l.shadows = LightShadows.None; l.renderMode = LightRenderMode.ForcePixel;
                    PreviewRenderer.FollowLight = l;
                }
                float savedShadowDistance = QualitySettings.shadowDistance;
                if (Arg("-shShadowDistance") != null)   // diagnostic, restored below (QualitySettings would be saved on exit)
                    QualitySettings.shadowDistance = float.Parse(Arg("-shShadowDistance"), System.Globalization.CultureInfo.InvariantCulture);
                if (Arg("-shMoonShadows") == "0" && RenderSettings.sun != null)
                    RenderSettings.sun.shadows = LightShadows.None;   // diagnostic: baked shadowmask only (scene is not saved)
                Physics.SyncTransforms();
                try { PreviewRenderer.RenderViews(Arg("-shArgs"), Arg("-shOut"), int.Parse(Arg("-shW", "960")), int.Parse(Arg("-shH", "540"))); }
                finally { QualitySettings.shadowDistance = savedShadowDistance; }
                return "rendered";
            });
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using System.Text;
using SilentHall.Gameplay;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.UI;

namespace SilentHall.EditorTools
{
    /// <summary>
    /// Scene assembly entry points: player, UI, audio, lighting, probes, quality and the bake.
    /// </summary>
    public static partial class ManorBuilder
    {
        public const string GameScenePath = "Assets/Scenes/Game.unity";
        const string StormClipPath = "Assets/Sounds/rain-weather-lightning-thunder.mp3";
        const string LightingPath = "Assets/Scenes/Game/GameLighting.lighting";
        const string UsedListPath = "Assets/Scenes/Game/UsedModels.txt";

        static readonly Vector3 MoonEuler = new Vector3(32f, 205f, 0f);

        // ---------------------------------------------------------------- entry points

        [MenuItem("Silent Hall/Build Game Scene")]
        static void BuildMenu() => Debug.Log(Build());

        [MenuItem("Silent Hall/Bake Game Scene Lighting")]
        static void BakeMenu() => Debug.Log(Bake());

        /// <summary>Rebuilds the whole Game scene from the imported assets and saves it.</summary>
        public static string Build()
        {
            var log = new StringBuilder();
            ResetState();
            EnsureShellReadable();
            FixUserTextureImport();
            ConfigureAudioImport();
            float[] thunder = AnalyzeThunder(StormClipPath, log);

            var scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
            foreach (var go in scene.GetRootGameObjects()) Object.DestroyImmediate(go);

            var env = Group("Environment").transform;
            var forest = Group("Forest").transform;
            var exterior = Group("Exterior").transform;
            var manor = Group("Manor").transform;
            var interior = Group("Interior").transform;
            var lighting = Group("Lighting").transform;
            var audio = Group("Audio").transform;
            var interactables = Group("Interactables").transform;
            var playerRoot = Group("Player").transform;
            var ui = Group("UI").transform;

            s_Path = SamplePath();
            DefineRooms();

            BuildTerrain(env);
            BuildManorExterior(manor);

            BuildShell(interior);
            BuildPartitions(interior);
            BuildStairs(interior, R("Hall").wall);
            BuildFloorsAndCeilings(interior);
            Furnish(interior);
            BuildInteriorFinish(interior);
            s_Lights.SetParent(lighting, true);

            PlantForest(forest);
            PaintGrass();
            DressForest(forest);
            BuildBoundaries(forest);

            var extLights = Group("ExteriorLights", lighting).transform;
            BuildGrounds(exterior, interactables, extLights);

            int unblocked = UnblockLights(scene);
            log.AppendLine($"Light fixtures set to not cast shadows (so their own bulbs/shades do not block the light): {unblocked}");

            var flash = BuildAtmosphere(lighting);
            BuildProbes(lighting);

            var (fps, cam) = BuildPlayer(playerRoot);
            BuildAudio(audio, cam.transform, flash, thunder);
            BuildUI(ui);

            var boot = new GameObject("GameBootstrap");
            boot.transform.SetParent(playerRoot, false);
            var spawn = new GameObject("SpawnPoint");
            spawn.transform.SetParent(playerRoot, false);
            spawn.transform.position = SpawnPosition;
            spawn.transform.rotation = Quaternion.LookRotation(SpawnForward, Vector3.up);
            var gb = boot.AddComponent<GameBootstrap>();
            gb.player = fps;
            gb.spawnPoint = spawn.transform;

            SetupLightingSettings();
            ApplyQuality();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();

            System.IO.File.WriteAllLines(UsedListPath, s_Used.OrderBy(s => s));
            AssetDatabase.ImportAsset(UsedListPath);

            log.AppendLine($"Scene built: rooms={s_Rooms.Count} doors={s_Doors.Count} models used={s_Used.Count}");
            log.AppendLine($"Spawn {SpawnPosition} forward {SpawnForward}; path samples {s_Path.Count}, length {PathLength():0.0} m");
            log.AppendLine(SceneStats(scene));
            return log.ToString();
        }

        /// <summary>Bakes lightmaps, light/reflection probes and occlusion culling for the Game scene.</summary>
        public static string Bake()
        {
            var sb = new StringBuilder();
            var scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Single);
            var ls = AssetDatabase.LoadAssetAtPath<LightingSettings>(LightingPath);
            if (ls != null) Lightmapping.lightingSettings = ls;
            var t0 = System.DateTime.Now;
            bool ok = Lightmapping.Bake();
            sb.AppendLine($"Lightmapping.Bake ok={ok} in {(System.DateTime.Now - t0).TotalSeconds:0}s, lightmaps={LightmapSettings.lightmaps.Length}");
            foreach (var lm in LightmapSettings.lightmaps)
                if (lm.lightmapColor != null) sb.AppendLine($"  lightmap {lm.lightmapColor.width}x{lm.lightmapColor.height}");

            StaticOcclusionCulling.smallestOccluder = 1.5f;
            StaticOcclusionCulling.smallestHole = 0.2f;
            StaticOcclusionCulling.backfaceThreshold = 100f;
            t0 = System.DateTime.Now;
            bool oc = StaticOcclusionCulling.Compute();
            sb.AppendLine($"Occlusion culling ok={oc} in {(System.DateTime.Now - t0).TotalSeconds:0}s, size={StaticOcclusionCulling.umbraDataSize} bytes");
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            return sb.ToString();
        }

        static void ResetState()
        {
            s_Prefabs.Clear();
            s_Bounds.Clear();
            s_Used.Clear();
            s_Rooms.Clear();
            s_Doors.Clear();
            s_Rng = new System.Random(1887);
            s_Terrain = null;
            s_Path = null;
            s_NoteLantern = null;
        }

        static float PathLength()
        {
            float l = 0f;
            for (int i = 1; i < s_Path.Count; i++) l += Vector2.Distance(s_Path[i - 1], s_Path[i]);
            return l;
        }

        static string SceneStats(UnityEngine.SceneManagement.Scene scene)
        {
            int renderers = 0, lights = 0, colliders = 0, lods = 0;
            long tris = 0;
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    renderers++;
                    if (r.name.Contains("_LOD") && !r.name.EndsWith("_LOD0")) continue;
                    var mf = r.GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null)
                        for (int s = 0; s < mf.sharedMesh.subMeshCount; s++) tris += mf.sharedMesh.GetIndexCount(s) / 3;
                }
                lights += root.GetComponentsInChildren<Light>(true).Length;
                colliders += root.GetComponentsInChildren<Collider>(true).Length;
                lods += root.GetComponentsInChildren<LODGroup>(true).Length;
            }
            return $"renderers={renderers} lights={lights} colliders={colliders} lodGroups={lods} trisLOD0(objects, no terrain trees)={tris}";
        }

        // ---------------------------------------------------------------- import settings needed by the build

        static void EnsureShellReadable()
        {
            const string p = TP + "Sketchfab/AbandonedMansion/MansionInteriorShell.fbx";
            var mi = AssetImporter.GetAtPath(p) as ModelImporter;
            if (mi != null && !mi.isReadable)
            {
                mi.isReadable = true;
                mi.SaveAndReimport();
            }
        }

        static void SetAudio(string file, AudioClipLoadType load, float quality, bool mono)
        {
            string p = "Assets/Sounds/" + file;
            var imp = AssetImporter.GetAtPath(p) as AudioImporter;
            if (imp == null) return;
            var s = imp.defaultSampleSettings;
            bool same = s.loadType == load && s.compressionFormat == AudioCompressionFormat.Vorbis &&
                        Mathf.Abs(s.quality - quality) < 0.01f && imp.forceToMono == mono;
            if (same) return;
            s.loadType = load;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = quality;
            imp.defaultSampleSettings = s;
            imp.forceToMono = mono;
            imp.SaveAndReimport();
        }

        /// <summary>Long beds stream from disk, loops stay compressed in memory, short one-shots are decompressed.</summary>
        static void ConfigureAudioImport()
        {
            SetAudio("rain-weather-lightning-thunder.mp3", AudioClipLoadType.Streaming, 0.5f, false);
            SetAudio("wind-outside-room-tone.mp3", AudioClipLoadType.Streaming, 0.45f, false);
            SetAudio("room-tone.mp3", AudioClipLoadType.CompressedInMemory, 0.45f, false);
            SetAudio("void-ambience.mp3", AudioClipLoadType.CompressedInMemory, 0.45f, true);
            SetAudio("footsteps-on-earth.mp3", AudioClipLoadType.CompressedInMemory, 0.5f, true);
            SetAudio("walking-on-a-gravel.mp3", AudioClipLoadType.CompressedInMemory, 0.5f, true);
            SetAudio("walking-on-a-wooden-floor.mp3", AudioClipLoadType.CompressedInMemory, 0.5f, true);
            SetAudio("foot-steps-on-carpet.mp3", AudioClipLoadType.CompressedInMemory, 0.5f, true);
            SetAudio("clock-ticking_1.mp3", AudioClipLoadType.CompressedInMemory, 0.5f, true);
            SetAudio("clock-ticking_2.mp3", AudioClipLoadType.CompressedInMemory, 0.5f, true);
            SetAudio("door-creaking.mp3", AudioClipLoadType.DecompressOnLoad, 0.6f, true);
            SetAudio("door-close.mp3", AudioClipLoadType.DecompressOnLoad, 0.6f, true);
            SetAudio("parchment.mp3", AudioClipLoadType.DecompressOnLoad, 0.6f, false);
            SetAudio("paper-flipping.mp3", AudioClipLoadType.DecompressOnLoad, 0.6f, false);
        }

        /// <summary>
        /// Finds the thunder onsets in the storm recording (low-frequency energy bursts against a running median),
        /// so the lightning flashes can be timed just ahead of the thunder that is actually heard.
        /// </summary>
        static float[] AnalyzeThunder(string path, StringBuilder log)
        {
            var imp = AssetImporter.GetAtPath(path) as AudioImporter;
            if (imp == null) return new float[0];
            var keep = imp.defaultSampleSettings;
            var tmp = keep;
            tmp.loadType = AudioClipLoadType.DecompressOnLoad;
            imp.defaultSampleSettings = tmp;
            imp.SaveAndReimport();
            var result = new List<float>();
            try
            {
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                clip.LoadAudioData();
                int sr = clip.frequency, ch = clip.channels, total = clip.samples;
                int win = sr / 20; // 50 ms
                var env = new List<float>();
                float lp = 0f, lp2 = 0f, a = Mathf.Exp(-2f * Mathf.PI * 160f / sr);
                double acc = 0;
                int cnt = 0;
                var buf = new float[sr * ch];
                for (int off = 0; off < total; off += sr)
                {
                    int n = Mathf.Min(sr, total - off);
                    if (n * ch != buf.Length) buf = new float[n * ch];
                    if (!clip.GetData(buf, off)) break;
                    for (int i = 0; i < n; i++)
                    {
                        float m = 0f;
                        for (int c = 0; c < ch; c++) m += buf[i * ch + c];
                        m /= ch;
                        lp = a * lp + (1f - a) * m;
                        lp2 = a * lp2 + (1f - a) * lp;
                        acc += lp2 * lp2;
                        if (++cnt == win)
                        {
                            env.Add((float)System.Math.Sqrt(acc / win));
                            acc = 0;
                            cnt = 0;
                        }
                    }
                }
                // 0.4 s forward-smoothed envelope compared with the median of the preceding 12 s
                int sm = 8, baseWin = 240;
                var s = new float[env.Count];
                for (int i = 0; i < env.Count; i++)
                {
                    float sum = 0f;
                    int k = 0;
                    for (int j = i; j < Mathf.Min(env.Count, i + sm); j++) { sum += env[j]; k++; }
                    s[i] = sum / Mathf.Max(1, k);
                }
                var sorted = s.OrderBy(v => v).ToArray();
                float global = sorted.Length > 0 ? sorted[sorted.Length / 2] : 0f;
                float last = -100f;
                var window = new List<float>(baseWin);
                for (int i = 0; i < s.Length; i++)
                {
                    int b0 = Mathf.Max(0, i - baseWin), b1 = Mathf.Max(b0 + 1, i - 10);
                    window.Clear();
                    for (int j = b0; j < b1 && j < s.Length; j++) window.Add(s[j]);
                    window.Sort();
                    float med = window.Count > 0 ? window[window.Count / 2] : global;
                    med = Mathf.Max(med, global * 0.6f);
                    float t = i * 0.05f;
                    if (s[i] > med * 2.6f && s[i] > global * 1.8f && t - last > 7f)
                    {
                        result.Add(t);
                        last = t;
                    }
                }
                log.AppendLine($"Storm clip: {clip.length:0.0}s, {sr} Hz x{ch}; thunder onsets ({result.Count}): " +
                               string.Join(", ", result.Select(v => v.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture))));
            }
            finally
            {
                imp.defaultSampleSettings = keep;
                imp.SaveAndReimport();
            }
            return result.ToArray();
        }

        // ---------------------------------------------------------------- manor exterior, entrance and porch

        static readonly HashSet<string> k_PorchParts = new HashSet<string> { "7", "8", "10", "11", "13" };

        static void BuildManorExterior(Transform parent)
        {
            var m = Spawn("Sketchfab/AbandonedMansion/Mansion.fbx", parent, Vector3.zero, 0f, null, "Mansion");
            MakeStatic(m, StaticKind.Architecture, 0.4f);
            KeepFacadeWindowsVisible(m);
            DoubleSidedGI(m);
            // the model has no roofing (see ManorBuilder.Roof)
            BuildManorRoof(parent);
            // detailed porch parts (columns, balustrade, stair cheeks) collide exactly
            foreach (var mf in m.GetComponentsInChildren<MeshFilter>())
            {
                if (!mf.name.EndsWith("_LOD0")) continue;
                string id = mf.name.Replace("M_Object_", "").Replace("_LOD0", "");
                if (!k_PorchParts.Contains(id)) continue;
                var mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
            }

            var cols = Group("ExteriorWallColliders", parent).transform;
            const float t = 0.45f, y0 = -1f, y1 = 10.5f;
            float h = y1 - y0, yc = (y0 + y1) * 0.5f;
            // front wings
            Box(cols, "FrontWingW", new Vector3(-(XOut + t + XProj) * 0.5f, yc, ZFront + t * 0.5f), new Vector3(XOut + t - XProj, h, t));
            Box(cols, "FrontWingE", new Vector3((XOut + t + XProj) * 0.5f, yc, ZFront + t * 0.5f), new Vector3(XOut + t - XProj, h, t));
            // projection sides
            Box(cols, "ProjSideW", new Vector3(-XProj - t * 0.5f, yc, (ZFront + ZFrontProj) * 0.5f), new Vector3(t, h, ZFrontProj - ZFront));
            Box(cols, "ProjSideE", new Vector3(XProj + t * 0.5f, yc, (ZFront + ZFrontProj) * 0.5f), new Vector3(t, h, ZFrontProj - ZFront));
            // projection front with the entrance opening (X ±1.14, up to Y 4.37)
            const float doorHalf = 1.14f, doorTop = 4.37f;
            float zf = ZFrontProj + t * 0.5f;
            Box(cols, "ProjFrontW", new Vector3(-(XProj + doorHalf) * 0.5f, yc, zf), new Vector3(XProj - doorHalf, h, t));
            Box(cols, "ProjFrontE", new Vector3((XProj + doorHalf) * 0.5f, yc, zf), new Vector3(XProj - doorHalf, h, t));
            Box(cols, "EntranceLintel", new Vector3(0f, (doorTop + y1) * 0.5f, zf), new Vector3(doorHalf * 2f, y1 - doorTop, t));
            // back and sides
            Box(cols, "Back", new Vector3(0f, yc, ZBack - t * 0.5f), new Vector3((XOut + t) * 2f, h, t));
            Box(cols, "SideW", new Vector3(-XOut - t * 0.5f, yc, (ZBack + ZFront) * 0.5f), new Vector3(t, h, ZFront - ZBack));
            Box(cols, "SideE", new Vector3(XOut + t * 0.5f, yc, (ZBack + ZFront) * 0.5f), new Vector3(t, h, ZFront - ZBack));

            // porch platform (top at the ground-floor level) and an even ramp over the front steps
            var porch = Box(cols, "PorchPlatform", new Vector3(0f, (GroundY - 1.2f) * 0.5f, (ZFrontProj + 4.85f) * 0.5f),
                new Vector3(7.7f, GroundY + 1.2f, 4.85f - ZFrontProj));
            porch.gameObject.AddComponent<SurfaceTag>().kind = SurfaceKind.Stone;
            var rampGo = new GameObject("PorchSteps");
            rampGo.transform.SetParent(cols, false);
            Ramp(rampGo.transform, "StepsRamp", new Vector3(0f, H(0f, 7.05f) + 0.02f, 7.05f), new Vector3(0f, GroundY, 4.8f), 3.6f);
            rampGo.AddComponent<SurfaceTag>().kind = SurfaceKind.Stone;

            // stone door case for the front entrance (the interior modules use dark wood)
            var stone = Triplanar("Facade_DoorStone", UserTex("Plaster007", "Color"), UserTex("Plaster007", "NormalGL"), UserTex("Plaster007", "Roughness"),
                UserTex("Plaster007", "AmbientOcclusion"), new Color(0.62f, 0.6f, 0.56f), 1.6f, 0.2f, 0.9f);
            var door = BuildDoor(parent, "EntranceDoor", new Vector3(0f, GroundY, ZFrontProj), 0f, (doorTop - GroundY) / PanelH, stone, doorHalf * 2f / DoorW);
            door.duration = 1.4f;
            var frameR = door.transform.Find("Frame").GetComponent<MeshRenderer>();
            var fm = frameR.sharedMaterials;
            for (int i = 0; i < fm.Length; i++)
                if (fm[i] != null && fm[i].name.StartsWith("ClassicWalls_wood")) fm[i] = stone;
            frameR.sharedMaterials = fm;
        }

        /// <summary>
        /// Small renderers that enclose a light (lamp shades, globes, lanterns, chandeliers) must not cast shadows,
        /// otherwise they block their own light in the bake.
        /// </summary>
        static int UnblockLights(UnityEngine.SceneManagement.Scene scene)
        {
            var lights = new List<Light>();
            var renderers = new List<Renderer>();
            foreach (var root in scene.GetRootGameObjects())
            {
                lights.AddRange(root.GetComponentsInChildren<Light>(true).Where(l => l.type == LightType.Point || l.type == LightType.Spot));
                renderers.AddRange(root.GetComponentsInChildren<Renderer>(true));
            }
            int n = 0;
            foreach (var r in renderers)
            {
                var b = r.bounds;
                if (b.size.x > 1.8f || b.size.z > 1.8f || b.size.y > 5f) continue;
                b.Expand(0.3f);
                foreach (var l in lights)
                {
                    if (!b.Contains(l.transform.position)) continue;
                    if (r.shadowCastingMode != ShadowCastingMode.Off) { r.shadowCastingMode = ShadowCastingMode.Off; n++; }
                    break;
                }
            }
            return n;
        }

        // The imported facade includes window panes. Only the solid interior masonry should occlude the grounds.
        static void KeepFacadeWindowsVisible(GameObject mansion)
        {
            foreach (var renderer in mansion.GetComponentsInChildren<MeshRenderer>())
            {
                var flags = GameObjectUtility.GetStaticEditorFlags(renderer.gameObject);
                GameObjectUtility.SetStaticEditorFlags(renderer.gameObject, flags & ~StaticEditorFlags.OccluderStatic);
            }
        }

        // ---------------------------------------------------------------- sky, moon, fog, lightning light

        static Light BuildAtmosphere(Transform parent)
        {
            var moonGo = new GameObject("Moonlight");
            moonGo.transform.SetParent(parent, false);
            moonGo.transform.rotation = Quaternion.Euler(MoonEuler);
            var moon = moonGo.AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.lightmapBakeType = LightmapBakeType.Mixed;
            moon.color = new Color(0.58f, 0.68f, 0.88f);
            moon.intensity = 0.42f;
            moon.bounceIntensity = 1.2f;
            moon.shadows = LightShadows.Soft;
            moon.shadowStrength = 0.82f;
            moon.shadowBias = 0.05f;
            moon.shadowNormalBias = 0.4f;
            moon.renderMode = LightRenderMode.ForcePixel;

            var flashGo = new GameObject("LightningFlash");
            flashGo.transform.SetParent(parent, false);
            flashGo.transform.rotation = Quaternion.Euler(52f, 165f, 0f);
            var flash = flashGo.AddComponent<Light>();
            flash.type = LightType.Directional;
            flash.lightmapBakeType = LightmapBakeType.Realtime;
            flash.color = new Color(0.78f, 0.85f, 1f);
            flash.intensity = 0f;
            flash.shadows = LightShadows.Hard;
            flash.shadowStrength = 0.9f;
            flash.renderMode = LightRenderMode.ForcePixel;
            flash.enabled = false;

            RenderSettings.sun = moon;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.115f, 0.135f, 0.175f);
            RenderSettings.ambientEquatorColor = new Color(0.075f, 0.082f, 0.095f);
            RenderSettings.ambientGroundColor = new Color(0.04f, 0.038f, 0.036f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.062f, 0.072f, 0.088f);
            RenderSettings.fogDensity = 0.021f;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.reflectionIntensity = 0.7f;
            RenderSettings.defaultReflectionResolution = 128;

            var sky = new Material(Shader.Find("Skybox/Procedural"));
            sky.SetFloat("_SunDisk", 0f);
            sky.EnableKeyword("_SUNDISK_NONE");
            sky.DisableKeyword("_SUNDISK_SIMPLE");
            sky.DisableKeyword("_SUNDISK_HIGH_QUALITY");
            sky.SetFloat("_AtmosphereThickness", 0.62f);
            sky.SetColor("_SkyTint", new Color(0.32f, 0.36f, 0.45f));
            sky.SetColor("_GroundColor", new Color(0.06f, 0.065f, 0.075f));
            sky.SetFloat("_Exposure", 0.11f);
            RenderSettings.skybox = SaveMat(sky, "NightSky");
            return flash;
        }

        // ---------------------------------------------------------------- reflection + light probes

        static void BuildProbes(Transform parent)
        {
            var rpRoot = Group("ReflectionProbes", parent).transform;
            foreach (var r in s_Rooms)
            {
                var go = new GameObject("RP_" + r.id);
                go.transform.SetParent(rpRoot, false);
                float hgt = r.WallTop - r.Y0;
                go.transform.position = new Vector3((r.ix0 + r.ix1) * 0.5f, r.Y0 + Mathf.Min(1.7f, hgt * 0.5f), (r.iz0 + r.iz1) * 0.5f);
                var rp = go.AddComponent<ReflectionProbe>();
                rp.mode = ReflectionProbeMode.Baked;
                rp.boxProjection = true;
                rp.size = new Vector3(r.ix1 - r.ix0 + 0.2f, hgt + 0.2f, r.iz1 - r.iz0 + 0.2f);
                rp.center = new Vector3(0f, r.Y0 + hgt * 0.5f - go.transform.position.y, 0f);
                rp.resolution = 128;
                rp.blendDistance = 0.6f;
                rp.importance = 2;
                rp.intensity = 1f;
                rp.nearClipPlane = 0.1f;
                rp.farClipPlane = 30f;
                rp.hdr = true;
            }
            var ext = new GameObject("RP_Exterior");
            ext.transform.SetParent(rpRoot, false);
            ext.transform.position = new Vector3(0f, 3f, 16f);
            var erp = ext.AddComponent<ReflectionProbe>();
            erp.mode = ReflectionProbeMode.Baked;
            erp.size = new Vector3(150f, 50f, 260f);
            erp.center = new Vector3(0f, 0f, 30f);
            erp.resolution = 128;
            erp.importance = 0;
            erp.farClipPlane = 200f;

            // light probes: a lattice in every room, the grounds and along the forest path
            var pts = new List<Vector3>();
            foreach (var r in s_Rooms)
            {
                float hgt = r.WallTop - r.Y0;
                int nx = Mathf.Max(2, Mathf.CeilToInt((r.ix1 - r.ix0 - 0.8f) / 2.2f) + 1);
                int nz = Mathf.Max(2, Mathf.CeilToInt((r.iz1 - r.iz0 - 0.8f) / 2.2f) + 1);
                foreach (float yo in new[] { 0.3f, 1.6f, hgt - 0.35f })
                    for (int i = 0; i < nx; i++)
                    for (int j = 0; j < nz; j++)
                    {
                        float x = Mathf.Lerp(r.ix0 + 0.4f, r.ix1 - 0.4f, i / (float)(nx - 1));
                        float z = Mathf.Lerp(r.iz0 + 0.4f, r.iz1 - 0.4f, j / (float)(nz - 1));
                        pts.Add(new Vector3(x, r.Y0 + yo, z));
                    }
            }
            for (float x = -GardenX + 2f; x <= GardenX - 2f; x += 6f)
            for (float z = GardenZ0 + 2f; z <= GardenZ1 + 1f; z += 6f)
            {
                if (Mathf.Abs(x) < XOut + 1f && z > ZBack - 1f && z < 7.5f) continue; // house + porch
                float y = H(x, z);
                pts.Add(new Vector3(x, y + 0.4f, z));
                pts.Add(new Vector3(x, y + 2.8f, z));
            }
            // probes around the porch and close to the facade
            foreach (var p in new[] { new Vector3(-2.5f, 1.4f, 3.4f), new Vector3(2.5f, 1.4f, 3.4f), new Vector3(0f, 1.4f, 5.6f), new Vector3(0f, 3.8f, 3.4f),
                         new Vector3(-8f, 1f, 2.6f), new Vector3(8f, 1f, 2.6f), new Vector3(-8f, 3.5f, 2.6f), new Vector3(8f, 3.5f, 2.6f) })
                pts.Add(p);
            for (int i = 0; i < s_Path.Count; i += 4)
            {
                var a = s_Path[Mathf.Max(0, i - 1)];
                var b = s_Path[Mathf.Min(s_Path.Count - 1, i + 1)];
                var dir = (b - a).normalized;
                var side = new Vector2(dir.y, -dir.x);
                foreach (float o in new[] { -3.2f, 0f, 3.2f })
                {
                    var q = s_Path[i] + side * o;
                    if (InGarden(q.x, q.y)) continue;
                    float y = H(q.x, q.y);
                    pts.Add(new Vector3(q.x, y + 0.4f, q.y));
                    pts.Add(new Vector3(q.x, y + 2.6f, q.y));
                }
            }
            var lpGo = new GameObject("LightProbes");
            lpGo.transform.SetParent(parent, false);
            var lpg = lpGo.AddComponent<LightProbeGroup>();
            lpg.probePositions = pts.ToArray();
        }

        // ---------------------------------------------------------------- player

        /// <summary>Spawn on the path centre at its second sample, facing along the path (towards the gate).</summary>
        static void ComputeSpawn()
        {
            int start = 1;
            var p0 = s_Path[start];
            var p1 = s_Path[Mathf.Min(s_Path.Count - 1, start + 6)];
            SpawnPosition = new Vector3(p0.x, H(p0.x, p0.y) + 0.08f, p0.y);
            SpawnForward = new Vector3(p1.x - p0.x, 0f, p1.y - p0.y).normalized;
        }

        static (FirstPersonController, Camera) BuildPlayer(Transform parent)
        {
            ComputeSpawn();
            var fwd = SpawnForward;

            var player = new GameObject("PlayerCharacter");
            player.transform.SetParent(parent, false);
            player.transform.position = SpawnPosition;
            player.transform.rotation = Quaternion.LookRotation(fwd, Vector3.up);
            player.tag = "Player";
            var cc = player.AddComponent<CharacterController>();
            cc.height = 1.75f;
            cc.radius = 0.3f;
            cc.center = new Vector3(0f, 0.875f, 0f);
            cc.stepOffset = 0.35f;
            cc.slopeLimit = 50f;
            cc.skinWidth = 0.04f;
            cc.minMoveDistance = 0f;

            var camGo = new GameObject("PlayerCamera");
            camGo.transform.SetParent(player.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.62f, 0f);
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 160f;
            cam.fieldOfView = 68f;
            cam.allowHDR = false;
            cam.allowMSAA = true;
            cam.useOcclusionCulling = true;
            cam.clearFlags = CameraClearFlags.Skybox;
            camGo.AddComponent<AudioListener>();
            var grade = camGo.AddComponent<CameraGrade>();
            grade.shader = Shader.Find("Hidden/SilentHall/CameraGrade");
            grade.exposure = 1.08f;
            grade.contrast = 1.05f;
            grade.saturation = 0.84f;
            grade.vignette = 0.26f;
            grade.grain = 0.02f;

            var fps = player.AddComponent<FirstPersonController>();
            fps.cameraPivot = camGo.transform;
            var inter = player.AddComponent<PlayerInteractor>();
            inter.viewCamera = cam;
            inter.range = 2.4f;
            inter.mask = ~(1 << 2);

            var src = player.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = true;
            src.spatialBlend = 0f;
            src.volume = 0f;
            var fs = player.AddComponent<Footsteps>();
            fs.source = src;
            fs.earth = Clip("footsteps-on-earth.mp3");
            fs.gravel = Clip("walking-on-a-gravel.mp3");
            fs.wood = Clip("walking-on-a-wooden-floor.mp3");
            fs.carpet = Clip("foot-steps-on-carpet.mp3");
            fs.volume = 0.5f;
            fs.gravelTerrainLayers = new[] { 3, 4 };
            return (fps, cam);
        }

        // ---------------------------------------------------------------- audio

        static AudioSource Loop2D(Transform parent, string name, string clip, float volume)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var s = go.AddComponent<AudioSource>();
            s.clip = Clip(clip);
            s.loop = true;
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            s.volume = volume;
            s.priority = 32;
            return s;
        }

        static void BuildAudio(Transform parent, Transform listener, Light flash, float[] thunder)
        {
            var storm = Loop2D(parent, "StormBed", "rain-weather-lightning-thunder.mp3", 0.26f);
            var lowPass = storm.gameObject.AddComponent<AudioLowPassFilter>();
            lowPass.cutoffFrequency = 22000f;
            var tone = Loop2D(parent, "IndoorRoomTone", "room-tone.mp3", 0f);
            var wind = Loop2D(parent, "IndoorWind", "wind-outside-room-tone.mp3", 0f);

            var volumes = Group("IndoorVolumes", parent).transform;
            var main = Box(volumes, "MainBlock", new Vector3(0f, 4.7f, (ZBack + ZFront) * 0.5f), new Vector3(XOut * 2f, 7.6f, ZFront - ZBack));
            var proj = Box(volumes, "Projection", new Vector3(0f, 4.7f, (ZFront + ZFrontProj) * 0.5f), new Vector3(XProj * 2f, 7.6f, ZFrontProj - ZFront));
            main.enabled = false;
            proj.enabled = false;

            var amb = parent.gameObject.AddComponent<AmbienceController>();
            amb.listener = listener;
            amb.indoorVolumes = new[] { main, proj };
            amb.outdoor = storm;
            amb.outdoorLowPass = lowPass;
            amb.indoorTone = tone;
            amb.indoorWind = wind;
            amb.outdoorVolume = 0.26f;        // footsteps and doors must stay clearly above the storm bed
            amb.outdoorVolumeInside = 0.11f;
            amb.indoorToneVolume = 0.32f;
            amb.indoorWindVolume = 0.28f;

            var lightning = parent.gameObject.AddComponent<LightningController>();
            lightning.stormSource = storm;
            lightning.thunderTimes = thunder;
            lightning.leadTime = 0.7f;
            lightning.flashLight = flash;
            lightning.flashIntensity = 1.3f;
            lightning.indoorScale = 0.6f;

            // a quiet low drone in the upper hall: the old house "breathing"
            var drone = new GameObject("UpperHallDrone");
            drone.transform.SetParent(parent, false);
            drone.transform.position = new Vector3(0f, UpperY + 1.8f, -5.2f);
            var ds = drone.AddComponent<AudioSource>();
            ds.clip = Clip("void-ambience.mp3");
            ds.loop = true;
            ds.playOnAwake = true;
            ds.spatialBlend = 1f;
            ds.rolloffMode = AudioRolloffMode.Linear;
            ds.minDistance = 2.5f;
            ds.maxDistance = 10f;
            ds.volume = 0.16f;
            ds.dopplerLevel = 0f;
        }

        // ---------------------------------------------------------------- UI

        static TMP_FontAsset s_Font;

        static RectTransform UiNode(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pos, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            return rt;
        }

        static TextMeshProUGUI Text(string name, Transform parent, Vector2 pos, Vector2 size, string text, float fontSize, Color color,
            TextAlignmentOptions align = TextAlignmentOptions.Center, Vector2? aMin = null, Vector2? aMax = null)
        {
            var rt = UiNode(name, parent, aMin ?? new Vector2(0.5f, 0.5f), aMax ?? new Vector2(0.5f, 0.5f), pos, size);
            var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
            t.font = s_Font;
            t.fontSize = fontSize;
            t.color = color;
            t.alignment = align;
            t.text = text;
            t.raycastTarget = false;
            t.textWrappingMode = TextWrappingModes.Normal;
            return t;
        }

        static Image Fill(string name, Transform parent, Color c)
        {
            var rt = UiNode(name, parent, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = c;
            img.raycastTarget = true;
            return img;
        }

        static Button MenuButton(string name, Transform parent, Vector2 pos, string label)
        {
            var rt = UiNode(name, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, new Vector2(380f, 62f));
            var img = rt.gameObject.AddComponent<Image>();
            img.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/UISprite.psd");
            img.type = Image.Type.Sliced;
            img.color = Color.white;
            var b = rt.gameObject.AddComponent<Button>();
            var cb = b.colors;
            cb.normalColor = new Color(0.08f, 0.08f, 0.08f, 0.55f);
            cb.highlightedColor = new Color(0.32f, 0.27f, 0.21f, 0.85f);
            cb.selectedColor = new Color(0.32f, 0.27f, 0.21f, 0.85f);
            cb.pressedColor = new Color(0.46f, 0.39f, 0.3f, 0.95f);
            cb.fadeDuration = 0.08f;
            b.colors = cb;
            Text("Label", rt, Vector2.zero, new Vector2(360f, 60f), label, 30f, new Color(0.9f, 0.87f, 0.8f));
            return b;
        }

        static void BuildUI(Transform parent)
        {
            s_Font = Load<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");

            var canvasGo = new GameObject("GameCanvas", typeof(RectTransform));
            canvasGo.transform.SetParent(parent, false);
            canvasGo.layer = 5;
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            // HUD: centre dot + interaction prompt
            var hud = UiNode("HUD", canvasGo.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var cross = UiNode("Crosshair", hud, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(6f, 6f));
            var ci = cross.gameObject.AddComponent<Image>();
            ci.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
            ci.color = new Color(1f, 1f, 1f, 0.5f);
            ci.raycastTarget = false;
            var prompt = UiNode("Prompt", hud, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -62f), new Vector2(640f, 48f));
            var pg = prompt.gameObject.AddComponent<CanvasGroup>();
            pg.alpha = 0f;
            pg.blocksRaycasts = false;
            pg.interactable = false;
            var pt = Text("PromptText", prompt, Vector2.zero, new Vector2(640f, 48f), "", 25f, new Color(0.93f, 0.9f, 0.84f, 0.95f));
            pt.fontStyle = FontStyles.Normal;
            var iui = hud.gameObject.AddComponent<InteractionUI>();
            iui.crosshair = ci;
            iui.promptText = pt;
            iui.promptGroup = pg;

            // note reading view
            var note = UiNode("NoteView", canvasGo.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var ng = note.gameObject.AddComponent<CanvasGroup>();
            ng.alpha = 0f;
            ng.blocksRaycasts = false;
            ng.interactable = false;
            Fill("Dim", note, new Color(0f, 0f, 0f, 0.72f));
            var paper = UiNode("Paper", note, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 14f), new Vector2(520f, 1000f));
            var raw = paper.gameObject.AddComponent<RawImage>();
            raw.texture = Load<Texture2D>(TP + "Sketchfab/OldPapers/Textures/material_3_baseColor.jpg");
            raw.uvRect = new Rect(0.022f, 0.05f, 0.462f, 0.928f);
            raw.color = new Color(1f, 0.97f, 0.9f);
            raw.raycastTarget = false;
            var ink = new Color(0.17f, 0.11f, 0.07f);
            var title = Text("Title", paper, new Vector2(0f, -96f), new Vector2(420f, 60f), "Записка", 38f, ink,
                TextAlignmentOptions.Center, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));
            title.fontStyle = FontStyles.Italic;
            var body = Text("Body", paper, new Vector2(0f, -40f), new Vector2(410f, 760f), "", 27f, ink,
                TextAlignmentOptions.TopJustified, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            body.lineSpacing = 12f;
            body.paragraphSpacing = 10f;
            body.fontStyle = FontStyles.Italic;
            Text("Hint", note, new Vector2(0f, 26f), new Vector2(600f, 30f), "[E] / [Esc] — закрыть", 20f, new Color(0.82f, 0.8f, 0.74f, 0.85f),
                TextAlignmentOptions.Center, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f));
            var noteAudio = note.gameObject.AddComponent<AudioSource>();
            noteAudio.playOnAwake = false;
            noteAudio.spatialBlend = 0f;
            noteAudio.ignoreListenerPause = true;
            var reader = note.gameObject.AddComponent<NoteReader>();
            reader.group = ng;
            reader.titleText = title;
            reader.bodyText = body;
            reader.uiAudio = noteAudio;
            reader.openClip = Clip("parchment.mp3");
            reader.closeClip = Clip("paper-flipping.mp3");

            // pause menu (Esc)
            var pause = UiNode("PauseView", canvasGo.transform, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero);
            var pgp = pause.gameObject.AddComponent<CanvasGroup>();
            Fill("Dim", pause, new Color(0.01f, 0.012f, 0.016f, 0.78f));
            Text("Title", pause, new Vector2(0f, 120f), new Vector2(600f, 80f), "Пауза", 56f, new Color(0.88f, 0.85f, 0.78f));
            var cont = MenuButton("ContinueButton", pause, new Vector2(0f, 10f), "Продолжить");
            var menu = MenuButton("MainMenuButton", pause, new Vector2(0f, -66f), "Главное меню");
            var pm = pause.gameObject.AddComponent<PauseMenu>();
            pm.group = pgp;
            pm.continueButton = cont;
            pm.menuButton = menu;
            pm.menuScene = "MainMenu";

            var es = new GameObject("EventSystem");
            es.transform.SetParent(parent, false);
            es.AddComponent<EventSystem>();
            es.AddComponent<StandaloneInputModule>();
        }

        // ---------------------------------------------------------------- lighting settings / quality

        static void SetupLightingSettings()
        {
            EnsureDir("Assets/Scenes/Game");
            var ls = AssetDatabase.LoadAssetAtPath<LightingSettings>(LightingPath);
            if (ls == null)
            {
                ls = new LightingSettings { name = "GameLighting" };
                AssetDatabase.CreateAsset(ls, LightingPath);
            }
            ls.bakedGI = true;
            ls.realtimeGI = false;
            ls.mixedBakeMode = MixedLightingMode.IndirectOnly;
            ls.lightmapper = LightingSettings.Lightmapper.ProgressiveGPU;
            ls.lightmapResolution = 14f;
            ls.lightmapPadding = 3;
            ls.lightmapMaxSize = 2048;
            ls.lightmapCompression = LightmapCompression.NormalQuality;
            ls.directionalityMode = LightmapsMode.NonDirectional;
            ls.ao = true;
            ls.aoMaxDistance = 0.6f;
            ls.aoExponentIndirect = 1f;
            ls.aoExponentDirect = 0f;
            ls.directSampleCount = 32;
            ls.indirectSampleCount = 256;
            ls.environmentSampleCount = 128;
            ls.maxBounces = 2;
            ls.filteringMode = LightingSettings.FilterMode.Auto;
            ls.indirectScale = 1.3f;
            ls.albedoBoost = 1f;
            EditorUtility.SetDirty(ls);
            Lightmapping.lightingSettings = ls;
        }

        /// <summary>The standalone default quality level (Ultra) gets shadow/LOD settings sized for this scene.</summary>
        static void ApplyQuality()
        {
            var asset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset").FirstOrDefault();
            if (asset == null) return;
            var so = new SerializedObject(asset);
            var arr = so.FindProperty("m_QualitySettings");
            for (int i = 0; i < arr.arraySize; i++)
            {
                var q = arr.GetArrayElementAtIndex(i);
                string n = q.FindPropertyRelative("name").stringValue;
                if (n != "Ultra" && n != "Very High") continue;
                q.FindPropertyRelative("shadowDistance").floatValue = n == "Ultra" ? 55f : 45f;
                q.FindPropertyRelative("shadowCascades").intValue = 2;
                q.FindPropertyRelative("shadowCascade2Split").floatValue = 0.22f;
                q.FindPropertyRelative("lodBias").floatValue = n == "Ultra" ? 1.3f : 1.1f;
                q.FindPropertyRelative("pixelLightCount").intValue = 4;
                q.FindPropertyRelative("realtimeReflectionProbes").boolValue = false;
                q.FindPropertyRelative("softVegetation").boolValue = false;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssets();
        }
    }
}

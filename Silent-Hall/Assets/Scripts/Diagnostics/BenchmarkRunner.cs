using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SilentHall.Gameplay;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SilentHall.Diagnostics
{
    /// <summary>
    /// Performance run for player builds, started only from the command line: <c>-shBenchmark &lt;report file&gt;</c>.
    /// Presses the main menu's play button, opens every door, carries the player along a fixed route (forest path,
    /// grounds, both floors of the manor) with vSync off and writes frame-time statistics per zone, then quits.
    /// With <c>-shShots &lt;folder&gt;</c> it instead saves screenshots from the game camera at fixed viewpoints
    /// (entrance, hall, stairs ...) and compares rendering with occlusion culling on/off inside the house.
    /// Has no effect in normal play.
    /// </summary>
    public class BenchmarkRunner : MonoBehaviour
    {
        struct P
        {
            public float x, z, floor;   // floor = NaN: outdoors (ground found by a ray from above)
            public P(float x, float z, float floor = float.NaN) { this.x = x; this.z = z; this.floor = floor; }
        }

        const float G = 0.95f, U = 4.85f, Speed = 3.2f;

        static readonly (string zone, P[] pts)[] k_Route =
        {
            ("Forest path", new[]
            {
                new P(14.8f, 151.5f), new P(10f, 140f), new P(0f, 128f), new P(-9f, 116f), new P(-11f, 103f), new P(-4f, 90f),
                new P(7f, 79f), new P(10f, 66f), new P(5f, 54f), new P(0.4f, 47f), new P(0f, 41.5f)
            }),
            ("Grounds", new[]
            {
                new P(0f, 41.5f), new P(0f, 28f), new P(0f, 15f), new P(-18f, 12f), new P(-21f, -10f), new P(0f, -20f), new P(21f, -10f),
                new P(18f, 12f), new P(0f, 9f), new P(0f, 6.6f)
            }),
            ("Ground floor", new[]
            {
                new P(0f, 4.0f, G), new P(0f, 1.2f, G), new P(0f, -1.5f, G), new P(2.6f, -1.85f, G), new P(5.5f, -1.85f, G), new P(6.46f, -1.0f, G),
                new P(6.46f, -4.4f, G), new P(11.64f, -4.4f, G), new P(11.64f, -1.0f, G), new P(11.64f, -4.4f, G), new P(2.6f, -4.99f, G),
                new P(-2.6f, -4.99f, G), new P(-6.46f, -4.4f, G), new P(-6.46f, -1.5f, G), new P(-10.2f, -1.19f, G), new P(-11.64f, -2.0f, G),
                new P(-11.64f, -4.4f, G), new P(-2.6f, -4.99f, G), new P(-0.2f, -1.5f, G), new P(0.75f, -2.6f, G)
            }),
            ("Upper floor", new[]
            {
                new P(0.75f, -2.6f, G), new P(0.75f, -5.1f, 2.9f), new P(-0.75f, -5.1f, 2.9f), new P(-0.75f, -2.1f, U), new P(0f, -1.2f, U),
                new P(0f, 0.6f, U), new P(0f, -1.2f, U), new P(2.6f, -2.0f, U), new P(2.6f, -4.99f, U), new P(6.46f, -4.4f, U), new P(6.46f, -1.5f, U),
                new P(6.46f, -4.4f, U), new P(11.64f, -4.4f, U), new P(11.64f, -1.0f, U), new P(11.64f, -4.4f, U), new P(2.6f, -4.99f, U),
                new P(2.6f, -2.0f, U), new P(-2.6f, -2.0f, U), new P(-2.6f, -4.99f, U), new P(-6.46f, -4.4f, U), new P(-6.46f, -1.0f, U),
                new P(-6.46f, -4.4f, U), new P(-10.4f, -4.99f, U), new P(-11.6f, -5.6f, U)
            })
        };

        string m_Out;
        string m_Shots;
        int m_Errors;
        readonly List<string> m_ErrorLines = new List<string>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-shBenchmark");
            int s = System.Array.IndexOf(args, "-shShots");
            bool bench = i >= 0 && i + 1 < args.Length, shots = s >= 0 && s + 1 < args.Length;
            if (!bench && !shots) return;
            var go = new GameObject("BenchmarkRunner");
            DontDestroyOnLoad(go);
            var runner = go.AddComponent<BenchmarkRunner>();
            if (shots) { runner.m_Shots = args[s + 1]; runner.m_Out = Path.Combine(runner.m_Shots, "shots.txt"); }
            else runner.m_Out = args[i + 1];
        }

        void OnEnable() => Application.logMessageReceived += OnLog;
        void OnDisable() => Application.logMessageReceived -= OnLog;

        void OnLog(string msg, string stack, LogType type)
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                m_Errors++;
                if (m_ErrorLines.Count < 20) m_ErrorLines.Add(type + ": " + msg);
            }
        }

        IEnumerator Start()
        {
            var sb = new StringBuilder();
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            sb.AppendLine($"Device: {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}, {SystemInfo.graphicsMemorySize} MB), " +
                          $"CPU: {SystemInfo.processorType}, RAM {SystemInfo.systemMemorySize} MB");
            sb.AppendLine($"Quality level: {QualitySettings.names[QualitySettings.GetQualityLevel()]}, vSync off");

            // start the game the way a player does: the main menu's play button
            yield return null;
            string startedBy = "SceneManager";
            if (SceneManager.GetActiveScene().name != "Game")
            {
                var play = FindObjectsByType<Button>(FindObjectsSortMode.None).FirstOrDefault(b =>
                    Enumerable.Range(0, b.onClick.GetPersistentEventCount()).Any(k => b.onClick.GetPersistentMethodName(k) == "PlayGame"));
                if (play != null) { play.onClick.Invoke(); startedBy = "main menu button '" + play.name + "'"; }
                else SceneManager.LoadScene("Game");
                float t0 = Time.realtimeSinceStartup;
                while (SceneManager.GetActiveScene().name != "Game" && Time.realtimeSinceStartup - t0 < 30f) yield return null;
            }
            sb.AppendLine($"Game scene loaded via {startedBy}: {SceneManager.GetActiveScene().name == "Game"}");
            yield return new WaitForSeconds(2f);
            sb.AppendLine($"Resolution: {Screen.width}x{Screen.height}, fullscreen={Screen.fullScreenMode}");

            var fps = FindFirstObjectByType<FirstPersonController>();
            if (fps == null) { Finish(sb.Append("No player found")); yield break; }
            var spawn = fps.transform.position;
            sb.AppendLine($"Player spawn {spawn}");
            fps.enabled = false;
            fps.GetComponent<CharacterController>().enabled = false;
            if (m_Shots == null)
                foreach (var d in FindObjectsByType<Door>(FindObjectsSortMode.None)) d.Interact(null);
            var cam = fps.cameraPivot;
            if (m_Shots != null) { yield return Shots(fps, sb); Finish(sb); yield break; }

            var batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            var setpass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            var tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            var mem = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory");

            var all = new List<float>();
            foreach (var (zone, pts) in k_Route)
            {
                var times = new List<float>();
                long sumB = 0, sumS = 0, sumT = 0, maxT = 0;
                int frames = 0;
                for (int k = 0; k < pts.Length - 1; k++)
                {
                    var a = pts[k];
                    var b = pts[k + 1];
                    var from = new Vector3(a.x, 0f, a.z);
                    var to = new Vector3(b.x, 0f, b.z);
                    float len = Vector3.Distance(from, to);
                    float t = 0f;
                    while (t < len)
                    {
                        float f = len > 0f ? t / len : 1f;
                        var pos = Vector3.Lerp(from, to, f);
                        float floor = Mathf.Lerp(float.IsNaN(a.floor) ? 0f : a.floor, float.IsNaN(b.floor) ? (float.IsNaN(a.floor) ? 0f : a.floor) : b.floor, f);
                        pos.y = Ground(pos, float.IsNaN(a.floor) && float.IsNaN(b.floor) ? float.NaN : floor);
                        fps.transform.position = pos;
                        var dir = to - from;
                        if (dir.sqrMagnitude > 0.001f)
                            fps.transform.rotation = Quaternion.Slerp(fps.transform.rotation, Quaternion.LookRotation(dir), 0.12f);
                        if (cam != null) cam.localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 0.7f) * 6f, Mathf.Sin(Time.time * 0.45f) * 25f, 0f);
                        yield return null;
                        float dt = Time.unscaledDeltaTime;
                        times.Add(dt);
                        all.Add(dt);
                        frames++;
                        if (batches.Valid) sumB += batches.LastValue;
                        if (setpass.Valid) sumS += setpass.LastValue;
                        if (tris.Valid) { sumT += tris.LastValue; maxT = System.Math.Max(maxT, tris.LastValue); }
                        t += Speed * Mathf.Min(dt, 0.1f);
                    }
                }
                sb.AppendLine(Stats(zone, times) + (frames > 0 && batches.Valid
                    ? $" | avg batches {sumB / frames}, setpass {sumS / frames}, tris {sumT / frames / 1000}k (max {maxT / 1000}k)" : ""));
            }
            sb.AppendLine(Stats("TOTAL", all));
            if (mem.Valid) sb.AppendLine($"Total used memory at end: {mem.LastValue / (1024 * 1024)} MB");
            batches.Dispose(); setpass.Dispose(); tris.Dispose(); mem.Dispose();
            Finish(sb);
        }

        // name, feet position, yaw, pitch (+ = down), open doors first
        static readonly (string name, Vector3 pos, float yaw, float pitch, bool open)[] k_Shots =
        {
            ("01_forest_spawn", new Vector3(float.NaN, 0f, 0f), float.NaN, 0f, false),
            ("02_facade_avenue", new Vector3(0f, float.NaN, 16f), 180f, -4f, false),
            ("03_porch_front_door", new Vector3(0f, float.NaN, 5.2f), 180f, 2f, false),
            ("04_vestibule_from_front_door", new Vector3(0f, 0.95f, 1.6f), 180f, 4f, true),
            ("05_hall_towards_stairs", new Vector3(0f, 0.95f, -0.9f), 180f, 6f, true),
            ("06_stairs_foot_flight1", new Vector3(0.75f, 0.95f, -2.2f), 180f, -12f, true),
            ("07_landing_towards_flight2", new Vector3(0.1f, 2.9f, -6.2f), 0f, -14f, true),
            ("08_upper_hall_down_flight2", new Vector3(-0.75f, 4.85f, -1.9f), 180f, 28f, true),
            ("09_flight1_down_to_hall", new Vector3(0.75f, 2.1f, -4.4f), 0f, 14f, true),
        };

        IEnumerator Shots(FirstPersonController fps, StringBuilder sb)
        {
            Directory.CreateDirectory(m_Shots);
            var cam = fps.cameraPivot != null ? fps.cameraPivot.GetComponent<Camera>() : Camera.main;
            sb.AppendLine($"Camera: {cam.name}, occlusion culling flag={cam.useOcclusionCulling}, far={cam.farClipPlane}, quality={QualitySettings.names[QualitySettings.GetQualityLevel()]}");
            var spawnPos = fps.transform.position;
            float spawnYaw = fps.transform.eulerAngles.y;
            bool opened = false;
            foreach (var (name, p0, yaw0, pitch, open) in k_Shots)
            {
                if (open && !opened)
                {
                    foreach (var d in FindObjectsByType<Door>(FindObjectsSortMode.None)) d.Interact(null);
                    opened = true;
                    yield return new WaitForSeconds(1.5f);
                }
                var p = float.IsNaN(p0.x) ? spawnPos : p0;
                if (float.IsNaN(p.y)) p.y = Ground(p, float.NaN);
                float yaw = float.IsNaN(yaw0) ? spawnYaw : yaw0;
                fps.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, yaw, 0f));
                fps.cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
                for (int k = 0; k < 20; k++) yield return null;   // let lights/LOD settle
                string file = Path.Combine(m_Shots, name + ".png");
                ScreenCapture.CaptureScreenshot(file);
                yield return null;
                yield return null;
                sb.AppendLine($"{name}: pos {p} yaw {yaw:0} pitch {pitch:0} -> {file}");
            }

            // occlusion culling: same view inside the house with the camera flag on / off
            using (var batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count"))
            using (var tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count"))
            {
                foreach (var (label, pos, yaw) in new[] { ("hall", new Vector3(0f, 0.95f, -1.2f), 0f), ("study", new Vector3(11.64f, 0.95f, -2.0f), 270f), ("upper hall", new Vector3(0f, 4.85f, -1.2f), 90f) })
                {
                    fps.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
                    fps.cameraPivot.localRotation = Quaternion.identity;
                    var res = new List<string>();
                    foreach (bool oc in new[] { true, false, true })
                    {
                        cam.useOcclusionCulling = oc;
                        for (int k = 0; k < 10; k++) yield return null;
                        long b = 0, t = 0;
                        for (int k = 0; k < 20; k++) { yield return null; b += batches.LastValue; t += tris.LastValue; }
                        res.Add($"OC {(oc ? "on " : "off")}: batches {b / 20}, tris {t / 20 / 1000}k");
                    }
                    sb.AppendLine($"Occlusion check at {label} {pos}: " + string.Join(" | ", res));
                }
                cam.useOcclusionCulling = true;
            }
        }

        static float Ground(Vector3 p, float floor)
        {
            float from = float.IsNaN(floor) ? 80f : floor + 1.0f;
            var hits = Physics.RaycastAll(new Vector3(p.x, from, p.z), Vector3.down, from + 40f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.NaN;
            foreach (var h in hits.OrderBy(h => h.distance))
            {
                if (h.collider is CharacterController) continue;
                if (float.IsNaN(floor) && !(h.collider is TerrainCollider)) continue;
                best = h.point.y;
                break;
            }
            return float.IsNaN(best) ? (float.IsNaN(floor) ? 0f : floor) : best;
        }

        static string Stats(string zone, List<float> times)
        {
            if (times.Count < 10) return $"{zone}: not enough frames";
            var skip = times.Skip(Mathf.Min(30, times.Count / 10)).ToList();   // ignore the first frames of the run
            var sorted = skip.OrderBy(v => v).ToList();
            float avg = skip.Average();
            float p99 = sorted[Mathf.Min(sorted.Count - 1, (int)(sorted.Count * 0.99f))];
            float p95 = sorted[Mathf.Min(sorted.Count - 1, (int)(sorted.Count * 0.95f))];
            float max = sorted[sorted.Count - 1];
            int below60 = skip.Count(v => v > 1f / 60f);
            return $"{zone}: {skip.Count} frames, avg {1f / avg:0.0} FPS ({avg * 1000f:0.00} ms), 95th pct {p95 * 1000f:0.0} ms, 99th pct {p99 * 1000f:0.0} ms " +
                   $"(1% low {1f / p99:0} FPS), worst {max * 1000f:0.0} ms, frames over 16.7 ms: {below60} ({100f * below60 / skip.Count:0.0}%)";
        }

        void Finish(StringBuilder sb)
        {
            sb.AppendLine($"Errors/exceptions logged during the run: {m_Errors}");
            foreach (var l in m_ErrorLines) sb.AppendLine("   " + l);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(m_Out));
                File.WriteAllText(m_Out, sb.ToString(), Encoding.UTF8);
            }
            catch (System.Exception e) { Debug.LogException(e); }
            Application.Quit();
        }
    }
}

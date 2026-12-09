using System;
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
    /// Fixed-spot frame-time probe for player builds, started only from the command line:
    /// <c>-shPerf &lt;report file&gt; [-shCap none|60|144|game] [-shSeconds 8]</c>.
    /// Holds the view still at the main menu, the forest spawn, the manor seen from the porch steps and the hall with
    /// the stairs (flashlight off, then on), and reports per spot the frame rate, CPU and GPU frame time (Frame Timing
    /// Stats, enabled by <c>BatchTasks.BuildPlayer -shFrameTiming</c>), batches and triangles, plus the wall-clock
    /// window of each spot so an external GPU-load log (nvidia-smi) can be matched to it.
    /// <c>-shCap none</c>: vSync off, no frame cap; <c>60</c>: vSync off, 60 FPS cap; <c>game</c>: the game's own settings.
    /// Has no effect in normal play.
    /// </summary>
    public class PerfProbe : MonoBehaviour
    {
        string m_Out, m_Cap;
        float m_Seconds = 8f;
        bool m_Experiments;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            var args = Environment.GetCommandLineArgs();
            string Arg(string n, string def) { int i = Array.IndexOf(args, n); return i >= 0 && i + 1 < args.Length ? args[i + 1] : def; }
            string output = Arg("-shPerf", null);
            if (output == null) return;
            var go = new GameObject("PerfProbe");
            DontDestroyOnLoad(go);
            var probe = go.AddComponent<PerfProbe>();
            probe.m_Out = output;
            probe.m_Cap = Arg("-shCap", "game");
            probe.m_Experiments = Array.IndexOf(args, "-shExperiments") >= 0;
            if (float.TryParse(Arg("-shSeconds", "8"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var s))
                probe.m_Seconds = s;
        }

        IEnumerator Start()
        {
            Application.runInBackground = true;   // keep rendering if the window loses focus during the run
            if (m_Cap == "none") { QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; }
            else if (m_Cap == "60") { QualitySettings.vSyncCount = 0; Application.targetFrameRate = 60; }
            else if (m_Cap == "144") { QualitySettings.vSyncCount = 0; Application.targetFrameRate = 144; }

            var sb = new StringBuilder();
            yield return new WaitForSeconds(1.5f);
            sb.AppendLine($"Device: {SystemInfo.graphicsDeviceName} ({SystemInfo.graphicsDeviceType}), CPU {SystemInfo.processorType}");
            sb.AppendLine($"Quality: {QualitySettings.names[QualitySettings.GetQualityLevel()]}, cap mode '{m_Cap}': vSyncCount {QualitySettings.vSyncCount}, " +
                          $"targetFrameRate {Application.targetFrameRate}, display {Screen.currentResolution.refreshRateRatio.value:0.#} Hz");
            sb.AppendLine($"Resolution: {Screen.width}x{Screen.height}, {Screen.fullScreenMode}; frame timing stats: {FrameTimingManager.IsFeatureEnabled()}; MSAA {QualitySettings.antiAliasing}x, shadow distance {QualitySettings.shadowDistance}");
            sb.AppendLine("spot | FPS | CPU ms (avg) | GPU ms (avg / p95) | batches | setpass | tris | wall clock");

            yield return Measure("Main menu", sb);

            var play = FindObjectsByType<Button>(FindObjectsSortMode.None).FirstOrDefault(b =>
                Enumerable.Range(0, b.onClick.GetPersistentEventCount()).Any(k => b.onClick.GetPersistentMethodName(k) == "PlayGame"));
            if (play != null) play.onClick.Invoke(); else SceneManager.LoadScene("Game");
            float t0 = Time.realtimeSinceStartup;
            while (SceneManager.GetActiveScene().name != "Game" && Time.realtimeSinceStartup - t0 < 30f) yield return null;
            yield return new WaitForSeconds(2f);

            var fps = FindFirstObjectByType<FirstPersonController>();
            if (fps == null) { Finish(sb.AppendLine("No player found")); yield break; }
            var light = fps.GetComponent<Flashlight>();
            fps.enabled = false;
            fps.GetComponent<CharacterController>().enabled = false;
            var spawn = fps.transform.position;
            float spawnYaw = fps.transform.eulerAngles.y;

            yield return At(fps, spawn, spawnYaw, 0f, "Forest at spawn", sb);
            var porch = new Vector3(0f, 0f, 10.5f);
            porch.y = Ground(porch);
            yield return At(fps, porch, 180f, -8f, "Manor from the porch steps", sb);

            foreach (var d in FindObjectsByType<Door>(FindObjectsSortMode.None)) d.Interact(null);
            yield return new WaitForSeconds(1.5f);
            var hall = new Vector3(0f, 0.95f, -0.9f);
            if (light != null) light.SetOn(false);
            yield return At(fps, hall, 180f, 6f, "Hall with stairs, flashlight off", sb);
            if (light != null) light.SetOn(true);
            yield return At(fps, hall, 180f, 6f, "Hall with stairs, flashlight on", sb);
            if (light != null) light.SetOn(false);
            yield return At(fps, hall, 180f, 6f, "Hall with stairs, flashlight off again", sb);
            Finish(sb);
        }

        IEnumerator At(FirstPersonController fps, Vector3 feet, float yaw, float pitch, string label, StringBuilder sb)
        {
            fps.transform.SetPositionAndRotation(feet, Quaternion.Euler(0f, yaw, 0f));
            fps.cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            yield return Measure(label, sb);
            if (!m_Experiments || label.Contains("again")) yield break;
            // -shExperiments: one setting changed at a time, restored after, to see what the GPU time depends on
            var terrain = Terrain.activeTerrain;
            var cam = fps.cameraPivot.GetComponent<Camera>();
            var grade = cam.GetComponent<CameraGrade>();
            var light = fps.GetComponent<Flashlight>();
            float sd = QualitySettings.shadowDistance;
            var tests = new List<(string, Action, Action)>
            {
                ("  - shadows off", () => QualitySettings.shadows = ShadowQuality.Disable, () => QualitySettings.shadows = ShadowQuality.All),
                ($"  - shadow distance 25 (now {sd:0})", () => QualitySettings.shadowDistance = 25f, () => QualitySettings.shadowDistance = sd),
                ($"  - shadow distance 12 (now {sd:0})", () => QualitySettings.shadowDistance = 12f, () => QualitySettings.shadowDistance = sd),
                ($"  - shadow distance 6 (now {sd:0})", () => QualitySettings.shadowDistance = 6f, () => QualitySettings.shadowDistance = sd),
                ("  - MSAA off", () => QualitySettings.antiAliasing = 0, () => QualitySettings.antiAliasing = 2),
                ("  - camera grade off", () => grade.enabled = false, () => grade.enabled = true),
            };
            if (terrain != null)
            {
                float td = terrain.treeDistance, dd = terrain.detailObjectDistance;
                tests.Add(("  - trees off", () => terrain.treeDistance = 0f, () => terrain.treeDistance = td));
                tests.Add(("  - grass off", () => terrain.detailObjectDistance = 0f, () => terrain.detailObjectDistance = dd));
            }
            if (light != null && light.IsOn)
                tests.Add(("  - flashlight shadows off", () => light.beam.shadows = LightShadows.None, () => light.beam.shadows = LightShadows.Soft));
            foreach (var (name, apply, undo) in tests)
            {
                apply();
                yield return Measure(name, sb);
                undo();
            }
        }

        IEnumerator Measure(string label, StringBuilder sb)
        {
            // settle: streaming, LOD cross-fades, shadow maps of a new view
            float settle = Time.realtimeSinceStartup + 1.5f;
            while (Time.realtimeSinceStartup < settle) yield return null;

            using var batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            using var setpass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            using var tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            var cpu = new List<double>();
            var gpu = new List<double>();
            var timings = new FrameTiming[1];
            long b = 0, s = 0, t = 0;
            int frames = 0;
            var start = DateTime.Now;
            float t0 = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - t0 < m_Seconds)
            {
                yield return null;
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1, timings) > 0)
                {
                    if (timings[0].cpuFrameTime > 0) cpu.Add(timings[0].cpuFrameTime);
                    if (timings[0].gpuFrameTime > 0) gpu.Add(timings[0].gpuFrameTime);
                }
                frames++;
                if (batches.Valid) b += batches.LastValue;
                if (setpass.Valid) s += setpass.LastValue;
                if (tris.Valid) t += tris.LastValue;
            }
            float elapsed = Time.realtimeSinceStartup - t0;
            var end = DateTime.Now;
            string gpuText = gpu.Count > 0
                ? $"{gpu.Average():0.00} / {gpu.OrderBy(v => v).ElementAt(Math.Min(gpu.Count - 1, (int)(gpu.Count * 0.95))):0.00}"
                : "n/a";
            string cpuText = cpu.Count > 0 ? cpu.Average().ToString("0.00") : "n/a";
            sb.AppendLine($"{label} [shadow dist {QualitySettings.shadowDistance:0}] | {frames / elapsed:0.0} | {cpuText} | {gpuText} | {b / Math.Max(1, frames)} | {s / Math.Max(1, frames)} | " +
                          $"{t / Math.Max(1, frames) / 1000}k | {start:HH:mm:ss.fff}-{end:HH:mm:ss.fff}");
        }

        static float Ground(Vector3 p)
        {
            foreach (var h in Physics.RaycastAll(new Vector3(p.x, 80f, p.z), Vector3.down, 120f, ~0, QueryTriggerInteraction.Ignore).OrderBy(h => h.distance))
                if (!(h.collider is CharacterController) && !h.collider.isTrigger) return h.point.y;
            return 0f;
        }

        void Finish(StringBuilder sb)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(m_Out)));
                File.WriteAllText(m_Out, sb.ToString(), Encoding.UTF8);
            }
            catch (Exception e) { Debug.LogException(e); }
            Application.Quit();
        }
    }
}

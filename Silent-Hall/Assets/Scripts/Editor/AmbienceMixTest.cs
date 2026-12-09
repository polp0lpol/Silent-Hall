using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SilentHall.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace SilentHall.EditorTools
{
    /// <summary>
    /// Measures the storm bed against footsteps and doors at the listener, the way the player hears it: each sound is
    /// soloed (every other source muted) and the RMS of the final mix is taken in the forest, on the porch and in the
    /// hall. Also counts the rain sources after the first load and after re-entering Game from the menu, and checks
    /// that the menu's master volume scales the rain.
    /// <c>Unity -batchmode -projectPath . -executeMethod SilentHall.EditorTools.AmbienceMixTest.Run -shReport file</c>
    /// </summary>
    [InitializeOnLoad]
    public static class AmbienceMixTest
    {
        const string Session = "SilentHall.AmbienceMix.";
        const string Profile = "evidence-test-ambience";
        const string GameScene = "Assets/Scenes/Game.unity";
        const float StormSegment = 20f;     // same stretch of the recording at every spot (rain, no thunder peak)
        const float Window = 2.5f;

        static int s_Errors;
        static IEnumerator<float> s_Steps;
        static double s_ResumeAt;
        static readonly List<string> s_Failures = new();

        static AmbienceMixTest()
        {
            if (!SessionState.GetBool(Session + "active", false))
                return;
            EditorApplication.update += Tick;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Application.logMessageReceived += (m, st, t) =>
            {
                if (t is LogType.Error or LogType.Exception or LogType.Assert) { s_Errors++; Log($"{t} {m}"); }
            };
        }

        public static void Run()
        {
            SessionState.SetBool(Session + "active", true);
            SessionState.SetString(Session + "report", BatchTasks.Arg("-shReport", "Logs/ambience-mix.txt"));
            File.WriteAllText(Report, "");
            EditorSceneManager.OpenScene(GameScene);
            double enterAt = EditorApplication.timeSinceStartup + 2;
            EditorApplication.update += EnterWhenIdle;
            void EnterWhenIdle()
            {
                if (EditorApplication.isUpdating || EditorApplication.isCompiling || EditorApplication.timeSinceStartup < enterAt)
                    return;
                EditorApplication.update -= EnterWhenIdle;
                EditorApplication.EnterPlaymode();
            }
        }

        static string Report => SessionState.GetString(Session + "report", "Logs/ambience-mix.txt");
        static void Log(string s) => File.AppendAllText(Report, s + "\n", Encoding.UTF8);

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != GameScene) return;
            var boot = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<GameBootstrap>()).Single();
            var so = new SerializedObject(boot);
            so.FindProperty("evidenceProfile").stringValue = Profile;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying || EditorApplication.timeSinceStartup < s_ResumeAt)
                return;
            try
            {
                s_Steps ??= Steps().GetEnumerator();
                if (!s_Steps.MoveNext())
                {
                    Finish();
                    return;
                }
                s_ResumeAt = EditorApplication.timeSinceStartup + s_Steps.Current;
            }
            catch (Exception e)
            {
                Log("FAIL " + e);
                s_Failures.Add(e.Message);
                Finish();
            }
        }

        // ---------------------------------------------------------------- measurement

        static readonly float[] s_Buffer = new float[1024];
        static double s_Sum;
        static long s_Count;
        static float s_PeakShort;   // loudest ~100 ms block
        static double s_BlockSum;
        static int s_BlockCount;

        static void ResetMeter() { s_Sum = 0; s_Count = 0; s_PeakShort = 0; s_BlockSum = 0; s_BlockCount = 0; }

        static void Sample()
        {
            for (int ch = 0; ch < 2; ch++)
            {
                AudioListener.GetOutputData(s_Buffer, ch);
                double sum = 0;
                foreach (float x in s_Buffer) sum += x * x;
                s_Sum += sum;
                s_Count += s_Buffer.Length;
                s_BlockSum += sum;
                s_BlockCount += s_Buffer.Length;
            }
            if (s_BlockCount >= 4096) // two channels x 1024 per frame, ~2 frames
            {
                s_PeakShort = Mathf.Max(s_PeakShort, (float)Math.Sqrt(s_BlockSum / s_BlockCount));
                s_BlockSum = 0;
                s_BlockCount = 0;
            }
        }

        static float Db(double rms) => rms <= 1e-7 ? -140f : 20f * (float)Math.Log10(rms);
        static float MeanDb => Db(Math.Sqrt(s_Sum / Math.Max(1, s_Count)));
        static float PeakDb => Db(s_PeakShort);

        static IEnumerable<float> Measure(float seconds)
        {
            ResetMeter();
            double end = EditorApplication.timeSinceStartup + seconds;
            while (EditorApplication.timeSinceStartup < end)
            {
                Sample();
                yield return 0f;
            }
        }

        static void Solo(params AudioSource[] keep)
        {
            foreach (var s in Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                s.mute = !keep.Contains(s);
        }

        static List<AudioSource> RainSources() => Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(s => s.clip != null && s.clip.name.IndexOf("rain", StringComparison.OrdinalIgnoreCase) >= 0).ToList();

        static void Check(bool ok, string message)
        {
            Log((ok ? "PASS " : "FAIL ") + message);
            if (!ok) s_Failures.Add(message);
        }

        static Vector3 Floor(float x, float z, float above)
        {
            var hits = Physics.RaycastAll(new Vector3(x, above, z), Vector3.down, 30f, ~0, QueryTriggerInteraction.Ignore);
            var hit = hits.Where(h => !(h.collider is CharacterController)).OrderBy(h => h.distance).First();
            return hit.point + Vector3.up * 0.08f;
        }

        static IEnumerable<float> Steps()
        {
            yield return 2f;
            var rain = RainSources();
            Check(rain.Count == 1 && rain[0].isPlaying, $"First entry: {rain.Count} rain source(s), playing {rain.Count(r => r.isPlaying)}: {string.Join(", ", rain.Select(r => r.name + "/" + r.clip.name))}");
            var storm = rain[0];
            var amb = Object.FindFirstObjectByType<AmbienceController>();
            Log($"Storm bed: volume outside {amb.outdoorVolume}, inside {amb.outdoorVolumeInside}; master volume {AudioListener.volume:0.00}");
            var player = Object.FindFirstObjectByType<FirstPersonController>();
            var steps = player.GetComponent<Footsteps>();
            steps.enabled = false;
            var stepSource = steps.source;
            var doors = Object.FindObjectsByType<Door>(FindObjectsSortMode.None);
            var front = doors.OrderBy(d => Mathf.Abs(d.transform.position.x) + Mathf.Abs(d.transform.position.z - ManorBuilder.ZFront)).First();
            Log($"Front door: {front.name} at {front.transform.position:F2}");
            float master = AudioListener.volume;
            AudioListener.volume = 1f;

            // door: heard from where the player opens it (within reach, 1.3 m in front of the leaf on that side)
            var dp = front.transform.position;
            var spots = new (string name, Vector3 pos, AudioClip step, Vector3? door)[]
            {
                ("Forest (spawn)", player.transform.position, steps.earth, null),
                ("Porch", Floor(dp.x + 0.6f, dp.z + 1.3f, 3f), steps.wood, Floor(dp.x + 0.4f, dp.z + 1.3f, 3f)),
                ("Hall inside", Floor(0.6f, -1.6f, ManorBuilder.GroundY + 1.5f), steps.wood, Floor(dp.x + 0.4f, dp.z - 1.3f, ManorBuilder.GroundY + 1.5f)),
            };
            var results = new List<(string spot, float rain, float rainPeak, float step, float stepPeak, float door, float doorPeak)>();
            foreach (var spot in spots)
            {
                player.Teleport(spot.pos, 180f);
                yield return amb.fadeTime + 0.6f;
                Log($"--- {spot.name} at {spot.pos:F2}, indoor factor {amb.IndoorFactor:0.00}, storm volume {storm.volume:0.00}");

                Solo(storm);
                storm.time = StormSegment;
                foreach (var w in Measure(Window)) yield return w;
                float rainDb = MeanDb, rainPeak = PeakDb;

                Solo(stepSource);
                stepSource.clip = spot.step;
                stepSource.volume = steps.volume;
                stepSource.pitch = 1f;
                stepSource.time = 1f;
                stepSource.Play();
                foreach (var w in Measure(Window)) yield return w;
                float stepDb = MeanDb, stepPeak = PeakDb;
                stepSource.Stop();

                float doorDb = float.NaN, doorPeak = float.NaN;
                if (spot.door.HasValue)
                {
                    // rain level where the door is opened (the storm bed is 2D, so it only depends on in/outside)
                    player.Teleport(spot.door.Value, 180f);
                    yield return 0.3f;
                    Solo(front.audioSource);
                    front.audioSource.pitch = 1f;
                    front.audioSource.PlayOneShot(front.openClip);
                    foreach (var w in Measure(Mathf.Min(front.openClip.length, 2f))) yield return w;
                    doorDb = MeanDb;
                    doorPeak = PeakDb;
                }

                Log($"rain {rainDb:0.0} dBFS (loudest 100 ms {rainPeak:0.0}) | steps on {spot.step.name} {stepDb:0.0} ({stepPeak:0.0}) | door open {doorDb:0.0} ({doorPeak:0.0})");
                results.Add((spot.name, rainDb, rainPeak, stepDb, stepPeak, doorDb, doorPeak));
            }

            // master volume from the menu (AudioListener.volume) scales the rain bed
            player.Teleport(spots[0].pos, 180f);
            yield return amb.fadeTime + 0.6f;
            Solo(storm);
            storm.time = StormSegment;
            AudioListener.volume = 1f;
            foreach (var w in Measure(Window)) yield return w;
            float full = MeanDb;
            AudioListener.volume = 0.25f;
            storm.time = StormSegment;
            foreach (var w in Measure(Window)) yield return w;
            float quarter = MeanDb;
            Check(Mathf.Abs(full - quarter - 12.04f) < 2f, $"Master volume 100% -> 25% lowers the rain by {full - quarter:0.0} dB (expected 12.0)");
            AudioListener.volume = master;
            Solo(Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None));

            foreach (var r in results)
                Log($"SUMMARY {r.spot}: rain {r.rain:0.0} dB, steps above rain {r.stepPeak - r.rain:+0.0;-0.0} dB, door above rain {r.doorPeak - r.rain:+0.0;-0.0} dB");
            var forest = results[0];
            Check(forest.rain > -40f, $"Rain stays audible outside ({forest.rain:0.0} dBFS in the forest)");
            foreach (var r in results)
            {
                Check(r.stepPeak - r.rain >= 6f, $"{r.spot}: footsteps clearly above the rain ({r.stepPeak - r.rain:+0.0} dB)");
                if (!float.IsNaN(r.door))
                    Check(r.doorPeak - r.rain >= 6f, $"{r.spot}: the door clearly above the rain ({r.doorPeak - r.rain:+0.0} dB)");
            }

            // back to the menu and in again: still a single storm bed
            EditorSceneManager.LoadSceneInPlayMode("Assets/Scenes/MainMenu.unity", new LoadSceneParameters(LoadSceneMode.Single));
            yield return 1.5f;
            Check(RainSources().Count == 0, $"Main menu: {RainSources().Count} rain source(s)");
            EditorSceneManager.LoadSceneInPlayMode(GameScene, new LoadSceneParameters(LoadSceneMode.Single));
            yield return 3f;
            rain = RainSources();
            Check(rain.Count == 1 && rain.Count(r => r.isPlaying) == 1, $"Second entry: {rain.Count} rain source(s), playing {rain.Count(r => r.isPlaying)}");
            EditorSceneManager.LoadSceneInPlayMode(GameScene, new LoadSceneParameters(LoadSceneMode.Single));
            yield return 3f;
            rain = RainSources();
            Check(rain.Count == 1 && rain.Count(r => r.isPlaying) == 1, $"Third entry: {rain.Count} rain source(s), playing {rain.Count(r => r.isPlaying)}");
        }

        static void Finish()
        {
            bool ok = s_Failures.Count == 0 && s_Errors == 0;
            Log($"{(ok ? "PASS" : "FAIL")} ambience mix test, failures {s_Failures.Count}, Unity errors {s_Errors}");
            SessionState.SetBool(Session + "active", false);
            EditorApplication.update -= Tick;
            string dir = Path.Combine(Application.persistentDataPath, "EvidenceCamera", Profile);
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (IOException) { }
            EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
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
    /// Play Mode checks of the flashlight in the production Game scene: off at start, toggling, one light that is
    /// disabled with the flashlight, the beam following the view, no toggling under the journal / pause / note reader,
    /// photographs with the light on, door and note lighting, and game-camera frames of a room with and without it.
    /// <c>Unity -batchmode -projectPath . -executeMethod SilentHall.EditorTools.FlashlightPlayModeTest.Run -shReport file -shOut dir</c>
    /// </summary>
    [InitializeOnLoad]
    public static class FlashlightPlayModeTest
    {
        const string Session = "SilentHall.FlashlightTest.";
        const string Profile = "evidence-test-flashlight";
        const string GameScene = "Assets/Scenes/Game.unity";

        static IEnumerator<float> s_Steps;
        static double s_ResumeAt;
        static int s_Errors;
        static readonly List<string> s_Failures = new();

        static FlashlightPlayModeTest()
        {
            if (!SessionState.GetBool(Session + "active", false)) return;
            EditorApplication.update += Tick;
            SceneManager.sceneLoaded += (scene, mode) =>
            {
                if (scene.path != GameScene) return;
                var boot = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<GameBootstrap>()).Single();
                var so = new SerializedObject(boot);
                so.FindProperty("evidenceProfile").stringValue = Profile;
                so.ApplyModifiedPropertiesWithoutUndo();
            };
            Application.logMessageReceived += (m, st, t) =>
            {
                if (t is LogType.Error or LogType.Exception or LogType.Assert) { s_Errors++; Log($"{t} {m}"); }
            };
        }

        public static void Run()
        {
            SessionState.SetBool(Session + "active", true);
            SessionState.SetString(Session + "report", BatchTasks.Arg("-shReport", "Logs/flashlight.txt"));
            SessionState.SetString(Session + "out", BatchTasks.Arg("-shOut", "Logs/flashlight"));
            File.WriteAllText(Report, "");
            EditorSceneManager.OpenScene(GameScene);
            double enterAt = EditorApplication.timeSinceStartup + 2;
            EditorApplication.update += EnterWhenIdle;
            void EnterWhenIdle()
            {
                if (EditorApplication.isUpdating || EditorApplication.isCompiling || EditorApplication.timeSinceStartup < enterAt) return;
                EditorApplication.update -= EnterWhenIdle;
                EditorApplication.EnterPlaymode();
            }
        }

        static string Report => SessionState.GetString(Session + "report", "Logs/flashlight.txt");
        static string OutDir => SessionState.GetString(Session + "out", "Logs/flashlight");
        static void Log(string s) => File.AppendAllText(Report, s + "\n", Encoding.UTF8);

        static void Check(bool ok, string message)
        {
            Log((ok ? "PASS " : "FAIL ") + message);
            if (!ok) s_Failures.Add(message);
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying || EditorApplication.timeSinceStartup < s_ResumeAt) return;
            try
            {
                s_Steps ??= Steps().GetEnumerator();
                if (!s_Steps.MoveNext()) { Finish(); return; }
                s_ResumeAt = EditorApplication.timeSinceStartup + s_Steps.Current;
            }
            catch (Exception e)
            {
                Log("FAIL " + e);
                s_Failures.Add(e.Message);
                Finish();
            }
        }

        static Vector3 Floor(float x, float z, float above)
        {
            var hit = Physics.RaycastAll(new Vector3(x, above, z), Vector3.down, 30f, ~0, QueryTriggerInteraction.Ignore)
                .Where(h => !(h.collider is CharacterController)).OrderBy(h => h.distance).First();
            return hit.point + Vector3.up * 0.08f;
        }

        static void Place(FirstPersonController player, Vector3 feet, float yaw, float pitch)
        {
            player.Teleport(feet, yaw);
            SetPitch(player, pitch);
        }

        /// <summary>The controller re-applies its own pitch every frame, so the look angle is set there.</summary>
        static void SetPitch(FirstPersonController player, float pitch)
        {
            typeof(FirstPersonController).GetField("m_Pitch", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(player, pitch);
            player.cameraPivot.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        /// <summary>Renders the game camera (with its grade) and returns the mean luma of the centre third.</summary>
        static float Shot(Camera view, string file = null)
        {
            const int w = 960, h = 540;
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
            var old = view.targetTexture;
            view.targetTexture = rt;
            view.Render();
            view.targetTexture = old;
            var active = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(rt);
            double sum = 0; int n = 0;
            for (int y = h / 3; y < 2 * h / 3; y++)
                for (int x = w / 3; x < 2 * w / 3; x++)
                {
                    var c = tex.GetPixel(x, y);
                    sum += 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
                    n++;
                }
            if (file != null)
            {
                Directory.CreateDirectory(OutDir);
                File.WriteAllBytes(Path.Combine(OutDir, file), tex.EncodeToPNG());
            }
            Object.Destroy(tex);
            return (float)(sum / n);
        }

        /// <summary>Share of pixels with a channel at the top of the range in a game-camera frame.</summary>
        static float Clipped(Camera view, string file)
        {
            Shot(view, file);
            var tex = new Texture2D(2, 2);
            tex.LoadImage(File.ReadAllBytes(Path.Combine(OutDir, file)));
            var px = tex.GetPixels();
            int n = px.Count(c => c.r >= 0.98f || c.g >= 0.98f || c.b >= 0.98f);
            Object.Destroy(tex);
            return n / (float)px.Length;
        }

        static IEnumerable<float> Steps()
        {
            yield return 2f;
            var player = Object.FindFirstObjectByType<FirstPersonController>();
            var light = player.GetComponent<Flashlight>();
            Check(light != null && light.beam != null, "The player has a flashlight");
            var view = player.cameraPivot.GetComponent<Camera>();
            var lights = player.GetComponentsInChildren<Light>(true);
            Check(lights.Length == 1 && lights[0] == light.beam && light.beam.type == LightType.Spot,
                $"The flashlight is a single spot light ({lights.Length} light(s) on the player)");
            Check(!light.IsOn && !light.beam.enabled, "Off when the game starts, light component disabled");
            Check(light.key == KeyCode.F, "Toggled by F (legacy Input Manager, project input handling = Input Manager)");

            Check(light.TryToggle() && light.IsOn && light.beam.enabled, "First press turns it on");
            Check(light.TryToggle() && !light.IsOn && !light.beam.enabled, "Second press turns it off and disables the light");
            light.TryToggle();
            yield return 0.2f;

            // follows the view
            player.Teleport(player.transform.position, player.transform.eulerAngles.y + 70f);
            SetPitch(player, 25f);
            yield return 0.1f;
            float angle = Vector3.Angle(light.beam.transform.forward, view.transform.forward);
            Check(angle < 0.5f, $"The beam follows the view (beam vs camera direction {angle:0.00} deg)");

            // UI holds the input: journal, pause, note reader
            var journal = Object.FindFirstObjectByType<EvidenceJournalUI>();
            Check(journal.TrySetOpen(true), "Journal opens");
            Check(!light.TryToggle() && light.IsOn, "Journal open: F is ignored, the light keeps its state");
            journal.TrySetOpen(false);
            yield return 0.2f;
            var pause = Object.FindFirstObjectByType<PauseMenu>();
            typeof(PauseMenu).GetMethod("Pause", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(pause, null);
            Check(!light.TryToggle() && light.IsOn, "Pause menu: F is ignored, the light keeps its state");
            pause.Resume();
            yield return 0.2f;
            var note = GameObject.Find("IntroNote").GetComponent<Note>();
            NoteReader.Instance.Open(note);
            Check(!light.TryToggle() && light.IsOn, "Note reader open: F is ignored");
            NoteReader.Instance.Close();
            yield return 0.3f;
            Check(light.TryToggle() && !light.IsOn && light.TryToggle() && light.IsOn, "Toggling works again after the UIs close");

            // evidence camera with the light on
            var equipment = Object.FindFirstObjectByType<CameraEquipmentController>();
            Check(equipment.SetEquipped(true), "Evidence camera can be raised with the flashlight on");
            yield return 0.8f;
            Check(equipment.TryTakePhoto(), "A photograph is taken with the flashlight on");
            Check(light.IsOn && light.beam.enabled, "The flashlight stays on through the photograph");
            equipment.SetEquipped(false);
            yield return 0.6f;

            // a door handle from where the player opens the door (inside the vestibule, 1.3 m from the front door)
            var front = Object.FindObjectsByType<Door>(FindObjectsSortMode.None)
                .OrderBy(d => Mathf.Abs(d.transform.position.x) + Mathf.Abs(d.transform.position.z - ManorBuilder.ZFront)).First();
            var dp = front.transform.position;
            Place(player, Floor(dp.x + 0.35f, dp.z - 1.3f, ManorBuilder.GroundY + 1.5f), 0f, 8f);
            light.SetOn(false);
            yield return 0.4f;
            float doorOff = Shot(view, "door_off.png");
            light.SetOn(true);
            yield return 0.6f;
            float doorOn = Shot(view, "door_on.png");
            Check(doorOn > doorOff * 1.5f, $"The beam lights the front door and its handle from 1.3 m (centre luma {doorOff:0.000} -> {doorOn:0.000})");

            // close to the intro note the beam dims (no washed-out paper)
            var nr = note.GetComponentsInChildren<Renderer>().Select(r => r.bounds).Aggregate((x, y) => { x.Encapsulate(y); return x; });
            var np = nr.center;
            // stand 0.45 m from the note (ground below its support), eyes above it, looking at it
            var feet = Floor(np.x, np.z + 0.45f, np.y - 0.15f);
            player.Teleport(feet, 180f);
            yield return 0.1f;
            var look = Quaternion.LookRotation(np - view.transform.position);
            player.Teleport(player.transform.position, look.eulerAngles.y);
            SetPitch(player, Mathf.DeltaAngle(0f, look.eulerAngles.x));
            yield return 1.2f;
            Log($"Note {note.name} at {np:F2}, camera {view.transform.position:F2}, distance {Vector3.Distance(np, view.transform.position):0.00} m");
            var bt = light.beam.transform;
            Check(Physics.Raycast(bt.position, bt.forward, out var near, light.fullDistance, light.surfaceMask, QueryTriggerInteraction.Ignore),
                "The beam centre falls on the note's bench within the dimming distance");
            float expected = Mathf.Lerp(light.nearScale, 1f, Mathf.InverseLerp(light.nearDistance, light.fullDistance, near.distance));
            float scale = light.beam.intensity / light.intensity;
            Check(Mathf.Abs(scale - expected) < 0.05f && scale < 0.85f,
                $"Close to the note ({near.collider.name} at {near.distance:0.00} m) the beam is dimmed to {scale:P0} (expected {expected:P0})");
            float clipped = Clipped(view, "note_close.png");
            Check(clipped < 0.01f, $"The lit note is not washed out ({clipped:P2} of the frame clipped to white)");

            // a dark room from the game camera, without and with the flashlight (report frames)
            Place(player, Floor(-6.2f, -2.4f, ManorBuilder.GroundY + 1.5f), -40f, 6f);
            light.SetOn(false);
            yield return 0.5f;
            float roomOff = Shot(view, "dining_flashlight_off.png");
            light.SetOn(true);
            yield return 0.6f;
            float roomOn = Shot(view, "dining_flashlight_on.png");
            Log($"Dining room centre luma: off {roomOff:0.000}, on {roomOn:0.000}");
            Check(roomOn > roomOff, "The flashlight brightens a dark room");
            light.SetOn(false);
            Check(!light.beam.enabled, "Off again: light component disabled");
        }

        static void Finish()
        {
            bool ok = s_Failures.Count == 0 && s_Errors == 0;
            Log($"{(ok ? "PASS" : "FAIL")} flashlight Play Mode test, failures {s_Failures.Count}, Unity errors {s_Errors}");
            SessionState.SetBool(Session + "active", false);
            EditorApplication.update -= Tick;
            string dir = Path.Combine(Application.persistentDataPath, "EvidenceCamera", Profile);
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (IOException) { }
            EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}

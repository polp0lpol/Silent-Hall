using System;
using System.IO;
using System.Linq;
using SilentHall.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace SilentHall.EditorTools
{
    [InitializeOnLoad]
    public static class EvidenceCameraPlayModeTest
    {
        const string Demo = "Assets/Scenes/EvidenceCameraDemo.unity";
        const string TestScene = "Assets/InitTestSceneEvidenceCamera.unity";
        const string Session = "SilentHall.EvidenceTest.";
        static int s_Stage;
        static int s_Errors;
        static double s_ReadyAt;
        static double s_Deadline;

        static EvidenceCameraPlayModeTest()
        {
            if (!SessionState.GetBool(Session + "active", false))
                return;
            EditorApplication.update += Tick;
            Application.logMessageReceived += CountError;
            s_Deadline = EditorApplication.timeSinceStartup + 90;
        }

        [MenuItem("Silent Hall/Play Evidence Camera Demo")]
        public static void PlayDemo()
        {
            EditorSceneManager.OpenScene(Demo);
            EditorApplication.delayCall += EditorApplication.EnterPlaymode;
        }

        // Run twice with the same -shEvidenceProfile. On the second launch add -shEvidenceReload.
        public static void Run()
        {
            string profile = BatchTasks.Arg("-shEvidenceProfile", "evidence-automated-test");
            bool reload = Environment.GetCommandLineArgs().Contains("-shEvidenceReload");
            if (!profile.StartsWith("evidence-test-", StringComparison.Ordinal))
                throw new ArgumentException("Set -shEvidenceProfile to a unique name starting with evidence-test-.");

            if (!reload)
            {
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(TestScene) != null)
                    AssetDatabase.DeleteAsset(TestScene);
                if (!AssetDatabase.CopyAsset(Demo, TestScene))
                    throw new InvalidOperationException("Could not copy the demo for the isolated Play Mode test.");
            }

            var scene = EditorSceneManager.OpenScene(TestScene);
            var bootstrap = new SerializedObject(Object.FindFirstObjectByType<GameBootstrap>());
            bootstrap.FindProperty("evidenceProfile").stringValue = profile;
            bootstrap.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.SaveScene(scene);

            SessionState.SetString(Session + "profile", profile);
            SessionState.SetString(Session + "report", BatchTasks.Arg("-shReport", "Logs/evidence-playmode.txt"));
            SessionState.SetBool(Session + "active", true);
            SessionState.SetBool(Session + "reload", reload);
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

        static void CountError(string message, string stack, LogType type)
        {
            if (type is not (LogType.Error or LogType.Assert or LogType.Exception))
                return;
            s_Errors++;
            File.AppendAllText(Report, $"{type} {message}\n{stack}\n");
        }

        static string Report => SessionState.GetString(Session + "report", "Logs/evidence-playmode.txt");

        static void Tick()
        {
            if (!EditorApplication.isPlaying)
                return;
            try
            {
                if (EditorApplication.timeSinceStartup > s_Deadline)
                    throw new TimeoutException("Waited for the player, evidence rig or scene reload.");
                if (EditorApplication.timeSinceStartup < s_ReadyAt || Time.timeSinceLevelLoad < 0.3f)
                    return;

                var manager = EvidenceManager.Current;
                if (manager == null && s_Stage != 5)
                    return;
                if (SessionState.GetBool(Session + "reload", false))
                {
                    AssertRestored(manager);
                    var store = new EvidenceSaveSystem(SessionState.GetString(Session + "profile", ""));
                    Check(store.StartNewGame(), "Starting a new case saves a fresh journal");
                    EditorSceneManager.LoadSceneInPlayMode(TestScene, new LoadSceneParameters(LoadSceneMode.Single));
                    SessionState.SetBool(Session + "reload", false);
                    s_Stage = 7;
                    s_ReadyAt = EditorApplication.timeSinceStartup + .6;
                    return;
                }

                switch (s_Stage)
                {
                    case 0:
                        CheckFraming();
                        CaptureAndOpen(manager);
                        s_ReadyAt = EditorApplication.timeSinceStartup + 0.8;
                        break;
                    case 1:
                        CheckJournal(manager);
                        s_ReadyAt = EditorApplication.timeSinceStartup + 0.8;
                        break;
                    case 2:
                        var equipment = Object.FindFirstObjectByType<CameraEquipmentController>();
                        Check(equipment.TryTakePhoto() && manager.Records.Count == 2,
                            "Rephotographing the clues saves a photo without duplicate records");
                        s_ReadyAt = EditorApplication.timeSinceStartup + 0.8;
                        break;
                    case 3:
                        CheckOrdinaryPhoto(manager);
                        break;
                    case 4:
                        AssertRestored(manager);
                        EditorSceneManager.LoadSceneInPlayMode("Assets/Scenes/MainMenu.unity", new LoadSceneParameters(LoadSceneMode.Single));
                        break;
                    case 5:
                        CheckMainMenu();
                        break;
                    case 6:
                        CheckCampaign();
                        Finish(true);
                        return;
                    case 7:
                        Check(manager.Records.Count == 0, "New case remains empty after scene reload");
                        Finish(true);
                        return;
                }
                s_Stage++;
            }
            catch (Exception error)
            {
                File.AppendAllText(Report, $"FAIL {error}\n");
                Finish(false);
            }
        }

        static void CheckFraming()
        {
            var player = Object.FindFirstObjectByType<FirstPersonController>();
            var lens = player.cameraPivot.GetComponent<Camera>();
            var detector = Object.FindFirstObjectByType<EvidenceDetector>();

            string[] Visible() => detector.FindVisible(lens, player.transform).Select(clue => clue.Id).ToArray();

            Check(Visible().SequenceEqual(new[] { "demo-letter", "demo-key" }),
                "Two noncentral clues qualify, occluded, distant and offscreen clues are excluded");

            var wall = GameObject.Find("Occluding wall");
            wall.SetActive(false);
            Check(Visible().Contains("demo-clock"), "Clock becomes visible once the opaque wall is removed");
            wall.SetActive(true);
            var mesh = wall.GetComponent<Renderer>();
            Material opaque = mesh.sharedMaterial;
            var glass = new Material(opaque) { renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent };
            mesh.sharedMaterial = glass;
            Check(Visible().Contains("demo-clock"), "A transparent surface does not block the clue");
            mesh.sharedMaterial = opaque;
            Object.Destroy(glass);

            var footprint = GameObject.Find("Footprint").transform;
            Vector3 position = footprint.position;
            Vector3 scale = footprint.localScale;
            footprint.position = new Vector3(0f, 1.7f, 3f);
            Check(Visible().Contains("demo-footprint"), "Footprint qualifies once inside its allowed distance");
            footprint.localScale = scale * .01f;
            Check(!Visible().Contains("demo-footprint"), "A tiny visible clue fails the minimum coverage check");
            footprint.position = position;
            footprint.localScale = scale;

            Quaternion oldRotation = lens.transform.localRotation;
            lens.transform.localRotation = Quaternion.Euler(0f, 62f, 0f);
            Check(Visible().Contains("demo-photo"), "Turning the camera brings the offscreen clue into frame");
            lens.transform.localRotation = oldRotation;
        }

        static void CaptureAndOpen(EvidenceManager manager)
        {
            var equipment = Object.FindFirstObjectByType<CameraEquipmentController>();
            var journal = Object.FindFirstObjectByType<EvidenceJournalUI>();
            Check(manager.Records.Count == 0, "The isolated test starts with an empty journal");
            Check(!equipment.TryTakePhoto(), "A stowed camera cannot take a photo");
            Check(journal.TrySetOpen(true), "Empty journal opens");
            Check(journal.GetComponentsInChildren<Text>(true).Any(text => text.text == "Улики пока не найдены"),
                "Empty journal shows its empty message");
            Check(journal.TrySetOpen(false), "Empty journal closes");
            Check(!equipment.SetEquipped(true), "Closing the journal consumes equipment input for that frame");
        }

        static void CheckJournal(EvidenceManager manager)
        {
            var equipment = Object.FindFirstObjectByType<CameraEquipmentController>();
            var journal = Object.FindFirstObjectByType<EvidenceJournalUI>();
            Check(equipment.SetEquipped(true), "Camera equips after the journal closes");

            var player = Object.FindFirstObjectByType<FirstPersonController>();
            var anchor = player.cameraPivot.Find("Camera in hands");
            anchor.position = player.cameraPivot.TransformPoint(new Vector3(0f, 0f, 0.6f));
            anchor.localRotation = Quaternion.identity;
            anchor.gameObject.SetActive(true);
            var renderer = anchor.GetComponentInChildren<MeshRenderer>();
            Material old = renderer.sharedMaterial;
            var testMaterial = new Material(Shader.Find("Unlit/Color")) { color = Color.magenta };
            renderer.sharedMaterial = testMaterial;

            var overlay = new GameObject("Test HUD", typeof(Canvas));
            overlay.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var marker = new GameObject("Magenta overlay", typeof(RectTransform), typeof(Image));
            marker.transform.SetParent(overlay.transform, false);
            var rect = (RectTransform)marker.transform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            marker.GetComponent<Image>().color = Color.magenta;

            Check(equipment.TryTakePhoto(), "Equipped camera captures a PNG through the real render path");
            renderer.sharedMaterial = old;
            Object.Destroy(testMaterial);
            Object.Destroy(overlay);
            Check(!equipment.TryTakePhoto(), "Shutter cooldown rejects consecutive captures");
            Check(manager.Records.Select(record => record.id).SequenceEqual(new[] { "demo-letter", "demo-key" }),
                "One shot registers both clues in deterministic order");
            Check(manager.Records.Select(record => record.photoId).Distinct().Count() == 1
                && manager.Records.All(record => !record.viewed), "Both new entries share one photo and are unread");

            AssertPhoto();
            Check(journal.TrySetOpen(true) && FirstPersonController.InputBlocked && Cursor.visible,
                "The journal opens, unlocks the cursor and blocks movement/look input");
            Check(!equipment.TryTakePhoto() && !equipment.SetEquipped(false), "The open journal blocks camera input");
            var entries = journal.GetComponentsInChildren<EvidenceEntryUI>(true);
            Check(entries.Length == 2 && entries.All(entry => entry.Thumbnail.texture != null),
                "Both thumbnails are loaded in the journal");
            entries[0].GetComponent<Button>().onClick.Invoke();
            Check(manager.Records[0].viewed && !manager.Records[1].viewed, "Selecting a row marks only that entry read");
            Check(journal.GetComponentsInChildren<RawImage>(true).Any(image => image.texture != null && image.texture.width >= 320),
                "Selecting a clue shows its full-size photo");
            Check(journal.GetComponentsInChildren<Text>(true).Any(text => text.text.Contains("Найдено 2") && text.text.Contains("Новых 1")),
                "Journal counters refresh when a record is read");
            for (int i = 0; i < 8; i++)
            {
                Check(journal.TrySetOpen(false) && !FirstPersonController.InputBlocked,
                    i == 0 ? "Closing the journal releases the player input block" : null);
                if (i < 7)
                    Check(journal.TrySetOpen(true) && FirstPersonController.InputBlocked, null);
            }
        }

        static void AssertPhoto()
        {
            string caseRoot = Path.Combine(Application.persistentDataPath, "EvidenceCamera",
                SessionState.GetString(Session + "profile", ""));
            string png = Directory.GetFiles(caseRoot, "*.png", SearchOption.AllDirectories).Single();
            var decoded = new Texture2D(2, 2);
            Check(ImageConversion.LoadImage(decoded, File.ReadAllBytes(png)), "Saved photograph is a decodable PNG");
            var colors = decoded.GetPixels32();
            Check(colors.Select(pixel => pixel.r + pixel.g + pixel.b).Distinct().Take(50).Count() >= 50,
                "Photo has rendered scene detail");
            Check(colors.All(pixel => pixel.r < 220 || pixel.g > 35 || pixel.b < 220),
                "Photo excludes the magenta HUD and held model");
            Object.Destroy(decoded);
        }

        static void CheckOrdinaryPhoto(EvidenceManager manager)
        {
            var equipment = Object.FindFirstObjectByType<CameraEquipmentController>();
            var player = Object.FindFirstObjectByType<FirstPersonController>();
            player.cameraPivot.localRotation = Quaternion.Euler(80f, 0f, 0f);
            Check(equipment.TryTakePhoto() && manager.Records.Count == 2,
                "A photo of ordinary geometry adds no records");
            EditorSceneManager.LoadSceneInPlayMode(TestScene, new LoadSceneParameters(LoadSceneMode.Single));
            s_ReadyAt = EditorApplication.timeSinceStartup + .6;
        }

        static void AssertRestored(EvidenceManager manager)
        {
            Check(manager.Records.Count == 2 && manager.Records[0].order == 1 && manager.Records[1].order == 2
                && manager.Records[0].viewed && !manager.Records[1].viewed,
                "Discovery IDs, order and read state survive reloading");
            var photo = manager.LoadPhoto(manager.Records[0]);
            Check(photo != null && photo.width >= 320, "The photograph is available after reloading");
            Object.Destroy(photo);
        }

        static void CheckMainMenu()
        {
            Check(SceneManager.GetActiveScene().name == "MainMenu", "The production main menu loads");
            GameObject.Find("New Game").GetComponent<Button>().onClick.Invoke();
            var confirmation = GameObject.Find("Confirm new game");
            Check(confirmation != null && confirmation.activeSelf, "New Game opens a confirmation dialog");
            confirmation.transform.Find("Dialog/Отмена").GetComponent<Button>().onClick.Invoke();
            Check(!confirmation.activeSelf, "Cancel returns from the confirmation without starting a new case");
            GameObject.Find("PlayButton").GetComponent<Button>().onClick.Invoke();
        }

        static void CheckCampaign()
        {
            Check(SceneManager.GetActiveScene().name == "Game", "Playing from the menu loads the production Game scene");
            var player = Object.FindFirstObjectByType<FirstPersonController>();
            var equipment = Object.FindFirstObjectByType<CameraEquipmentController>();
            var journal = Object.FindFirstObjectByType<EvidenceJournalUI>();
            Check(player != null && player.IsGrounded && equipment != null && journal != null,
                "The production player spawns grounded with the camera and journal connected");
            var pause = Object.FindFirstObjectByType<PauseMenu>();
            var sliders = pause.GetComponentsInChildren<Slider>(true);
            Check(sliders.Length == 2 && sliders.All(slider => slider.handleRect.GetComponent<Image>().sprite != null),
                "Existing pause settings still create both sliders with their original handle sprite");

            var note = GameObject.Find("IntroNote").GetComponent<Note>();
            Check(note != null && note.GetComponent<Evidence>() != null, "The original readable note also has evidence data");
            NoteReader.Instance.Open(note);
            Check(!journal.TrySetOpen(true) && !equipment.SetEquipped(true),
                "The existing note reader blocks both new systems");
            NoteReader.Instance.Close();
            Check(journal.TrySetOpen(true) && journal.TrySetOpen(false) && !FirstPersonController.InputBlocked,
                "The journal releases control after the note reader closes");
        }

        static void Check(bool success, string message)
        {
            if (!success)
                throw new InvalidOperationException(message ?? "Rapid journal switching left an invalid state.");
            if (message != null)
                File.AppendAllText(Report, $"PASS {message}\n");
        }

        static void Finish(bool passed)
        {
            bool success = passed && s_Errors == 0;
            File.AppendAllText(Report, $"{(success ? "PASS" : "FAIL")} evidence Play Mode run, Unity errors: {s_Errors}\n");
            SessionState.SetBool(Session + "active", false);
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= CountError;
            EditorApplication.Exit(success ? 0 : 1);
        }
    }
}

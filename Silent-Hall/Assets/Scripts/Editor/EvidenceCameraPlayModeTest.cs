using System;
using System.Collections.Generic;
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
        const string GameScene = "Assets/Scenes/Game.unity";
        const string Session = "SilentHall.EvidenceTest.";
        static readonly string[] StoryClueIds =
        {
            "manor-housekeeper-statement", "manor-solicitor-letter", "manor-duty-ledger"
        };

        static readonly Dictionary<string, Pose> StoryViews = new();
        static int s_StoryShot;
        static int s_Stage;
        static int s_Errors;
        static double s_ReadyAt;
        static double s_Deadline;

        static EvidenceCameraPlayModeTest()
        {
            if (!SessionState.GetBool(Session + "active", false))
                return;
            EditorApplication.update += Tick;
            SceneManager.sceneLoaded += ConfigureProfile;
            Application.logMessageReceived += CountError;
            s_Deadline = EditorApplication.timeSinceStartup + 90;
        }

        // Run twice with the same -shEvidenceProfile. On the second launch add -shEvidenceReload.
        public static void Run()
        {
            string profile = BatchTasks.Arg("-shEvidenceProfile", "evidence-automated-test");
            bool reload = Environment.GetCommandLineArgs().Contains("-shEvidenceReload");
            if (!profile.StartsWith("evidence-test-", StringComparison.Ordinal))
                throw new ArgumentException("Set -shEvidenceProfile to a unique name starting with evidence-test-.");

            EditorSceneManager.OpenScene(GameScene);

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

        static void ConfigureProfile(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != GameScene)
                return;

            var bootstrap = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<GameBootstrap>()).Single();
            var fields = new SerializedObject(bootstrap);
            fields.FindProperty("evidenceProfile").stringValue = SessionState.GetString(Session + "profile", "");
            fields.ApplyModifiedPropertiesWithoutUndo();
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
                if (manager != null && manager.Profile != SessionState.GetString(Session + "profile", ""))
                    throw new InvalidOperationException("The test did not isolate the evidence save profile.");
                if (SessionState.GetBool(Session + "reload", false))
                {
                    AssertRestored(manager);
                    Check(StoryClueIds.All(manager.HasDiscovered), "All three story clues survive a full restart");
                    var restored = manager.Records.Single(record => record.id == StoryClueIds[0]);
                    Check(restored.title == MargaretTitle && restored.description.Contains("Прислуга поместья") && restored.viewed,
                        "The old saved title and role text are refreshed with the read state preserved");
                    Check(StoryClueIds.All(id => manager.Records.Single(record => record.id == id).description.Contains("Маргарет Эллис")),
                        "The legacy versions of all three documents have been updated");
                    var earlierPhoto = manager.LoadPhoto(restored);
                    Check(earlierPhoto != null, "The original saved photograph is still available");
                    Object.Destroy(earlierPhoto);
                    var store = new EvidenceSaveSystem(SessionState.GetString(Session + "profile", ""));
                    Check(store.StartNewGame(), "Starting a new case saves a fresh journal");
                    EditorSceneManager.LoadSceneInPlayMode(GameScene, new LoadSceneParameters(LoadSceneMode.Single));
                    SessionState.SetBool(Session + "reload", false);
                    s_Stage = 8;
                    s_ReadyAt = EditorApplication.timeSinceStartup + .6;
                    return;
                }

                switch (s_Stage)
                {
                    case 0:
                        CheckCampaign();
                        BuildFixtures();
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
                        CheckReachableEvidence();
                        CheckIntroNoteAim();
                        break;
                    case 7:
                        if (s_StoryShot < StoryClueIds.Length)
                        {
                            CheckStoryPhoto(manager, StoryClueIds[s_StoryShot++]);
                            s_ReadyAt = EditorApplication.timeSinceStartup + .9;
                            return;
                        }
                        var journal = Object.FindFirstObjectByType<EvidenceJournalUI>();
                        Check(journal.TrySetOpen(true) && journal.GetComponentsInChildren<EvidenceEntryUI>(true)
                            .Count(entry => entry.Thumbnail.texture != null) >= StoryClueIds.Length + 2,
                            "The journal lists the captured story clues with their thumbnails");
                        CheckRevisedJournal(journal, manager);
                        journal.TrySetOpen(false);
                        WriteLegacyStoryText(manager.Profile);
                        Finish(true);
                        return;
                    case 8:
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

        // Keep controlled geometry in memory while testing the actual Game scene and player.
        static void BuildFixtures()
        {
            var player = Object.FindFirstObjectByType<FirstPersonController>();
            player.Teleport(new Vector3(0f, 201f, 0f), 0f);
            var lens = View(player);
            Vector3 origin = lens.transform.position;
            var roof = new GameObject("Evidence test light", typeof(Light)).GetComponent<Light>();
            roof.type = LightType.Directional;
            roof.intensity = 1.4f;
            roof.transform.rotation = Quaternion.Euler(50f, -32f, 0f);
            Part("Test floor", new Vector3(0f, 200.81f, 6f), new Vector3(20f, .35f, 26f), new Color(.32f, .35f, .4f));
            Part("Occluding wall", origin + new Vector3(-2.2f, 0f, 4.55f), new Vector3(1.05f, 3.2f, .28f), new Color(.44f, .31f, .19f));
            Clue("Letter", "fixture-letter", new Vector3(-1.04f, -.11f, 3.8f), new Vector3(.48f, .30f, .048f), new Color(.82f, .63f, .38f), 1, 5f);
            Clue("Key", "fixture-key", new Vector3(.84f, -.08f, 3.85f), new Vector3(.41f, .24f, .12f), new Color(.66f, .42f, .23f), 2, 5f);
            Clue("Clock", "fixture-clock", new Vector3(-2.65f, -.08f, 5.85f), new Vector3(.58f, .58f, .08f), new Color(.30f, .13f, .10f), 3, 7f);
            Clue("Footprint", "fixture-footprint", new Vector3(.08f, .07f, 9.2f), new Vector3(.75f, .4f, .05f), new Color(.5f, .27f, .16f), 4, 3.5f);
            Clue("Old photograph", "fixture-photo", new Vector3(4.7f, -.01f, 2.6f), new Vector3(.58f, .43f, .055f), new Color(.7f, .63f, .47f), 5, 6f);

            void Clue(string name, string id, Vector3 offset, Vector3 size, Color tint, int order, float range)
            {
                var part = Part(name, origin + offset, size, tint);
                var clue = part.AddComponent<Evidence>();
                clue.enabled = false;
                var fields = new SerializedObject(clue);
                fields.FindProperty("evidenceId").stringValue = id;
                fields.FindProperty("title").stringValue = name;
                fields.FindProperty("investigationOrder").intValue = order;
                fields.FindProperty("maxDistance").floatValue = range;
                fields.FindProperty("minimumFrameArea").floatValue = .00075f;
                fields.ApplyModifiedPropertiesWithoutUndo();
                clue.enabled = true;
            }

            GameObject Part(string name, Vector3 position, Vector3 size, Color tint)
            {
                var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
                part.name = name;
                part.transform.position = position;
                part.transform.localScale = size;
                part.GetComponent<Renderer>().material.color = tint;
                return part;
            }
        }

        static Camera View(FirstPersonController player) => player.cameraPivot.GetComponentInChildren<Camera>();

        static void CheckFraming()
        {
            var player = Object.FindFirstObjectByType<FirstPersonController>();
            var lens = View(player);
            var detector = Object.FindFirstObjectByType<EvidenceDetector>();

            string[] Visible() => detector.FindVisible(lens, player.transform).Select(clue => clue.Id).ToArray();

            Check(Visible().SequenceEqual(new[] { "fixture-letter", "fixture-key" }),
                "Two noncentral clues qualify, occluded, distant and offscreen clues are excluded");

            var wall = GameObject.Find("Occluding wall");
            wall.SetActive(false);
            Check(Visible().Contains("fixture-clock"), "Clock becomes visible once the opaque wall is removed");
            wall.SetActive(true);
            var mesh = wall.GetComponent<Renderer>();
            Material opaque = mesh.sharedMaterial;
            var glass = new Material(opaque) { renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent };
            mesh.sharedMaterial = glass;
            Check(Visible().Contains("fixture-clock"), "A transparent surface does not block the clue");
            mesh.sharedMaterial = opaque;
            Object.Destroy(glass);

            var footprint = GameObject.Find("Footprint").transform;
            Vector3 position = footprint.position;
            Vector3 scale = footprint.localScale;
            footprint.position = lens.transform.position + new Vector3(0f, .07f, 3f);
            Check(Visible().Contains("fixture-footprint"), "Footprint qualifies once inside its allowed distance");
            footprint.localScale = scale * .01f;
            Check(!Visible().Contains("fixture-footprint"), "A tiny visible clue fails the minimum coverage check");
            footprint.position = position;
            footprint.localScale = scale;

            Quaternion oldRotation = lens.transform.localRotation;
            lens.transform.localRotation = Quaternion.Euler(0f, 62f, 0f);
            Check(Visible().Contains("fixture-photo"), "Turning the camera brings the offscreen clue into frame");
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
            Transform view = View(player).transform;
            var anchor = view.Find("Camera in hands");
            anchor.position = view.TransformPoint(new Vector3(0f, 0f, 0.6f));
            anchor.localRotation = Quaternion.identity;
            anchor.gameObject.SetActive(true);
            var renderer = anchor.GetComponentInChildren<MeshRenderer>();
            Material[] old = renderer.sharedMaterials;
            var testMaterial = new Material(Shader.Find("Unlit/Color")) { color = Color.magenta };
            renderer.sharedMaterials = old.Select(_ => testMaterial).ToArray();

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
            renderer.sharedMaterials = old;
            Object.Destroy(testMaterial);
            Object.Destroy(overlay);
            Check(!equipment.TryTakePhoto(), "Shutter cooldown rejects consecutive captures");
            Check(manager.Records.Select(record => record.id).SequenceEqual(new[] { "fixture-letter", "fixture-key" }),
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
            View(player).transform.localRotation = Quaternion.Euler(80f, 0f, 0f);
            Check(equipment.TryTakePhoto() && manager.Records.Count == 2,
                "A photo of ordinary geometry adds no records");
            EditorSceneManager.LoadSceneInPlayMode(GameScene, new LoadSceneParameters(LoadSceneMode.Single));
            s_ReadyAt = EditorApplication.timeSinceStartup + .6;
        }

        static void AssertRestored(EvidenceManager manager)
        {
            Check(manager.Records.Count >= 2 && manager.Records[0].order == 1 && manager.Records[1].order == 2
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
            Check(SceneManager.GetActiveScene().name == "Game", "The production Game scene loads");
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

        static void CheckReachableEvidence()
        {
            var player = Object.FindFirstObjectByType<FirstPersonController>();
            var view = View(player);
            var detector = Object.FindFirstObjectByType<EvidenceDetector>();
            var clues = Object.FindObjectsByType<Evidence>(FindObjectsSortMode.None);
            var expected = new[]
            {
                "manor-intro-note", "manor-library-volumes", "manor-study-clock",
                "manor-vestibule-case", "manor-vestibule-portrait"
            }.Concat(StoryClueIds);
            Check(expected.All(id => clues.Count(clue => clue.Id == id) == 1),
                "Each of the eight campaign clues has a unique instance in Game");
            var model = view.transform.Find("Camera in hands").GetComponentInChildren<MeshRenderer>(true);
            Check(model.sharedMaterials.Length == 4 && model.sharedMaterials.Count(material => material.mainTexture != null) == 3,
                "The first-person camera uses its textured leather, metal and cloth materials in Game");

            var cameraPosition = view.transform.position;
            var cameraRotation = view.transform.rotation;
            try
            {
                bool allReachable = true;
                foreach (var clue in clues)
                {
                    var parts = clue.GetComponentsInChildren<Renderer>();
                    Bounds bounds = parts[0].bounds;
                    foreach (var part in parts)
                        bounds.Encapsulate(part.bounds);
                    bool reachable = CanPhotograph(bounds.center, clue);
                    allReachable &= reachable;
                    File.AppendAllText(Report, $"{(reachable ? "PASS" : "FAIL")} A floor-level view can photograph {clue.Id} at {bounds}\n");
                }
                Check(allReachable, "Campaign clues have valid shooting positions");
            }
            finally
            {
                view.transform.SetPositionAndRotation(cameraPosition, cameraRotation);
            }

            bool CanPhotograph(Vector3 center, Evidence clue)
            {
                int clear = 0;
                bool story = StoryClueIds.Contains(clue.Id);
                Vector3 approach = story ? -clue.transform.forward : Vector3.forward;
                foreach (float radius in new[] { .72f, .85f, 1.1f, 1.45f, 2f, 2.6f })
                {
                    for (int i = 0; i < 16; i++)
                    {
                        Vector3 side = Quaternion.Euler(0f, i * 22.5f, 0f) * approach * radius;
                        if (!Physics.Raycast(center + side + Vector3.up * .45f, Vector3.down, out var floor, 3.2f,
                                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                            || floor.normal.y < .8f || (story && floor.point.y > center.y - .35f))
                            continue;
                        Vector3 feet = floor.point + Vector3.up * .1f;
                        if (Physics.CheckCapsule(feet + Vector3.up * .25f, feet + Vector3.up * 1.5f, .21f,
                                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                            continue;
                        clear++;
                        Vector3 eye = feet + Vector3.up * 1.55f;
                        Quaternion look = Quaternion.LookRotation(center - eye);
                        view.transform.SetPositionAndRotation(eye, look);
                        if (!detector.FindVisible(view, player.transform).Contains(clue))
                            continue;
                        if (story || clue.GetComponent<Note>() != null)
                            StoryViews[clue.Id] = new Pose(eye, look);
                        return true;
                    }
                }
                File.AppendAllText(Report, $"{clue.Id}: {clear} clear positions. Camera mask {view.cullingMask}. "
                    + $"Renderers: {string.Join(", ", clue.GetComponentsInChildren<Renderer>().Select(part => $"{part.name}, layer={part.gameObject.layer}, enabled={part.enabled}"))}\n");
                return false;
            }
        }

        static void CheckStoryPhoto(EvidenceManager manager, string id)
        {
            var clue = Object.FindObjectsByType<Evidence>(FindObjectsSortMode.None).Single(candidate => candidate.Id == id);
            var note = clue.GetComponent<Note>();
            Check(note != null && note.body == clue.Description && note.body.Contains("Маргарет Эллис"),
                $"Examination and journal show the same revised text for {id}");
            var equipment = Object.FindFirstObjectByType<CameraEquipmentController>();
            var player = Object.FindFirstObjectByType<FirstPersonController>();
            var view = View(player).transform;
            var savedPose = new Pose(view.position, view.rotation);
            Pose shot = StoryViews[id];
            Check(equipment.SetEquipped(true), "Camera equips in Game for the story clue");
            try
            {
                view.SetPositionAndRotation(shot.position, shot.rotation);
                var interactor = Object.FindFirstObjectByType<PlayerInteractor>();
                Check(interactor.FindTarget() == note, $"Direct aiming reaches {id}");
                Check(equipment.TryTakePhoto(), $"The gameplay shutter saved a shot of {id}");
                CheckNearbyReading(interactor, note, view);
                interactor.FindTarget().Interact(interactor);
                Check(NoteReader.IsOpen && NoteReader.Instance.bodyText.text == note.body,
                    $"The reading panel opens the full text for {id}");
                NoteReader.Instance.Close();
            }
            finally
            {
                view.SetPositionAndRotation(savedPose.position, savedPose.rotation);
            }
            var record = manager.Records.SingleOrDefault(item => item.id == id);
            Check(record != null && record.description == note.body, $"The shot added {id} and its text to the journal");
            var photo = manager.LoadPhoto(record);
            Check(photo != null && photo.width >= 320, $"The journal PNG for {id} can be decoded");
            Object.Destroy(photo);
            string caseRoot = Path.Combine(Application.persistentDataPath, "EvidenceCamera", manager.Profile);
            string preview = Directory.GetFiles(caseRoot, record.photoId + ".png", SearchOption.AllDirectories).Single();
            File.Copy(preview, Path.Combine("Logs", id + ".png"), true);
        }

        const string MargaretTitle = "Записка Маргарет Эллис";

        static void CheckRevisedJournal(EvidenceJournalUI journal, EvidenceManager manager)
        {
            var images = journal.GetComponentsInChildren<Image>(true);
            Check(images.Any(image => image.gameObject.name == "Journal cover" && image.sprite != null)
                && images.Count(image => (image.name == "Left page" || image.name == "Right page") && image.sprite != null) == 2,
                "The journal has a textured cover and two textured pages");

            var row = journal.GetComponentsInChildren<EvidenceEntryUI>(true).Single(entry =>
                entry.GetComponentsInChildren<Text>(true).Any(label => label.text == MargaretTitle));
            row.GetComponent<Button>().onClick.Invoke();
            Check(journal.GetComponentsInChildren<Text>(true).Any(label => label.text.Contains("Прислуга поместья"))
                && manager.Records.Single(record => record.id == StoryClueIds[0]).viewed,
                "Selecting Margaret's note reveals her role and marks the record read");

            string previewPath = BatchTasks.Arg("-shJournalPreview", "");
            if (!string.IsNullOrEmpty(previewPath))
                CaptureJournalPreview(journal, previewPath);
        }

        static void WriteLegacyStoryText(string profile)
        {
            string path = Path.Combine(Application.persistentDataPath, "EvidenceCamera", profile, "journal.json");
            string journal = File.ReadAllText(path);
            Check(journal.Contains(MargaretTitle), "The test case contains the revised story records");
            File.WriteAllText(path, journal.Replace(MargaretTitle, "Записка экономки")
                .Replace("Маргарет Эллис", "Экономка").Replace("\\nПрислуга поместья", ""));
        }

        static void CaptureJournalPreview(EvidenceJournalUI journal, string path)
        {
            var view = View(Object.FindFirstObjectByType<FirstPersonController>());
            var canvas = journal.GetComponentInParent<Canvas>();
            var group = canvas.transform.Find("Evidence journal").GetComponent<CanvasGroup>();
            group.gameObject.SetActive(true);
            group.alpha = 1f;
            var heldCamera = view.transform.Find("Camera in hands").gameObject;
            bool cameraVisible = heldCamera.activeSelf;
            var toast = canvas.transform.Find("Evidence notification");
            bool toastVisible = toast != null && toast.gameObject.activeSelf;
            RenderTexture target = RenderTexture.GetTemporary(1440, 900, 24);
            RenderTexture previous = RenderTexture.active;
            var photo = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
            try
            {
                heldCamera.SetActive(false);
                if (toast != null)
                    toast.gameObject.SetActive(false);
                view.targetTexture = target;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = view;
                canvas.planeDistance = 1f;
                Canvas.ForceUpdateCanvases();
                view.Render();
                RenderTexture.active = target;
                photo.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
                File.WriteAllBytes(path, photo.EncodeToPNG());
            }
            finally
            {
                heldCamera.SetActive(cameraVisible);
                if (toast != null)
                    toast.gameObject.SetActive(toastVisible);
                canvas.worldCamera = null;
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                view.targetTexture = null;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(photo);
            }
        }

        static void CheckIntroNoteAim()
        {
            var interactor = Object.FindFirstObjectByType<PlayerInteractor>();
            var view = interactor.viewCamera.transform;
            var saved = new Pose(view.position, view.rotation);
            Pose intro = StoryViews["manor-intro-note"];
            view.SetPositionAndRotation(intro.position, intro.rotation);
            try
            {
                CheckNearbyReading(interactor, GameObject.Find("IntroNote").GetComponent<Note>(), view);
            }
            finally
            {
                view.SetPositionAndRotation(saved.position, saved.rotation);
            }
        }

        static void CheckNearbyReading(PlayerInteractor interactor, Note note, Transform view)
        {
            Vector3 center = note.GetComponent<Collider>().bounds.center;
            var facing = new Pose(view.position, view.rotation);
            foreach (Vector3 axis in new[] { view.right, -view.right, view.up, -view.up })
            {
                foreach (float offset in new[] { .12f, .18f, .24f })
                {
                    Vector3 target = center + axis * offset;
                    view.rotation = Quaternion.LookRotation(target - view.position);
                    Ray ray = interactor.viewCamera.ViewportPointToRay(new Vector3(.5f, .5f));
                    bool direct = Physics.Raycast(ray, out var hit, interactor.range, interactor.mask,
                        QueryTriggerInteraction.Ignore) && hit.collider.GetComponentInParent<Note>() == note;
                    if (direct || interactor.FindTarget() != note)
                        continue;

                    Check(true, $"Reading selects {note.name} when the centre ray misses it");
                    var obstacle = new GameObject("Test occluder", typeof(BoxCollider));
                    obstacle.transform.position = Vector3.Lerp(view.position, center, .5f);
                    obstacle.GetComponent<BoxCollider>().size = Vector3.one * .55f;
                    Physics.SyncTransforms();
                    try
                    {
                        Check(interactor.FindTarget() != note, $"A solid obstruction blocks reading {note.name}");
                    }
                    finally
                    {
                        obstacle.SetActive(false);
                        Object.Destroy(obstacle);
                        Physics.SyncTransforms();
                    }

                    Vector3 retreat = (facing.position - center).normalized;
                    var offCentre = new Pose(view.position, view.rotation);
                    view.SetPositionAndRotation(center + retreat * (interactor.range + .4f), facing.rotation);
                    Check(interactor.FindTarget() != note, $"{note.name} is out of reach beyond interaction range");
                    view.SetPositionAndRotation(offCentre.position, offCentre.rotation);
                    return;
                }
            }

            Check(false, $"Reading requires a direct hit on {note.name}");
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
            SceneManager.sceneLoaded -= ConfigureProfile;
            Application.logMessageReceived -= CountError;
            EditorApplication.Exit(success ? 0 : 1);
        }
    }
}

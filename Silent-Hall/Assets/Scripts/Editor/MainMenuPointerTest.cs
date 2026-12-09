using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using SilentHall.Gameplay;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace SilentHall.EditorTools
{
    /// <summary>
    /// Clicks the main menu the way a player does: a pointer raycast at the centre of each button and the click sent
    /// to whatever the EventSystem actually hits (unlike onClick.Invoke(), this catches overlapping UI).
    /// Covers the first launch, a launch with an existing journal and two returns from the pause menu.
    /// <c>Unity -batchmode -projectPath . -executeMethod SilentHall.EditorTools.MainMenuPointerTest.Run -shReport file</c>
    /// </summary>
    [InitializeOnLoad]
    public static class MainMenuPointerTest
    {
        const string Session = "SilentHall.MenuPointerTest.";
        const string Profile = "evidence-test-main-menu";
        const string MenuScene = "Assets/Scenes/MainMenu.unity";
        const string GameScene = "Assets/Scenes/Game.unity";
        const int Rounds = 3;

        static double s_ReadyAt, s_Deadline;
        static int s_Errors;

        static MainMenuPointerTest()
        {
            if (!SessionState.GetBool(Session + "active", false))
                return;
            EditorApplication.update += Tick;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Application.logMessageReceived += CountError;
            s_Deadline = EditorApplication.timeSinceStartup + 240;
        }

        public static void Run()
        {
            string dir = Path.Combine(Application.persistentDataPath, "EvidenceCamera", Profile);
            if (Directory.Exists(dir))
                Directory.Delete(dir, true);
            SessionState.SetBool(Session + "active", true);
            SessionState.SetString(Session + "report", BatchTasks.Arg("-shReport", "Logs/main-menu-pointer.txt"));
            SessionState.SetInt(Session + "stage", 0);
            SessionState.SetInt(Session + "round", 0);
            SessionState.SetInt(Session + "gameLoads", 0);
            SessionState.SetString(Session + "caseId", "");
            File.WriteAllText(Report, "");
            EditorSceneManager.OpenScene(MenuScene);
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

        static string Report => SessionState.GetString(Session + "report", "Logs/main-menu-pointer.txt");
        static int Stage { get => SessionState.GetInt(Session + "stage", 0); set => SessionState.SetInt(Session + "stage", value); }
        static int Round { get => SessionState.GetInt(Session + "round", 0); set => SessionState.SetInt(Session + "round", value); }
        static int GameLoads { get => SessionState.GetInt(Session + "gameLoads", 0); set => SessionState.SetInt(Session + "gameLoads", value); }

        static void Log(string line) => File.AppendAllText(Report, line + "\n", Encoding.UTF8);

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != GameScene)
                return;
            GameLoads++;
            var bootstrap = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<GameBootstrap>()).Single();
            var fields = new SerializedObject(bootstrap);
            fields.FindProperty("evidenceProfile").stringValue = Profile;
            fields.ApplyModifiedPropertiesWithoutUndo();
        }

        static void CountError(string message, string stack, LogType type)
        {
            if (type is not (LogType.Error or LogType.Assert or LogType.Exception))
                return;
            s_Errors++;
            Log($"{type} {message}\n{stack}");
        }

        static void Check(bool ok, string message)
        {
            Log((ok ? "PASS " : "FAIL ") + message);
            if (!ok)
                throw new InvalidOperationException(message);
        }

        static string Label(Button b)
        {
            var tmp = b.GetComponentInChildren<TMP_Text>(true);
            if (tmp != null) return tmp.text;
            var text = b.GetComponentInChildren<Text>(true);
            return text != null ? text.text : b.name;
        }

        static Vector2 ScreenCenter(RectTransform rect)
        {
            var canvas = rect.GetComponentInParent<Canvas>().rootCanvas;
            var cam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            return RectTransformUtility.WorldToScreenPoint(cam, rect.TransformPoint(rect.rect.center));
        }

        static GameObject TopHit(Vector2 position, out string all)
        {
            var data = new PointerEventData(EventSystem.current) { position = position };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(data, hits);
            all = string.Join(" > ", hits.Select(h => h.gameObject.name));
            return hits.Count > 0 ? hits[0].gameObject : null;
        }

        /// <summary>Sends down/up/click to what the pointer hits at the centre of <paramref name="rect"/>, as a mouse click would.</summary>
        static GameObject PointerClick(RectTransform rect)
        {
            var pos = ScreenCenter(rect);
            var top = TopHit(pos, out _);
            if (top == null)
                return null;
            var data = new PointerEventData(EventSystem.current) { position = pos, button = PointerEventData.InputButton.Left, clickCount = 1 };
            var down = ExecuteEvents.ExecuteHierarchy(top, data, ExecuteEvents.pointerDownHandler);
            data.pointerPress = down ?? ExecuteEvents.GetEventHandler<IPointerClickHandler>(top);
            data.rawPointerPress = top;
            ExecuteEvents.Execute(data.pointerPress, data, ExecuteEvents.pointerUpHandler);
            var clickTarget = ExecuteEvents.GetEventHandler<IPointerClickHandler>(top);
            if (clickTarget == data.pointerPress)
                ExecuteEvents.Execute(clickTarget, data, ExecuteEvents.pointerClickHandler);
            return clickTarget;
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying)
                return;
            try
            {
                if (EditorApplication.timeSinceStartup > s_Deadline)
                    throw new TimeoutException($"Stage {Stage} round {Round} timed out (game loads {GameLoads}).");
                if (EditorApplication.timeSinceStartup < s_ReadyAt)
                    return;
                var scene = SceneManager.GetActiveScene().name;
                switch (Stage)
                {
                    case 0: // main menu: inspect and click Play once (twice in the same frame on the last round)
                        if (scene != "MainMenu" || Time.timeSinceLevelLoad < 0.5f) return;
                        MenuChecks();
                        break;
                    case 2: // settings panel (raycasts need a canvas rebuild, so one stage per frame)
                        SettingsChecks();
                        break;
                    case 3: // back on the main screen
                        Check(!Object.FindObjectsByType<Slider>(FindObjectsSortMode.None).Any(x => x.isActiveAndEnabled),
                            "Назад returns to the main screen");
                        ClickPlay(MainButtons(false), Round);
                        break;
                    case 1: // game: control handed to the player, then back to the menu through the pause menu
                        if (scene != "Game" || Time.timeSinceLevelLoad < 1.5f) return;
                        GameChecks();
                        break;
                }
            }
            catch (Exception error)
            {
                Log("FAIL " + error.Message);
                Finish(false);
            }
        }

        static List<Button> MainButtons(bool log)
        {
            var buttons = Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
                .Where(b => b.isActiveAndEnabled && b.interactable).ToList();
            if (log)
                foreach (var b in buttons)
                {
                    TopHit(ScreenCenter((RectTransform)b.transform), out string all);
                    Log($"  button '{b.name}' label '{Label(b)}' -> pointer hits [{all}]");
                }
            var labels = buttons.Select(Label).OrderBy(s => s).ToArray();
            Check(labels.SequenceEqual(new[] { "Выход", "Играть", "Настройки" }),
                "Main screen shows exactly Играть / Настройки / Выход (found: " + string.Join(", ", labels) + ")");
            foreach (var b in buttons)
            {
                var target = ExecuteEvents.GetEventHandler<IPointerClickHandler>(TopHit(ScreenCenter((RectTransform)b.transform), out _));
                Check(target == b.gameObject, $"A click at the centre of '{Label(b)}' reaches that button");
            }
            return buttons;
        }

        static void MenuChecks()
        {
            int round = Round;
            Log($"--- Main menu, round {round + 1} ({(round == 0 ? "first launch, no journal" : "journal exists")}), screen {Screen.width}x{Screen.height}");
            Check(Cursor.lockState == CursorLockMode.None && Cursor.visible, "Cursor is free and visible in the menu");
            var buttons = MainButtons(true);
            if (round == 0)
            {
                var settings = buttons.Single(b => Label(b) == "Настройки");
                Check(PointerClick((RectTransform)settings.transform) == settings.gameObject, "A click on Настройки opens the settings");
                Stage = 2;
                return;
            }
            ClickPlay(buttons, round);
        }

        static void ClickPlay(List<Button> buttons, int round)
        {
            var play = buttons.Single(b => Label(b) == "Играть");
            var journal = Path.Combine(Application.persistentDataPath, "EvidenceCamera", Profile, "journal.json");
            if (round == 1)
            {
                Check(File.Exists(journal), "A journal exists before the second launch");
                SessionState.SetString(Session + "caseId", File.ReadAllText(journal));
            }
            int loadsBefore = GameLoads;
            Check(PointerClick((RectTransform)play.transform) == play.gameObject, "First click on Играть reaches the button");
            if (round == Rounds - 1)
                PointerClick((RectTransform)play.transform); // impatient double click in the same frame
            SessionState.SetInt(Session + "expectedLoads", loadsBefore + 1);
            Stage = 1;
            s_ReadyAt = EditorApplication.timeSinceStartup + 0.5;
        }

        static void SettingsChecks()
        {
            var sliders = Object.FindObjectsByType<Slider>(FindObjectsSortMode.None).Where(s => s.isActiveAndEnabled).ToList();
            Check(sliders.Count == 2, "Settings opens with the volume and sensitivity sliders");
            var volume = sliders.Single(s => s.name.Contains("Volume"));
            var sensitivity = sliders.Single(s => s.name.Contains("Sensitivity"));
            float oldVolume = volume.value, oldSensitivity = sensitivity.value;
            volume.value = 30f;
            Check(Mathf.Approximately(AudioListener.volume, 0.3f) && Mathf.Approximately(MenuSettings.MasterVolume, 30f),
                "The volume slider changes the master volume");
            sensitivity.value = 2f;
            Check(Mathf.Approximately(MenuSettings.MouseSensitivity, 2f), "The sensitivity slider changes the mouse sensitivity");
            volume.value = oldVolume;
            sensitivity.value = oldSensitivity;
            var back = Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Single(b => b.isActiveAndEnabled && Label(b) == "Назад");
            Check(PointerClick((RectTransform)back.transform) == back.gameObject, "A click on Назад reaches the back button");
            Stage = 3;
        }

        static void GameChecks()
        {
            int round = Round;
            Check(GameLoads == SessionState.GetInt(Session + "expectedLoads", -1),
                $"One click on Играть loaded Game exactly once (total loads {GameLoads})");
            var player = Object.FindFirstObjectByType<FirstPersonController>();
            // In -batchmode there is no window to lock the cursor to, so only the requested state is checked there.
            bool cursorOk = Cursor.lockState == CursorLockMode.Locked || (Application.isBatchMode && !Cursor.visible);
            Check(player != null && player.isActiveAndEnabled && !FirstPersonController.InputBlocked && cursorOk
                  && Time.timeScale == 1f && !AudioListener.pause,
                $"The player has control: input blocked={FirstPersonController.InputBlocked}, cursor={Cursor.lockState}/visible={Cursor.visible}, timeScale={Time.timeScale}");
            Check(EvidenceManager.Current != null && EvidenceManager.Current.Profile == Profile, "Evidence journal uses the isolated test profile");
            var journal = Path.Combine(Application.persistentDataPath, "EvidenceCamera", Profile, "journal.json");
            if (round == 0)
                Check(new EvidenceSaveSystem(Profile).StartNewGame(), "A journal is saved for the next launch");
            else if (round == 1)
                Check(File.ReadAllText(journal) == SessionState.GetString(Session + "caseId", ""),
                    "Играть keeps the existing journal (no reset)");

            if (round == Rounds - 1)
            {
                Finish(true);
                return;
            }

            var pause = Object.FindFirstObjectByType<PauseMenu>();
            typeof(PauseMenu).GetMethod("Pause", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(pause, null);
            Check(PointerClick((RectTransform)pause.menuButton.transform) == pause.menuButton.gameObject,
                "Pause menu: a click on the menu button reaches it");
            Round = round + 1;
            Stage = 0;
            s_ReadyAt = EditorApplication.timeSinceStartup + 0.5;
        }

        static void Finish(bool passed)
        {
            bool ok = passed && s_Errors == 0;
            Log($"{(ok ? "PASS" : "FAIL")} main menu pointer test, Unity errors: {s_Errors}");
            SessionState.SetBool(Session + "active", false);
            EditorApplication.update -= Tick;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Application.logMessageReceived -= CountError;
            string dir = Path.Combine(Application.persistentDataPath, "EvidenceCamera", Profile);
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (IOException) { }
            EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}

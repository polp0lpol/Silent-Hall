using System.IO;
using System.Linq;
using System.Text;
using SilentHall.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SilentHall.EditorTools
{
    /// <summary>
    /// Command-line check that the editor enters Play Mode with the main menu, that its play button loads the Game
    /// scene and that the player stands on the ground after a few seconds:
    /// <c>Unity -batchmode -projectPath . -executeMethod SilentHall.EditorTools.PlayModeSmokeTest.Run -shReport file</c>
    /// (no -quit: the editor exits by itself). State is kept in SessionState across the Play Mode domain reload.
    /// </summary>
    [InitializeOnLoad]
    public static class PlayModeSmokeTest
    {
        const string KeyActive = "SH_Smoke_Active", KeyReport = "SH_Smoke_Report", KeyLog = "SH_Smoke_Log";
        static double s_Start = -1;
        static int s_Stage;
        static int s_Errors;

        static PlayModeSmokeTest()
        {
            if (!SessionState.GetBool(KeyActive, false))
                return;
            EditorApplication.update += Tick;
            Application.logMessageReceived += (m, st, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                {
                    s_Errors++;
                    Log($"{type}: {m}");
                }
            };
        }

        public static void Run()
        {
            SessionState.SetBool(KeyActive, true);
            SessionState.SetString(KeyReport, BatchTasks.Arg("-shReport", Path.Combine("Logs", "playmode_smoke.txt")));
            SessionState.SetString(KeyLog, "");
            EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity", OpenSceneMode.Single);
            Log("Opened MainMenu, entering Play Mode");
            EditorApplication.EnterPlaymode();
        }

        static void Log(string s) => SessionState.SetString(KeyLog, SessionState.GetString(KeyLog, "") + s + "\n");

        static void Tick()
        {
            if (!EditorApplication.isPlaying)
                return;
            if (s_Start < 0) { s_Start = EditorApplication.timeSinceStartup; Log("Play Mode entered, active scene: " + SceneManager.GetActiveScene().name); }
            double t = EditorApplication.timeSinceStartup - s_Start;
            if (s_Stage == 0 && t > 2)
            {
                var play = Object.FindObjectsByType<Button>(FindObjectsSortMode.None).FirstOrDefault(b =>
                    Enumerable.Range(0, b.onClick.GetPersistentEventCount()).Any(k => b.onClick.GetPersistentMethodName(k) == "PlayGame"));
                Log(play != null ? $"Pressing main menu button '{play.name}'" : "FAIL: no button calls PlayGame");
                if (play != null) play.onClick.Invoke();
                s_Stage = 1;
            }
            else if (s_Stage == 1 && t > 9)
            {
                var scene = SceneManager.GetActiveScene().name;
                // Scene loading can consume the whole wall-clock timeout before the controller's first Update.
                if (scene == "Game" && Time.timeSinceLevelLoad < 2f && t < 90)
                    return;
                var fps = Object.FindFirstObjectByType<FirstPersonController>();
                bool ok = scene == "Game" && fps != null;
                if (fps != null)
                {
                    var p = fps.transform.position;
                    bool ground = Physics.Raycast(p + Vector3.up * 0.5f, Vector3.down, out var hit, 2f, ~0, QueryTriggerInteraction.Ignore);
                    Log($"Player at {p}, grounded={fps.IsGrounded}, ground below: {(ground ? hit.collider.name + " dy=" + (p.y - hit.point.y).ToString("0.00") : "none")}");
                    ok &= fps.IsGrounded;
                }
                Log($"Active scene: {scene}; player found: {fps != null}; errors/exceptions logged: {s_Errors}");
                Log((ok && s_Errors == 0 ? "PASS" : "FAIL") + " play mode smoke test");
                s_Stage = 2;
                File.WriteAllText(SessionState.GetString(KeyReport, "playmode_smoke.txt"), SessionState.GetString(KeyLog, ""), Encoding.UTF8);
                SessionState.SetBool(KeyActive, false);
                EditorApplication.ExitPlaymode();
                EditorApplication.Exit(ok && s_Errors == 0 ? 0 : 1);
            }
        }
    }
}

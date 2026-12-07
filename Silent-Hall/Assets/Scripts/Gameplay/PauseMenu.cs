using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace SilentHall.Gameplay
{
    /// <summary>
    /// Esc (when no note is open) pauses the game and offers "continue" or "back to the main menu".
    /// </summary>
    public class PauseMenu : MonoBehaviour
    {
        public CanvasGroup group;
        public Button continueButton;
        public Button menuButton;
        public string menuScene = "MainMenu";

        static int s_SuppressFrame = -1;
        bool m_Paused;

        public static void SuppressEscapeThisFrame() { s_SuppressFrame = Time.frameCount; }

        void Awake()
        {
            SetVisible(false);
            if (continueButton != null) continueButton.onClick.AddListener(Resume);
            if (menuButton != null) menuButton.onClick.AddListener(ToMenu);
        }

        void Update()
        {
            if (!Input.GetKeyDown(KeyCode.Escape) || s_SuppressFrame == Time.frameCount || NoteReader.IsOpen)
                return;
            if (m_Paused) Resume();
            else Pause();
        }

        void Pause()
        {
            m_Paused = true;
            Time.timeScale = 0f;
            AudioListener.pause = true;
            FirstPersonController.PushBlock();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            SetVisible(true);
        }

        public void Resume()
        {
            if (!m_Paused)
                return;
            m_Paused = false;
            Time.timeScale = 1f;
            AudioListener.pause = false;
            FirstPersonController.PopBlock();
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            SetVisible(false);
        }

        void ToMenu()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            SceneManager.LoadScene(menuScene);
        }

        void OnDestroy()
        {
            if (m_Paused)
            {
                Time.timeScale = 1f;
                AudioListener.pause = false;
            }
        }

        void SetVisible(bool v)
        {
            if (group == null)
                return;
            group.alpha = v ? 1f : 0f;
            group.blocksRaycasts = v;
            group.interactable = v;
        }
    }
}

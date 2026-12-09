using UnityEngine;
using UnityEngine.SceneManagement;

public class MainMenuController : MonoBehaviour
{
    [SerializeField] string gameScene = "Game";

    bool m_Loading;

    void Awake()
    {
        // The menu can be reached from the pause menu or after a crash out of a locked game view.
        Time.timeScale = 1f;
        AudioListener.pause = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    /// <summary>Continues the investigation: the Game scene restores the saved evidence journal by itself.</summary>
    public void PlayGame()
    {
        if (m_Loading)
            return;
        m_Loading = true;
        SceneManager.LoadScene(gameScene);
    }

    public void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}

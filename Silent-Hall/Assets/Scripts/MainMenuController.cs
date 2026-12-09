using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class MainMenuController : MonoBehaviour
{
    [SerializeField] string gameScene = "Game";

    [Header("Keyboard navigation")]
    [SerializeField] GameObject mainPanel;
    [SerializeField] GameObject settingsPanel;
    [SerializeField] Selectable firstMain;
    [SerializeField] Selectable firstSettings;
    [SerializeField] Button settingsBack;

    bool m_Loading;
    bool m_Keyboard;
    GameObject m_ActivePanel;
    Vector3 m_LastMouse;

    void Awake()
    {
        // The menu can be reached from the pause menu or after a crash out of a locked game view.
        Time.timeScale = 1f;
        AudioListener.pause = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
        m_LastMouse = Input.mousePosition;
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

    void Update()
    {
        var events = EventSystem.current;
        if (events == null || m_Loading)
            return;

        var panel = settingsPanel != null && settingsPanel.activeInHierarchy ? settingsPanel : mainPanel;
        bool panelChanged = panel != m_ActivePanel;
        m_ActivePanel = panel;

        if (settingsPanel != null && panel == settingsPanel && Input.GetKeyDown(KeyCode.Escape) && settingsBack != null)
        {
            m_Keyboard = true;
            settingsBack.onClick.Invoke();
            return;
        }

        bool navigate = Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.DownArrow)
                        || Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.S) || Input.GetKeyDown(KeyCode.Tab)
                        || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);
        if (navigate)
            m_Keyboard = true;
        else if ((Input.mousePosition - m_LastMouse).sqrMagnitude > 4f || Input.GetMouseButtonDown(0))
            m_Keyboard = false;
        m_LastMouse = Input.mousePosition;

        var selected = events.currentSelectedGameObject;
        bool selectionValid = selected != null && selected.activeInHierarchy && selected.transform.IsChildOf(panel.transform);
        if (!m_Keyboard)
        {
            // Mouse users see the hover look only; a keyboard mark left on another entry would be a second focus.
            if (selected != null && !Input.GetMouseButton(0))
                events.SetSelectedGameObject(null);
            return;
        }

        var first = panel == settingsPanel ? firstSettings : firstMain;
        if ((panelChanged || !selectionValid) && first != null)
        {
            events.SetSelectedGameObject(first.gameObject);
            return; // this key press only brings up the mark; the next one moves it
        }

        if (selectionValid && (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)))
        {
            var fx = selected.GetComponent<MenuButtonFx>();
            if (fx != null) fx.FlashPressed();
        }
        else if (selectionValid && Input.GetKeyDown(KeyCode.Tab))
        {
            var current = selected.GetComponent<Selectable>();
            var next = Input.GetKey(KeyCode.LeftShift) ? current.FindSelectableOnUp() : current.FindSelectableOnDown();
            if (next != null) events.SetSelectedGameObject(next.gameObject);
        }
    }
}

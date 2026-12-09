using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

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
        [SerializeField] Sprite sliderHandleSprite;

        static int s_SuppressFrame = -1;
        bool m_Paused;
        bool m_SettingsOpen;
        CanvasGroup m_SettingsGroup;
        Button m_SettingsButton;
        GameObject m_PauseTitle;

        public static void SuppressEscapeThisFrame() { s_SuppressFrame = Time.frameCount; }

        void Awake()
        {
            SetVisible(false);
            if (continueButton != null) continueButton.onClick.AddListener(Resume);
            if (menuButton != null) menuButton.onClick.AddListener(ToMenu);
            BuildSettingsView();
        }

        void Update()
        {
            if (!Input.GetKeyDown(KeyCode.Escape) || s_SuppressFrame == Time.frameCount || NoteReader.IsOpen)
                return;
            if (m_Paused && m_SettingsOpen) CloseSettings();
            else if (m_Paused) Resume();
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
            m_SettingsOpen = false;
            SetSettingsVisible(false);
            SetVisible(true);
            ShowPauseButtons(true);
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
            m_SettingsOpen = false;
        }

        void ToMenu()
        {
            MenuSettings.Save();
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

        void BuildSettingsView()
        {
            if (group == null)
                return;

            var panel = new GameObject("PauseSettingsView", typeof(RectTransform), typeof(CanvasGroup));
            panel.transform.SetParent(group.transform, false);
            var rect = panel.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            m_PauseTitle = group.transform.Find("Title")?.gameObject;
            m_SettingsGroup = panel.GetComponent<CanvasGroup>();
            SetSettingsVisible(false);

            if (menuButton != null)
            {
                var menuRect = menuButton.GetComponent<RectTransform>();
                if (menuRect != null)
                    menuRect.anchoredPosition = new Vector2(menuRect.anchoredPosition.x, -142f);
            }
            m_SettingsButton = CreateButton(group.transform, "Настройки", new Vector2(0f, -66f));
            m_SettingsButton.onClick.AddListener(OpenSettings);

            CreateLabel(panel.transform, "Настройки", new Vector2(0f, 120f), new Vector2(600f, 80f), 56f);
            CreateLabel(panel.transform, "Общая громкость", new Vector2(0f, 32f), new Vector2(500f, 42f), 30f);
            var volume = CreateSlider(panel.transform, "VolumeSlider", new Vector2(0f, -8f), 0f, 100f, 50f);
            volume.SetValueWithoutNotify(MenuSettings.MasterVolume);
            volume.onValueChanged.AddListener(value => { MenuSettings.SetMasterVolume(value); MenuSettings.Save(); });

            CreateLabel(panel.transform, "Чувствительность мыши", new Vector2(0f, -78f), new Vector2(560f, 42f), 30f);
            var sensitivity = CreateSlider(panel.transform, "SensitivitySlider", new Vector2(0f, -118f), 0.25f, 3f, 1f);
            sensitivity.SetValueWithoutNotify(MenuSettings.MouseSensitivity);
            sensitivity.onValueChanged.AddListener(value => { MenuSettings.SetMouseSensitivity(value); MenuSettings.Save(); });

            var back = CreateButton(panel.transform, "Назад", new Vector2(0f, -220f));
            back.onClick.AddListener(CloseSettings);
        }

        void OpenSettings()
        {
            if (!m_Paused)
                return;
            m_SettingsOpen = true;
            ShowPauseButtons(false);
            if (m_PauseTitle != null) m_PauseTitle.SetActive(false);
            SetSettingsVisible(true);
        }

        void CloseSettings()
        {
            m_SettingsOpen = false;
            SetSettingsVisible(false);
            if (m_PauseTitle != null) m_PauseTitle.SetActive(true);
            ShowPauseButtons(true);
        }

        void ShowPauseButtons(bool show)
        {
            if (continueButton != null) continueButton.gameObject.SetActive(show);
            if (menuButton != null) menuButton.gameObject.SetActive(show);
            if (m_SettingsButton != null) m_SettingsButton.gameObject.SetActive(show);
        }

        void SetSettingsVisible(bool visible)
        {
            if (m_SettingsGroup == null)
                return;
            m_SettingsGroup.alpha = visible ? 1f : 0f;
            m_SettingsGroup.interactable = visible;
            m_SettingsGroup.blocksRaycasts = visible;
        }

        static TextMeshProUGUI CreateLabel(Transform parent, string value, Vector2 position, Vector2 size, float fontSize)
        {
            var go = new GameObject(value, typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            var text = go.GetComponent<TextMeshProUGUI>();
            text.text = value;
            text.fontSize = fontSize;
            text.color = new Color(0.9f, 0.87f, 0.8f);
            text.alignment = TextAlignmentOptions.Center;
            text.raycastTarget = false;
            return text;
        }

        Slider CreateSlider(Transform parent, string name, Vector2 position, float min, float max, float initial)
        {
            var root = new GameObject(name, typeof(RectTransform), typeof(Slider));
            root.transform.SetParent(parent, false);
            var rect = root.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(440f, 28f);
            rect.anchoredPosition = position;

            var track = CreateImageChild(root.transform, "Track", new Color(0.22f, 0.23f, 0.24f), Vector2.zero, Vector2.zero);
            var trackRect = track.rectTransform;
            trackRect.anchorMin = Vector2.zero;
            trackRect.anchorMax = Vector2.one;
            trackRect.offsetMin = new Vector2(0f, 8f);
            trackRect.offsetMax = new Vector2(0f, -8f);

            var fill = CreateImageChild(root.transform, "Fill", new Color(0.72f, 0.64f, 0.48f), Vector2.zero, Vector2.zero);
            var fillRect = fill.rectTransform;
            fillRect.anchorMin = new Vector2(0f, 0f);
            fillRect.anchorMax = new Vector2(1f, 1f);
            fillRect.offsetMin = new Vector2(0f, 8f);
            fillRect.offsetMax = new Vector2(0f, -8f);

            var handle = CreateImageChild(root.transform, "Handle", new Color(0.92f, 0.88f, 0.79f), Vector2.zero, new Vector2(22f, 22f));
            handle.sprite = sliderHandleSprite;
            handle.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            handle.rectTransform.anchorMax = new Vector2(0f, 0.5f);
            var slider = root.GetComponent<Slider>();
            slider.minValue = min;
            slider.maxValue = max;
            slider.value = initial;
            slider.fillRect = fill.GetComponent<RectTransform>();
            slider.handleRect = handle.GetComponent<RectTransform>();
            slider.targetGraphic = handle;
            return slider;
        }

        static Image CreateImageChild(Transform parent, string name, Color color, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            rect.anchoredPosition = position;
            var image = go.GetComponent<Image>();
            image.color = color;
            return image;
        }

        Button CreateButton(Transform parent, string label, Vector2 position)
        {
            var go = new GameObject(label + "Button", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(380f, 62f);
            rect.anchoredPosition = position;
            var image = go.GetComponent<Image>();
            if (continueButton != null && continueButton.targetGraphic is Image existingImage)
            {
                image.sprite = existingImage.sprite;
                image.type = existingImage.type;
            }
            image.color = Color.white;
            var button = go.GetComponent<Button>();
            var colors = button.colors;
            colors.normalColor = new Color(0.08f, 0.08f, 0.08f, 0.55f);
            colors.highlightedColor = new Color(0.32f, 0.27f, 0.21f, 0.85f);
            colors.selectedColor = colors.highlightedColor;
            colors.pressedColor = new Color(0.46f, 0.39f, 0.3f, 0.95f);
            colors.fadeDuration = 0.08f;
            button.colors = colors;
            button.targetGraphic = image;
            CreateLabel(go.transform, label, Vector2.zero, new Vector2(360f, 60f), 30f);
            return button;
        }
    }
}

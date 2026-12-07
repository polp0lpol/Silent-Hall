using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SilentHall.Gameplay
{
    /// <summary>Minimal HUD: a small dot in the screen centre and the "[E] action" prompt below it.</summary>
    public class InteractionUI : MonoBehaviour
    {
        public static InteractionUI Instance { get; private set; }

        public Image crosshair;
        public TextMeshProUGUI promptText;
        public CanvasGroup promptGroup;

        string m_Current;
        float m_Alpha;

        void Awake()
        {
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public void SetPrompt(string verb)
        {
            if (verb != m_Current)
            {
                m_Current = verb;
                if (!string.IsNullOrEmpty(verb) && promptText != null)
                    promptText.text = "<b>[E]</b>  " + verb;
            }
        }

        void Update()
        {
            bool hidden = FirstPersonController.InputBlocked;
            float target = (!hidden && !string.IsNullOrEmpty(m_Current)) ? 1f : 0f;
            m_Alpha = Mathf.MoveTowards(m_Alpha, target, Time.unscaledDeltaTime * 8f);
            if (promptGroup != null)
                promptGroup.alpha = m_Alpha;
            if (crosshair != null)
            {
                var c = crosshair.color;
                c.a = hidden ? 0f : Mathf.Lerp(0.35f, 0.85f, m_Alpha);
                crosshair.color = c;
                crosshair.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, 1.5f, m_Alpha);
            }
        }
    }
}

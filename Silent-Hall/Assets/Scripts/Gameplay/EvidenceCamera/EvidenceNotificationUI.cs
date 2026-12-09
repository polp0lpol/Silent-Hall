using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace SilentHall.Gameplay
{
    [DisallowMultipleComponent]
    public sealed class EvidenceNotificationUI : MonoBehaviour
    {
        [SerializeField] Color foreground = new Color32(237, 220, 184, 255);
        [SerializeField] Color card = new Color32(35, 29, 26, 240);
        [SerializeField, Min(0.25f)] float messageDuration = 3f;
        [SerializeField, Min(0.05f)] float flashDuration = 0.25f;
        [SerializeField] Sprite viewfinderOverlay;
        [SerializeField] AudioSource audioSource;
        [SerializeField] AudioClip discoveryClip;

        EvidenceManager m_Manager;
        CanvasGroup m_Indicator;
        CanvasGroup m_Message;
        Text m_Text;
        Image m_Flash;
        float m_FlashLeft;
        float m_MessageLeft;

        internal void Initialize(Transform canvas, Font font, EvidenceManager manager)
        {
            m_Manager = manager;
            var finder = EvidenceUI.Rect(canvas, "Camera viewfinder", Vector2.zero, Vector2.one);
            m_Indicator = finder.gameObject.AddComponent<CanvasGroup>();
            m_Indicator.blocksRaycasts = false;
            m_Indicator.alpha = 0f;
            if (viewfinderOverlay != null)
                EvidenceUI.Panel(finder, foreground).sprite = viewfinderOverlay;
            else
                BuildBrackets(finder);
            var baseAnchor = new Vector2(0.5f, 0.06f);
            var label = EvidenceUI.Rect(finder, "Shutter hint", baseAnchor, baseAnchor, -170, -16, -170, -16);
            EvidenceUI.Panel(label, card);
            EvidenceUI.Label(EvidenceUI.Rect(label, "Caption", Vector2.zero, Vector2.one), font,
                "ЛКМ    ·    Сделать снимок", 15, foreground, TextAnchor.MiddleCenter);

            m_Flash = EvidenceUI.Panel(EvidenceUI.Rect(canvas, "Shutter flash", Vector2.zero, Vector2.one), Color.clear);
            var message = EvidenceUI.Rect(canvas, "Evidence notification",
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), -238, -94, -238, 22);
            EvidenceUI.Panel(message, card);
            m_Message = message.gameObject.AddComponent<CanvasGroup>();
            m_Message.alpha = 0f;
            m_Message.blocksRaycasts = false;
            m_Text = EvidenceUI.Label(EvidenceUI.Rect(message, "Message", Vector2.zero, Vector2.one, 14, 6, 14, 6),
                font, "", 21, foreground, TextAnchor.MiddleCenter);
            manager.Discovered += Notify;
        }

        void BuildBrackets(RectTransform finder)
        {
            foreach (int x in new[] { -1, 1 })
            {
                foreach (int y in new[] { -1, 1 })
                {
                    var anchor = new Vector2(x < 0 ? 0.035f : 0.965f, y < 0 ? 0.06f : 0.94f);
                    CornerLine(finder, anchor, x < 0 ? 0 : -38, y < 0 ? 0 : -2, 38, 2);
                    CornerLine(finder, anchor, x < 0 ? 0 : -2, y < 0 ? 0 : -27, 2, 27);
                }
            }
        }

        void CornerLine(RectTransform finder, Vector2 anchor, int x, int y, int width, int height)
        {
            EvidenceUI.Panel(EvidenceUI.Rect(finder, "Frame corner", anchor, anchor,
                x, y, -x - width, -y - height), foreground);
        }

        void OnDestroy()
        {
            if (m_Manager != null)
                m_Manager.Discovered -= Notify;
        }

        internal void SetViewfinder(float amount) => m_Indicator.alpha = amount;
        internal void ShowFlash()
        {
            m_FlashLeft = flashDuration;
            m_Flash.color = new Color(1f, 0.94f, 0.83f, 0.84f);
        }

        internal void ShowCaptureError() => Show("Не удалось сохранить снимок");

        void Notify(IReadOnlyList<EvidenceRecord> records)
        {
            Show(records.Count == 1 ? "Новая улика обнаружена\n" + records[0].title
                : $"Новая улика обнаружена\nДобавлено в дневник: {records.Count}");
            if (audioSource != null && discoveryClip != null)
                audioSource.PlayOneShot(discoveryClip);
        }

        void Show(string message)
        {
            m_Text.text = message;
            m_MessageLeft = messageDuration;
        }

        void Update()
        {
            if (m_Message == null)
                return;
            m_MessageLeft = Mathf.Max(0f, m_MessageLeft - Time.unscaledDeltaTime);
            m_FlashLeft = Mathf.Max(0f, m_FlashLeft - Time.unscaledDeltaTime);
            m_Message.alpha = Mathf.Clamp01(m_MessageLeft * 4f);
            float strength = m_FlashLeft / flashDuration;
            m_Flash.color = strength > 0.65f
                ? new Color(1f, 0.94f, 0.83f, (strength - 0.65f) * 2.4f)
                : new Color(0.05f, 0.032f, 0.02f, strength * 0.42f);
        }
    }
}

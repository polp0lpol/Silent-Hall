using TMPro;
using UnityEngine;

namespace SilentHall.Gameplay
{
    /// <summary>
    /// Full-screen reading view for a Note. While open, movement and camera are blocked.
    /// Closes with E or Esc.
    /// </summary>
    public class NoteReader : MonoBehaviour
    {
        public static NoteReader Instance { get; private set; }
        public static bool IsOpen => Instance != null && Instance.m_Open;

        public CanvasGroup group;
        public TextMeshProUGUI titleText;
        public TextMeshProUGUI bodyText;
        public AudioSource uiAudio;
        public AudioClip openClip;
        public AudioClip closeClip;

        bool m_Open;
        int m_OpenedFrame;

        void Awake()
        {
            Instance = this;
            SetVisible(0f);
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
            if (m_Open)
                FirstPersonController.PopBlock();
        }

        public void Open(Note note)
        {
            if (m_Open || note == null)
                return;
            m_Open = true;
            m_OpenedFrame = Time.frameCount;
            titleText.text = note.title;
            bodyText.text = note.body;
            FirstPersonController.PushBlock();
            if (uiAudio != null && openClip != null)
                uiAudio.PlayOneShot(openClip, 0.8f);
        }

        public void Close()
        {
            if (!m_Open)
                return;
            m_Open = false;
            FirstPersonController.PopBlock();
            if (uiAudio != null && closeClip != null)
                uiAudio.PlayOneShot(closeClip, 0.7f);
        }

        void Update()
        {
            if (m_Open && Time.frameCount != m_OpenedFrame &&
                (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Escape)))
            {
                Close();
                PauseMenu.SuppressEscapeThisFrame();
            }
            float target = m_Open ? 1f : 0f;
            if (group != null && !Mathf.Approximately(group.alpha, target))
                SetVisible(Mathf.MoveTowards(group.alpha, target, Time.unscaledDeltaTime * 6f));
        }

        void SetVisible(float a)
        {
            if (group == null)
                return;
            group.alpha = a;
            group.blocksRaycasts = a > 0.01f;
            group.interactable = a > 0.99f;
        }
    }
}

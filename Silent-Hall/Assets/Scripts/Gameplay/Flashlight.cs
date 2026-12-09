using UnityEngine;

namespace SilentHall.Gameplay
{
    /// <summary>
    /// Hand-held flashlight: one spot light under the player camera, off when the game starts, toggled by a single
    /// press of <see cref="key"/> (legacy Input Manager, like the rest of the controls; holding the key does nothing
    /// more). Toggling is ignored while a note, the evidence journal or the pause menu has the input. Close to a
    /// surface the beam dims so a note or a clue held up to it is not washed out.
    /// </summary>
    [DisallowMultipleComponent]
    public class Flashlight : MonoBehaviour
    {
        public Light beam;
        public KeyCode key = KeyCode.F;
        public float intensity = 2.1f;
        [Tooltip("Beam strength left when the surface in front is closer than nearDistance.")]
        [Range(0.1f, 1f)] public float nearScale = 0.4f;
        public float nearDistance = 0.5f;
        public float fullDistance = 2.2f;
        public LayerMask surfaceMask = ~(1 << 2);
        public AudioSource clickSource;
        public AudioClip clickOn, clickOff;

        public bool IsOn { get; private set; }
        float m_Scale = 1f;

        void Awake()
        {
            IsOn = false;
            if (beam != null)
                beam.enabled = false;
        }

        void Update()
        {
            if (Input.GetKeyDown(key))
                TryToggle();
            if (IsOn && beam != null)
                beam.intensity = intensity * NearDimming();
        }

        /// <summary>Same rules as the F key: refused while a UI holds the player's input.</summary>
        public bool TryToggle()
        {
            if (FirstPersonController.InputBlocked || beam == null || Time.timeScale == 0f)
                return false;
            SetOn(!IsOn);
            return true;
        }

        public void SetOn(bool on)
        {
            IsOn = on;
            if (beam != null)
            {
                beam.enabled = on;
                m_Scale = Target();
                beam.intensity = intensity * m_Scale;
            }
            var clip = on ? clickOn : clickOff;
            if (clickSource != null && clip != null)
                clickSource.PlayOneShot(clip, 0.5f);
        }

        float Target()
        {
            var t = beam.transform;
            if (!Physics.Raycast(t.position, t.forward, out var hit, fullDistance, surfaceMask, QueryTriggerInteraction.Ignore))
                return 1f;
            return Mathf.Lerp(nearScale, 1f, Mathf.InverseLerp(nearDistance, fullDistance, hit.distance));
        }

        float NearDimming()
        {
            m_Scale = Mathf.MoveTowards(m_Scale, Target(), Time.unscaledDeltaTime * 3f);
            return m_Scale;
        }
    }
}

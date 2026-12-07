using UnityEngine;

namespace SilentHall.Gameplay
{
    /// <summary>
    /// Weather ambience: short lightning flashes of a shadowless directional light that are timed
    /// slightly ahead of the thunder peaks found in the storm recording (pre-analysed in the editor).
    /// Falls back to random intervals when no analysis data is present.
    /// </summary>
    public class LightningController : MonoBehaviour
    {
        public AudioSource stormSource;
        public float[] thunderTimes;           // seconds inside stormSource.clip
        public float leadTime = 0.6f;
        public Light flashLight;
        public float flashIntensity = 1.4f;
        public Vector2 randomInterval = new Vector2(25f, 60f);
        public float indoorScale = 0.55f;

        float m_LastClipTime = -1f;
        float m_NextRandom;
        float m_Flash;          // remaining flash envelope time
        float m_FlashStrength;
        int m_Pulses;

        void Start()
        {
            if (flashLight != null)
            {
                flashLight.enabled = false;
                flashLight.intensity = 0f;
            }
            m_NextRandom = Time.time + Random.Range(randomInterval.x, randomInterval.y);
        }

        void Update()
        {
            if (stormSource != null && stormSource.isPlaying && thunderTimes != null && thunderTimes.Length > 0)
            {
                float t = stormSource.time + leadTime;
                if (m_LastClipTime >= 0f)
                {
                    foreach (float th in thunderTimes)
                    {
                        bool crossed = m_LastClipTime < th && t >= th;
                        if (crossed)
                            Trigger(Random.Range(0.7f, 1f));
                    }
                }
                m_LastClipTime = t;
            }
            else if (Time.time >= m_NextRandom)
            {
                Trigger(Random.Range(0.5f, 1f));
                m_NextRandom = Time.time + Random.Range(randomInterval.x, randomInterval.y);
            }

            if (flashLight == null)
                return;
            if (m_Flash > 0f)
            {
                m_Flash -= Time.deltaTime;
                float phase = Mathf.Clamp01(m_Flash / 0.22f);
                float flicker = (Mathf.PerlinNoise(Time.time * 40f, 0.3f) > 0.35f) ? 1f : 0.35f;
                float inside = AmbienceController.Instance != null ? Mathf.Lerp(1f, indoorScale, AmbienceController.Instance.IndoorFactor) : 1f;
                flashLight.intensity = flashIntensity * m_FlashStrength * phase * flicker * inside;
                flashLight.enabled = flashLight.intensity > 0.01f;
                if (m_Flash <= 0f && m_Pulses > 0)
                {
                    m_Pulses--;
                    m_Flash = Random.Range(0.12f, 0.22f);
                    m_FlashStrength *= Random.Range(0.6f, 1f);
                }
            }
            else if (flashLight.enabled)
            {
                flashLight.enabled = false;
            }
        }

        void Trigger(float strength)
        {
            m_Flash = Random.Range(0.14f, 0.22f);
            m_FlashStrength = strength;
            m_Pulses = Random.Range(0, 3);
        }
    }
}

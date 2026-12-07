using UnityEngine;

namespace SilentHall.Gameplay
{
    /// <summary>Subtle candle / fire / gas-flame flicker for a realtime light.</summary>
    [RequireComponent(typeof(Light))]
    public class LightFlicker : MonoBehaviour
    {
        public float amount = 0.12f;
        public float speed = 6f;
        public float positionJitter = 0.0f;

        Light m_Light;
        float m_Base;
        float m_Seed;
        Vector3 m_Pos;

        void Awake()
        {
            m_Light = GetComponent<Light>();
            m_Base = m_Light.intensity;
            m_Seed = Random.value * 100f;
            m_Pos = transform.localPosition;
        }

        void Update()
        {
            float t = Time.time * speed + m_Seed;
            float n = Mathf.PerlinNoise(t, m_Seed) * 0.7f + Mathf.PerlinNoise(t * 2.7f, m_Seed + 3f) * 0.3f;
            m_Light.intensity = m_Base * (1f + (n - 0.5f) * 2f * amount);
            if (positionJitter > 0f)
                transform.localPosition = m_Pos + new Vector3(Mathf.PerlinNoise(t, 7f) - 0.5f, 0f, Mathf.PerlinNoise(9f, t) - 0.5f) * positionJitter;
        }
    }
}

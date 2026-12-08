using UnityEngine;

namespace SilentHall.Gameplay
{
    /// <summary>
    /// Footstep audio from continuous walking recordings: the loop for the current surface fades in while
    /// the player walks on the ground and fades out when they stop or jump.
    /// </summary>
    [RequireComponent(typeof(FirstPersonController))]
    public class Footsteps : MonoBehaviour
    {
        public AudioSource source;
        public AudioClip earth, gravel, wood, carpet;
        public float volume = 0.55f;
        public float runPitch = 1.45f;
        [Tooltip("Terrain layer indices that count as gravel / paving.")]
        public int[] gravelTerrainLayers = new int[0];

        FirstPersonController m_Fps;
        SurfaceKind m_Kind = SurfaceKind.Earth;
        AudioClip m_Clip;
        float m_Fade;
        float m_SurfaceTimer;

        void Awake()
        {
            m_Fps = GetComponent<FirstPersonController>();
            if (source != null)
            {
                source.loop = true;
                source.volume = 0f;
            }
        }

        void Update()
        {
            if (source == null)
                return;
            m_SurfaceTimer -= Time.deltaTime;
            if (m_SurfaceTimer <= 0f)
            {
                m_SurfaceTimer = 0.2f;
                m_Kind = DetectSurface();
            }
            AudioClip wanted = ClipFor(m_Kind);
            bool walking = m_Fps.IsGrounded && m_Fps.HorizontalSpeed > 0.4f && !FirstPersonController.InputBlocked;
            float target = walking ? 1f : 0f;
            if (wanted != m_Clip)
            {
                // fade out, swap, fade in
                m_Fade = Mathf.MoveTowards(m_Fade, 0f, Time.deltaTime * 8f);
                if (m_Fade <= 0.001f)
                {
                    m_Clip = wanted;
                    source.clip = wanted;
                    if (wanted != null)
                    {
                        source.time = Random.Range(0f, Mathf.Max(0f, wanted.length - 1f));
                        source.Play();
                    }
                }
            }
            else
            {
                m_Fade = Mathf.MoveTowards(m_Fade, target, Time.deltaTime * (walking ? 6f : 9f));
                if (m_Clip != null && !source.isPlaying)
                    source.Play();
            }
            source.volume = volume * m_Fade;
            float walkBlend = Mathf.Clamp01(
            m_Fps.HorizontalSpeed / Mathf.Max(0.1f, m_Fps.walkSpeed));

            float runBlend = Mathf.InverseLerp(
                m_Fps.walkSpeed, m_Fps.runSpeed, m_Fps.HorizontalSpeed);

            float walkPitch = Mathf.Lerp(0.85f, 1.05f, walkBlend);

            source.pitch = Mathf.Lerp(walkPitch, runPitch, runBlend);
        }

        AudioClip ClipFor(SurfaceKind k)
        {
            switch (k)
            {
                case SurfaceKind.Gravel: return gravel != null ? gravel : earth;
                case SurfaceKind.Wood: return wood;
                case SurfaceKind.Carpet: return carpet != null ? carpet : wood;
                case SurfaceKind.Stone: return gravel != null ? gravel : wood;
                default: return earth;
            }
        }

        SurfaceKind DetectSurface()
        {
            if (!Physics.Raycast(transform.position + Vector3.up * 0.3f, Vector3.down, out RaycastHit hit, 1.6f, ~0, QueryTriggerInteraction.Ignore))
                return m_Kind;
            var tag = hit.collider.GetComponentInParent<SurfaceTag>();
            if (tag != null)
                return tag.kind;
            var terrain = hit.collider.GetComponent<Terrain>();
            if (terrain != null && gravelTerrainLayers.Length > 0)
            {
                TerrainData d = terrain.terrainData;
                Vector3 local = hit.point - terrain.transform.position;
                int x = Mathf.Clamp((int)(local.x / d.size.x * d.alphamapWidth), 0, d.alphamapWidth - 1);
                int z = Mathf.Clamp((int)(local.z / d.size.z * d.alphamapHeight), 0, d.alphamapHeight - 1);
                float[,,] a = d.GetAlphamaps(x, z, 1, 1);
                float g = 0f;
                foreach (int li in gravelTerrainLayers)
                    if (li < a.GetLength(2)) g += a[0, 0, li];
                return g > 0.5f ? SurfaceKind.Gravel : SurfaceKind.Earth;
            }
            return SurfaceKind.Earth;
        }
    }
}

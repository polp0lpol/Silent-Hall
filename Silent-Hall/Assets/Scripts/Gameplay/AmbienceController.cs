using UnityEngine;

namespace SilentHall.Gameplay
{
    /// <summary>
    /// Cross-fades the outdoor storm bed and the indoor room tone depending on whether the listener
    /// is inside one of the indoor volumes. Outdoor rain gets muffled with a low-pass filter indoors.
    /// </summary>
    public class AmbienceController : MonoBehaviour
    {
        public Transform listener;
        public BoxCollider[] indoorVolumes;

        public AudioSource outdoor;          // rain + thunder, 2D loop
        public AudioLowPassFilter outdoorLowPass;
        public AudioSource indoorTone;       // room tone, 2D loop
        public AudioSource indoorWind;       // wind heard through the walls, 2D loop

        // The storm recording is mastered loud: at 0.85 it covered footsteps and the front door (QA 2026-12-09).
        public float outdoorVolume = 0.26f;
        public float outdoorVolumeInside = 0.11f;
        public float indoorToneVolume = 0.35f;
        public float indoorWindVolume = 0.3f;
        public float fadeTime = 1.2f;

        public float IndoorFactor { get; private set; }
        public static AmbienceController Instance { get; private set; }

        void Awake()
        {
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        void Start()
        {
            if (listener == null && Camera.main != null)
                listener = Camera.main.transform;
            IndoorFactor = IsInside() ? 1f : 0f;
            Apply();
            foreach (var s in new[] { outdoor, indoorTone, indoorWind })
            {
                if (s != null && !s.isPlaying)
                {
                    if (s.clip != null && s.clip.length > 30f)
                        s.time = Random.Range(0f, s.clip.length * 0.5f);
                    s.Play();
                }
            }
        }

        public bool IsInside()
        {
            if (listener == null || indoorVolumes == null)
                return false;
            Vector3 p = listener.position;
            foreach (var v in indoorVolumes)
            {
                if (v == null) continue;
                Vector3 local = v.transform.InverseTransformPoint(p) - v.center;
                Vector3 h = v.size * 0.5f;
                if (Mathf.Abs(local.x) <= h.x && Mathf.Abs(local.y) <= h.y && Mathf.Abs(local.z) <= h.z)
                    return true;
            }
            return false;
        }

        void Update()
        {
            float target = IsInside() ? 1f : 0f;
            IndoorFactor = Mathf.MoveTowards(IndoorFactor, target, Time.deltaTime / Mathf.Max(0.05f, fadeTime));
            Apply();
        }

        void Apply()
        {
            float f = IndoorFactor * IndoorFactor * (3f - 2f * IndoorFactor);
            if (outdoor != null)
                outdoor.volume = Mathf.Lerp(outdoorVolume, outdoorVolumeInside, f);
            if (outdoorLowPass != null)
                outdoorLowPass.cutoffFrequency = Mathf.Lerp(22000f, 900f, Mathf.Sqrt(f));
            if (indoorTone != null)
                indoorTone.volume = indoorToneVolume * f;
            if (indoorWind != null)
                indoorWind.volume = indoorWindVolume * f;
        }
    }
}

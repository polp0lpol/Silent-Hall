using UnityEngine;

namespace SilentHall.Gameplay
{
    /// <summary>
    /// Light-weight single-pass colour grade for the built-in pipeline: exposure, contrast, saturation,
    /// split toning (cold shadows / warm highlights) and a soft vignette.
    /// </summary>
    [ExecuteAlways]
    [RequireComponent(typeof(Camera))]
    public class CameraGrade : MonoBehaviour
    {
        public Shader shader;
        [Range(0.5f, 2f)] public float exposure = 1.05f;
        [Range(0.5f, 1.5f)] public float contrast = 1.06f;
        [Range(0f, 1.5f)] public float saturation = 0.86f;
        public Color shadowTint = new Color(0.86f, 0.93f, 1.04f);
        public Color highlightTint = new Color(1.04f, 0.99f, 0.92f);
        [Range(0f, 1f)] public float vignette = 0.28f;
        [Range(0f, 0.1f)] public float grain = 0.025f;

        Material m_Material;

        void OnDisable()
        {
            if (m_Material != null)
            {
                if (Application.isPlaying) Destroy(m_Material);
                else DestroyImmediate(m_Material);
            }
        }

        void OnRenderImage(RenderTexture src, RenderTexture dst)
        {
            if (shader == null)
                shader = Shader.Find("Hidden/SilentHall/CameraGrade");
            if (shader == null || !shader.isSupported)
            {
                Graphics.Blit(src, dst);
                return;
            }
            if (m_Material == null)
                m_Material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            m_Material.SetVector("_Params", new Vector4(exposure, contrast, saturation, vignette));
            m_Material.SetColor("_ShadowTint", shadowTint);
            m_Material.SetColor("_HighlightTint", highlightTint);
            m_Material.SetFloat("_Grain", grain);
            m_Material.SetFloat("_TimeSeed", Application.isPlaying ? (Time.frameCount % 64) * 0.137f : 0f);
            Graphics.Blit(src, dst, m_Material);
        }
    }
}

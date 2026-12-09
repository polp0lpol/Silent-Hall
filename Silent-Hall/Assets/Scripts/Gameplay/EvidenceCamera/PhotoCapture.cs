using System;
using UnityEngine;

namespace SilentHall.Gameplay
{
    [DisallowMultipleComponent]
    public sealed class PhotoCapture : MonoBehaviour
    {
        [SerializeField, Range(320, 1920)] int photoWidth = 1024;
        [SerializeField] LayerMask photoLayers = ~(1 << 5);
        [SerializeField] EvidenceDetector detector;

        Camera m_Frame;

        internal bool TakePhoto(Camera view, Transform player, Renderer[] equipment, EvidenceManager manager)
        {
            if (m_Frame == null)
            {
                var root = new GameObject("Photo exposure camera");
                root.transform.SetParent(transform, false);
                m_Frame = root.AddComponent<Camera>();
                m_Frame.enabled = false;
            }

            int height = Mathf.Clamp(Mathf.RoundToInt(photoWidth / view.aspect), 1, 2160);
            var target = RenderTexture.GetTemporary(photoWidth, height, 24, RenderTextureFormat.ARGB32);
            var oldActive = RenderTexture.active;
            var hidden = new bool[equipment.Length];
            Texture2D texture = null;

            try
            {
                m_Frame.CopyFrom(view);
                m_Frame.enabled = false;
                m_Frame.targetTexture = target;
                m_Frame.rect = new Rect(0f, 0f, 1f, 1f);
                m_Frame.aspect = view.aspect;
                m_Frame.projectionMatrix = view.projectionMatrix;
                m_Frame.cullingMask &= photoLayers;
                for (int i = 0; i < equipment.Length; i++)
                {
                    if (equipment[i] == null)
                        continue;
                    hidden[i] = equipment[i].forceRenderingOff;
                    equipment[i].forceRenderingOff = true;
                }

                var clues = detector.FindVisible(m_Frame, player);
                m_Frame.Render();
                RenderTexture.active = target;
                texture = new Texture2D(photoWidth, height, TextureFormat.RGB24, false);
                texture.ReadPixels(new Rect(0f, 0f, photoWidth, height), 0, 0, false);
                return manager.RecordPhoto(texture.EncodeToPNG(), clues);
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Photo capture failed: {exception.Message}", this);
                return false;
            }
            finally
            {
                for (int i = 0; i < equipment.Length; i++)
                {
                    if (equipment[i] != null)
                        equipment[i].forceRenderingOff = hidden[i];
                }
                m_Frame.targetTexture = null;
                RenderTexture.active = oldActive;
                RenderTexture.ReleaseTemporary(target);
                if (texture != null)
                    Destroy(texture);
            }
        }
    }
}

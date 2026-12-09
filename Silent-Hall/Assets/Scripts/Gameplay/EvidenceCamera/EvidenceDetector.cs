using System;
using System.Collections.Generic;
using UnityEngine;

namespace SilentHall.Gameplay
{
    [DisallowMultipleComponent]
    public sealed class EvidenceDetector : MonoBehaviour
    {
        [Tooltip("Opaque surfaces. Put glass and other see-through colliders on layers outside this mask.")]
        [SerializeField] LayerMask occluders = Physics.DefaultRaycastLayers & ~(1 << 1 | 1 << 5);
        [SerializeField, Range(4, 16)] int samplesPerAxis = 9;

        readonly List<Bounds> m_Bounds = new();
        readonly Vector3[] m_Corners = new Vector3[8];

        public List<Evidence> FindVisible(Camera frame, Transform player)
        {
            Physics.SyncTransforms();
            var visible = new List<Evidence>();
            foreach (var clue in Evidence.Available)
            {
                if (!clue.IsDiscovered && IsVisible(clue, frame, player))
                    visible.Add(clue);
            }

            visible.Sort((left, right) =>
            {
                int order = left.InvestigationOrder.CompareTo(right.InvestigationOrder);
                return order != 0 ? order : StringComparer.Ordinal.Compare(left.Id, right.Id);
            });
            return visible;
        }

        bool IsVisible(Evidence clue, Camera frame, Transform player)
        {
            m_Bounds.Clear();
            foreach (var renderer in clue.GetComponentsInChildren<Renderer>())
            {
                if (renderer.enabled && !renderer.forceRenderingOff
                    && (frame.cullingMask & (1 << renderer.gameObject.layer)) != 0
                    && renderer.GetComponentInParent<Evidence>() == clue)
                    m_Bounds.Add(renderer.bounds);
            }

            float distanceLimit = clue.MaxDistance;
            Rect viewport = default;
            bool projected = false;
            foreach (Bounds bounds in m_Bounds)
            {
                if (bounds.SqrDistance(frame.transform.position) > distanceLimit * distanceLimit
                    || !ProjectBounds(frame, bounds, out Rect rect))
                    continue;

                viewport = projected ? Rect.MinMaxRect(
                    Mathf.Min(viewport.xMin, rect.xMin), Mathf.Min(viewport.yMin, rect.yMin),
                    Mathf.Max(viewport.xMax, rect.xMax), Mathf.Max(viewport.yMax, rect.yMax)) : rect;
                projected = true;
            }

            float area = viewport.width * viewport.height;
            if (!projected || area < clue.MinimumFrameArea)
                return false;

            var surfaces = new List<Collider>();
            foreach (var collider in clue.VisibilityColliders)
            {
                if (collider != null && collider.enabled && collider.gameObject.activeInHierarchy
                    && !collider.isTrigger && collider.GetComponentInParent<Evidence>() == clue)
                    surfaces.Add(collider);
            }

            int count = samplesPerAxis;
            int required = Mathf.CeilToInt(clue.MinimumFrameArea / area * count * count);
            int hits = 0;
            for (int y = 0; y < count; y++)
            {
                for (int x = 0; x < count; x++)
                {
                    var sample = new Vector3(
                        viewport.xMin + viewport.width * (x + 0.5f) / count,
                        viewport.yMin + viewport.height * (y + 0.5f) / count);
                    Ray ray = frame.ViewportPointToRay(sample);
                    if (SampleVisible(ray, frame, player, clue, surfaces) && ++hits >= required)
                        return true;
                }
            }
            return false;
        }

        bool SampleVisible(Ray ray, Camera frame, Transform player, Evidence clue, List<Collider> surfaces)
        {
            float entry = float.PositiveInfinity;
            foreach (Bounds bounds in m_Bounds)
            {
                if (bounds.IntersectRay(ray, out float distance))
                    entry = Mathf.Min(entry, Mathf.Max(0f, distance));
            }
            if (float.IsPositiveInfinity(entry))
                return false;

            if (surfaces.Count != 0)
            {
                entry = float.PositiveInfinity;
                foreach (var surface in surfaces)
                {
                    if (surface.Raycast(ray, out var hit, clue.MaxDistance))
                        entry = Mathf.Min(entry, hit.distance);
                }
                if (float.IsPositiveInfinity(entry))
                    return false;
            }

            Vector3 point = ray.GetPoint(entry);
            if ((point - frame.transform.position).sqrMagnitude > clue.MaxDistance * clue.MaxDistance
                || frame.transform.InverseTransformPoint(point).z > frame.farClipPlane)
                return false;

            foreach (var hit in Physics.RaycastAll(ray, entry, occluders, QueryTriggerInteraction.Ignore))
            {
                if (player != null && hit.transform.IsChildOf(player))
                    continue;
                if (hit.collider.GetComponentInParent<Evidence>() != clue && !IsTransparent(hit.collider))
                    return false;
            }
            return true;
        }

        static bool IsTransparent(Collider collider)
        {
            if (!collider.TryGetComponent<Renderer>(out var renderer))
                return false;

            var materials = renderer.sharedMaterials;
            if (materials.Length == 0)
                return false;

            foreach (var material in materials)
            {
                if (material == null || material.renderQueue < (int)UnityEngine.Rendering.RenderQueue.Transparent)
                    return false;
            }
            return true;
        }

        bool ProjectBounds(Camera camera, Bounds bounds, out Rect rect)
        {
            var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            float near = camera.nearClipPlane;
            for (int i = 0; i < m_Corners.Length; i++)
            {
                Vector3 corner = new Vector3(
                    (i & 1) == 0 ? bounds.min.x : bounds.max.x,
                    (i & 2) == 0 ? bounds.min.y : bounds.max.y,
                    (i & 4) == 0 ? bounds.min.z : bounds.max.z);
                m_Corners[i] = corner;
                Vector3 projected = camera.WorldToViewportPoint(corner);
                if (projected.z >= near)
                    Extend(projected, ref min, ref max);
            }

            // Clip the box edges against the near plane before using their viewport coordinates.
            for (int i = 0; i < m_Corners.Length; i++)
            {
                float start = camera.transform.InverseTransformPoint(m_Corners[i]).z;
                for (int axis = 1; axis <= 4; axis <<= 1)
                {
                    if ((i & axis) != 0)
                        continue;

                    Vector3 end = m_Corners[i | axis];
                    float depth = camera.transform.InverseTransformPoint(end).z;
                    if ((start >= near) == (depth >= near))
                        continue;

                    Vector3 intersection = Vector3.Lerp(m_Corners[i], end, (near - start) / (depth - start));
                    Extend(camera.WorldToViewportPoint(intersection), ref min, ref max);
                }
            }

            rect = Rect.MinMaxRect(
                Mathf.Clamp01(min.x), Mathf.Clamp01(min.y), Mathf.Clamp01(max.x), Mathf.Clamp01(max.y));
            return rect.width > 0f && rect.height > 0f;
        }

        static void Extend(Vector3 projected, ref Vector2 min, ref Vector2 max)
        {
            min = Vector2.Min(min, projected);
            max = Vector2.Max(max, projected);
        }
    }
}

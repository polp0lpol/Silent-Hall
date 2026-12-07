using System.Collections.Generic;
using UnityEngine;

namespace SilentHall.Gameplay
{
    /// <summary>
    /// Single or double hinged door. Each leaf is a child transform whose pivot sits on the hinge axis.
    /// The leaves always swing away from the player who opens the door and stop short of furniture or walls
    /// in their way (the free angle is measured with the leaf colliders the first time the door opens that way).
    /// </summary>
    public class Door : MonoBehaviour, IInteractable
    {
        public Transform[] leaves;
        public float openAngle = 100f;
        [Tooltip("Seconds for a full open/close motion.")]
        public float duration = 1.1f;
        public AudioClip openClip;
        public AudioClip closeClip;
        public AudioSource audioSource;

        const float AngleStep = 2.5f;
        const float PlayerRadius = 0.35f;

        bool m_Open;
        float m_T;            // 0 closed .. 1 open
        float m_Away = 1f;    // +1: swing towards local -Z, -1: towards local +Z
        float m_Angle;        // opening angle used for the current swing (<= openAngle)
        Quaternion[] m_Closed;
        float[] m_Side;       // which side of the hinge the leaf extends to (local X sign)
        float[] m_Length;     // leaf length from the hinge (door-local units)
        readonly float[] m_Limit = { -1f, -1f };   // free opening angle for m_Away = +1 / -1, measured lazily
        Transform m_Player;

        public bool IsOpen => m_Open;
        public string Prompt => m_Open ? "Закрыть" : "Открыть";
        public bool CanInteract => leaves != null && leaves.Length > 0;

        void Awake() => Init();

        void Init()
        {
            if (m_Closed != null)
                return;
            if (leaves == null)
                leaves = new Transform[0];
            m_Closed = new Quaternion[leaves.Length];
            m_Side = new float[leaves.Length];
            m_Length = new float[leaves.Length];
            for (int i = 0; i < leaves.Length; i++)
            {
                m_Closed[i] = leaves[i].localRotation;
                var r = leaves[i].GetComponentInChildren<Renderer>();
                float side = 1f, length = 0.6f;
                if (r != null)
                {
                    Vector3 c = transform.InverseTransformPoint(r.bounds.center) - transform.InverseTransformPoint(leaves[i].position);
                    side = c.x >= 0f ? 1f : -1f;
                    length = Mathf.Max(0.2f, Mathf.Abs(c.x) * 2f);
                }
                m_Side[i] = side;
                m_Length[i] = length;
            }
            if (audioSource == null)
                audioSource = GetComponent<AudioSource>();
        }

        public void Interact(PlayerInteractor interactor)
        {
            m_Player = interactor != null ? interactor.transform : null;
            if (!m_Open)
            {
                if (m_T <= 0.001f)
                {
                    if (m_Player != null)
                    {
                        float z = transform.InverseTransformPoint(m_Player.position).z;
                        m_Away = z >= 0f ? 1f : -1f;
                    }
                    m_Angle = OpenLimit(m_Away);
                }
                m_Open = true;
                Play(openClip);
            }
            else
            {
                if (PlayerInSwing())
                    return;
                m_Open = false;
                Play(closeClip != null ? closeClip : openClip);
            }
        }

        /// <summary>
        /// Largest opening angle (degrees, up to openAngle) at which no leaf overlaps a collider that it does not
        /// already touch when closed (frame, floor, wall ends). The player and other doors are ignored.
        /// Measured from the closed pose; cached per swing direction.
        /// </summary>
        public float OpenLimit(float away)
        {
            Init();
            int k = away > 0f ? 0 : 1;
            if (m_Limit[k] >= 0f)
                return m_Limit[k];
            if (m_T > 0.001f)
                return openAngle;   // leaves are not in the closed pose: cannot measure now

            Physics.SyncTransforms();
            var touching = new HashSet<Collider>();
            for (int i = 0; i < leaves.Length; i++)
                foreach (var c in Overlap(i, 0f, away))
                    touching.Add(c);

            float limit = openAngle;
            for (float a = AngleStep; a <= openAngle + 0.01f; a += AngleStep)
            {
                bool blocked = false;
                for (int i = 0; i < leaves.Length && !blocked; i++)
                    foreach (var c in Overlap(i, a, away))
                        if (!touching.Contains(c)) { blocked = true; break; }
                if (blocked) { limit = a - AngleStep; break; }
            }
            m_Limit[k] = limit;
            if (limit < 70f)
                Debug.LogWarning($"[Door] {name} at {transform.position} opens only {limit:0}° towards {(away > 0f ? "-Z" : "+Z")} (blocked)");
            return limit;
        }

        /// <summary>Colliders (not triggers, not the player, not door leaves) overlapping leaf i when opened by 'angle'.</summary>
        public List<Collider> Overlap(int i, float angle, float away)
        {
            Init();
            var result = new List<Collider>();
            var leaf = leaves[i];
            var bc = leaf.GetComponent<BoxCollider>();
            if (bc == null)
                return result;
            Transform pivotSpace = leaf.parent != null ? leaf.parent : leaf;
            var q = Quaternion.AngleAxis(angle * away * m_Side[i], pivotSpace.up);
            Vector3 hinge = leaf.position;
            Vector3 center = hinge + q * (leaf.TransformPoint(bc.center) - hinge);
            Vector3 half = Vector3.Scale(bc.size * 0.5f, leaf.lossyScale) * 0.92f;
            half = new Vector3(Mathf.Abs(half.x), Mathf.Abs(half.y), Mathf.Abs(half.z));
            foreach (var c in Physics.OverlapBox(center, half, q * leaf.rotation, ~0, QueryTriggerInteraction.Ignore))
            {
                if (c.transform.IsChildOf(transform) || c is CharacterController || c.GetComponentInParent<Door>() != null)
                    continue;
                result.Add(c);
            }
            return result;
        }

        /// <summary>True when the player stands where a closing leaf would sweep (or in the doorway).</summary>
        bool PlayerInSwing()
        {
            if (m_Player == null)
                return false;
            Vector3 p = transform.InverseTransformPoint(m_Player.position);
            for (int i = 0; i < leaves.Length; i++)
            {
                Vector3 h = transform.InverseTransformPoint(leaves[i].position);
                float dx = p.x - h.x, dz = p.z - h.z;
                float reach = m_Length[i] + PlayerRadius;
                bool onLeafSide = dx * m_Side[i] > -PlayerRadius;
                // the side the (partly) open leaf is on, measured from its current pose
                var r = leaves[i].GetComponentInChildren<Renderer>();
                float swing = r != null ? transform.InverseTransformPoint(r.bounds.center).z - h.z : 0f;
                bool onSwingSide = Mathf.Abs(swing) < 0.02f ? Mathf.Abs(dz) < PlayerRadius + 0.3f : dz * Mathf.Sign(swing) > -PlayerRadius;
                if (onLeafSide && onSwingSide && dx * dx + dz * dz < reach * reach)
                    return true;
            }
            return false;
        }

        void Play(AudioClip clip)
        {
            if (audioSource != null && clip != null)
            {
                audioSource.pitch = Random.Range(0.94f, 1.06f);
                audioSource.PlayOneShot(clip);
            }
        }

        void Update()
        {
            float target = m_Open ? 1f : 0f;
            if (Mathf.Approximately(m_T, target))
                return;
            m_T = Mathf.MoveTowards(m_T, target, Time.deltaTime / Mathf.Max(0.05f, duration));
            float e = m_T * m_T * (3f - 2f * m_T);
            for (int i = 0; i < leaves.Length; i++)
            {
                float angle = m_Angle * e * m_Away * m_Side[i];
                // rotate around the parent's (door root) vertical axis so imported leaf rotations do not matter
                leaves[i].localRotation = Quaternion.Euler(0f, angle, 0f) * m_Closed[i];
            }
        }
    }
}

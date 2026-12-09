using System;
using System.Collections.Generic;
using UnityEngine;

namespace SilentHall.Gameplay
{
    [DisallowMultipleComponent]
    public sealed class Evidence : MonoBehaviour
    {
        static readonly HashSet<Evidence> Active = new();
        internal static IEnumerable<Evidence> Available => Active;

        [SerializeField] string evidenceId;
        [SerializeField] string title = "Улика";
        [SerializeField, TextArea(3, 10)] string description;
        [SerializeField] string category = "Предмет";
        [SerializeField] string investigation = "Сайлент-Холл";
        [SerializeField, Min(0)] int investigationOrder;
        [SerializeField, Min(0.1f)] float maxDistance = 5f;
        [SerializeField, Range(0.0001f, 0.2f)] float minimumFrameArea = 0.0015f;
        [Tooltip("Optional colliders that describe the visible clue. Child colliders are used by default.")]
        [SerializeField] Collider[] visibilityColliders;

        public string Id => evidenceId;
        public string Title => title;
        public string Description => description;
        public string Category => category;
        public string Investigation => investigation;
        public int InvestigationOrder => investigationOrder;
        public float MaxDistance => maxDistance;
        public float MinimumFrameArea => minimumFrameArea;
        public bool IsDiscovered => EvidenceManager.Current != null && EvidenceManager.Current.HasDiscovered(Id);
        internal Collider[] VisibilityColliders => visibilityColliders != null && visibilityColliders.Length > 0
            ? visibilityColliders : GetComponentsInChildren<Collider>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ClearRegistry() => Active.Clear();

        void OnEnable()
        {
            if (string.IsNullOrWhiteSpace(evidenceId))
            {
                Debug.LogWarning("Evidence needs a persistent ID.", this);
                return;
            }

            foreach (var other in Active)
            {
                if (other.Id != evidenceId)
                    continue;

                Debug.LogWarning($"Duplicate evidence ID: {evidenceId}", this);
                break;
            }
            Active.Add(this);
        }

        void OnDisable() => Active.Remove(this);

        void OnValidate()
        {
            if (string.IsNullOrWhiteSpace(evidenceId))
                evidenceId = Guid.NewGuid().ToString("N");
        }

        [ContextMenu("Generate new evidence ID")]
        void GenerateId()
        {
#if UNITY_EDITOR
            UnityEditor.Undo.RecordObject(this, "Generate evidence ID");
#endif
            evidenceId = Guid.NewGuid().ToString("N");
#if UNITY_EDITOR
            UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(this);
            UnityEditor.EditorUtility.SetDirty(this);
#endif
        }
    }
}

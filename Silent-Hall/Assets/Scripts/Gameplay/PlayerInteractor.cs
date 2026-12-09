using UnityEngine;

namespace SilentHall.Gameplay
{
    // Runs before the note reader / pause menu so the key press that closes a UI cannot re-trigger an interaction.
    [DefaultExecutionOrder(-20)]
    public class PlayerInteractor : MonoBehaviour
    {
        public Camera viewCamera;
        public float range = 2.4f;
        public LayerMask mask = ~0;
        [SerializeField, Min(0f)] float noteAimRadius = .26f;

        readonly Collider[] m_Nearby = new Collider[32];

        public IInteractable Current { get; private set; }

        void Awake()
        {
            if (viewCamera == null)
                viewCamera = GetComponentInChildren<Camera>();
        }

        void Update()
        {
            Current = FindTarget();
            if (InteractionUI.Instance != null)
                InteractionUI.Instance.SetPrompt(Current != null ? Current.Prompt : null);

            if (Current != null && Input.GetKeyDown(KeyCode.E))
                Current.Interact(this);
        }

        public IInteractable FindTarget()
        {
            if (FirstPersonController.InputBlocked || viewCamera == null)
                return null;

            Ray aim = viewCamera.ViewportPointToRay(new Vector3(.5f, .5f));
            if (Physics.Raycast(aim, out var hit, range, mask, QueryTriggerInteraction.Ignore))
            {
                var direct = hit.collider.GetComponentInParent<IInteractable>();
                if (direct != null && direct.CanInteract)
                    return direct;
            }

            return noteAimRadius > 0f ? FindNearbyNote(aim) : null;
        }

        Note FindNearbyNote(Ray aim)
        {
            Vector3 end = aim.GetPoint(range);
            Collider[] nearby = m_Nearby;
            int count = Physics.OverlapCapsuleNonAlloc(aim.origin, end, noteAimRadius, nearby, mask,
                QueryTriggerInteraction.Ignore);
            if (count == nearby.Length)
            {
                nearby = Physics.OverlapCapsule(aim.origin, end, noteAimRadius, mask, QueryTriggerInteraction.Ignore);
                count = nearby.Length;
            }

            Note best = null;
            float bestAlignment = 0f;
            float bestDistance = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var collider = nearby[i];
                var note = collider.GetComponentInParent<Note>();
                if (note == null || !note.isActiveAndEnabled || !note.CanInteract)
                    continue;

                Vector3 toNote = collider.bounds.center - aim.origin;
                Vector3 direction = toNote.normalized;
                float alignment = Vector3.Dot(aim.direction, direction);
                float distance = toNote.sqrMagnitude;
                if (alignment <= 0f || alignment < bestAlignment
                    || (alignment == bestAlignment && distance >= bestDistance))
                    continue;

                // The larger area is only for aiming. Intervening geometry still blocks interaction.
                if (!Physics.Raycast(aim.origin, direction, out var sight, range, mask, QueryTriggerInteraction.Ignore)
                    || sight.collider.GetComponentInParent<Note>() != note)
                    continue;

                best = note;
                bestAlignment = alignment;
                bestDistance = distance;
            }
            return best;
        }
    }
}

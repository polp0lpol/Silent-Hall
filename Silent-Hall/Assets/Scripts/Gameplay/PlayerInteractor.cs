using UnityEngine;

namespace SilentHall.Gameplay
{
    /// <summary>
    /// Casts a ray from the centre of the screen and forwards the E key to the IInteractable it hits.
    /// </summary>
    // Runs before the note reader / pause menu so the key press that closes a UI cannot re-trigger an interaction.
    [DefaultExecutionOrder(-20)]
    public class PlayerInteractor : MonoBehaviour
    {
        public Camera viewCamera;
        public float range = 2.4f;
        public LayerMask mask = ~0;

        public IInteractable Current { get; private set; }

        void Awake()
        {
            if (viewCamera == null)
                viewCamera = GetComponentInChildren<Camera>();
        }

        void Update()
        {
            Current = null;
            if (!FirstPersonController.InputBlocked && viewCamera != null)
            {
                Ray ray = viewCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
                if (Physics.Raycast(ray, out RaycastHit hit, range, mask, QueryTriggerInteraction.Ignore))
                {
                    var candidate = hit.collider.GetComponentInParent<IInteractable>();
                    if (candidate != null && candidate.CanInteract)
                        Current = candidate;
                }
            }

            if (InteractionUI.Instance != null)
                InteractionUI.Instance.SetPrompt(Current != null ? Current.Prompt : null);

            if (Current != null && Input.GetKeyDown(KeyCode.E))
                Current.Interact(this);
        }
    }
}

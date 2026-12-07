using UnityEngine;

namespace SilentHall.Gameplay
{
    /// <summary>Anything the player can use with the E key.</summary>
    public interface IInteractable
    {
        /// <summary>Short verb shown next to the key hint, e.g. "Открыть".</summary>
        string Prompt { get; }
        bool CanInteract { get; }
        void Interact(PlayerInteractor interactor);
    }
}

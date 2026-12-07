using UnityEngine;

namespace SilentHall.Gameplay
{
    /// <summary>A readable sheet of paper. Opens the full-screen note reader; nothing is collected.</summary>
    public class Note : MonoBehaviour, IInteractable
    {
        public string title = "Записка";
        [TextArea(4, 12)]
        public string body;

        public string Prompt => "Прочитать";
        public bool CanInteract => !NoteReader.IsOpen;

        public void Interact(PlayerInteractor interactor)
        {
            if (NoteReader.Instance != null)
                NoteReader.Instance.Open(this);
        }
    }
}

using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace SilentHall.Gameplay
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster))]
    public sealed class EvidenceCameraRig : MonoBehaviour
    {
        [SerializeField] EvidenceManager manager;
        [SerializeField] CameraEquipmentController equipment;
        [SerializeField] EvidenceJournalUI journal;
        [SerializeField] EvidenceNotificationUI notification;
        [SerializeField] Font journalFont;
        [SerializeField] int sortingOrder = 60;

        public void Initialize(FirstPersonController player, string profile = "campaign")
        {
            Camera view = player.cameraPivot != null ? player.cameraPivot.GetComponentInChildren<Camera>() : null;
            if (view == null)
            {
                Debug.LogError("The evidence camera needs the player's view camera.", this);
                return;
            }

            var canvas = GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = sortingOrder;
            var scaler = GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 800f);
            scaler.matchWidthOrHeight = 0.5f;

            if (EventSystem.current == null)
            {
                var events = new GameObject("Evidence EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
                events.transform.SetParent(transform, false);
            }

            Font font = journalFont != null ? journalFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            manager.Initialize(profile);
            notification.Initialize(canvas.transform, font, manager);
            journal.Initialize(canvas.transform, font, manager);
            equipment.Initialize(player, view, journal, manager, notification);
        }
    }
}

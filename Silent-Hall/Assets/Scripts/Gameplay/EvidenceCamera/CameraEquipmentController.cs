using UnityEngine;

namespace SilentHall.Gameplay
{
    [DefaultExecutionOrder(40)]
    [DisallowMultipleComponent]
    public sealed class CameraEquipmentController : MonoBehaviour
    {
        [SerializeField] PhotoCapture capture;
        [SerializeField] GameObject cameraModel;
        [SerializeField] AudioSource audioSource;
        [SerializeField] AudioClip shutterClip;
        [SerializeField] KeyCode equipmentKey = KeyCode.Alpha1;
        [SerializeField, Min(0.1f)] float cooldown = 0.65f;
        [SerializeField, Min(0.05f)] float equipDuration = 0.28f;
        [SerializeField, Min(0.05f)] float aimDuration = 0.18f;
        [SerializeField, Range(15f, 80f)] float viewfinderFov = 43f;
        [SerializeField] Vector3 hiddenPosition = new(0.36f, -0.75f, 0.55f);
        [SerializeField] Vector3 carryPosition = new(0.31f, -0.23f, 0.59f);
        [SerializeField] Vector3 aimPosition = new(0f, -0.28f, 0.5f);
        [SerializeField] Vector3 hiddenAngles = new(36f, 10f, -12f);
        [SerializeField] Vector3 carryAngles = new(9f, -6f, -9f);
        [SerializeField] Vector3 aimAngles = Vector3.zero;

        FirstPersonController m_Player;
        Camera m_View;
        EvidenceJournalUI m_Journal;
        EvidenceManager m_Manager;
        EvidenceNotificationUI m_Notification;
        Transform m_ModelAnchor;
        Renderer[] m_Renderers;
        float m_Raise;
        float m_Aim;
        float m_NextShot;

        public bool IsEquipped { get; private set; }
        public bool IsAiming { get; private set; }

        internal void Initialize(FirstPersonController player, Camera view, EvidenceJournalUI journal,
            EvidenceManager manager, EvidenceNotificationUI notification)
        {
            m_Player = player;
            m_View = view;
            m_Journal = journal;
            m_Manager = manager;
            m_Notification = notification;
            m_ModelAnchor = new GameObject("Camera in hands").transform;
            m_ModelAnchor.SetParent(view.transform, false);
            if (cameraModel != null)
                Instantiate(cameraModel, m_ModelAnchor);
            m_Renderers = m_ModelAnchor.GetComponentsInChildren<Renderer>(true);
            m_ModelAnchor.gameObject.SetActive(false);
        }

        void LateUpdate()
        {
            if (m_View == null)
                return;

            bool inputAllowed = !FirstPersonController.InputBlocked && !m_Journal.InputConsumedThisFrame;
            if (inputAllowed && Input.GetKeyDown(equipmentKey))
                SetEquipped(!IsEquipped);

            IsAiming = inputAllowed && IsEquipped && Input.GetMouseButton(1);
            UpdatePose(FirstPersonController.InputBlocked);
            if (inputAllowed && Input.GetMouseButtonDown(0))
                TryTakePhoto();
        }

        public bool SetEquipped(bool equipped)
        {
            if (m_View == null || !isActiveAndEnabled || FirstPersonController.InputBlocked
                || m_Journal.InputConsumedThisFrame)
                return false;
            IsEquipped = equipped;
            return true;
        }

        void UpdatePose(bool blocked)
        {
            float dt = Time.unscaledDeltaTime;
            m_Raise = Mathf.MoveTowards(m_Raise, IsEquipped && !blocked ? 1f : 0f, dt / equipDuration);
            m_Aim = Mathf.MoveTowards(m_Aim, IsAiming ? 1f : 0f, dt / aimDuration);
            float raise = Mathf.SmoothStep(0f, 1f, m_Raise);
            float aim = Mathf.SmoothStep(0f, 1f, m_Aim);

            Vector3 position = Vector3.Lerp(carryPosition, aimPosition, aim);
            Quaternion rotation = Quaternion.Slerp(Quaternion.Euler(carryAngles), Quaternion.Euler(aimAngles), aim);
            m_ModelAnchor.localPosition = Vector3.Lerp(hiddenPosition, position, raise);
            m_ModelAnchor.localRotation = Quaternion.Slerp(Quaternion.Euler(hiddenAngles), rotation, raise);
            m_ModelAnchor.gameObject.SetActive(m_Raise > 0f);
            m_View.fieldOfView = Mathf.Lerp(m_Player.GameplayFieldOfView, viewfinderFov, aim);
            m_Notification.SetViewfinder(!blocked ? aim : 0f);
        }

        public bool TryTakePhoto()
        {
            if (m_View == null || !isActiveAndEnabled || !IsEquipped || FirstPersonController.InputBlocked
                || m_Journal.InputConsumedThisFrame || Time.unscaledTime < m_NextShot)
                return false;

            m_NextShot = Time.unscaledTime + cooldown;
            if (!capture.TakePhoto(m_View, m_Player.transform, m_Renderers, m_Manager))
            {
                m_Notification.ShowCaptureError();
                return false;
            }

            if (audioSource != null && shutterClip != null)
                audioSource.PlayOneShot(shutterClip);
            m_Notification.ShowFlash();
            return true;
        }

        void OnDisable()
        {
            if (m_View == null)
                return;
            m_View.fieldOfView = m_Player.GameplayFieldOfView;
            m_ModelAnchor.gameObject.SetActive(false);
            m_Notification.SetViewfinder(0f);
        }

        void OnDestroy()
        {
            if (m_ModelAnchor != null)
                Destroy(m_ModelAnchor.gameObject);
        }
    }
}

using UnityEngine;

namespace SilentHall.Gameplay
{
    /// <summary>
    /// First-person walking, mouse look and jump on top of a CharacterController.
    /// Uses the legacy Input Manager axes (Horizontal/Vertical/Jump/Mouse X/Mouse Y) and the
    /// mouse sensitivity stored by the main menu (MenuSettings.MouseSensitivity).
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class FirstPersonController : MonoBehaviour
    {
        [Header("References")]
        public Transform cameraPivot;

        [Header("Movement")]
        public float walkSpeed = 2.9f;
        public float acceleration = 14f;
        public float airControl = 0.35f;
        public float jumpHeight = 0.85f;
        public float gravity = -19f;

        [Header("Look")]
        public float lookSensitivity = 2.2f;
        public float maxPitch = 84f;

        [Header("Head bob")]
        public float bobAmplitude = 0.028f;
        public float bobFrequency = 1.75f;

        static int s_BlockCount;

        /// <summary>True while a UI (note, pause) takes over the input.</summary>
        public static bool InputBlocked => s_BlockCount > 0;

        public static void PushBlock() { s_BlockCount++; }
        public static void PopBlock() { s_BlockCount = Mathf.Max(0, s_BlockCount - 1); }

        public bool IsGrounded { get; private set; }
        public float HorizontalSpeed { get; private set; }

        CharacterController m_Controller;
        Vector3 m_Velocity;
        float m_Yaw, m_Pitch;
        float m_BobPhase;
        Vector3 m_CameraRest;

        void Awake()
        {
            s_BlockCount = 0;
            m_Controller = GetComponent<CharacterController>();
            if (cameraPivot == null && Camera.main != null)
                cameraPivot = Camera.main.transform;
            m_CameraRest = cameraPivot != null ? cameraPivot.localPosition : Vector3.zero;
            m_Yaw = transform.eulerAngles.y;
        }

        void OnEnable()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;

            bool blocked = InputBlocked;

            if (!blocked)
            {
                float sens = lookSensitivity * Mathf.Max(0.05f, MenuSettings.MouseSensitivity);
                m_Yaw += Input.GetAxis("Mouse X") * sens;
                m_Pitch -= Input.GetAxis("Mouse Y") * sens;
                m_Pitch = Mathf.Clamp(m_Pitch, -maxPitch, maxPitch);
            }
            transform.rotation = Quaternion.Euler(0f, m_Yaw, 0f);
            if (cameraPivot != null)
                cameraPivot.localRotation = Quaternion.Euler(m_Pitch, 0f, 0f);

            Vector2 input = Vector2.zero;
            if (!blocked)
            {
                input = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
                if (input.sqrMagnitude > 1f)
                    input.Normalize();
            }

            IsGrounded = m_Controller.isGrounded;
            Vector3 wish = (transform.right * input.x + transform.forward * input.y) * walkSpeed;
            Vector3 horizontal = new Vector3(m_Velocity.x, 0f, m_Velocity.z);
            float accel = IsGrounded ? acceleration : acceleration * airControl;
            horizontal = Vector3.MoveTowards(horizontal, wish, accel * dt);
            m_Velocity.x = horizontal.x;
            m_Velocity.z = horizontal.z;

            if (IsGrounded && m_Velocity.y < 0f)
                m_Velocity.y = -2f;

            if (IsGrounded && !blocked && Input.GetButtonDown("Jump"))
                m_Velocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);

            m_Velocity.y += gravity * dt;
            CollisionFlags flags = m_Controller.Move(m_Velocity * dt);
            if ((flags & CollisionFlags.Above) != 0 && m_Velocity.y > 0f)
                m_Velocity.y = 0f;

            Vector3 real = m_Controller.velocity;
            HorizontalSpeed = new Vector2(real.x, real.z).magnitude;
            UpdateHeadBob(dt);
        }

        void UpdateHeadBob(float dt)
        {
            if (cameraPivot == null)
                return;
            float speed01 = IsGrounded ? Mathf.Clamp01(HorizontalSpeed / Mathf.Max(0.01f, walkSpeed)) : 0f;
            if (speed01 > 0.05f)
                m_BobPhase += dt * bobFrequency * Mathf.PI * 2f * Mathf.Lerp(0.6f, 1f, speed01);
            Vector3 target = m_CameraRest + new Vector3(
                Mathf.Cos(m_BobPhase * 0.5f) * bobAmplitude * 0.6f * speed01,
                Mathf.Sin(m_BobPhase) * bobAmplitude * speed01, 0f);
            cameraPivot.localPosition = Vector3.Lerp(cameraPivot.localPosition, target, 1f - Mathf.Exp(-12f * dt));
        }

        /// <summary>Teleport helper used by the spawn logic (CharacterController must be disabled to move).</summary>
        public void Teleport(Vector3 position, float yaw)
        {
            m_Controller.enabled = false;
            transform.position = position;
            m_Yaw = yaw;
            m_Pitch = 0f;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            m_Velocity = Vector3.zero;
            m_Controller.enabled = true;
        }
    }
}

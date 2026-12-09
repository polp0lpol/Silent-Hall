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
        public float runSpeed = 5f;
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

        public float runBobAmplitudeMultiplier = 1.6f;
        public float runBobFrequencyMultiplier = 1.45f;

        public float walkRoll = 0.5f;
        public float runRoll = 1.6f;

        public float walkPitch = 0.3f;
        public float runPitch = 0.8f;

        public float bobSmoothness = 6f;
        public float bobReturnSmoothness = 4.5f;

        [Header("Sprint FOV")]
        public float sprintFovIncrease = 4f;

        static int s_BlockCount;

        /// <summary>True while a UI (note, pause) takes over the input.</summary>
        public static bool InputBlocked => s_BlockCount > 0;

        public static void PushBlock() { s_BlockCount++; }
        public static void PopBlock() { s_BlockCount = Mathf.Max(0, s_BlockCount - 1); }

        public bool IsGrounded { get; private set; }
        public float HorizontalSpeed { get; private set; }
        public float GameplayFieldOfView => m_BaseFov + sprintFovIncrease * m_BobRunBlend;

        CharacterController m_Controller;
        Vector3 m_Velocity;
        float m_Yaw, m_Pitch;
        float m_BobPhase;
        Vector3 m_CameraRest;
        float m_BobWeight;
        float m_BobRunBlend;

        Camera m_ViewCamera;
        float m_BaseFov;

        void Awake()
        {
            s_BlockCount = 0;
            m_Controller = GetComponent<CharacterController>();
            if (cameraPivot == null && Camera.main != null)
                cameraPivot = Camera.main.transform;
            m_CameraRest = cameraPivot != null ? cameraPivot.localPosition : Vector3.zero;
            m_Yaw = transform.eulerAngles.y;
            if (cameraPivot != null)
                m_ViewCamera = cameraPivot.GetComponentInChildren<Camera>();

            if (m_ViewCamera != null)
                m_BaseFov = m_ViewCamera.fieldOfView;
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
            bool isRunning = !blocked && Input.GetKey(KeyCode.LeftShift);
            float speed = isRunning ? runSpeed : walkSpeed;
            Vector3 wish = (transform.right * input.x + transform.forward * input.y) * speed;
            Vector3 horizontal = new Vector3(m_Velocity.x, 0f, m_Velocity.z);
            float accel = IsGrounded ? acceleration : acceleration * airControl;
            horizontal = blocked ? Vector3.zero : Vector3.MoveTowards(horizontal, wish, accel * dt);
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

            float speed01 = Mathf.Clamp01(
                HorizontalSpeed / Mathf.Max(0.01f, walkSpeed));

            float targetWeight = IsGrounded ? speed01 : 0f;

            float targetRunBlend = Mathf.InverseLerp(
                walkSpeed, runSpeed, HorizontalSpeed);

            // Smooth acceleration and return
            float smooth = 1f - Mathf.Exp(-bobSmoothness * dt);
            float returnSmooth = 1f - Mathf.Exp(-bobReturnSmoothness * dt);

            m_BobWeight = Mathf.Lerp(
                m_BobWeight,
                targetWeight,
                targetWeight < m_BobWeight ? returnSmooth : smooth);

            m_BobRunBlend = Mathf.Lerp(
                m_BobRunBlend,
                targetRunBlend,
                targetRunBlend < m_BobRunBlend ? returnSmooth : smooth);

            float amplitude = bobAmplitude * Mathf.Lerp(
                1f, runBobAmplitudeMultiplier, m_BobRunBlend);

            float frequency = bobFrequency * Mathf.Lerp(
                1f, runBobFrequencyMultiplier, m_BobRunBlend);

            if (m_BobWeight > 0.01f)
            {
                m_BobPhase += dt * frequency * Mathf.PI * 2f
                    * Mathf.Lerp(0.6f, 1f, speed01);
            }

            float phase = m_BobPhase;
            float stride = phase * 0.5f;

            // Camera position
            float side = Mathf.Sin(stride) * amplitude * 0.85f;

            float vertical = (
                Mathf.Sin(phase) * 0.8f +
                Mathf.Sin(phase * 2f) * 0.2f
            ) * amplitude;

            float forward = Mathf.Cos(phase) * amplitude * 0.4f;

            Vector3 offset = new Vector3(side, vertical, forward);

            cameraPivot.localPosition =
                m_CameraRest + offset * m_BobWeight;

            // Camera rotation
            float roll = -Mathf.Sin(stride) *
                Mathf.Lerp(walkRoll, runRoll, m_BobRunBlend);

            float pitch = Mathf.Cos(phase) *
                Mathf.Lerp(walkPitch, runPitch, m_BobRunBlend);

            float yaw = Mathf.Cos(stride) *
                Mathf.Lerp(0.1f, 0.2f, m_BobRunBlend);

            Quaternion lookRotation = Quaternion.Euler(m_Pitch, 0f, 0f);

            Quaternion bobRotation = Quaternion.Euler(
                pitch * m_BobWeight,
                yaw * m_BobWeight,
                roll * m_BobWeight);

            cameraPivot.localRotation = lookRotation * bobRotation;

            // Dynamic sprint FOV
            if (m_ViewCamera != null)
            {
                m_ViewCamera.fieldOfView = GameplayFieldOfView;
            }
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

using UnityEngine;

namespace StrangeTheory
{
    /// <summary>
    /// Simple first-person controller for the Strange Theory prototype.
    ///
    /// Controls:
    ///   WASD / Arrow keys ........ move
    ///   Mouse .................... look around (click the game view to lock the cursor)
    ///   Shift .................... sprint
    ///   Space .................... jump
    ///   Esc ...................... free the cursor
    ///
    /// Uses the classic (legacy) UnityEngine.Input API on purpose, so no
    /// Input System package needs to be installed. The scene builder
    /// (Tools > Strange Theory > Build Main Scene) sets the project to
    /// legacy input and / or the shipped ProjectSettings already does.
    ///
    /// Structure expected by the builder:
    ///   Player (this script + CharacterController)
    ///     └─ Main Camera (assigned to <see cref="cameraHolder"/>)
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class FirstPersonController : MonoBehaviour
    {
        [Header("Movement")]
        public float walkSpeed = 4f;
        public float sprintSpeed = 7f;

        [Header("Look")]
        public float mouseSensitivity = 2f;
        public float pitchLimit = 80f;

        [Header("Jump & Gravity")]
        public float jumpForce = 5f;
        public float gravity = -20f;

        [Header("Camera")]
        public Transform cameraHolder;

        [Header("Cutscene")]
        [Tooltip("Disabled by CutsceneController during the intro fade and the entrance cutscene.")]
        public bool controlEnabled = true;

        private CharacterController characterController;
        private float pitch;
        private float verticalVelocity;

        private void Awake()
        {
            characterController = GetComponent<CharacterController>();

            if (cameraHolder == null)
            {
                Camera mainCamera = Camera.main;
                if (mainCamera != null)
                {
                    cameraHolder = mainCamera.transform;
                }
            }

            LockCursor();

            // If this scene was saved before cutscene support existed, it
            // has no CutsceneController/fade/trigger objects at all — in
            // that case install the cutscene rig at runtime so pressing
            // Play still shows the fade-in and entrance cutscene.
            CutsceneController.EnsureInstalled(this);
        }

        private void Start()
        {
            // Lock again on Start: in some editor setups Awake is too early.
            LockCursor();

            Debug.Log("[Strange Theory] Controls: WASD = move, Mouse = look, Shift = sprint, Space = jump, Esc = free cursor, Click = lock cursor again.");
        }

        private void Update()
        {
            if (!controlEnabled)
            {
                return;
            }

            HandleLook();
            HandleMovement();
        }

        /// <summary>
        /// Rebuilds the stored pitch from the camera's current local
        /// rotation. The cutscene rotates the camera directly; call this
        /// afterwards so mouse look resumes from the camera's new angle
        /// instead of snapping back to the old pitch.
        /// </summary>
        public void SyncLookFromCamera()
        {
            if (cameraHolder == null)
            {
                return;
            }

            float cameraPitch = cameraHolder.localEulerAngles.x;
            if (cameraPitch > 180f)
            {
                cameraPitch -= 360f;
            }
            pitch = Mathf.Clamp(cameraPitch, -pitchLimit, pitchLimit);
        }

        private void HandleLook()
        {
            if (Cursor.lockState != CursorLockMode.Locked)
            {
                if (Input.GetMouseButtonDown(0))
                {
                    LockCursor();
                }
                return;
            }

            float mouseX = Input.GetAxis("Mouse X") * mouseSensitivity;
            float mouseY = Input.GetAxis("Mouse Y") * mouseSensitivity;

            // Yaw on the player body...
            transform.Rotate(Vector3.up * mouseX);

            // ...pitch on the camera only, so movement stays on the ground plane.
            pitch = Mathf.Clamp(pitch - mouseY, -pitchLimit, pitchLimit);

            if (cameraHolder != null)
            {
                cameraHolder.localRotation = Quaternion.Euler(pitch, 0f, 0f);
            }
        }

        private void HandleMovement()
        {
            float horizontal = 0f;
            float vertical = 0f;

            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) vertical += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) vertical -= 1f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) horizontal -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) horizontal += 1f;

            bool sprinting = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            float speed = sprinting ? sprintSpeed : walkSpeed;

            Vector3 wishDirection = (transform.forward * vertical + transform.right * horizontal);
            if (wishDirection.sqrMagnitude > 1f)
            {
                wishDirection.Normalize();
            }

            if (characterController.isGrounded)
            {
                // Small downward stick force so we stay glued to slopes/stairs.
                if (verticalVelocity < 0f)
                {
                    verticalVelocity = -2f;
                }

                if (Input.GetKeyDown(KeyCode.Space))
                {
                    verticalVelocity = jumpForce;
                }
            }

            verticalVelocity += gravity * Time.deltaTime;

            Vector3 move = wishDirection * speed + Vector3.up * verticalVelocity;
            characterController.Move(move * Time.deltaTime);
        }

        public void LockCursor()
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        public void UnlockCursor()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void OnDisable()
        {
            UnlockCursor();
        }
    }
}

using UnityEngine;

/// <summary>
/// Simple first-person controller for "Strange Theory".
/// Attach this to a GameObject that has a CharacterController component.
/// The camera should be a CHILD of this GameObject (see SceneBuilder).
/// Uses the built-in legacy Input (no extra packages needed).
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class FirstPersonController : MonoBehaviour
{
    [Header("Movement")]
    public float moveSpeed = 4.5f;      // metres per second
    public float mouseSensitivity = 2f; // how fast the view turns
    public float jumpHeight = 1.2f;     // how high you can hop

    [Header("World")]
    public float gravity = -9.81f;      // Earth-like gravity

    private CharacterController controller;
    private Camera playerCamera;
    private float verticalVelocity;      // current up/down speed
    private float pitch;                 // up/down look angle

    void Awake()
    {
        controller = GetComponent<CharacterController>();
        // Find the camera that is a child of this player object.
        playerCamera = GetComponentInChildren<Camera>();
        if (playerCamera == null)
            playerCamera = Camera.main;
    }

    void Start()
    {
        // Lock the mouse so it doesn't leave the game window.
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    void Update()
    {
        // ---------- MOUSE LOOK ----------
        float mouseX = Input.GetAxis("Mouse X") * mouseSensitivity;
        float mouseY = Input.GetAxis("Mouse Y") * mouseSensitivity;

        // Turn the whole player left/right (yaw).
        transform.Rotate(Vector3.up * mouseX);

        // Look up/down (pitch) on the camera only, and clamp so we
        // can't flip upside down.
        pitch -= mouseY;
        pitch = Mathf.Clamp(pitch, -89f, 89f);
        if (playerCamera != null)
            playerCamera.transform.localEulerAngles = new Vector3(pitch, 0f, 0f);

        // ---------- MOVEMENT ----------
        float x = Input.GetAxis("Horizontal"); // A / D
        float z = Input.GetAxis("Vertical");   // W / S

        // Move relative to where we are facing (flat on the ground).
        Vector3 move = transform.right * x + transform.forward * z;
        move.y = 0f;
        move.Normalize();

        // ---------- GRAVITY ----------
        if (controller.isGrounded && verticalVelocity < 0f)
            verticalVelocity = -2f; // small stick-to-ground force

        if (Input.GetButtonDown("Jump") && controller.isGrounded)
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);

        verticalVelocity += gravity * Time.deltaTime;

        // Combine horizontal speed with vertical gravity, then move.
        Vector3 velocity = move * moveSpeed;
        velocity.y = verticalVelocity;
        controller.Move(velocity * Time.deltaTime);
    }

    // Tiny crosshair in the middle of the screen (no UI canvas needed).
    void OnGUI()
    {
        GUI.color = Color.white;
        float size = 4f;
        float cx = Screen.width / 2f;
        float cy = Screen.height / 2f;
        GUI.DrawTexture(new Rect(cx - size / 2f, cy - size / 2f, size, size), Texture2D.whiteTexture);
    }

    // Let the player free the mouse with Esc, then click back in to re-lock.
    void OnApplicationFocus(bool hasFocus)
    {
        if (hasFocus)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
        else
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }
}

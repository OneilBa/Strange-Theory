using UnityEngine;

[RequireComponent(typeof(CharacterController))]
public class FirstPersonController : MonoBehaviour
{
    [SerializeField] Transform cameraPivot;
    [SerializeField] float speed = 4f;
    [SerializeField] float mouseSensitivity = 2f;
    [SerializeField] float gravity = -20f;
    CharacterController controller;
    float pitch, verticalVelocity;

    void Awake() { controller = GetComponent<CharacterController>(); }
    void Start() { SetCursor(true); }
    void SetCursor(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape)) SetCursor(false);
        if (Input.GetMouseButtonDown(0) && Cursor.lockState != CursorLockMode.Locked) SetCursor(true);
        if (Cursor.lockState != CursorLockMode.Locked) return;
        transform.Rotate(0, Input.GetAxis("Mouse X") * mouseSensitivity, 0);
        pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * mouseSensitivity, -85f, 85f);
        if (cameraPivot) cameraPivot.localRotation = Quaternion.Euler(pitch, 0, 0);
        Vector3 move = Vector3.ClampMagnitude(transform.right * Input.GetAxisRaw("Horizontal") +
            transform.forward * Input.GetAxisRaw("Vertical"), 1f);
        if (controller.isGrounded && verticalVelocity < 0) verticalVelocity = -2f;
        verticalVelocity += gravity * Time.deltaTime;
        move = move * speed + Vector3.up * verticalVelocity;
        controller.Move(move * Time.deltaTime);
    }
}

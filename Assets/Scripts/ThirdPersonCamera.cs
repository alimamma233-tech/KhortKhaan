using UnityEngine;
using UnityEngine.InputSystem;

public class ThirdPersonCamera : MonoBehaviour
{
    [SerializeField] private Transform target;
    [SerializeField] private Vector3 shoulderOffset = new Vector3(0.65f, 1.6f, 0f);
    [SerializeField] private float distance = 7f;
    [SerializeField] private float height = 2.4f;
    [SerializeField] private float mouseSensitivity = 2f;
    [SerializeField] private float minPitch = -20f;
    [SerializeField] private float maxPitch = 65f;
    [SerializeField] private float minDistance = 1.2f;
    [SerializeField] private LayerMask obstacleMask = ~0;

    private float yaw;
    private float pitch = 18f;

    private void Start()
    {
        if (target == null)
        {
            PlayerMotor motor = FindAnyObjectByType<PlayerMotor>();
            if (motor != null) target = motor.transform;
        }
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
    }

    private void Update()
    {
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            bool unlocked = Cursor.lockState != CursorLockMode.Locked;
            Cursor.lockState = unlocked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !unlocked;
        }
        if (Mouse.current == null || Cursor.lockState != CursorLockMode.Locked) return;
        Vector2 look = Mouse.current.delta.ReadValue() * mouseSensitivity * 0.02f;
        yaw += look.x;
        pitch = Mathf.Clamp(pitch - look.y, minPitch, maxPitch);
    }

    private void LateUpdate()
    {
        if (target == null) return;
        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 pivot = target.position + shoulderOffset;
        Vector3 desired = pivot - rotation * Vector3.forward * distance + Vector3.up * height;
        Vector3 direction = desired - pivot;
        float desiredDistance = direction.magnitude;
        if (Physics.SphereCast(pivot, 0.18f, direction.normalized, out RaycastHit hit,
                Mathf.Max(desiredDistance, minDistance), obstacleMask, QueryTriggerInteraction.Ignore))
            desired = pivot + direction.normalized * Mathf.Clamp(hit.distance, minDistance, desiredDistance);
        transform.position = desired;
        transform.rotation = Quaternion.LookRotation(pivot - transform.position, Vector3.up);
    }
}

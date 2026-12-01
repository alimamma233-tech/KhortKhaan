using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// CharacterController movement (WASD / Arrows) + directional dash (Left Shift).
/// Walk and dash speed are both scaled by PlayerStats.speedMultiplier.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class PlayerMotor : MonoBehaviour
{
    [Header("Movement")]
    [SerializeField] private float baseMoveSpeed = 6f;
    [SerializeField] private float gravity = -25f;
    [Tooltip("Optional. Assign the camera to move relative to its yaw; leave empty for world-space axes.")]
    [SerializeField] private Transform moveReference;

    [Header("Dash")]
    [SerializeField] private float baseDashSpeed = 18f;
    [SerializeField] private float dashDuration = 0.18f;
    [SerializeField] private float dashCooldown = 0.9f;

    private CharacterController controller;
    private PlayerStats stats;

    private Vector3 lastMoveDirection;
    private Vector3 dashDirection;
    private float dashEndTime;
    private float nextDashTime;
    private float verticalVelocity;
    private Vector3 externalImpulse;
    private float externalImpulseDecay = 12f;

    private float SpeedMultiplier => stats != null ? Mathf.Max(0f, stats.speedMultiplier) : 1f; // speedMultiplier

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        stats = GetComponent<PlayerStats>();

        Vector3 flatForward = transform.forward;
        flatForward.y = 0f;
        lastMoveDirection = flatForward.sqrMagnitude > 0.001f ? flatForward.normalized : Vector3.forward;
    }

    private void Update()
    {
        Vector3 moveDirection = ReadMoveDirection();
        if (moveDirection.sqrMagnitude > 0.001f)
            lastMoveDirection = moveDirection.normalized;

        TryStartDash(moveDirection);

        Vector3 horizontal;
        if (Time.time < dashEndTime)
            horizontal = dashDirection * (baseDashSpeed * SpeedMultiplier);      // speedMultiplier
        else
            horizontal = moveDirection * (baseMoveSpeed * SpeedMultiplier);      // speedMultiplier

        if (externalImpulse.sqrMagnitude > 0.0001f)
        {
            horizontal += externalImpulse;
            externalImpulse = Vector3.Lerp(externalImpulse, Vector3.zero, 1f - Mathf.Exp(-externalImpulseDecay * Time.deltaTime));
        }

        if (controller.isGrounded && verticalVelocity < 0f)
            verticalVelocity = -2f;
        else
            verticalVelocity += gravity * Time.deltaTime;

        Vector3 velocity = horizontal;
        velocity.y = verticalVelocity;
        controller.Move(velocity * Time.deltaTime);
    }

    public void ApplyExternalImpulse(Vector3 impulse, float decayPerSecond = 12f)
    {
        externalImpulse += impulse;
        externalImpulseDecay = Mathf.Max(0f, decayPerSecond);
    }

    public void StartForcedDash(Vector3 direction, float speed, float duration)
    {
        Vector3 flatDirection = Vector3.ProjectOnPlane(direction, Vector3.up);
        dashDirection = flatDirection.sqrMagnitude > 0.001f ? flatDirection.normalized : lastMoveDirection;
        dashEndTime = Time.time + Mathf.Max(0.05f, duration);
        baseDashSpeed = Mathf.Max(baseDashSpeed, speed);
    }

    private void TryStartDash(Vector3 moveDirection)
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;

        if (keyboard.leftShiftKey.wasPressedThisFrame && Time.time >= nextDashTime)
        {
            dashDirection = moveDirection.sqrMagnitude > 0.001f ? moveDirection.normalized : lastMoveDirection;
            dashEndTime = Time.time + dashDuration;
            nextDashTime = Time.time + dashCooldown;
        }
    }

    private Vector3 ReadMoveDirection()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return Vector3.zero;

        Vector2 input = Vector2.zero;
        if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) input.y += 1f;
        if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) input.y -= 1f;
        if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) input.x += 1f;
        if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) input.x -= 1f;
        input = Vector2.ClampMagnitude(input, 1f);

        Vector3 forward = Vector3.forward;
        Vector3 right = Vector3.right;
        if (moveReference != null)
        {
            forward = Vector3.ProjectOnPlane(moveReference.forward, Vector3.up).normalized;
            right = Vector3.ProjectOnPlane(moveReference.right, Vector3.up).normalized;
        }

        return forward * input.y + right * input.x;
    }
}

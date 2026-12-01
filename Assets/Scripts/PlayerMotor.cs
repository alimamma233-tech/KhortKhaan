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
    [SerializeField, Min(0.1f)] private float jumpHeight = 1.6f;
    [Tooltip("Optional. Assign the camera to move relative to its yaw; leave empty for world-space axes.")]
    [SerializeField] private Transform moveReference;
    [SerializeField, Min(0f)] private float combatTurnSpeed = 1080f;
    [SerializeField, Min(1f)] private float fallbackAimDistance = 50f;

    [Header("Dash")]
    [SerializeField] private float baseDashSpeed = 18f;
    [SerializeField] private float dashDuration = 0.18f;
    [SerializeField] private float dashCooldown = 0.9f;

    private CharacterController controller;
    private PlayerStats stats;
    private ThirdPersonCamera aimCamera;

    private Vector3 lastMoveDirection;
    private Vector3 dashDirection;
    private float dashEndTime;
    private float dashCooldownRemaining;
    private float verticalVelocity;
    private Vector3 externalImpulse;
    private float externalImpulseDecay = 12f;
    private float combatStanceRemaining;

    private float SpeedMultiplier => stats != null ? Mathf.Max(0f, stats.speedMultiplier) : 1f; // speedMultiplier
    public Vector3 AimPoint => aimCamera != null
        ? aimCamera.AimPoint
        : transform.position + transform.forward * fallbackAimDistance;
    public Vector3 AimDirection => GetAimDirection(transform.position + Vector3.up);
    public bool IsCombatStanceActive => combatStanceRemaining > 0f || Time.time < dashEndTime;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        stats = GetComponent<PlayerStats>();
        Camera mainCamera = Camera.main;
        if (mainCamera != null)
            aimCamera = mainCamera.GetComponent<ThirdPersonCamera>();
        if (aimCamera == null)
            aimCamera = FindAnyObjectByType<ThirdPersonCamera>();
        if (moveReference == null && aimCamera != null)
            moveReference = aimCamera.transform;

        Vector3 flatForward = transform.forward;
        flatForward.y = 0f;
        lastMoveDirection = flatForward.sqrMagnitude > 0.001f ? flatForward.normalized : Vector3.forward;
    }

    private void Update()
    {
        if (stats != null && !stats.IsRunActive)
        {
            externalImpulse = Vector3.zero;
            dashEndTime = 0f;
            verticalVelocity = 0f;
            return;
        }

        combatStanceRemaining = Mathf.Max(0f, combatStanceRemaining - Time.unscaledDeltaTime);
        dashCooldownRemaining = Mathf.Max(0f, dashCooldownRemaining - Time.unscaledDeltaTime);
        Vector3 moveDirection = ReadMoveDirection();
        if (moveDirection.sqrMagnitude > 0.001f)
            lastMoveDirection = moveDirection.normalized;

        TryStartDash(moveDirection);
        if (IsCombatStanceActive)
            RotateTowardAim(Time.deltaTime);

        Keyboard keyboard = Keyboard.current;
        bool jumpPressed = keyboard != null && keyboard.spaceKey.wasPressedThisFrame;
        bool grounded = controller.isGrounded;
        if (jumpPressed && grounded)
            verticalVelocity = Mathf.Sqrt(jumpHeight * -2f * gravity);
        else if (grounded && verticalVelocity < 0f)
            verticalVelocity = -2f;
        else
            verticalVelocity += gravity * Time.deltaTime;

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

        Vector3 velocity = horizontal;
        velocity.y = verticalVelocity;
        controller.Move(velocity * Time.deltaTime);
    }

    public void ApplyExternalImpulse(Vector3 impulse, float decayPerSecond = 12f)
    {
        externalImpulse += impulse;
        externalImpulseDecay = Mathf.Max(0f, decayPerSecond);
    }

    public Vector3 GetAimDirection(Vector3 origin)
    {
        if (aimCamera != null)
            return aimCamera.GetAimDirection(origin);

        Vector3 direction = AimPoint - origin;
        return direction.sqrMagnitude > 0.0001f ? direction.normalized : transform.forward;
    }

    public void BeginCombatStance(float duration)
    {
        combatStanceRemaining = Mathf.Max(combatStanceRemaining, Mathf.Max(0f, duration));
    }

    public void FaceCombatDirection(Vector3 direction)
    {
        Vector3 flatDirection = Vector3.ProjectOnPlane(direction, Vector3.up);
        if (flatDirection.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.LookRotation(flatDirection.normalized, Vector3.up);
    }

    public void StartForcedDash(Vector3 direction, float speed, float duration)
    {
        Vector3 flatDirection = Vector3.ProjectOnPlane(direction, Vector3.up);
        dashDirection = flatDirection.sqrMagnitude > 0.001f ? flatDirection.normalized : lastMoveDirection;
        dashEndTime = Time.time + Mathf.Max(0.05f, duration);
        baseDashSpeed = Mathf.Max(baseDashSpeed, speed);
        BeginCombatStance(duration + 0.2f);
    }

    private void TryStartDash(Vector3 moveDirection)
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;

        if (keyboard.leftShiftKey.wasPressedThisFrame && dashCooldownRemaining <= 0f)
        {
            Vector3 aimDirection = Vector3.ProjectOnPlane(
                GetAimDirection(transform.position + Vector3.up), Vector3.up);
            dashDirection = aimDirection.sqrMagnitude > 0.001f
                ? aimDirection.normalized
                : moveDirection.sqrMagnitude > 0.001f ? moveDirection.normalized : lastMoveDirection;
            dashEndTime = Time.time + dashDuration;
            dashCooldownRemaining = Mathf.Max(0f, dashCooldown);
            BeginCombatStance(dashDuration + 0.2f);
        }
    }

    private void RotateTowardAim(float deltaTime)
    {
        Vector3 aimDirection = Vector3.ProjectOnPlane(
            GetAimDirection(transform.position + Vector3.up), Vector3.up);
        if (aimDirection.sqrMagnitude < 0.001f) return;

        Quaternion targetRotation = Quaternion.LookRotation(aimDirection.normalized, Vector3.up);
        transform.rotation = Quaternion.RotateTowards(
            transform.rotation, targetRotation, combatTurnSpeed * deltaTime);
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

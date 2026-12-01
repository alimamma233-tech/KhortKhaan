using UnityEngine;
using UnityEngine.InputSystem;

public class ThirdPersonCamera : MonoBehaviour
{
    private const float DamageJoltDuration = 0.22f;

    [SerializeField] private Transform target;
    [SerializeField] private Vector3 shoulderOffset = new Vector3(0.65f, 1.6f, 0f);
    [SerializeField] private Vector3 combatShoulderOffset = new Vector3(0.5f, 1.55f, 0f);
    [SerializeField] private float distance = 7f;
    [SerializeField] private float height = 2.4f;
    [SerializeField] private float mouseSensitivity = 2f;
    [SerializeField] private float minPitch = -20f;
    [SerializeField] private float maxPitch = 65f;
    [SerializeField] private float minDistance = 1.2f;
    [SerializeField] private LayerMask obstacleMask = ~0;
    [SerializeField] private LayerMask aimMask = ~0;
    [SerializeField, Min(1f)] private float aimDistance = 100f;
    [SerializeField, Min(0.1f)] private float stanceBlendSpeed = 8f;

    private readonly RaycastHit[] aimHits = new RaycastHit[32];
    private Camera viewCamera;
    private PlayerMotor playerMotor;
    private PlayerStats playerStats;
    private float yaw;
    private float pitch = 18f;
    private float stanceBlend;
    private Vector3 combatPunchOffset;
    private float damageJoltRemaining;
    private float damageJoltStrength;

    public Vector3 AimPoint { get; private set; }
    public Vector3 AimDirection { get; private set; }
    public Ray AimRay { get; private set; }
    public EnemyTarget AimTarget { get; private set; }
    public bool IsCombatStanceActive => playerMotor != null && playerMotor.IsCombatStanceActive;
    public float MouseSensitivity
    {
        get => mouseSensitivity;
        set => mouseSensitivity = Mathf.Clamp(value, 0.1f, 10f);
    }

    public void SetCombatPunchOffset(Vector3 offset)
    {
        combatPunchOffset = offset;
    }

    private void Awake()
    {
        viewCamera = GetComponent<Camera>();
    }

    private void Start()
    {
        if (target == null)
        {
            PlayerMotor motor = FindAnyObjectByType<PlayerMotor>();
            if (motor != null) target = motor.transform;
        }
        if (target != null)
        {
            playerMotor = target.GetComponent<PlayerMotor>();
            playerStats = target.GetComponent<PlayerStats>();
            if (playerStats == null)
                playerStats = target.GetComponentInChildren<PlayerStats>();
        }

        AimPoint = transform.position + transform.forward * aimDistance;
        AimRay = viewCamera != null
            ? viewCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f))
            : new Ray(transform.position, transform.forward);
        AimDirection = target != null
            ? GetAimDirection(target.position + Vector3.up)
            : transform.forward;
        if (playerStats != null)
        {
            playerStats.OnDamageTaken += HandlePlayerDamage;
            playerStats.OnRunStarted += HandleRunStarted;
        }
        SetCursorLocked(playerStats == null || playerStats.IsRunActive);
    }

    private void Update()
    {
        bool runCanControlCursor = playerStats == null || playerStats.IsRunActive;
        if (runCanControlCursor && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
        {
            bool unlocked = Cursor.lockState != CursorLockMode.Locked;
            SetCursorLocked(unlocked);
        }
        if (Mouse.current == null || Cursor.lockState != CursorLockMode.Locked) return;
        Vector2 look = Mouse.current.delta.ReadValue() * mouseSensitivity * 0.02f;
        yaw += look.x;
        pitch = Mathf.Clamp(pitch - look.y, minPitch, maxPitch);
    }

    private void LateUpdate()
    {
        if (target == null) return;
        if (playerMotor == null)
            playerMotor = target.GetComponent<PlayerMotor>();

        stanceBlend = Mathf.MoveTowards(
            stanceBlend,
            IsCombatStanceActive ? 1f : 0f,
            stanceBlendSpeed * Time.unscaledDeltaTime);
        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
        Vector3 activeShoulderOffset = Vector3.Lerp(shoulderOffset, combatShoulderOffset, stanceBlend);
        Vector3 pivot = target.position + activeShoulderOffset;
        Vector3 desired = pivot - rotation * Vector3.forward * distance + Vector3.up * height;
        Vector3 direction = desired - pivot;
        float desiredDistance = direction.magnitude;
        if (Physics.SphereCast(pivot, 0.18f, direction.normalized, out RaycastHit hit,
                Mathf.Max(desiredDistance, minDistance), obstacleMask, QueryTriggerInteraction.Ignore))
            desired = pivot + direction.normalized * Mathf.Clamp(hit.distance, minDistance, desiredDistance);
        Quaternion cameraRotation = Quaternion.LookRotation(pivot - desired, Vector3.up);
        Vector3 damageJolt = UpdateDamageJolt();
        transform.position = desired + cameraRotation * (combatPunchOffset + damageJolt);
        transform.rotation = cameraRotation;
        ResolveAimPoint();
    }

    public void SetCursorLocked(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }

    private Vector3 UpdateDamageJolt()
    {
        if (damageJoltRemaining <= 0f)
            return Vector3.zero;

        damageJoltRemaining = Mathf.Max(0f, damageJoltRemaining - Time.unscaledDeltaTime);
        float envelope = damageJoltRemaining / DamageJoltDuration;
        float wave = Time.unscaledTime * 62f;
        return new Vector3(
            Mathf.Sin(wave) * damageJoltStrength,
            Mathf.Cos(wave * 1.37f) * damageJoltStrength * 0.55f,
            Mathf.Sin(wave * 0.73f) * damageJoltStrength * 0.35f) * envelope;
    }

    private void HandlePlayerDamage(float amount)
    {
        damageJoltRemaining = DamageJoltDuration;
        damageJoltStrength = Mathf.Lerp(0.08f, 0.36f, Mathf.Clamp01(amount / 24f));
    }

    private void HandleRunStarted()
    {
        SetCursorLocked(true);
    }

    private void OnDestroy()
    {
        if (playerStats != null)
        {
            playerStats.OnDamageTaken -= HandlePlayerDamage;
            playerStats.OnRunStarted -= HandleRunStarted;
        }
    }

    public Vector3 GetAimDirection(Vector3 origin)
    {
        Vector3 direction = AimPoint - origin;
        return direction.sqrMagnitude > 0.0001f ? direction.normalized : transform.forward;
    }

    private void ResolveAimPoint()
    {
        if (viewCamera == null)
            viewCamera = GetComponent<Camera>();
        if (viewCamera == null)
        {
            AimRay = new Ray(transform.position, transform.forward);
            AimPoint = transform.position + transform.forward * aimDistance;
            AimTarget = null;
        }
        else
        {
            Ray ray = viewCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            AimRay = ray;
            int hitCount = Physics.RaycastNonAlloc(
                ray, aimHits, aimDistance, aimMask, QueryTriggerInteraction.Ignore);
            float nearestDistance = aimDistance;
            AimTarget = null;

            for (int i = 0; i < hitCount; i++)
            {
                Transform hitTransform = aimHits[i].transform;
                if (hitTransform == null || IsTargetCollider(hitTransform)) continue;
                if (aimHits[i].distance < nearestDistance)
                {
                    nearestDistance = aimHits[i].distance;
                    AimTarget = hitTransform.GetComponentInParent<EnemyTarget>();
                }
            }

            AimPoint = ray.GetPoint(nearestDistance);
        }

        Vector3 origin = target != null ? target.position + Vector3.up : transform.position;
        AimDirection = GetAimDirection(origin);
    }

    private bool IsTargetCollider(Transform hitTransform)
    {
        return target != null && (hitTransform == target || hitTransform.IsChildOf(target));
    }
}

using UnityEngine;
using UnityEngine.InputSystem;

public class ThirdPersonCamera : MonoBehaviour
{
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
    private float yaw;
    private float pitch = 18f;
    private float stanceBlend;
    private Vector3 combatPunchOffset;

    public Vector3 AimPoint { get; private set; }
    public Vector3 AimDirection { get; private set; }
    public Ray AimRay { get; private set; }
    public EnemyTarget AimTarget { get; private set; }
    public bool IsCombatStanceActive => playerMotor != null && playerMotor.IsCombatStanceActive;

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
            playerMotor = target.GetComponent<PlayerMotor>();

        AimPoint = transform.position + transform.forward * aimDistance;
        AimRay = viewCamera != null
            ? viewCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f))
            : new Ray(transform.position, transform.forward);
        AimDirection = target != null
            ? GetAimDirection(target.position + Vector3.up)
            : transform.forward;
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
        transform.position = desired + cameraRotation * combatPunchOffset;
        transform.rotation = cameraRotation;
        ResolveAimPoint();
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

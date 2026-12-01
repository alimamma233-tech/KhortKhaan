using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Enemy movement and melee, charger, or ranged-shooter attack behavior.
/// </summary>
public class EnemyChaser : MonoBehaviour
{
    public enum BehaviorMode
    {
        MeleeChaser,
        Charger,
        RangedShooter
    }

    [Header("Behavior")]
    [SerializeField] private BehaviorMode behaviorMode;

    [Header("Movement")]
    [SerializeField] private float moveSpeed = 3.5f;
    [SerializeField] private float turnSpeedDegPerSec = 540f;
    [SerializeField] private float stopDistance = 1.4f;

    [Header("Melee")]
    [SerializeField] private float attackRange = 1.8f;
    [SerializeField] private float attackDamage = 10f;
    [SerializeField] private float attackCooldown = 1.2f;
    [Tooltip("Grace period after spawning before the first hit can land.")]
    [SerializeField] private float firstAttackDelay = 0.6f;

    [Header("Attack Telegraph")]
    [SerializeField, Min(0.05f)] private float attackTelegraphDuration = 0.25f;
    [SerializeField] private Color attackTelegraphColor = new Color(1f, 0.72f, 0.08f, 1f);

    [Header("Charger")]
    [SerializeField, Min(1f)] private float chargeStartRange = 9f;
    [SerializeField, Min(1f)] private float chargeSpeed = 19f;
    [SerializeField, Min(1f)] private float chargeDistance = 11f;
    [SerializeField, Min(0.05f)] private float chargeTelegraphDuration = 0.65f;
    [SerializeField, Min(0f)] private float chargeDamage = 22f;
    [SerializeField, Min(0f)] private float chargeKnockback = 12f;
    [SerializeField, Min(0.05f)] private float chargeRecoveryDuration = 0.8f;
    [SerializeField] private Color chargeTelegraphColor = new Color(1f, 0.72f, 0.08f, 1f);

    [Header("Ranged Shooter")]
    [SerializeField, Min(1f)] private float preferredMinRange = 10f;
    [SerializeField, Min(1f)] private float preferredMaxRange = 16f;
    [SerializeField, Min(0.1f)] private float rangedMoveSpeed = 3.2f;
    [SerializeField, Min(0.05f)] private float shotTelegraphDuration = 0.55f;
    [SerializeField, Min(0.1f)] private float shotCooldown = 2.2f;
    [SerializeField, Min(0f)] private float projectileDamage = 12f;
    [SerializeField, Min(1f)] private float projectileSpeed = 24f;
    [SerializeField, Min(0.1f)] private float projectileLifetime = 3f;
    [SerializeField, Min(0.01f)] private float projectileRadius = 0.16f;
    [SerializeField, Min(0f)] private float projectileKnockback = 4f;
    [SerializeField] private Color shotTelegraphColor = new Color(0.4f, 0.2f, 1f, 1f);
    [SerializeField] private GameObject rangedWeaponModel;
    [SerializeField] private Transform rangedWeaponSocket;
    [SerializeField, Min(0.1f)] private float rangedWeaponDisplayLength = 0.85f;

    [Header("Enemy Gravity and Jump")]
    [SerializeField, Min(0.1f)] private float gravityAcceleration = 22f;
    [SerializeField, Min(0.1f)] private float obstacleJumpHeight = 1.2f;
    [SerializeField, Min(0f)] private float obstacleJumpCooldown = 1.8f;

    private static Transform playerTransform;
    private static PlayerStats playerStats;
    private static bool missingPlayerWarningLogged;
    private static bool missingWeaponWarningLogged;
    private static Material warningMaterial;
    private static int warningMaterialUsers;

    private float attackCooldownRemaining;
    private float playerSearchRemaining;
    private float telegraphRemaining;
    private bool isTelegraphing;
    private float staggerRemaining;
    private Vector3 knockbackVelocity;
    private float difficultySpeedScale = 1f;
    private float difficultyDamageScale = 1f;
    private EnemyTarget enemyTarget;
    private Color telegraphBaseColor;
    private float telegraphDuration;
    private Vector3 baseScale;
    private float verticalVelocity;
    private float jumpCooldownRemaining;
    private bool isGrounded;
    private Collider bodyCollider;
    private GameObject warningVisuals;
    private Transform rangedWeaponMuzzlePoint;
    private LineRenderer warningLine;
    private LineRenderer warningRing;
    private bool ownsWarningMaterialReference;
    private ChargePhase chargePhase;
    private Vector3 lockedChargeDirection;
    private float chargeRemainingDistance;
    private float chargeRecoveryRemaining;
    private Vector3 lockedShotDirection;
    private readonly List<EnemyProjectile> projectiles = new List<EnemyProjectile>();
    private readonly RaycastHit[] projectileHits = new RaycastHit[24];
    private readonly RaycastHit[] groundHits = new RaycastHit[16];
    private readonly RaycastHit[] obstacleHits = new RaycastHit[16];

    private enum ChargePhase
    {
        Approach,
        Telegraph,
        Charging,
        Recovery
    }

    private void Awake()
    {
        enemyTarget = GetComponent<EnemyTarget>();
        bodyCollider = GetComponent<Collider>();
        baseScale = transform.localScale;
        CreateWarningIndicators();
        if (behaviorMode == BehaviorMode.RangedShooter)
            CreateRangedWeapon();
    }

    private void Start()
    {
        if ((!TryAcquirePlayer() || playerStats == null) && !missingPlayerWarningLogged)
        {
            Debug.LogWarning(
                "EnemyChaser could not find a usable player. Add PlayerStats or PlayerMotor, or name the player GameObject 'Player' and attach PlayerStats.",
                this);
            missingPlayerWarningLogged = true;
        }
    }

    private void OnEnable()
    {
        attackCooldownRemaining = Mathf.Max(0f, firstAttackDelay);
    }

    private void Update()
    {
        jumpCooldownRemaining = Mathf.Max(0f, jumpCooldownRemaining - Time.deltaTime);

        if (enemyTarget != null && (enemyTarget.IsGrabbed || enemyTarget.IsThrown))
        {
            CancelAttackTelegraph();
            if (chargePhase == ChargePhase.Telegraph || chargePhase == ChargePhase.Charging)
                EnterChargeRecovery();
            return;
        }

        ApplyEnemyGravity(Time.deltaTime);
        if (playerTransform == null)
        {
            playerSearchRemaining -= Time.unscaledDeltaTime;
            if (playerSearchRemaining > 0f) return;
            if (!TryAcquirePlayer())
            {
                playerSearchRemaining = 0.5f;
                return;
            }
        }

        if (playerStats != null && !playerStats.IsRunActive)
        {
            CancelAttackTelegraph();
            return;
        }

        attackCooldownRemaining = Mathf.Max(0f, attackCooldownRemaining - Time.unscaledDeltaTime);
        if (knockbackVelocity.sqrMagnitude > 0.001f)
        {
            transform.position += knockbackVelocity * Time.deltaTime;
            knockbackVelocity = Vector3.Lerp(knockbackVelocity, Vector3.zero, 1f - Mathf.Exp(-9f * Time.deltaTime));
        }

        if (staggerRemaining > 0f)
        {
            staggerRemaining = Mathf.Max(0f, staggerRemaining - Time.unscaledDeltaTime);
            CancelAttackTelegraph();
            if (chargePhase == ChargePhase.Telegraph || chargePhase == ChargePhase.Charging)
                EnterChargeRecovery();
            return;
        }

        Vector3 toPlayer = playerTransform.position - transform.position;
        toPlayer.y = 0f;
        float distance = toPlayer.magnitude;

        switch (behaviorMode)
        {
            case BehaviorMode.Charger:
                UpdateCharger(toPlayer, distance);
                break;
            case BehaviorMode.RangedShooter:
                UpdateRangedShooter(toPlayer, distance);
                break;
            default:
                UpdateMeleeChaser(toPlayer, distance);
                break;
        }

        UpdateWarningIndicators();
    }

    private void UpdateMeleeChaser(Vector3 toPlayer, float distance)
    {
        if (distance > 0.001f)
        {
            Vector3 direction = toPlayer / distance;
            FaceDirection(direction);

            if (distance > stopDistance)
            {
                TryJumpOverObstacle(direction);
                float step = Mathf.Min(Mathf.Max(0f, moveSpeed * difficultySpeedScale) * Time.deltaTime, distance - stopDistance);
                transform.position += direction * step;
            }
        }

        if (isTelegraphing)
        {
            if (playerStats == null || distance > attackRange)
            {
                CancelAttackTelegraph();
                return;
            }

            telegraphRemaining -= Time.unscaledDeltaTime;
            if (telegraphRemaining <= 0f)
            {
                CancelAttackTelegraph();
                attackCooldownRemaining = Mathf.Max(0f, attackCooldown);
                playerStats.TakeDamage(attackDamage * difficultyDamageScale);
            }
            return;
        }

        if (playerStats != null && distance <= attackRange && attackCooldownRemaining <= 0f)
            BeginTelegraph(attackTelegraphColor, attackTelegraphDuration);
    }

    private void UpdateCharger(Vector3 toPlayer, float distance)
    {
        if (chargePhase == ChargePhase.Recovery)
        {
            chargeRecoveryRemaining = Mathf.Max(0f, chargeRecoveryRemaining - Time.unscaledDeltaTime);
            if (chargeRecoveryRemaining <= 0f)
                chargePhase = ChargePhase.Approach;
            return;
        }

        if (chargePhase == ChargePhase.Telegraph)
        {
            telegraphRemaining -= Time.unscaledDeltaTime;
            if (telegraphRemaining <= 0f)
            {
                CancelAttackTelegraph();
                chargePhase = ChargePhase.Charging;
                chargeRemainingDistance = chargeDistance;
            }
            return;
        }

        if (chargePhase == ChargePhase.Charging)
        {
            ExecuteChargeStep();
            return;
        }

        if (distance > 0.001f)
            FaceDirection(toPlayer / distance);

        if (distance > chargeStartRange)
        {
            MoveTowardPlayer(toPlayer, distance, stopDistance, moveSpeed);
            return;
        }

        if (attackCooldownRemaining <= 0f && distance > 0.001f)
        {
            lockedChargeDirection = toPlayer.normalized;
            chargePhase = ChargePhase.Telegraph;
            BeginTelegraph(chargeTelegraphColor, chargeTelegraphDuration);
        }
    }

    private void ExecuteChargeStep()
    {
        float step = Mathf.Min(chargeSpeed * difficultySpeedScale * Time.deltaTime, chargeRemainingDistance);
        if (step <= 0f)
        {
            EnterChargeRecovery();
            return;
        }

        Vector3 origin = transform.position + Vector3.up * 0.55f;
        int hitCount = Physics.SphereCastNonAlloc(
            origin,
            0.42f,
            lockedChargeDirection,
            projectileHits,
            step + 0.08f,
            ~0,
            QueryTriggerInteraction.Ignore);
        int nearestIndex = -1;
        float nearestDistance = step + 0.08f;
        for (int i = 0; i < hitCount; i++)
        {
            Transform hitTransform = projectileHits[i].transform;
            if (hitTransform == null || hitTransform == transform || hitTransform.IsChildOf(transform))
                continue;
            if (projectileHits[i].distance < nearestDistance)
            {
                nearestDistance = projectileHits[i].distance;
                nearestIndex = i;
            }
        }

        if (nearestIndex >= 0)
        {
            transform.position += lockedChargeDirection * Mathf.Max(0f, nearestDistance - 0.12f);
            Collider hitCollider = projectileHits[nearestIndex].collider;
            PlayerStats victim = hitCollider.GetComponentInParent<PlayerStats>();
            if (victim != null)
            {
                victim.TakeDamage(chargeDamage * difficultyDamageScale);
                PlayerMotor motor = victim.GetComponent<PlayerMotor>();
                if (motor != null)
                    motor.ApplyExternalImpulse(lockedChargeDirection * chargeKnockback, 10f);
            }
            else
            {
                EnemyTarget otherEnemy = hitCollider.GetComponentInParent<EnemyTarget>();
                if (otherEnemy != null && otherEnemy != enemyTarget)
                    otherEnemy.TakeImpactDamage(
                        chargeDamage,
                        null,
                        lockedChargeDirection,
                        chargeKnockback,
                        chargeRecoveryDuration);
            }

            EnterChargeRecovery();
            return;
        }

        transform.position += lockedChargeDirection * step;
        chargeRemainingDistance -= step;
        if (chargeRemainingDistance <= 0f)
            EnterChargeRecovery();
    }

    private void UpdateRangedShooter(Vector3 toPlayer, float distance)
    {
        if (distance > 0.001f)
            FaceDirection(toPlayer / distance);

        if (isTelegraphing)
        {
            telegraphRemaining -= Time.unscaledDeltaTime;
            if (telegraphRemaining <= 0f)
            {
                FireProjectile(lockedShotDirection);
                attackCooldownRemaining = Mathf.Max(0f, shotCooldown);
                CancelAttackTelegraph();
            }
            return;
        }

        if (distance > preferredMaxRange)
            MoveTowardPlayer(toPlayer, distance, preferredMaxRange, rangedMoveSpeed);
        else if (distance < preferredMinRange && distance > 0.001f)
            transform.position -= (toPlayer / distance) * (rangedMoveSpeed * difficultySpeedScale * Time.deltaTime);

        if (distance >= preferredMinRange && distance <= preferredMaxRange &&
            attackCooldownRemaining <= 0f)
        {
            Vector3 muzzle = rangedWeaponMuzzlePoint != null
                ? rangedWeaponMuzzlePoint.position
                : transform.position + Vector3.up * 0.45f;
            Vector3 aimPoint = playerTransform.position + Vector3.up * 0.45f;
            lockedShotDirection = (aimPoint - muzzle).sqrMagnitude > 0.001f
                ? (aimPoint - muzzle).normalized
                : transform.forward;
            BeginTelegraph(shotTelegraphColor, shotTelegraphDuration);
        }
    }

    private void MoveTowardPlayer(Vector3 toPlayer, float distance, float desiredDistance, float speed)
    {
        if (distance <= desiredDistance || distance <= 0.001f) return;
        TryJumpOverObstacle(toPlayer / distance);
        float step = Mathf.Min(speed * difficultySpeedScale * Time.deltaTime, distance - desiredDistance);
        transform.position += (toPlayer / distance) * step;
    }

    private void BeginTelegraph(Color color, float duration)
    {
        isTelegraphing = true;
        telegraphRemaining = Mathf.Max(0.05f, duration);
        telegraphDuration = telegraphRemaining;
        telegraphBaseColor = color;
    }

    private void EnterChargeRecovery()
    {
        CancelAttackTelegraph();
        chargePhase = ChargePhase.Recovery;
        chargeRecoveryRemaining = chargeRecoveryDuration;
        attackCooldownRemaining = Mathf.Max(attackCooldownRemaining, attackCooldown);
    }

    private void FireProjectile(Vector3 direction)
    {
        if (direction.sqrMagnitude < 0.001f) return;

        Vector3 muzzle = rangedWeaponMuzzlePoint != null
            ? rangedWeaponMuzzlePoint.position
            : transform.position + Vector3.up * 0.45f + direction.normalized * 0.55f;
        GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        visual.name = "Enemy Runic Projectile";
        visual.transform.position = muzzle;
        visual.transform.localScale = Vector3.one * projectileRadius * 2f;

        TrailRenderer trail = visual.AddComponent<TrailRenderer>();
        trail.time = 0.28f;
        trail.minVertexDistance = 0.04f;
        trail.startWidth = projectileRadius * 1.6f;
        trail.endWidth = 0.01f;

        EnemyProjectile projectile = visual.AddComponent<EnemyProjectile>();
        projectile.Initialize(
            this,
            direction,
            projectileSpeed,
            projectileDamage * difficultyDamageScale,
            projectileKnockback,
            projectileLifetime,
            projectileRadius,
            new Color(0.18f, 0.8f, 1f, 1f),
            trail);
        projectiles.Add(projectile);
    }

    private void CreateRangedWeapon()
    {
        if (rangedWeaponModel == null)
        {
            if (!missingWeaponWarningLogged)
            {
                Debug.LogError("RangedShooter requires a Rifle FBX model reference.", this);
                missingWeaponWarningLogged = true;
            }
            return;
        }

        if (rangedWeaponSocket == null)
        {
            GameObject socketObject = new GameObject("WeaponSocket");
            rangedWeaponSocket = socketObject.transform;
            rangedWeaponSocket.SetParent(transform, false);
            rangedWeaponSocket.localPosition = new Vector3(0f, 0.2f, 0.45f);
        }

        GunPackWeaponUtility.InstantiateWeapon(
            rangedWeaponModel,
            rangedWeaponSocket,
            rangedWeaponDisplayLength,
            out rangedWeaponMuzzlePoint,
            this);
    }

    private void OnDisable()
    {
        CancelAttackTelegraph();
        chargePhase = ChargePhase.Approach;
        DestroyProjectiles();
    }

    private void OnDestroy()
    {
        if (ownsWarningMaterialReference)
        {
            warningMaterialUsers = Mathf.Max(0, warningMaterialUsers - 1);
            if (warningMaterialUsers == 0 && warningMaterial != null)
            {
                Destroy(warningMaterial);
                warningMaterial = null;
            }
        }
    }

    public void ApplyDifficultyScale(float speedScale, float damageScale)
    {
        difficultySpeedScale = Mathf.Max(0.1f, speedScale);
        difficultyDamageScale = Mathf.Max(0.1f, damageScale);
    }

    public void ApplyKnockback(Vector3 direction, float speed, float staggerDuration)
    {
        Vector3 flatDirection = Vector3.ProjectOnPlane(direction, Vector3.up);
        if (flatDirection.sqrMagnitude > 0.001f)
            knockbackVelocity += flatDirection.normalized * Mathf.Max(0f, speed);
        staggerRemaining = Mathf.Max(staggerRemaining, Mathf.Max(0f, staggerDuration));
    }

    public void UnregisterProjectile(EnemyProjectile projectile)
    {
        projectiles.Remove(projectile);
    }

    private void DestroyProjectiles()
    {
        for (int i = 0; i < projectiles.Count; i++)
            if (projectiles[i] != null)
                Destroy(projectiles[i].gameObject);
        projectiles.Clear();
    }

    private void FaceDirection(Vector3 direction)
    {
        Quaternion target = Quaternion.LookRotation(direction, Vector3.up);
        transform.rotation = Quaternion.RotateTowards(
            transform.rotation, target, turnSpeedDegPerSec * Time.deltaTime);
    }

    private static bool TryAcquirePlayer()
    {
        if (playerTransform != null) return true;

        PlayerStats stats = FindAnyObjectByType<PlayerStats>();
        if (stats != null)
        {
            playerStats = stats;
            playerTransform = stats.transform;
            return true;
        }

        PlayerMotor motor = FindAnyObjectByType<PlayerMotor>();
        if (motor != null)
        {
            playerTransform = motor.transform;
            playerStats = motor.GetComponentInParent<PlayerStats>();
            if (playerStats == null)
                playerStats = motor.GetComponentInChildren<PlayerStats>();
            return true;
        }

        GameObject player = GameObject.Find("Player");
        if (player == null) return false;

        playerTransform = player.transform;
        playerStats = player.GetComponentInParent<PlayerStats>();
        if (playerStats == null)
            playerStats = player.GetComponentInChildren<PlayerStats>();

        return true;
    }

    private void CancelAttackTelegraph()
    {
        isTelegraphing = false;
        telegraphRemaining = 0f;
        if (warningVisuals != null)
            warningVisuals.SetActive(false);
        transform.localScale = baseScale;
    }

    private void CreateWarningIndicators()
    {
        warningVisuals = new GameObject("Attack Warning Indicators");
        warningVisuals.transform.SetParent(transform, false);
        warningVisuals.SetActive(false);

        if (warningMaterial == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                warningMaterial = new Material(shader)
                {
                    hideFlags = HideFlags.DontSave
                };
                warningMaterialUsers = 0;
            }
        }

        if (warningMaterial != null)
        {
            warningMaterialUsers++;
            ownsWarningMaterialReference = true;
        }

        warningLine = CreateWarningLine("Attack Warning Line", 2, false);
        warningRing = CreateWarningLine("Attack Warning Ring", 32, true);
    }

    private LineRenderer CreateWarningLine(string objectName, int pointCount, bool loop)
    {
        GameObject lineObject = new GameObject(objectName);
        lineObject.transform.SetParent(warningVisuals.transform, false);
        LineRenderer line = lineObject.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.loop = loop;
        line.positionCount = pointCount;
        line.numCapVertices = 2;
        line.numCornerVertices = 2;
        line.startWidth = 0.07f;
        line.endWidth = 0.035f;
        line.sharedMaterial = warningMaterial;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.enabled = false;
        return line;
    }

    private void UpdateWarningIndicators()
    {
        if (!isTelegraphing || warningVisuals == null)
            return;

        warningVisuals.SetActive(true);
        float progress = 1f - Mathf.Clamp01(telegraphRemaining / Mathf.Max(0.05f, telegraphDuration));
        float pulse = (Mathf.Sin(Time.unscaledTime * 18f) + 1f) * 0.5f;
        Vector3 stretchedScale = baseScale;
        stretchedScale.x *= 1f - 0.035f * progress;
        stretchedScale.z *= 1f - 0.035f * progress;
        stretchedScale.y *= 1f + 0.1f * progress + 0.025f * pulse;
        transform.localScale = stretchedScale;

        bool rangedWarning = behaviorMode == BehaviorMode.RangedShooter;
        Color warningColor = rangedWarning
            ? Color.Lerp(new Color(0.12f, 0.95f, 1f, 1f), telegraphBaseColor, pulse)
            : Color.Lerp(telegraphBaseColor, new Color(1f, 0.96f, 0.25f, 1f), pulse * 0.65f);

        Vector3 direction = chargePhase == ChargePhase.Telegraph
            ? lockedChargeDirection
            : rangedWarning
                ? Vector3.ProjectOnPlane(lockedShotDirection, Vector3.up)
                : playerTransform != null
                    ? Vector3.ProjectOnPlane(playerTransform.position - transform.position, Vector3.up)
                    : transform.forward;
        if (direction.sqrMagnitude < 0.001f)
            direction = transform.forward;
        direction.Normalize();

        float halfHeight = bodyCollider != null ? bodyCollider.bounds.extents.y : 0.5f;
        Vector3 groundOrigin = transform.position - Vector3.up * halfHeight + Vector3.up * 0.06f;
        float lineLength = chargePhase == ChargePhase.Telegraph
            ? chargeDistance
            : rangedWarning
                ? preferredMaxRange
                : Mathf.Max(attackRange, enemyTarget != null && enemyTarget.GrabResistance >= 1.75f
                    ? attackRange * 1.5f
                    : attackRange);

        warningLine.enabled = true;
        warningLine.startColor = warningColor;
        warningLine.endColor = new Color(warningColor.r, warningColor.g, warningColor.b, 0.2f);
        warningLine.SetPosition(0, groundOrigin);
        warningLine.SetPosition(1, groundOrigin + direction * lineLength);

        float ringRadius = chargePhase == ChargePhase.Telegraph
            ? 0.9f
            : rangedWarning
                ? 0.55f
                : enemyTarget != null && enemyTarget.GrabResistance >= 1.75f
                    ? attackRange
                    : 0.55f;
        warningRing.enabled = true;
        warningRing.startColor = warningColor;
        warningRing.endColor = new Color(warningColor.r, warningColor.g, warningColor.b, 0.3f);
        for (int i = 0; i < warningRing.positionCount; i++)
        {
            float angle = i / (float)warningRing.positionCount * Mathf.PI * 2f;
            warningRing.SetPosition(
                i,
                groundOrigin + new Vector3(Mathf.Cos(angle) * ringRadius, 0f, Mathf.Sin(angle) * ringRadius));
        }
    }

    private void ApplyEnemyGravity(float deltaTime)
    {
        if (deltaTime <= 0f)
            return;

        float halfHeight = bodyCollider != null ? bodyCollider.bounds.extents.y : 0.5f;
        bool groundFound = false;
        float nearestGround = halfHeight + 0.15f;
        Vector3 groundPoint = Vector3.zero;
        int hitCount = Physics.RaycastNonAlloc(
            transform.position + Vector3.up * 0.05f,
            Vector3.down,
            groundHits,
            halfHeight + 0.15f,
            ~0,
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < hitCount; i++)
        {
            Transform hitTransform = groundHits[i].transform;
            if (hitTransform == null || hitTransform == transform || hitTransform.IsChildOf(transform) ||
                hitTransform.GetComponentInParent<EnemyTarget>() != null ||
                hitTransform.GetComponentInParent<PlayerMotor>() != null)
                continue;
            if (groundHits[i].distance < nearestGround)
            {
                nearestGround = groundHits[i].distance;
                groundPoint = groundHits[i].point;
                groundFound = true;
            }
        }

        if (verticalVelocity <= 0f && groundFound)
        {
            Vector3 position = transform.position;
            position.y = groundPoint.y + halfHeight;
            transform.position = position;
            verticalVelocity = -2f;
            isGrounded = true;
            return;
        }

        isGrounded = false;
        verticalVelocity -= gravityAcceleration * deltaTime;
        transform.position += Vector3.up * verticalVelocity * deltaTime;
    }

    private void TryJumpOverObstacle(Vector3 direction)
    {
        if (!isGrounded || jumpCooldownRemaining > 0f || direction.sqrMagnitude < 0.001f)
            return;

        Vector3 flatDirection = Vector3.ProjectOnPlane(direction, Vector3.up).normalized;
        int hitCount = Physics.SphereCastNonAlloc(
            transform.position + Vector3.up * 0.25f,
            0.16f,
            flatDirection,
            obstacleHits,
            0.85f,
            ~0,
            QueryTriggerInteraction.Ignore);

        for (int i = 0; i < hitCount; i++)
        {
            Transform hitTransform = obstacleHits[i].transform;
            if (hitTransform == null || hitTransform == transform || hitTransform.IsChildOf(transform) ||
                hitTransform.GetComponentInParent<EnemyTarget>() != null ||
                hitTransform.GetComponentInParent<PlayerMotor>() != null)
                continue;

            verticalVelocity = Mathf.Sqrt(2f * gravityAcceleration * obstacleJumpHeight);
            jumpCooldownRemaining = obstacleJumpCooldown;
            isGrounded = false;
            return;
        }
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.72f, 0.08f, 1f);
        Gizmos.DrawWireSphere(transform.position, attackRange);
    }
}

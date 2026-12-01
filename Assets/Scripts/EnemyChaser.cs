using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Simple melee threat: walks toward the player on the horizontal plane and
/// deals contact damage on a cooldown. Independent of EnemyTarget (health/drops).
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
    [SerializeField] private Color attackTelegraphColor = new Color(1f, 0.12f, 0.08f, 1f);

    [Header("Charger")]
    [SerializeField, Min(1f)] private float chargeStartRange = 9f;
    [SerializeField, Min(1f)] private float chargeSpeed = 19f;
    [SerializeField, Min(1f)] private float chargeDistance = 11f;
    [SerializeField, Min(0.05f)] private float chargeTelegraphDuration = 0.65f;
    [SerializeField, Min(0f)] private float chargeDamage = 22f;
    [SerializeField, Min(0f)] private float chargeKnockback = 12f;
    [SerializeField, Min(0.05f)] private float chargeRecoveryDuration = 0.8f;
    [SerializeField] private Color chargeTelegraphColor = new Color(1f, 0.48f, 0.08f, 1f);

    [Header("Ranged Shooter")]
    [SerializeField, Min(1f)] private float preferredMinRange = 4.5f;
    [SerializeField, Min(1f)] private float preferredMaxRange = 9f;
    [SerializeField, Min(0.1f)] private float rangedMoveSpeed = 3.2f;
    [SerializeField, Min(0.05f)] private float shotTelegraphDuration = 0.55f;
    [SerializeField, Min(0.1f)] private float shotCooldown = 2.2f;
    [SerializeField, Min(0f)] private float projectileDamage = 12f;
    [SerializeField, Min(1f)] private float projectileSpeed = 17f;
    [SerializeField, Min(0.1f)] private float projectileLifetime = 3f;
    [SerializeField, Min(0.01f)] private float projectileRadius = 0.16f;
    [SerializeField, Min(0f)] private float projectileKnockback = 4f;
    [SerializeField] private Color shotTelegraphColor = new Color(0.2f, 0.75f, 1f, 1f);

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    private static Transform playerTransform;
    private static PlayerStats playerStats;
    private static bool missingPlayerWarningLogged;

    private float attackCooldownRemaining;
    private float playerSearchRemaining;
    private float telegraphRemaining;
    private bool isTelegraphing;
    private Renderer[] renderers;
    private int[] colorPropertyIds;
    private Color[] originalColors;
    private MaterialPropertyBlock propertyBlock;
    private float staggerRemaining;
    private Vector3 knockbackVelocity;
    private float difficultySpeedScale = 1f;
    private float difficultyDamageScale = 1f;
    private EnemyTarget enemyTarget;
    private Color currentTelegraphColor;
    private ChargePhase chargePhase;
    private Vector3 lockedChargeDirection;
    private float chargeRemainingDistance;
    private float chargeRecoveryRemaining;
    private Vector3 lockedShotDirection;
    private readonly List<EnemyProjectile> projectiles = new List<EnemyProjectile>();
    private readonly RaycastHit[] projectileHits = new RaycastHit[24];

    private enum ChargePhase
    {
        Approach,
        Telegraph,
        Charging,
        Recovery
    }

    private sealed class EnemyProjectile
    {
        public readonly GameObject Visual;
        public readonly Vector3 Direction;
        public readonly float Damage;
        public float Remaining;

        public EnemyProjectile(GameObject visual, Vector3 direction, float damage, float remaining)
        {
            Visual = visual;
            Direction = direction;
            Damage = damage;
            Remaining = remaining;
        }
    }

    private void Awake()
    {
        enemyTarget = GetComponent<EnemyTarget>();
        currentTelegraphColor = attackTelegraphColor;
        CacheRendererColors();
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
        attackCooldownRemaining = Mathf.Max(0f, attackCooldownRemaining - Time.unscaledDeltaTime);
        UpdateProjectiles(Time.deltaTime);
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

        if (knockbackVelocity.sqrMagnitude > 0.001f)
        {
            transform.position += knockbackVelocity * Time.deltaTime;
            knockbackVelocity = Vector3.Lerp(knockbackVelocity, Vector3.zero, 1f - Mathf.Exp(-9f * Time.deltaTime));
        }

        if (enemyTarget != null && (enemyTarget.IsGrabbed || enemyTarget.IsThrown))
        {
            CancelAttackTelegraph();
            if (chargePhase == ChargePhase.Telegraph || chargePhase == ChargePhase.Charging)
                EnterChargeRecovery();
            return;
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
    }

    private void UpdateMeleeChaser(Vector3 toPlayer, float distance)
    {
        if (distance > 0.001f)
        {
            Vector3 direction = toPlayer / distance;
            FaceDirection(direction);

            if (distance > stopDistance)
            {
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
        {
            isTelegraphing = true;
            telegraphRemaining = attackTelegraphDuration;
            currentTelegraphColor = attackTelegraphColor;
            ApplyTelegraphTint(1f);
        }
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
            Vector3 muzzle = transform.position + Vector3.up * 0.45f;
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
        float step = Mathf.Min(speed * difficultySpeedScale * Time.deltaTime, distance - desiredDistance);
        transform.position += (toPlayer / distance) * step;
    }

    private void BeginTelegraph(Color color, float duration)
    {
        isTelegraphing = true;
        telegraphRemaining = Mathf.Max(0.05f, duration);
        currentTelegraphColor = color;
        ApplyTelegraphTint(1f);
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

        Vector3 muzzle = transform.position + Vector3.up * 0.45f + direction.normalized * 0.55f;
        GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        visual.name = "Enemy Runic Projectile";
        visual.transform.position = muzzle;
        visual.transform.localScale = Vector3.one * projectileRadius * 2f;
        SphereCollider sphere = visual.GetComponent<SphereCollider>();
        if (sphere != null) sphere.enabled = false;

        Renderer projectileRenderer = visual.GetComponent<Renderer>();
        Material projectileMaterial = GetProjectileMaterial();
        if (projectileRenderer != null)
        {
            if (projectileMaterial != null)
                projectileRenderer.sharedMaterial = projectileMaterial;
            MaterialPropertyBlock block = new MaterialPropertyBlock();
            Color tint = new Color(0.15f, 0.72f, 1f, 1f);
            block.SetColor(BaseColorId, tint);
            block.SetColor(ColorId, tint);
            projectileRenderer.SetPropertyBlock(block);
        }

        TrailRenderer trail = visual.AddComponent<TrailRenderer>();
        trail.time = 0.28f;
        trail.minVertexDistance = 0.04f;
        trail.startWidth = projectileRadius * 1.6f;
        trail.endWidth = 0.01f;
        if (projectileMaterial != null)
            trail.sharedMaterial = projectileMaterial;

        projectiles.Add(new EnemyProjectile(
            visual,
            direction.normalized,
            projectileDamage * difficultyDamageScale,
            projectileLifetime));
    }

    private Material GetProjectileMaterial()
    {
        if (renderers == null) return null;
        foreach (Renderer targetRenderer in renderers)
        {
            if (targetRenderer == null) continue;
            Material[] materials = targetRenderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
                if (materials[i] != null)
                    return materials[i];
        }
        return null;
    }

    private void UpdateProjectiles(float deltaTime)
    {
        if (deltaTime <= 0f) return;

        for (int i = projectiles.Count - 1; i >= 0; i--)
        {
            EnemyProjectile projectile = projectiles[i];
            if (projectile.Visual == null)
            {
                projectiles.RemoveAt(i);
                continue;
            }

            float step = projectileSpeed * deltaTime;
            int hitCount = Physics.SphereCastNonAlloc(
                projectile.Visual.transform.position,
                projectileRadius,
                projectile.Direction,
                projectileHits,
                step,
                ~0,
                QueryTriggerInteraction.Ignore);
            int nearestIndex = -1;
            float nearestDistance = step;
            for (int hitIndex = 0; hitIndex < hitCount; hitIndex++)
            {
                Transform hitTransform = projectileHits[hitIndex].transform;
                if (hitTransform == null || hitTransform == transform || hitTransform.IsChildOf(transform))
                    continue;
                if (projectileHits[hitIndex].distance < nearestDistance)
                {
                    nearestDistance = projectileHits[hitIndex].distance;
                    nearestIndex = hitIndex;
                }
            }

            if (nearestIndex >= 0)
            {
                projectile.Visual.transform.position +=
                    projectile.Direction * Mathf.Max(0f, nearestDistance - 0.03f);
                ApplyProjectileImpact(projectile, projectileHits[nearestIndex].collider);
                Destroy(projectile.Visual);
                projectiles.RemoveAt(i);
                continue;
            }

            projectile.Visual.transform.position += projectile.Direction * step;
            projectile.Remaining -= deltaTime;
            if (projectile.Remaining <= 0f)
            {
                Destroy(projectile.Visual);
                projectiles.RemoveAt(i);
            }
        }
    }

    private void ApplyProjectileImpact(EnemyProjectile projectile, Collider hitCollider)
    {
        PlayerStats victim = hitCollider.GetComponentInParent<PlayerStats>();
        if (victim != null)
        {
            victim.TakeDamage(projectile.Damage);
            PlayerMotor motor = victim.GetComponent<PlayerMotor>();
            if (motor != null)
                motor.ApplyExternalImpulse(projectile.Direction * projectileKnockback, 8f);
            return;
        }

        EnemyTarget otherEnemy = hitCollider.GetComponentInParent<EnemyTarget>();
        if (otherEnemy != null && otherEnemy != enemyTarget)
            otherEnemy.TakeImpactDamage(
                projectile.Damage,
                null,
                projectile.Direction,
                projectileKnockback,
                0.2f);
    }

    private void OnDisable()
    {
        CancelAttackTelegraph();
        chargePhase = ChargePhase.Approach;
        DestroyProjectiles();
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

    private void DestroyProjectiles()
    {
        for (int i = 0; i < projectiles.Count; i++)
            if (projectiles[i].Visual != null)
                Destroy(projectiles[i].Visual);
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

    private void CacheRendererColors()
    {
        renderers = GetComponentsInChildren<Renderer>(true);
        colorPropertyIds = new int[renderers.Length];
        originalColors = new Color[renderers.Length];
        propertyBlock = new MaterialPropertyBlock();

        MaterialPropertyBlock block = new MaterialPropertyBlock();
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer targetRenderer = renderers[i];
            if (targetRenderer == null) continue;

            Material[] materials = targetRenderer.sharedMaterials;
            for (int materialIndex = 0; materialIndex < materials.Length; materialIndex++)
            {
                Material material = materials[materialIndex];
                if (material == null) continue;

                if (material.HasProperty(BaseColorId))
                {
                    colorPropertyIds[i] = BaseColorId;
                    originalColors[i] = material.GetColor(BaseColorId);
                    break;
                }

                if (material.HasProperty(ColorId))
                {
                    colorPropertyIds[i] = ColorId;
                    originalColors[i] = material.GetColor(ColorId);
                    break;
                }
            }

            if (colorPropertyIds[i] == 0) continue;

            block.Clear();
            targetRenderer.GetPropertyBlock(block);
            if (block.HasColor(colorPropertyIds[i]))
                originalColors[i] = block.GetColor(colorPropertyIds[i]);
        }
    }

    private void ApplyTelegraphTint(float blend)
    {
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer targetRenderer = renderers[i];
            if (targetRenderer == null || colorPropertyIds[i] == 0) continue;

            propertyBlock.Clear();
            targetRenderer.GetPropertyBlock(propertyBlock);
            propertyBlock.SetColor(
                colorPropertyIds[i],
                Color.Lerp(originalColors[i], currentTelegraphColor, Mathf.Clamp01(blend)));
            targetRenderer.SetPropertyBlock(propertyBlock);
        }
    }

    private void CancelAttackTelegraph()
    {
        if (!isTelegraphing) return;

        isTelegraphing = false;
        telegraphRemaining = 0f;
        ApplyTelegraphTint(0f);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, attackRange);
    }
}

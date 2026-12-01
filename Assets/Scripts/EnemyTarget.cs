using System.Collections.Generic;
using UnityEngine;

public class EnemyTarget : MonoBehaviour
{
    [Header("Enemy Stats")]
    public float maxHp = 60f;
    public int flatDamageRewardOnKill = 2;
    public float speedMultiplierRewardOnKill = 0.02f;
    public float maxHpRewardOnKill = 5f;

    [Header("Optional Physical Drop (Organ / Graft / Tech)")]
    public bool dropPlunderOrb;
    public GameObject plunderDropPrefab;

    [Header("Grab and Throw")]
    [SerializeField, Min(0.1f)] private float grabResistance = 1f;

    [Header("Damage Feedback")]
    [SerializeField, Min(0.01f)] private float damageFlashDuration = 0.1f;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private float _hp;
    private bool _dead;
    private float _flashDuration;
    private float _flashElapsed;
    private float _flashRemaining;
    private Renderer[] _renderers;
    private int[] _colorPropertyIds;
    private Color[] _originalColors;
    private MaterialPropertyBlock _propertyBlock;
    private Vector3 knockbackVelocity;
    private float staggerRemaining;
    private float difficultyHealthScale = 1f;
    private bool isGrabbed;
    private bool isThrown;
    private Transform grabber;
    private Vector3 grabLocalOffset;
    private float grabPullSpeed;
    private float grabRemaining;
    private Vector3 throwDirection;
    private Transform thrower;
    private PlayerStats throwerStats;
    private PlayerCombat throwerCombat;
    private float throwSpeed;
    private float throwDamage;
    private float throwImpactRadius;
    private float throwKnockback;
    private float throwStagger;
    private Rigidbody throwBody;
    private Collider[] throwerColliders;
    private Collider[] ownColliders;
    private bool throwImpactResolved;

    private static readonly Color GrabTint = new Color(0.2f, 0.85f, 1f, 1f);
    private static readonly Color ThrownTint = new Color(1f, 0.72f, 0.25f, 1f);

    public float GrabResistance => grabResistance;
    public bool IsGrabbed => isGrabbed;
    public bool IsThrown => isThrown;
    private void Awake()
    {
        _hp = maxHp;
        throwBody = GetComponent<Rigidbody>();
        CacheRendererColors();
    }

    private void Update()
    {
        if (isThrown)
        {
            if (transform.position.y < -50f)
                FinishThrow();
        }
        else if (isGrabbed)
            UpdateGrabbed();
        else if (knockbackVelocity.sqrMagnitude > 0.001f)
        {
            transform.position += knockbackVelocity * Time.deltaTime;
            knockbackVelocity = Vector3.Lerp(knockbackVelocity, Vector3.zero, 1f - Mathf.Exp(-10f * Time.deltaTime));
        }
        if (staggerRemaining > 0f)
            staggerRemaining = Mathf.Max(0f, staggerRemaining - Time.unscaledDeltaTime);

        if (_flashRemaining <= 0f) return;

        _flashElapsed += Time.unscaledDeltaTime;
        _flashRemaining = Mathf.Max(0f, _flashDuration - _flashElapsed);

        ApplyTint(Color.white, _flashRemaining / _flashDuration);

        if (_flashRemaining <= 0f)
            ApplyTint(Color.white, 0f);
    }

    public void TakeDamage(float amount, PlayerStats attackerStats)
    {
        if (_dead) return;
        _hp -= amount;
        StartDamageFlash();

        if (_hp <= 0f)
        {
            _dead = true;
            if (attackerStats != null)
            {
                attackerStats.RegisterKill(flatDamageRewardOnKill, speedMultiplierRewardOnKill, maxHpRewardOnKill);
            }

            if (dropPlunderOrb && plunderDropPrefab != null)
            {
                Instantiate(plunderDropPrefab, transform.position + Vector3.up * 0.5f, Quaternion.identity);
            }

            Destroy(gameObject);
        }
    }

    public void TakeDamage(float amount, PlayerStats attackerStats, Vector3 knockbackDirection, float knockbackSpeed, float staggerDuration)
    {
        if (_dead) return;
        Vector3 flatDirection = Vector3.ProjectOnPlane(knockbackDirection, Vector3.up);
        if (flatDirection.sqrMagnitude > 0.001f)
            knockbackVelocity += flatDirection.normalized * Mathf.Max(0f, knockbackSpeed);
        staggerRemaining = Mathf.Max(staggerRemaining, Mathf.Max(0f, staggerDuration));
        TakeDamage(amount, attackerStats);
    }

    public void TakeImpactDamage(
        float amount,
        PlayerStats attackerStats,
        Vector3 knockbackDirection,
        float knockbackSpeed,
        float staggerDuration)
    {
        EnemyChaser chaser = GetComponent<EnemyChaser>();
        if (chaser == null)
        {
            TakeDamage(amount, attackerStats, knockbackDirection, knockbackSpeed, staggerDuration);
            return;
        }

        TakeDamage(amount, attackerStats);
        chaser.ApplyKnockback(knockbackDirection, knockbackSpeed, staggerDuration);
    }

    public bool BeginGrab(Transform holder, float duration, float pullSpeed, Vector3 localHoldOffset)
    {
        if (_dead || isGrabbed || isThrown || holder == null) return false;

        isGrabbed = true;
        grabber = holder;
        grabRemaining = Mathf.Max(0.1f, duration);
        grabPullSpeed = Mathf.Max(0f, pullSpeed);
        grabLocalOffset = localHoldOffset;
        knockbackVelocity = Vector3.zero;
        staggerRemaining = Mathf.Max(staggerRemaining, grabRemaining);
        ApplyTint(GrabTint, 0.85f);
        return true;
    }

    public void ReleaseGrab()
    {
        if (!isGrabbed) return;

        isGrabbed = false;
        grabber = null;
        grabRemaining = 0f;
        grabPullSpeed = 0f;
        staggerRemaining = Mathf.Max(staggerRemaining, 0.15f);
        EnemyChaser chaser = GetComponent<EnemyChaser>();
        if (chaser != null)
            chaser.ApplyKnockback(Vector3.zero, 0f, 0.2f);
        ApplyTint(Color.white, 0f);
    }

    public void Launch(
        Vector3 direction,
        float speed,
        float damage,
        float impactRadius,
        float knockbackSpeed,
        float staggerDuration,
        PlayerStats attackerStats,
        Transform attacker)
    {
        if (_dead || !isGrabbed) return;

        ReleaseGrab();
        isThrown = true;
        throwDirection = direction.sqrMagnitude > 0.001f ? direction.normalized : transform.forward;
        throwSpeed = Mathf.Max(1f, speed);
        throwDamage = Mathf.Max(0f, damage);
        throwImpactRadius = Mathf.Max(0.1f, impactRadius);
        throwKnockback = Mathf.Max(0f, knockbackSpeed);
        throwStagger = Mathf.Max(0f, staggerDuration);
        throwerStats = attackerStats;
        thrower = attacker;
        throwerCombat = attacker != null ? attacker.GetComponent<PlayerCombat>() : null;
        throwImpactResolved = false;
        staggerRemaining = 0f;
        IgnoreThrowerCollisions(true);
        if (throwBody == null)
            throwBody = gameObject.AddComponent<Rigidbody>();
        throwBody.isKinematic = false;
        throwBody.useGravity = true;
        throwBody.mass = Mathf.Max(1f, grabResistance * 2f);
        throwBody.interpolation = RigidbodyInterpolation.Interpolate;
        throwBody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        throwBody.linearVelocity = throwDirection * throwSpeed + Vector3.up * 2f;
        throwBody.angularVelocity = Vector3.Cross(throwDirection, Vector3.up) * 2.5f;
        ApplyTint(ThrownTint, 0.65f);
    }

    private void UpdateGrabbed()
    {
        if (grabber == null || grabRemaining <= 0f)
        {
            ReleaseGrab();
            return;
        }

        grabRemaining = Mathf.Max(0f, grabRemaining - Time.unscaledDeltaTime);
        Vector3 holdPoint = grabber.TransformPoint(grabLocalOffset);
        if (grabPullSpeed > 0f)
        {
            transform.position = Vector3.MoveTowards(
                transform.position, holdPoint, grabPullSpeed * Time.deltaTime);
            if ((transform.position - holdPoint).sqrMagnitude < 0.01f)
                transform.position = holdPoint;
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (!isThrown || collision == null)
            return;

        if (!throwImpactResolved)
        {
            throwImpactResolved = true;
            DetonateThrow(collision.collider);
        }

        bool grounded = false;
        Vector3 normal = Vector3.up;
        for (int i = 0; i < collision.contactCount; i++)
        {
            ContactPoint contact = collision.GetContact(i);
            if (contact.normal.y > normal.y || i == 0)
                normal = contact.normal;
            if (contact.normal.y > 0.55f)
                grounded = true;
        }

        if (grounded)
        {
            FinishThrow();
            return;
        }

        if (throwBody != null)
            throwBody.linearVelocity = Vector3.ProjectOnPlane(throwBody.linearVelocity, normal) * 0.35f;
    }

    private void IgnoreThrowerCollisions(bool ignore)
    {
        if (thrower == null)
        {
            if (!ignore)
                throwerColliders = null;
            return;
        }

        if (ownColliders == null)
            ownColliders = GetComponentsInChildren<Collider>(true);
        if (ignore || throwerColliders == null)
            throwerColliders = thrower.GetComponentsInChildren<Collider>(true);

        foreach (Collider ownCollider in ownColliders)
        {
            if (ownCollider == null) continue;
            foreach (Collider attackerCollider in throwerColliders)
            {
                if (attackerCollider != null)
                    Physics.IgnoreCollision(ownCollider, attackerCollider, ignore);
            }
        }

        if (!ignore)
            throwerColliders = null;
    }

    private void DetonateThrow(Collider directHit)
    {
        EnemyTarget directEnemy = directHit.GetComponentInParent<EnemyTarget>();
        PlayerStats directPlayer = directHit.GetComponentInParent<PlayerStats>();
        if (directPlayer != null && directPlayer.transform != thrower)
        {
            directPlayer.TakeDamage(throwDamage);
            PlayerMotor playerMotor = directPlayer.GetComponent<PlayerMotor>();
            if (playerMotor != null)
                playerMotor.ApplyExternalImpulse(throwDirection * throwKnockback, 10f);
        }

        Collider[] impacts = Physics.OverlapSphere(
            transform.position, throwImpactRadius, ~0, QueryTriggerInteraction.Ignore);
        HashSet<EnemyTarget> damagedEnemies = new HashSet<EnemyTarget>();
        if (directEnemy != null && directEnemy != this)
        {
            directEnemy.TakeImpactDamage(
                throwDamage,
                throwerStats,
                throwDirection,
                throwKnockback,
                throwStagger);
            damagedEnemies.Add(directEnemy);
        }

        foreach (Collider impact in impacts)
        {
            EnemyTarget enemy = impact.GetComponentInParent<EnemyTarget>();
            if (enemy == null || enemy == this || !damagedEnemies.Add(enemy)) continue;
            if (thrower != null && (enemy.transform == thrower || enemy.transform.IsChildOf(thrower)))
                continue;

            Vector3 knockback = enemy.transform.position - transform.position;
            enemy.TakeImpactDamage(
                throwDamage * 0.5f,
                throwerStats,
                knockback,
                throwKnockback,
                throwStagger);
        }

        if (throwerCombat != null)
            throwerCombat.NotifyThrownImpact();
    }

    private void FinishThrow()
    {
        isThrown = false;
        if (throwBody != null)
        {
            throwBody.linearVelocity = Vector3.zero;
            throwBody.angularVelocity = Vector3.zero;
            throwBody.useGravity = false;
            throwBody.isKinematic = true;
        }
        IgnoreThrowerCollisions(false);
        thrower = null;
        throwerStats = null;
        throwerCombat = null;
        staggerRemaining = Mathf.Max(staggerRemaining, throwStagger);
        EnemyChaser chaser = GetComponent<EnemyChaser>();
        if (chaser != null)
            chaser.ApplyKnockback(Vector3.zero, 0f, throwStagger);
        ApplyTint(Color.white, 0f);
    }

    public void ApplyDifficultyScale(float healthScale)
    {
        difficultyHealthScale = Mathf.Max(0.1f, healthScale);
        _hp = maxHp * difficultyHealthScale;
    }

    public bool IsStaggered => staggerRemaining > 0f;

    private void CacheRendererColors()
    {
        _renderers = GetComponentsInChildren<Renderer>(true);
        _colorPropertyIds = new int[_renderers.Length];
        _originalColors = new Color[_renderers.Length];
        _propertyBlock = new MaterialPropertyBlock();
        _flashDuration = Mathf.Max(0.01f, damageFlashDuration);

        MaterialPropertyBlock block = new MaterialPropertyBlock();
        for (int i = 0; i < _renderers.Length; i++)
        {
            Renderer targetRenderer = _renderers[i];
            if (targetRenderer == null) continue;

            Material[] materials = targetRenderer.sharedMaterials;
            for (int materialIndex = 0; materialIndex < materials.Length; materialIndex++)
            {
                Material material = materials[materialIndex];
                if (material == null) continue;

                if (material.HasProperty(BaseColorId))
                {
                    _colorPropertyIds[i] = BaseColorId;
                    _originalColors[i] = material.GetColor(BaseColorId);
                    break;
                }

                if (material.HasProperty(ColorId))
                {
                    _colorPropertyIds[i] = ColorId;
                    _originalColors[i] = material.GetColor(ColorId);
                    break;
                }
            }

            if (_colorPropertyIds[i] == 0) continue;

            block.Clear();
            targetRenderer.GetPropertyBlock(block);
            if (block.HasColor(_colorPropertyIds[i]))
                _originalColors[i] = block.GetColor(_colorPropertyIds[i]);
        }
    }

    private void StartDamageFlash()
    {
        _flashElapsed = 0f;
        _flashRemaining = _flashDuration;
        ApplyTint(Color.white, 1f);
    }

    private void ApplyTint(Color tint, float blend)
    {
        for (int i = 0; i < _renderers.Length; i++)
        {
            Renderer targetRenderer = _renderers[i];
            if (targetRenderer == null || _colorPropertyIds[i] == 0) continue;

            _propertyBlock.Clear();
            targetRenderer.GetPropertyBlock(_propertyBlock);
            _propertyBlock.SetColor(
                _colorPropertyIds[i],
                Color.Lerp(_originalColors[i], tint, Mathf.Clamp01(blend)));
            targetRenderer.SetPropertyBlock(_propertyBlock);
        }
    }
}
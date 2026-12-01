using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

[RequireComponent(typeof(PlayerStats))]
[RequireComponent(typeof(PlayerMotor))]
public class PlayerCombat : MonoBehaviour
{
    [Header("Three-Hit Combo")]
    [SerializeField] private float attackRange = 3.2f;
    [SerializeField] private float hitboxRadius = 1.6f;
    [SerializeField] private float comboWindow = 0.48f;
    [SerializeField] private float thirdHitMultiplier = 1.35f;
    [SerializeField] private float[] strikeCooldowns = { 0.28f, 0.32f, 0.42f };
    [SerializeField, Min(0f)] private float strikeLungeSpeed = 1.5f;

    [Header("Secondary Dash-Strike")]
    [SerializeField] private float dashStrikeCooldown = 3f;
    [SerializeField] private float dashStrikeSpeed = 22f;
    [SerializeField] private float dashStrikeDuration = 0.16f;
    [SerializeField] private float dashStrikeRange = 4.5f;
    [SerializeField] private float dashStrikeDamage = 40f;

    [Header("Utility Runic-Bio Shockwave")]
    [SerializeField] private float shockwaveCooldown = 7f;
    [SerializeField] private float shockwaveRadius = 6f;
    [SerializeField] private float shockwaveDamage = 22f;
    [SerializeField] private float shockwaveKnockback = 13f;

    [Header("Grab")]
    [SerializeField, Min(0.1f)] private float grabRange = 8f;
    [SerializeField, Min(0.1f)] private float grabConeRadius = 0.45f;
    [SerializeField, Min(0.1f)] private float grabHoldDuration = 1.5f;
    [SerializeField, Min(0f)] private float grabPullSpeed = 9f;
    [SerializeField, Min(0f)] private float heavyGrabPullForce = 7f;
    [SerializeField, Min(0f)] private float grabCooldown = 1.25f;

    [Header("Kinetic Throw")]
    [SerializeField, Min(0f)] private float throwCooldown = 3.5f;
    [SerializeField, Min(1f)] private float slugSpeed = 32f;
    [SerializeField, Min(0.1f)] private float slugLifetime = 2.5f;
    [SerializeField, Min(0f)] private float throwDamage = 48f;
    [SerializeField, Min(0.1f)] private float throwImpactRadius = 2.2f;
    [SerializeField, Min(0f)] private float throwKnockback = 15f;
    [SerializeField, Min(0f)] private float throwStagger = 0.45f;

    [Header("Feedback")]
    [SerializeField] private float hitstopDuration = 0.045f;
    [SerializeField] private float shakeDuration = 0.1f;
    [SerializeField] private float shakeMagnitude = 0.18f;
    [SerializeField] private float strikeVisualDuration = 0.18f;
    [SerializeField] private float strikeVisualWidth = 0.16f;
    [SerializeField] private Color strikeVisualColor = new Color(1f, 0.78f, 0.28f, 1f);
    [SerializeField] private Color shockwaveColor = new Color(0.35f, 0.8f, 1f, 1f);

    private const int ArcSegments = 18;
    private PlayerStats stats;
    private PlayerMotor motor;
    private float comboTimer;
    private float strikeCooldownRemaining;
    private float dashStrikeTimer;
    private float shockwaveTimer;
    private int comboStep;
    private bool attackBuffered;
    private float visualRemaining;
    private float ringRemaining;
    private LineRenderer strikeArc;
    private LineRenderer ring;
    private LineRenderer grabTether;
    private Material strikeMaterial;
    private Material ringMaterial;
    private ThirdPersonCamera combatCamera;
    private Coroutine shakeRoutine;
    private float hitstopRemaining;
    private float grabCooldownRemaining;
    private float throwCooldownRemaining;
    private float crosshairPulseRemaining;
    private float crosshairPulseIntensity;
    private EnemyTarget grabTarget;
    private EnemyTarget grabbedTarget;
    private readonly RaycastHit[] grabHits = new RaycastHit[32];
    private readonly RaycastHit[] projectileHits = new RaycastHit[32];
    private readonly List<KineticSlug> kineticSlugs = new List<KineticSlug>();
    private readonly HashSet<EnemyTarget> hitTargets = new HashSet<EnemyTarget>();

    public float DashStrikeCooldownRemaining => Mathf.Max(0f, dashStrikeTimer);
    public float ShockwaveCooldownRemaining => Mathf.Max(0f, shockwaveTimer);
    public float GrabCooldownRemaining => Mathf.Max(0f, grabCooldownRemaining);
    public float ThrowCooldownRemaining => Mathf.Max(0f, throwCooldownRemaining);
    public float CrosshairPulseStrength => crosshairPulseRemaining > 0f
        ? crosshairPulseIntensity * Mathf.Clamp01(crosshairPulseRemaining / 0.2f)
        : 0f;
    public bool IsGrabTargetInRange => grabTarget != null &&
        Vector3.Distance(transform.position, grabTarget.transform.position) <= grabRange;
    public Vector3 AimPoint => motor != null ? motor.AimPoint : transform.position + transform.forward * attackRange;
    public Vector3 AimDirection => motor != null ? motor.AimDirection : transform.forward;
    public bool IsCombatStanceActive => motor != null && motor.IsCombatStanceActive;

    public void NotifyThrownImpact()
    {
        TriggerGameFeel();
        TriggerCrosshairPulse(0.9f);
    }

    private void Awake()
    {
        stats = GetComponent<PlayerStats>();
        motor = GetComponent<PlayerMotor>();
        CreateVisuals();
        if (Camera.main != null)
            combatCamera = Camera.main.GetComponent<ThirdPersonCamera>();
        if (combatCamera == null)
            combatCamera = FindAnyObjectByType<ThirdPersonCamera>();
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        comboTimer = Mathf.Max(0f, comboTimer - dt);
        strikeCooldownRemaining = Mathf.Max(0f, strikeCooldownRemaining - dt);
        dashStrikeTimer = Mathf.Max(0f, dashStrikeTimer - dt);
        shockwaveTimer = Mathf.Max(0f, shockwaveTimer - dt);
        grabCooldownRemaining = Mathf.Max(0f, grabCooldownRemaining - dt);
        throwCooldownRemaining = Mathf.Max(0f, throwCooldownRemaining - dt);
        crosshairPulseRemaining = Mathf.Max(0f, crosshairPulseRemaining - dt);
        if (crosshairPulseRemaining <= 0f)
            crosshairPulseIntensity = 0f;
        visualRemaining = Mathf.Max(0f, visualRemaining - dt);
        ringRemaining = Mathf.Max(0f, ringRemaining - dt);
        if (hitstopRemaining > 0f)
        {
            hitstopRemaining = Mathf.Max(0f, hitstopRemaining - dt);
            if (hitstopRemaining <= 0f)
                Time.timeScale = 1f;
        }
        if (strikeArc != null) strikeArc.enabled = visualRemaining > 0f;
        if (ring != null) ring.enabled = ringRemaining > 0f;

        if (stats != null && !stats.IsRunActive)
        {
            attackBuffered = false;
            return;
        }

        UpdateKineticSlugs(Time.deltaTime);
        UpdateGrabTarget();
        UpdateGrabTether();

        if (comboTimer <= 0f)
            comboStep = 0;

        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;
        bool primaryPressed = (mouse != null && mouse.leftButton.wasPressedThisFrame) ||
                              (keyboard != null && keyboard.jKey.wasPressedThisFrame);
        bool secondaryPressed = (mouse != null && mouse.rightButton.wasPressedThisFrame) ||
                                (keyboard != null && keyboard.eKey.wasPressedThisFrame);
        bool utilityPressed = keyboard != null &&
                              (keyboard.qKey.wasPressedThisFrame || keyboard.rKey.wasPressedThisFrame);
        bool grabPressed = (keyboard != null && keyboard.fKey.wasPressedThisFrame) ||
                           (mouse != null && mouse.middleButton.wasPressedThisFrame);
        bool throwPressed = keyboard != null && keyboard.gKey.wasPressedThisFrame;

        if (primaryPressed)
            attackBuffered = true;
        if (secondaryPressed)
            TryPerformDashStrike();
        if (utilityPressed)
            TryPerformShockwave();
        if (grabPressed)
            TryGrabOrThrow();
        if (throwPressed)
            TryThrowAction();

        if (attackBuffered)
            TryPerformBufferedAttack();
    }

    private void TryPerformBufferedAttack()
    {
        if (!attackBuffered || strikeCooldownRemaining > 0f) return;

        int step = comboTimer > 0f && comboStep > 0 ? comboStep : 0;
        float attackSpeed = Mathf.Max(0.1f, stats.speedMultiplier);
        float cooldown = strikeCooldowns != null && strikeCooldowns.Length > 0
            ? strikeCooldowns[Mathf.Clamp(step, 0, strikeCooldowns.Length - 1)]
            : 0f;
        attackBuffered = false;
        PerformStrike(step);
        strikeCooldownRemaining = Mathf.Max(0f, cooldown / attackSpeed);
        comboStep = (step + 1) % 3;
        comboTimer = Mathf.Max(0f, comboWindow / attackSpeed);
    }

    private void PerformStrike(int step)
    {
        Vector3 origin = transform.position + Vector3.up;
        Vector3 aimDirection = GetHorizontalAimDirection(origin);
        float attackSpeed = Mathf.Max(0.1f, stats.speedMultiplier);
        motor.FaceCombatDirection(aimDirection);
        motor.BeginCombatStance(comboWindow / attackSpeed + 0.15f);
        motor.ApplyExternalImpulse(aimDirection * strikeLungeSpeed * attackSpeed, 16f);
        TriggerStrikeVisual(step);
        float damage = stats.GetAttackDamage() * (step == 2 ? thirdHitMultiplier : 1f);
        Vector3 halfExtents = new Vector3(hitboxRadius, 1.2f, Mathf.Max(0.1f, attackRange * 0.5f));
        Collider[] hits = Physics.OverlapBox(
            origin + aimDirection * attackRange * 0.5f,
            halfExtents,
            Quaternion.LookRotation(aimDirection, Vector3.up),
            ~0,
            QueryTriggerInteraction.Ignore);
        hitTargets.Clear();
        bool landed = false;
        foreach (Collider hit in hits)
        {
            EnemyTarget enemy = hit.GetComponentInParent<EnemyTarget>();
            if (enemy == null || !hitTargets.Add(enemy)) continue;
            Vector3 knockback = enemy.transform.position - origin;
            ApplyDamage(enemy, damage, knockback, step == 2 ? 8f : 5f, step == 2 ? 0.18f : 0f);
            landed = true;
        }
        if (landed)
        {
            TriggerGameFeel();
            if (step == 2) TriggerCrosshairPulse(1f);
        }
    }

    private void TryPerformDashStrike()
    {
        if (dashStrikeTimer > 0f) return;
        dashStrikeTimer = dashStrikeCooldown;
        Vector3 origin = transform.position + Vector3.up;
        Vector3 direction = GetHorizontalAimDirection(origin);
        motor.FaceCombatDirection(direction);
        motor.BeginCombatStance(dashStrikeDuration + 0.25f);
        motor.StartForcedDash(direction, dashStrikeSpeed, dashStrikeDuration);
        TriggerRingVisual(dashStrikeRange, strikeVisualColor);
        Vector3 halfExtents = new Vector3(hitboxRadius, 1.2f, Mathf.Max(0.1f, dashStrikeRange * 0.5f));
        Collider[] hits = Physics.OverlapBox(
            origin + direction * dashStrikeRange * 0.5f,
            halfExtents,
            Quaternion.LookRotation(direction, Vector3.up),
            ~0,
            QueryTriggerInteraction.Ignore);
        hitTargets.Clear();
        bool landed = false;
        foreach (Collider hit in hits)
        {
            EnemyTarget enemy = hit.GetComponentInParent<EnemyTarget>();
            if (enemy == null || !hitTargets.Add(enemy)) continue;
            Vector3 knockback = enemy.transform.position - origin;
            ApplyDamage(enemy, dashStrikeDamage * stats.damageMultiplier, knockback, 12f, 0.35f);
            landed = true;
        }
        if (landed) TriggerGameFeel();
    }

    private void TryPerformShockwave()
    {
        if (shockwaveTimer > 0f) return;
        shockwaveTimer = shockwaveCooldown;
        Vector3 aimDirection = GetHorizontalAimDirection(transform.position + Vector3.up);
        motor.FaceCombatDirection(aimDirection);
        motor.BeginCombatStance(0.35f);
        TriggerRingVisual(shockwaveRadius, shockwaveColor);
        hitTargets.Clear();
        bool landed = false;
        foreach (Collider hit in Physics.OverlapSphere(
                     transform.position, shockwaveRadius, ~0, QueryTriggerInteraction.Ignore))
        {
            EnemyTarget enemy = hit.GetComponentInParent<EnemyTarget>();
            if (enemy == null || !hitTargets.Add(enemy)) continue;
            Vector3 knockback = enemy.transform.position - transform.position;
            ApplyDamage(enemy, shockwaveDamage * stats.damageMultiplier, knockback, shockwaveKnockback, 0.45f);
            landed = true;
        }
        if (landed) TriggerGameFeel();
    }

    private void TryGrabOrThrow()
    {
        if (grabbedTarget != null && grabbedTarget.IsGrabbed)
        {
            TryThrowGrabbedTarget();
            return;
        }

        TryGrabTarget();
    }

    private void TryGrabTarget()
    {
        if (grabCooldownRemaining > 0f || !IsGrabTargetInRange || grabTarget.IsGrabbed) return;

        bool heavyTarget = grabTarget.GrabResistance >= 1.75f;
        float pullSpeed = heavyTarget ? 0f : grabPullSpeed / Mathf.Max(0.5f, grabTarget.GrabResistance);
        if (!grabTarget.BeginGrab(transform, grabHoldDuration, pullSpeed, new Vector3(0f, 1f, 1.2f)))
            return;

        grabbedTarget = grabTarget;
        grabCooldownRemaining = grabCooldown;
        motor.BeginCombatStance(grabHoldDuration);
        if (heavyTarget)
        {
            Vector3 pullDirection = Vector3.ProjectOnPlane(
                grabTarget.transform.position - transform.position, Vector3.up).normalized;
            motor.ApplyExternalImpulse(pullDirection * heavyGrabPullForce, 7f);
        }
        TriggerCrosshairPulse(0.9f);
    }

    private void TryThrowAction()
    {
        if (throwCooldownRemaining > 0f) return;
        if (grabbedTarget != null && grabbedTarget.IsGrabbed)
            TryThrowGrabbedTarget();
        else
            FireKineticSlug();
    }

    private void TryThrowGrabbedTarget()
    {
        if (throwCooldownRemaining > 0f || grabbedTarget == null || !grabbedTarget.IsGrabbed) return;

        Vector3 origin = transform.position + Vector3.up;
        Vector3 direction = GetAimDirection(origin);
        grabbedTarget.Launch(
            direction,
            22f,
            throwDamage * stats.damageMultiplier,
            throwImpactRadius,
            throwKnockback,
            throwStagger,
            stats,
            transform);
        grabbedTarget = null;
        throwCooldownRemaining = throwCooldown;
        motor.BeginCombatStance(0.35f);
        TriggerCrosshairPulse(1f);
    }

    private void FireKineticSlug()
    {
        Vector3 origin = transform.position + Vector3.up;
        Vector3 direction = GetAimDirection(origin);
        GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        visual.name = "Kinetic Runic Slug";
        visual.transform.position = origin + direction * 0.65f;
        visual.transform.localScale = Vector3.one * 0.28f;

        SphereCollider sphere = visual.GetComponent<SphereCollider>();
        if (sphere != null) sphere.enabled = false;
        Renderer projectileRenderer = visual.GetComponent<Renderer>();
        if (projectileRenderer != null)
        {
            if (strikeMaterial != null)
                projectileRenderer.sharedMaterial = strikeMaterial;
            MaterialPropertyBlock block = new MaterialPropertyBlock();
            projectileRenderer.GetPropertyBlock(block);
            block.SetColor("_BaseColor", new Color(0.25f, 0.9f, 1f, 1f));
            block.SetColor("_Color", new Color(0.25f, 0.9f, 1f, 1f));
            projectileRenderer.SetPropertyBlock(block);
        }

        TrailRenderer trail = visual.AddComponent<TrailRenderer>();
        trail.time = 0.24f;
        trail.minVertexDistance = 0.04f;
        trail.startWidth = 0.14f;
        trail.endWidth = 0.01f;
        if (strikeMaterial != null) trail.sharedMaterial = strikeMaterial;
        kineticSlugs.Add(new KineticSlug(visual, direction, slugLifetime));
        throwCooldownRemaining = throwCooldown;
        motor.BeginCombatStance(0.25f);
    }

    private void UpdateKineticSlugs(float deltaTime)
    {
        for (int i = kineticSlugs.Count - 1; i >= 0; i--)
        {
            KineticSlug slug = kineticSlugs[i];
            if (slug.Visual == null)
            {
                kineticSlugs.RemoveAt(i);
                continue;
            }

            if (deltaTime <= 0f) continue;
            float travelDistance = slugSpeed * deltaTime;
            int hitCount = Physics.SphereCastNonAlloc(
                slug.Visual.transform.position,
                0.14f,
                slug.Direction,
                projectileHits,
                travelDistance,
                ~0,
                QueryTriggerInteraction.Ignore);
            int nearestIndex = -1;
            float nearestDistance = travelDistance;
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
                slug.Visual.transform.position += slug.Direction * Mathf.Max(0f, nearestDistance - 0.04f);
                DetonateKineticSlug(slug.Visual.transform.position, projectileHits[nearestIndex].collider);
                Destroy(slug.Visual);
                kineticSlugs.RemoveAt(i);
                continue;
            }

            slug.Visual.transform.position += slug.Direction * travelDistance;
            slug.Remaining -= deltaTime;
            if (slug.Remaining <= 0f)
            {
                Destroy(slug.Visual);
                kineticSlugs.RemoveAt(i);
            }
        }
    }

    private void DetonateKineticSlug(Vector3 position, Collider directHit)
    {
        Collider[] impacts = Physics.OverlapSphere(
            position, throwImpactRadius, ~0, QueryTriggerInteraction.Ignore);
        hitTargets.Clear();
        HashSet<PlayerStats> damagedPlayers = new HashSet<PlayerStats>();
        bool confirmed = false;

        EnemyTarget directEnemy = directHit.GetComponentInParent<EnemyTarget>();
        if (directEnemy != null && hitTargets.Add(directEnemy))
        {
            ApplyDamage(
                directEnemy,
                throwDamage * stats.damageMultiplier,
                directEnemy.transform.position - position,
                throwKnockback,
                throwStagger);
            confirmed = true;
        }

        PlayerStats directPlayer = directHit.GetComponentInParent<PlayerStats>();
        if (directPlayer != null && directPlayer != stats && damagedPlayers.Add(directPlayer))
        {
            directPlayer.TakeDamage(throwDamage * stats.damageMultiplier);
            confirmed = true;
        }

        foreach (Collider impact in impacts)
        {
            EnemyTarget enemy = impact.GetComponentInParent<EnemyTarget>();
            if (enemy != null && hitTargets.Add(enemy))
            {
                Vector3 knockback = enemy.transform.position - position;
                ApplyDamage(
                    enemy,
                    throwDamage * stats.damageMultiplier * 0.5f,
                    knockback,
                    throwKnockback,
                    throwStagger);
                confirmed = true;
                continue;
            }

            PlayerStats victim = impact.GetComponentInParent<PlayerStats>();
            if (victim != null && victim != stats && damagedPlayers.Add(victim))
            {
                victim.TakeDamage(throwDamage * stats.damageMultiplier * 0.5f);
                confirmed = true;
            }
        }

        if (confirmed)
        {
            TriggerGameFeel();
            TriggerCrosshairPulse(0.9f);
        }
    }

    private void UpdateGrabTarget()
    {
        if (grabbedTarget == null || !grabbedTarget.IsGrabbed)
            grabbedTarget = null;

        if (combatCamera == null)
        {
            grabTarget = null;
            return;
        }

        Ray aimRay = combatCamera.AimRay;
        float cameraOffset = Vector3.Distance(aimRay.origin, transform.position);
        int hitCount = Physics.SphereCastNonAlloc(
            aimRay,
            grabConeRadius,
            grabHits,
            grabRange + cameraOffset,
            ~0,
            QueryTriggerInteraction.Ignore);
        int nearestIndex = -1;
        float nearestDistance = grabRange + cameraOffset;
        for (int i = 0; i < hitCount; i++)
        {
            Transform hitTransform = grabHits[i].transform;
            if (hitTransform == null || hitTransform == transform || hitTransform.IsChildOf(transform))
                continue;
            if (grabHits[i].distance < nearestDistance)
            {
                nearestDistance = grabHits[i].distance;
                nearestIndex = i;
            }
        }

        grabTarget = nearestIndex >= 0
            ? grabHits[nearestIndex].collider.GetComponentInParent<EnemyTarget>()
            : null;
        if (grabTarget != null &&
            Vector3.Distance(transform.position, grabTarget.transform.position) > grabRange)
            grabTarget = null;
    }

    private void UpdateGrabTether()
    {
        if (grabTether == null) return;
        if (grabbedTarget == null || !grabbedTarget.IsGrabbed)
        {
            grabTether.enabled = false;
            return;
        }

        grabTether.enabled = true;
        grabTether.SetPosition(0, transform.position + Vector3.up);
        grabTether.SetPosition(1, grabbedTarget.transform.position + Vector3.up);
    }

    private void TriggerCrosshairPulse(float intensity)
    {
        crosshairPulseIntensity = Mathf.Max(crosshairPulseIntensity, Mathf.Clamp01(intensity));
        crosshairPulseRemaining = Mathf.Max(crosshairPulseRemaining, 0.2f);
    }

    private Vector3 GetHorizontalAimDirection(Vector3 origin)
    {
        Vector3 direction = GetAimDirection(origin);
        Vector3 horizontalDirection = Vector3.ProjectOnPlane(direction, Vector3.up);
        if (horizontalDirection.sqrMagnitude < 0.001f)
            horizontalDirection = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        return horizontalDirection.sqrMagnitude > 0.001f ? horizontalDirection.normalized : Vector3.forward;
    }

    private Vector3 GetAimDirection(Vector3 origin)
    {
        return motor != null ? motor.GetAimDirection(origin) : transform.forward;
    }

    private void ApplyDamage(EnemyTarget enemy, float damage, Vector3 knockback, float knockbackSpeed, float staggerDuration)
    {
        enemy.TakeImpactDamage(damage, stats, knockback, knockbackSpeed, staggerDuration);
    }

    private void TriggerGameFeel()
    {
        TriggerCrosshairPulse(0.65f);
        hitstopRemaining = Mathf.Max(hitstopRemaining, hitstopDuration);
        Time.timeScale = hitstopRemaining > 0f ? 0.05f : 1f;
        if (shakeRoutine != null) StopCoroutine(shakeRoutine);
        shakeRoutine = StartCoroutine(ShakeRoutine());
    }

    private IEnumerator ShakeRoutine()
    {
        if (combatCamera == null)
        {
            shakeRoutine = null;
            yield break;
        }
        float elapsed = 0f;
        while (elapsed < shakeDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            Vector3 offset = Random.insideUnitSphere * shakeMagnitude;
            offset.z = 0f;
            combatCamera.SetCombatPunchOffset(offset);
            yield return null;
        }
        combatCamera.SetCombatPunchOffset(Vector3.zero);
        shakeRoutine = null;
    }

    private void CreateVisuals()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) return;
        strikeArc = CreateLine("Melee Strike Arc", transform, shader, strikeVisualWidth);
        strikeMaterial = CreateMaterial(shader);
        strikeArc.sharedMaterial = strikeMaterial;
        ring = CreateLine("Shockwave Ring", transform, shader, strikeVisualWidth);
        ring.loop = true;
        ring.positionCount = 33;
        ringMaterial = CreateMaterial(shader);
        ring.sharedMaterial = ringMaterial;
        grabTether = CreateLine("Grab Tether", transform, shader, 0.06f);
        grabTether.useWorldSpace = true;
        grabTether.positionCount = 2;
        grabTether.startWidth = 0.055f;
        grabTether.endWidth = 0.025f;
        grabTether.startColor = new Color(0.25f, 0.9f, 1f, 0.95f);
        grabTether.endColor = new Color(0.25f, 0.9f, 1f, 0.6f);
        grabTether.sharedMaterial = strikeMaterial;
    }

    private static LineRenderer CreateLine(string name, Transform parent, Shader shader, float width)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        LineRenderer line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = false;
        line.numCornerVertices = 3;
        line.numCapVertices = 3;
        line.alignment = LineAlignment.View;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.startWidth = width;
        line.endWidth = width * 0.25f;
        line.enabled = false;
        return line;
    }

    private static Material CreateMaterial(Shader shader)
    {
        Material material = new Material(shader);
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
        if (material.HasProperty("_Color")) material.SetColor("_Color", Color.white);
        material.renderQueue = (int)RenderQueue.Transparent;
        return material;
    }

    private void TriggerStrikeVisual(int step)
    {
        if (strikeArc == null) return;
        visualRemaining = strikeVisualDuration;
        strikeArc.enabled = true;
        Vector3[] points = new Vector3[ArcSegments + 1];
        float radius = hitboxRadius * (step == 2 ? 1.15f : 1f);
        for (int i = 0; i <= ArcSegments; i++)
        {
            float angle = Mathf.Lerp(-70f, 70f, i / (float)ArcSegments) * Mathf.Deg2Rad;
            points[i] = new Vector3(Mathf.Sin(angle) * radius, 1f, attackRange * 0.6f + Mathf.Cos(angle) * radius);
        }
        strikeArc.positionCount = points.Length;
        strikeArc.SetPositions(points);
        strikeArc.startColor = strikeVisualColor;
        strikeArc.endColor = strikeVisualColor;
    }

    private void TriggerRingVisual(float radius, Color color)
    {
        if (ring == null) return;
        ringRemaining = 0.35f;
        ring.enabled = true;
        Vector3[] points = new Vector3[33];
        for (int i = 0; i < 33; i++)
        {
            float angle = i / 32f * Mathf.PI * 2f;
            points[i] = new Vector3(Mathf.Cos(angle) * radius, 0.1f, Mathf.Sin(angle) * radius);
        }
        ring.SetPositions(points);
        ring.startColor = color;
        ring.endColor = color;
    }

    private sealed class KineticSlug
    {
        public readonly GameObject Visual;
        public readonly Vector3 Direction;
        public float Remaining;

        public KineticSlug(GameObject visual, Vector3 direction, float remaining)
        {
            Visual = visual;
            Direction = direction;
            Remaining = remaining;
        }
    }

    private void OnDestroy()
    {
        hitstopRemaining = 0f;
        Time.timeScale = 1f;
        DestroyKineticSlugs();
        if (strikeMaterial != null) Destroy(strikeMaterial);
        if (ringMaterial != null) Destroy(ringMaterial);
    }

    private void OnDisable()
    {
        hitstopRemaining = 0f;
        Time.timeScale = 1f;
        if (shakeRoutine != null)
        {
            StopCoroutine(shakeRoutine);
            shakeRoutine = null;
        }
        if (combatCamera != null)
            combatCamera.SetCombatPunchOffset(Vector3.zero);
        ReleaseGrabbedTarget();
        DestroyKineticSlugs();
    }

    private void ReleaseGrabbedTarget()
    {
        if (grabbedTarget != null)
            grabbedTarget.ReleaseGrab();
        grabbedTarget = null;
    }

    private void DestroyKineticSlugs()
    {
        for (int i = 0; i < kineticSlugs.Count; i++)
            if (kineticSlugs[i].Visual != null)
                Destroy(kineticSlugs[i].Visual);
        kineticSlugs.Clear();
    }
}

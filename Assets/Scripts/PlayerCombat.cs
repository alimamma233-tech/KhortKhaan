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
    private Material strikeMaterial;
    private Material ringMaterial;
    private ThirdPersonCamera combatCamera;
    private Coroutine shakeRoutine;
    private float hitstopRemaining;
    private readonly HashSet<EnemyTarget> hitTargets = new HashSet<EnemyTarget>();

    public float DashStrikeCooldownRemaining => Mathf.Max(0f, dashStrikeTimer);
    public float ShockwaveCooldownRemaining => Mathf.Max(0f, shockwaveTimer);
    public Vector3 AimPoint => motor != null ? motor.AimPoint : transform.position + transform.forward * attackRange;
    public Vector3 AimDirection => motor != null ? motor.AimDirection : transform.forward;
    public bool IsCombatStanceActive => motor != null && motor.IsCombatStanceActive;

    private void Awake()
    {
        stats = GetComponent<PlayerStats>();
        motor = GetComponent<PlayerMotor>();
        CreateVisuals();
        if (Camera.main != null)
            combatCamera = Camera.main.GetComponent<ThirdPersonCamera>();
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        comboTimer = Mathf.Max(0f, comboTimer - dt);
        strikeCooldownRemaining = Mathf.Max(0f, strikeCooldownRemaining - dt);
        dashStrikeTimer = Mathf.Max(0f, dashStrikeTimer - dt);
        shockwaveTimer = Mathf.Max(0f, shockwaveTimer - dt);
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

        if (primaryPressed)
            attackBuffered = true;
        if (secondaryPressed)
            TryPerformDashStrike();
        if (utilityPressed)
            TryPerformShockwave();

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
        if (landed) TriggerGameFeel();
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

    private Vector3 GetHorizontalAimDirection(Vector3 origin)
    {
        Vector3 direction = motor.GetAimDirection(origin);
        Vector3 horizontalDirection = Vector3.ProjectOnPlane(direction, Vector3.up);
        if (horizontalDirection.sqrMagnitude < 0.001f)
            horizontalDirection = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        return horizontalDirection.sqrMagnitude > 0.001f ? horizontalDirection.normalized : Vector3.forward;
    }

    private void ApplyDamage(EnemyTarget enemy, float damage, Vector3 knockback, float knockbackSpeed, float staggerDuration)
    {
        EnemyChaser chaser = enemy.GetComponent<EnemyChaser>();
        if (chaser == null)
        {
            enemy.TakeDamage(damage, stats, knockback, knockbackSpeed, staggerDuration);
            return;
        }

        enemy.TakeDamage(damage, stats);
        chaser.ApplyKnockback(knockback, knockbackSpeed, staggerDuration);
    }

    private void TriggerGameFeel()
    {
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

    private void OnDestroy()
    {
        hitstopRemaining = 0f;
        Time.timeScale = 1f;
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
    }
}

using UnityEngine;

/// <summary>
/// Simple melee threat: walks toward the player on the horizontal plane and
/// deals contact damage on a cooldown. Independent of EnemyTarget (health/drops).
/// </summary>
public class EnemyChaser : MonoBehaviour
{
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

    private void Awake()
    {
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
        if (staggerRemaining > 0f)
        {
            staggerRemaining = Mathf.Max(0f, staggerRemaining - Time.unscaledDeltaTime);
            return;
        }

        Vector3 toPlayer = playerTransform.position - transform.position;
        toPlayer.y = 0f;
        float distance = toPlayer.magnitude;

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
            ApplyTelegraphTint(1f);
        }
    }

    private void OnDisable()
    {
        CancelAttackTelegraph();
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
                Color.Lerp(originalColors[i], attackTelegraphColor, Mathf.Clamp01(blend)));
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

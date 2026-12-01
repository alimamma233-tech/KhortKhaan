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

    [Header("Damage Feedback")]
    [SerializeField, Min(0.01f)] private float damageFlashDuration = 0.2f;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly Color DamageCrimson = new Color(0.8f, 0.02f, 0.08f, 1f);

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

    private void Awake()
    {
        _hp = maxHp;
        CacheRendererColors();
    }

    private void Update()
    {
        if (knockbackVelocity.sqrMagnitude > 0.001f)
        {
            transform.position += knockbackVelocity * Time.deltaTime;
            knockbackVelocity = Vector3.Lerp(knockbackVelocity, Vector3.zero, 1f - Mathf.Exp(-10f * Time.deltaTime));
        }
        if (staggerRemaining > 0f)
            staggerRemaining = Mathf.Max(0f, staggerRemaining - Time.deltaTime);

        if (_flashRemaining <= 0f) return;

        _flashElapsed += Time.unscaledDeltaTime;
        _flashRemaining = Mathf.Max(0f, _flashDuration - _flashElapsed);

        float pulse = Mathf.PingPong(_flashElapsed * 14f, 1f);
        Color flashColor = Color.Lerp(Color.white, DamageCrimson, pulse);
        ApplyTint(flashColor, _flashRemaining / _flashDuration);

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
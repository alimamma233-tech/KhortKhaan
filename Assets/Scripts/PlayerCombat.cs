using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

[RequireComponent(typeof(PlayerStats))]
public class PlayerCombat : MonoBehaviour
{
    [Header("Attack")]
    public float attackRange = 3.2f;
    public float attackCooldown = 0.35f;
    public float hitboxRadius = 1.6f;

    [Header("Strike Visual")]
    [SerializeField, Min(0.01f)] private float strikeVisualDuration = 0.18f;
    [SerializeField, Min(0.01f)] private float strikeVisualWidth = 0.16f;
    [SerializeField] private Color strikeVisualColor = new Color(1f, 0.78f, 0.28f, 1f);

    [Header("Game Feel")]
    public float hitstopDuration = 0.045f;
    public float shakeDuration = 0.1f;
    public float shakeMagnitude = 0.18f;

    private const int StrikeArcSegments = 18;

    private PlayerStats _stats;
    private float _cooldownTimer;
    private float _strikeVisualRemaining;
    private float _strikeVisualLifetime;
    private Transform _camTransform;
    private Vector3 _camBaseLocalPos;
    private Coroutine _hitstopRoutine;
    private Coroutine _shakeRoutine;
    private LineRenderer _strikeArc;
    private Material _strikeVisualMaterial;
    private Vector3[] _strikeArcPoints;

    private void Awake()
    {
        _stats = GetComponent<PlayerStats>();
        CreateStrikeVisual();
        if (Camera.main != null)
        {
            _camTransform = Camera.main.transform;
            _camBaseLocalPos = _camTransform.localPosition;
        }
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        if (_cooldownTimer > 0f)
        {
            _cooldownTimer -= dt;
        }

        UpdateStrikeVisual();

        var kb = Keyboard.current;
        var mouse = Mouse.current;

        bool attackPressed = false;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame) attackPressed = true;
        if (kb != null && (kb.jKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)) attackPressed = true;

        if (attackPressed && _cooldownTimer <= 0f)
        {
            _cooldownTimer = attackCooldown;
            PerformStrike();
        }
    }

    private void PerformStrike()
    {
        TriggerStrikeVisual();

        Vector3 strikeOrigin = transform.position + transform.forward * (attackRange * 0.6f) + Vector3.up * 1f;
        Collider[] hits = Physics.OverlapSphere(strikeOrigin, hitboxRadius);

        bool landedHit = false;
        float dmg = _stats.GetAttackDamage();

        for (int i = 0; i < hits.Length; i++)
        {
            EnemyTarget enemy = hits[i].GetComponentInParent<EnemyTarget>();
            if (enemy != null)
            {
                enemy.TakeDamage(dmg, _stats);
                landedHit = true;
            }
        }

        if (landedHit)
        {
            if (_hitstopRoutine != null) StopCoroutine(_hitstopRoutine);
            _hitstopRoutine = StartCoroutine(HitstopRoutine());

            if (_shakeRoutine != null) StopCoroutine(_shakeRoutine);
            _shakeRoutine = StartCoroutine(ShakeRoutine());
        }
    }

    private void CreateStrikeVisual()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null)
        {
            Debug.LogWarning("PlayerCombat could not find the URP Unlit shader; melee strike visuals are disabled.", this);
            return;
        }

        GameObject visualObject = new GameObject("Melee Strike Arc");
        visualObject.transform.SetParent(transform, false);

        _strikeArc = visualObject.AddComponent<LineRenderer>();
        _strikeArc.useWorldSpace = false;
        _strikeArc.loop = false;
        _strikeArc.positionCount = StrikeArcSegments + 1;
        _strikeArc.numCornerVertices = 3;
        _strikeArc.numCapVertices = 3;
        _strikeArc.alignment = LineAlignment.View;
        _strikeArc.shadowCastingMode = ShadowCastingMode.Off;
        _strikeArc.receiveShadows = false;
        _strikeArc.startWidth = strikeVisualWidth;
        _strikeArc.endWidth = strikeVisualWidth * 0.25f;
        _strikeArc.enabled = false;

        _strikeVisualMaterial = new Material(shader);
        _strikeVisualMaterial.name = "Runtime Melee Strike Arc";
        if (_strikeVisualMaterial.HasProperty("_Surface"))
            _strikeVisualMaterial.SetFloat("_Surface", 1f);
        if (_strikeVisualMaterial.HasProperty("_Blend"))
            _strikeVisualMaterial.SetFloat("_Blend", 0f);
        if (_strikeVisualMaterial.HasProperty("_SrcBlend"))
            _strikeVisualMaterial.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        if (_strikeVisualMaterial.HasProperty("_DstBlend"))
            _strikeVisualMaterial.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        if (_strikeVisualMaterial.HasProperty("_ZWrite"))
            _strikeVisualMaterial.SetFloat("_ZWrite", 0f);
        if (_strikeVisualMaterial.HasProperty("_BaseColor"))
            _strikeVisualMaterial.SetColor("_BaseColor", Color.white);
        _strikeVisualMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        _strikeVisualMaterial.renderQueue = (int)RenderQueue.Transparent;
        _strikeArc.sharedMaterial = _strikeVisualMaterial;

        _strikeArcPoints = new Vector3[StrikeArcSegments + 1];
    }

    private void TriggerStrikeVisual()
    {
        if (_strikeArc == null) return;

        _strikeVisualLifetime = Mathf.Max(0.01f, strikeVisualDuration);
        _strikeVisualRemaining = _strikeVisualLifetime;
        _strikeArc.enabled = true;
        UpdateStrikeArc(0f);
    }

    private void UpdateStrikeVisual()
    {
        if (_strikeArc == null || _strikeVisualRemaining <= 0f) return;

        _strikeVisualRemaining = Mathf.Max(0f, _strikeVisualRemaining - Time.unscaledDeltaTime);
        float progress = 1f - _strikeVisualRemaining / _strikeVisualLifetime;
        UpdateStrikeArc(progress);

        if (_strikeVisualRemaining <= 0f)
            _strikeArc.enabled = false;
    }

    private void UpdateStrikeArc(float progress)
    {
        float radius = hitboxRadius * Mathf.Lerp(0.78f, 1f, progress);
        float centerZ = attackRange * 0.6f;
        for (int i = 0; i <= StrikeArcSegments; i++)
        {
            float angle = Mathf.Lerp(-70f, 70f, i / (float)StrikeArcSegments) * Mathf.Deg2Rad;
            _strikeArcPoints[i] = new Vector3(
                Mathf.Sin(angle) * radius,
                1f,
                centerZ + Mathf.Cos(angle) * radius);
        }

        _strikeArc.SetPositions(_strikeArcPoints);
        Color color = strikeVisualColor;
        color.a *= 1f - progress;
        _strikeArc.startColor = color;
        _strikeArc.endColor = color;
        _strikeArc.startWidth = strikeVisualWidth * Mathf.Lerp(1f, 0.65f, progress);
        _strikeArc.endWidth = _strikeArc.startWidth * 0.25f;
    }

    private void OnDestroy()
    {
        if (_strikeVisualMaterial != null)
            Destroy(_strikeVisualMaterial);
    }

    private IEnumerator HitstopRoutine()
    {
        Time.timeScale = 0.05f;
        yield return new WaitForSecondsRealtime(hitstopDuration);
        Time.timeScale = 1f;
        _hitstopRoutine = null;
    }

    private IEnumerator ShakeRoutine()
    {
        if (_camTransform == null) yield break;
        float elapsed = 0f;
        while (elapsed < shakeDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            Vector3 offset = Random.insideUnitSphere * shakeMagnitude;
            offset.z = 0f;
            _camTransform.localPosition = _camBaseLocalPos + offset;
            yield return null;
        }
        _camTransform.localPosition = _camBaseLocalPos;
        _shakeRoutine = null;
    }
}
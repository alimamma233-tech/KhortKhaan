using UnityEngine;

[RequireComponent(typeof(SphereCollider), typeof(Rigidbody))]
public sealed class EnemyProjectile : MonoBehaviour
{
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
    private static Material sharedGlowMaterial;

    private EnemyChaser source;
    private Transform sourceTransform;
    private Rigidbody body;
    private SphereCollider sphere;
    private float damage;
    private float knockback;
    private float remainingLifetime;
    private bool impacted;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        sphere = GetComponent<SphereCollider>();
    }

    public void Initialize(
        EnemyChaser shooter,
        Vector3 direction,
        float speed,
        float projectileDamage,
        float projectileKnockback,
        float lifetime,
        float radius,
        Color tint,
        TrailRenderer trail)
    {
        source = shooter;
        sourceTransform = shooter != null ? shooter.transform : null;
        damage = Mathf.Max(0f, projectileDamage);
        knockback = Mathf.Max(0f, projectileKnockback);
        remainingLifetime = Mathf.Max(0.1f, lifetime);

        sphere.radius = 0.5f;
        sphere.isTrigger = true;
        body.useGravity = false;
        body.isKinematic = false;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.constraints = RigidbodyConstraints.FreezeRotation;

        Vector3 normalizedDirection = direction.sqrMagnitude > 0.001f
            ? direction.normalized
            : Vector3.forward;
        body.linearVelocity = normalizedDirection * Mathf.Max(1f, speed);

        Renderer projectileRenderer = GetComponent<Renderer>();
        Material glowMaterial = GetGlowMaterial();
        if (projectileRenderer != null)
        {
            if (glowMaterial != null)
                projectileRenderer.sharedMaterial = glowMaterial;
            MaterialPropertyBlock block = new MaterialPropertyBlock();
            block.SetColor(BaseColorId, tint);
            block.SetColor(ColorId, tint);
            block.SetColor(EmissionColorId, tint * 2f);
            projectileRenderer.SetPropertyBlock(block);
        }

        if (trail != null && glowMaterial != null)
            trail.sharedMaterial = glowMaterial;
    }

    private void Update()
    {
        remainingLifetime -= Time.deltaTime;
        if (remainingLifetime <= 0f)
            Destroy(gameObject);
    }

    private void OnTriggerEnter(Collider other)
    {
        HandleImpact(other);
    }

    private void OnCollisionEnter(Collision collision)
    {
        HandleImpact(collision.collider);
    }

    private void HandleImpact(Collider other)
    {
        if (impacted || other == null || IsSourceCollider(other))
            return;

        impacted = true;
        PlayerStats player = other.GetComponentInParent<PlayerStats>();
        if (player != null)
        {
            player.TakeDamage(damage);
            PlayerMotor motor = player.GetComponent<PlayerMotor>();
            if (motor != null)
                motor.ApplyExternalImpulse(body.linearVelocity.normalized * knockback, 8f);
        }
        else
        {
            EnemyTarget enemy = other.GetComponentInParent<EnemyTarget>();
            if (enemy != null && (sourceTransform == null || enemy.transform != sourceTransform))
            {
                enemy.TakeImpactDamage(
                    damage,
                    null,
                    body.linearVelocity,
                    knockback,
                    0.2f);
            }
        }

        Destroy(gameObject);
    }

    private bool IsSourceCollider(Collider other)
    {
        Transform otherTransform = other.transform;
        return otherTransform == transform ||
               otherTransform.IsChildOf(transform) ||
               (sourceTransform != null &&
                (otherTransform == sourceTransform || otherTransform.IsChildOf(sourceTransform)));
    }

    private void OnDestroy()
    {
        if (source != null)
            source.UnregisterProjectile(this);
    }

    private static Material GetGlowMaterial()
    {
        if (sharedGlowMaterial != null)
            return sharedGlowMaterial;

        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null)
            shader = Shader.Find("Unlit/Color");
        if (shader == null)
            return null;

        sharedGlowMaterial = new Material(shader)
        {
            hideFlags = HideFlags.DontSave
        };
        Color glow = new Color(0.2f, 0.9f, 1f, 1f);
        if (sharedGlowMaterial.HasProperty(BaseColorId))
            sharedGlowMaterial.SetColor(BaseColorId, glow);
        if (sharedGlowMaterial.HasProperty(ColorId))
            sharedGlowMaterial.SetColor(ColorId, glow);
        if (sharedGlowMaterial.HasProperty(EmissionColorId))
        {
            sharedGlowMaterial.EnableKeyword("_EMISSION");
            sharedGlowMaterial.SetColor(EmissionColorId, glow * 2f);
        }

        return sharedGlowMaterial;
    }
}

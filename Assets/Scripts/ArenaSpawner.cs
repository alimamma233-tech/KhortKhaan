using UnityEngine;

public class ArenaSpawner : MonoBehaviour
{
    [Header("Spawn Config")]
    [SerializeField] private GameObject swarmerPrefab;
    [SerializeField] private GameObject dronePrefab;
    [SerializeField] private GameObject brutePrefab;
    [SerializeField] private DifficultyDirector director;
    public int maxActiveEnemies = 5;
    public float spawnInterval = 2.5f;
    public float spawnRadius = 12f;
    [SerializeField] private float creditPerSecond = 1f;
    [SerializeField] private float startingCredits = 12f;
    [SerializeField] private float minSpawnInterval = 0.35f;

    private float _timer;
    private float credits;

    private void Start()
    {
        credits = Mathf.Max(0f, startingCredits);
        if (director == null) director = FindAnyObjectByType<DifficultyDirector>();
    }

    private void Update()
    {
        float coefficient = director != null ? director.DifficultyCoefficient : 1f;
        credits += creditPerSecond * Mathf.Max(1f, coefficient) * Time.deltaTime;
        if (swarmerPrefab == null && dronePrefab == null && brutePrefab == null) return;

        int activeCount = FindObjectsByType<EnemyTarget>().Length;
        int scaledMax = Mathf.RoundToInt(maxActiveEnemies * Mathf.Lerp(1f, 1.8f, Mathf.Clamp01((coefficient - 1f) / 4f)));
        if (activeCount >= scaledMax)
        {
            _timer = 0f;
            return;
        }

        _timer += Time.deltaTime;
        float interval = Mathf.Max(minSpawnInterval, spawnInterval / Mathf.Sqrt(Mathf.Max(1f, coefficient)));
        if (_timer < interval) return;

        _timer = 0f;
        Vector2 direction = Random.insideUnitCircle;
        if (direction.sqrMagnitude < 0.0001f)
            direction = Vector2.right;
        else
            direction.Normalize();

        float outerRadius = Mathf.Max(0f, spawnRadius);
        float innerRadius = Mathf.Min(4f, outerRadius);
        float radius = Random.Range(innerRadius, outerRadius);
        Vector3 spawnPos = transform.position + new Vector3(direction.x * radius, 1f, direction.y * radius);
        GameObject prefab = SelectWeightedPrefab(coefficient);
        if (prefab == null) return;
        float cost = GetCost(prefab);
        if (credits < cost) return;
        credits -= cost;
        GameObject enemy = Instantiate(prefab, spawnPos, Quaternion.identity);
        EnemyTarget target = enemy.GetComponent<EnemyTarget>();
        EnemyChaser chaser = enemy.GetComponent<EnemyChaser>();
        if (director != null)
        {
            if (target != null) target.ApplyDifficultyScale(director.HealthScale);
            if (chaser != null) chaser.ApplyDifficultyScale(director.SpeedScale, director.DamageScale);
        }
    }

    private GameObject SelectWeightedPrefab(float coefficient)
    {
        float swarmerWeight = 70f;
        float droneWeight = Mathf.Clamp(coefficient * 12f, 12f, 42f);
        float bruteWeight = Mathf.Clamp((coefficient - 2f) * 18f, 0f, 28f);
        float roll = Random.Range(0f, swarmerWeight + droneWeight + bruteWeight);
        if (roll < swarmerWeight) return swarmerPrefab != null ? swarmerPrefab : dronePrefab != null ? dronePrefab : brutePrefab;
        if (roll < swarmerWeight + droneWeight) return dronePrefab != null ? dronePrefab : brutePrefab != null ? brutePrefab : swarmerPrefab;
        return brutePrefab != null ? brutePrefab : dronePrefab != null ? dronePrefab : swarmerPrefab;
    }

    private float GetCost(GameObject prefab)
    {
        if (prefab == brutePrefab) return 16f;
        if (prefab == dronePrefab) return 8f;
        return 4f;
    }
}
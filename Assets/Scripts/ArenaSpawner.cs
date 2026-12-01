using UnityEngine;

public class ArenaSpawner : MonoBehaviour
{
    [Header("Spawn Config")]
    public GameObject enemyPrefab;
    public int maxActiveEnemies = 5;
    public float spawnInterval = 2.5f;
    public float spawnRadius = 12f;

    private float _timer;

    private void Update()
    {
        if (enemyPrefab == null || maxActiveEnemies <= 0) return;

        int activeCount = FindObjectsByType<EnemyTarget>().Length;
        if (activeCount >= maxActiveEnemies)
        {
            _timer = 0f;
            return;
        }

        _timer += Time.deltaTime;
        if (_timer < Mathf.Max(0f, spawnInterval)) return;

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
        Instantiate(enemyPrefab, spawnPos, Quaternion.identity);
    }
}
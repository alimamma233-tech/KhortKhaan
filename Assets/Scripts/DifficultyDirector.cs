using UnityEngine;

public class DifficultyDirector : MonoBehaviour
{
    [SerializeField] private float baseCoefficient = 1f;
    [SerializeField] private float timeCoefficientPerMinute = 0.5f;
    [SerializeField] private float killCoefficientPerKill = 0.025f;
    [SerializeField] private float[] tierThresholds = { 2f, 4f, 7f, 11f };

    private float elapsed;
    private int kills;

    public float DifficultyCoefficient { get; private set; } = 1f;
    public int DifficultyTier { get; private set; }
    public float ElapsedTime => elapsed;

    private void Update()
    {
        elapsed += Time.deltaTime;
        PlayerStats player = FindAnyObjectByType<PlayerStats>();
        if (player != null) kills = player.Kills;
        DifficultyCoefficient = baseCoefficient + (elapsed / 60f) * timeCoefficientPerMinute + kills * killCoefficientPerKill;
        DifficultyTier = 0;
        for (int i = 0; i < tierThresholds.Length; i++)
            if (DifficultyCoefficient >= tierThresholds[i]) DifficultyTier = i + 1;
    }

    public float HealthScale => 1f + Mathf.Max(0f, DifficultyCoefficient - 1f) * 0.18f;
    public float SpeedScale => 1f + Mathf.Max(0f, DifficultyCoefficient - 1f) * 0.08f;
    public float DamageScale => 1f + Mathf.Max(0f, DifficultyCoefficient - 1f) * 0.12f;
}

using UnityEngine;

public class DifficultyDirector : MonoBehaviour
{
    [SerializeField] private float baseCoefficient = 1f;
    [SerializeField] private float timeCoefficientPerMinute = 0.5f;
    [SerializeField] private float killCoefficientPerKill = 0.025f;
    [SerializeField, Min(0f)] private float levelCoefficientPerLevel = 0.2f;
    [SerializeField, Min(0f)] private float coefficientPerFiveMinuteTier = 1.5f;
    [SerializeField, Min(0.5f)] private float escalationAlertDuration = 4f;
    [SerializeField] private float[] tierThresholds = { 2f, 4f, 7f, 11f };

    private float elapsed;
    private int kills;
    private int escalationTier;
    private float alertRemaining;
    private float playerSearchRemaining;
    private PlayerStats playerStats;

    public float DifficultyCoefficient { get; private set; } = 1f;
    public int DifficultyTier { get; private set; }
    public float ElapsedTime => elapsed;
    public float RunElapsedSeconds => elapsed;
    public int EscalationTier => escalationTier;
    public float EscalationAlertRemaining => alertRemaining;
    public float EscalationAlertProgress =>
        Mathf.Clamp01(alertRemaining / Mathf.Max(0.5f, escalationAlertDuration));
    public string RunTimerText
    {
        get
        {
            int totalSeconds = Mathf.FloorToInt(elapsed);
            return $"{totalSeconds / 60:00}:{totalSeconds % 60:00}";
        }
    }

    private void Start()
    {
        playerStats = FindAnyObjectByType<PlayerStats>();
    }

    private void Update()
    {
        if (playerStats == null)
        {
            playerSearchRemaining -= Time.unscaledDeltaTime;
            if (playerSearchRemaining <= 0f)
            {
                playerStats = FindAnyObjectByType<PlayerStats>();
                playerSearchRemaining = 1f;
            }
        }

        if (playerStats != null && !playerStats.IsRunActive)
            return;

        elapsed += Time.deltaTime;
        alertRemaining = Mathf.Max(0f, alertRemaining - Time.unscaledDeltaTime);
        if (playerStats != null)
            kills = playerStats.Kills;

        int nextEscalationTier = Mathf.FloorToInt(elapsed / 300f);
        if (nextEscalationTier > escalationTier)
        {
            escalationTier = nextEscalationTier;
            alertRemaining = escalationAlertDuration;
        }

        int playerLevel = playerStats != null ? playerStats.Level : 1;
        DifficultyCoefficient = baseCoefficient +
                                (elapsed / 60f) * timeCoefficientPerMinute +
                                kills * killCoefficientPerKill +
                                Mathf.Max(0, playerLevel - 1) * levelCoefficientPerLevel +
                                escalationTier * coefficientPerFiveMinuteTier;
        DifficultyTier = 0;
        for (int i = 0; i < tierThresholds.Length; i++)
            if (DifficultyCoefficient >= tierThresholds[i]) DifficultyTier = i + 1;
    }

    public float HealthScale => 1f + Mathf.Max(0f, DifficultyCoefficient - 1f) * 0.18f;
    public float SpeedScale => 1f + Mathf.Max(0f, DifficultyCoefficient - 1f) * 0.08f;
    public float DamageScale => 1f + Mathf.Max(0f, DifficultyCoefficient - 1f) * 0.12f;
}

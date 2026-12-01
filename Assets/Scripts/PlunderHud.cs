using UnityEngine;

[RequireComponent(typeof(PlayerStats))]
public class PlunderHud : MonoBehaviour
{
    private PlayerStats _stats;
    private PlayerCombat _combat;
    private DifficultyDirector _director;
    private ThirdPersonCamera _camera;

    private void Awake()
    {
        _stats = GetComponent<PlayerStats>();
        _combat = GetComponent<PlayerCombat>();
        _director = FindAnyObjectByType<DifficultyDirector>();
        Camera mainCamera = Camera.main;
        if (mainCamera != null)
            _camera = mainCamera.GetComponent<ThirdPersonCamera>();
        if (_camera == null)
            _camera = FindAnyObjectByType<ThirdPersonCamera>();
    }

    private void OnGUI()
    {
        if (_stats == null) return;

        GUI.Box(new Rect(14, 14, 310, 222), "KHORT'KHAAN // ARTIFACT TELEMETRY");
        GUI.Label(new Rect(24, 38, 250, 22), $"HP: {_stats.currentHealth:0} / {_stats.maxHealth:0}");
        GUI.Label(new Rect(24, 60, 250, 22), $"Kills (Plundered): {_stats.Kills}");
        GUI.Label(new Rect(24, 82, 250, 22), $"Damage: {_stats.GetAttackDamage():0.0} ({_stats.damageMultiplier:0.00}x)");
        GUI.Label(new Rect(24, 104, 250, 22), $"Speed Mult: {_stats.speedMultiplier:0.00}x");
        GUI.Label(new Rect(24, 126, 290, 22), $"Hunger Overclock: {_stats.HungerOverclockStacks}");
        float dash = _combat != null ? _combat.DashStrikeCooldownRemaining : 0f;
        float shock = _combat != null ? _combat.ShockwaveCooldownRemaining : 0f;
        GUI.Label(new Rect(24, 148, 290, 22), $"Dash-Strike: {dash:0.0}s  Shockwave: {shock:0.0}s");
        GUI.Label(new Rect(24, 170, 290, 22),
            $"Run: {_stats.RunTimer / 60f:00}:{_stats.RunTimer % 60f:00}  Difficulty: {(_director != null ? _director.DifficultyTier : 0)}");
        float grab = _combat != null ? _combat.GrabCooldownRemaining : 0f;
        float kineticThrow = _combat != null ? _combat.ThrowCooldownRemaining : 0f;
        GUI.Label(new Rect(24, 192, 290, 22), $"Grab: {grab:0.0}s  Throw: {kineticThrow:0.0}s");
        DrawCrosshair();
    }

    private void DrawCrosshair()
    {
        float pulse = _combat != null ? _combat.CrosshairPulseStrength : 0f;
        bool hasTarget = _camera != null && _camera.AimTarget != null;
        bool grabReady = _combat != null && _combat.IsGrabTargetInRange;
        float centerX = Screen.width * 0.5f;
        float centerY = Screen.height * 0.5f;
        float rangePulse = grabReady ? (Mathf.Sin(Time.unscaledTime * 8f) + 1f) * 0.75f : 0f;
        float gap = 5f + pulse * 4f + (grabReady ? 2f : 0f) + rangePulse;
        float length = 7f + pulse * 5f + rangePulse;
        const float thickness = 2f;
        Color previousColor = GUI.color;
        GUI.color = grabReady
            ? new Color(0.25f, 1f, 0.7f, 0.95f)
            : hasTarget ? new Color(1f, 0.82f, 0.28f, 0.95f) : new Color(0.9f, 0.96f, 1f, 0.85f);

        Texture2D pixel = Texture2D.whiteTexture;
        GUI.DrawTexture(new Rect(centerX - thickness * 0.5f, centerY - gap - length, thickness, length), pixel);
        GUI.DrawTexture(new Rect(centerX - thickness * 0.5f, centerY + gap, thickness, length), pixel);
        GUI.DrawTexture(new Rect(centerX - gap - length, centerY - thickness * 0.5f, length, thickness), pixel);
        GUI.DrawTexture(new Rect(centerX + gap, centerY - thickness * 0.5f, length, thickness), pixel);
        GUI.DrawTexture(new Rect(centerX - 1f, centerY - 1f, 2f, 2f), pixel);
        GUI.color = previousColor;
    }
}
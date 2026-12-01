using UnityEngine;

[RequireComponent(typeof(PlayerStats))]
public class PlunderHud : MonoBehaviour
{
    private PlayerStats _stats;
    private PlayerCombat _combat;
    private DifficultyDirector _director;

    private void Awake()
    {
        _stats = GetComponent<PlayerStats>();
        _combat = GetComponent<PlayerCombat>();
        _director = FindAnyObjectByType<DifficultyDirector>();
    }

    private void OnGUI()
    {
        if (_stats == null) return;

        GUI.Box(new Rect(14, 14, 310, 198), "KHORT'KHAAN // ARTIFACT TELEMETRY");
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
    }
}
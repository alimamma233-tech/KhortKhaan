using UnityEngine;

[RequireComponent(typeof(PlayerStats))]
public class PlunderHud : MonoBehaviour
{
    private PlayerStats _stats;

    private void Awake()
    {
        _stats = GetComponent<PlayerStats>();
    }

    private void OnGUI()
    {
        if (_stats == null) return;

        GUI.Box(new Rect(14, 14, 270, 128), "KHORT'KHAAN // ARTIFACT TELEMETRY");
        GUI.Label(new Rect(24, 38, 250, 22), $"HP: {_stats.currentHealth:0} / {_stats.maxHealth:0}");
        GUI.Label(new Rect(24, 60, 250, 22), $"Kills (Plundered): {_stats.Kills}");
        GUI.Label(new Rect(24, 82, 250, 22), $"Damage: {_stats.GetAttackDamage():0.0} ({_stats.damageMultiplier:0.00}x)");
        GUI.Label(new Rect(24, 104, 250, 22), $"Speed Mult: {_stats.speedMultiplier:0.00}x");
    }
}
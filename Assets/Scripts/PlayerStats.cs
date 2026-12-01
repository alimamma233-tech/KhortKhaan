using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public class PlayerStats : MonoBehaviour
{
    [Header("Base Stats")]
    public float maxHealth = 100f;
    public float currentHealth = 100f;
    public float baseAttackDamage = 25f;
    public float speedMultiplier = 1f;
    public float damageMultiplier = 1f;

    [Header("Per-Kill Scaling")]
    public float damagePercentPerKill = 0.02f;
    public float speedPercentPerKill = 0.01f;

    [Header("Kill Milestones")]
    public int[] milestones = { 10, 25, 50, 100, 250, 500, 1000, 2000, 5000 };
    public float milestoneDamageBonus = 0.15f;
    public float milestoneSpeedBonus = 0.08f;
    [SerializeField, Min(1)] private int killsPerLevel = 10;

    public int Kills { get; private set; }
    public int Level => 1 + Kills / Mathf.Max(1, killsPerLevel);
    public bool IsRunActive { get; private set; }
    private readonly HashSet<int> _triggeredMilestones = new HashSet<int>();

    public event Action<int, float, float> OnPlunderUpdated;
    public event Action<int> OnOverclockChanged;
    public event Action<int> OnLevelChanged;
    public event Action<float> OnDamageTaken;
    public event Action OnRunStarted;

    [Header("Hunger Overclock")]
    [SerializeField] private float overclockDecayPerSecond = 0.25f;
    [SerializeField] private int maxOverclockStacks = 10;
    public int HungerOverclockStacks { get; private set; }
    private float runTimer;

    public float RunTimer => runTimer;

    private void Update()
    {
        if (!IsRunActive) return;

        runTimer += Time.deltaTime;
        if (HungerOverclockStacks > 0)
        {
            float decay = overclockDecayPerSecond * Time.deltaTime;
            int previous = HungerOverclockStacks;
            HungerOverclockStacks = Mathf.Clamp(
                Mathf.CeilToInt(HungerOverclockStacks - decay),
                0,
                maxOverclockStacks);
            if (HungerOverclockStacks != previous)
                OnOverclockChanged?.Invoke(HungerOverclockStacks);
        }
    }

    private void Awake()
    {
        currentHealth = maxHealth;
    }

    public float GetAttackDamage()
    {
        return baseAttackDamage * damageMultiplier;
    }

    public void RegisterKill(int bonusFlatDamage = 0, float bonusSpeedMult = 0f, float bonusMaxHp = 0f)
    {
        int previousLevel = Level;
        Kills++;
        AddOverclockStack();

        damageMultiplier += damagePercentPerKill;
        speedMultiplier += speedPercentPerKill;

        if (bonusFlatDamage > 0)
        {
            baseAttackDamage += bonusFlatDamage;
        }

        if (bonusSpeedMult > 0f)
        {
            speedMultiplier += bonusSpeedMult;
        }

        if (bonusMaxHp > 0f)
        {
            maxHealth += bonusMaxHp;
            currentHealth = Mathf.Min(maxHealth, currentHealth + bonusMaxHp);
        }

        for (int i = 0; i < milestones.Length; i++)
        {
            int m = milestones[i];
            if (Kills >= m && !_triggeredMilestones.Contains(m))
            {
                _triggeredMilestones.Add(m);
                damageMultiplier += milestoneDamageBonus;
                speedMultiplier += milestoneSpeedBonus;
                currentHealth = Mathf.Min(maxHealth, currentHealth + 25f);
                Debug.Log($"[ARTIFACT SURGE] {m} kills reached! Dmg Mult: {damageMultiplier:F2}x | Spd Mult: {speedMultiplier:F2}x");
            }
        }

        if (Level != previousLevel)
            OnLevelChanged?.Invoke(Level);
        OnPlunderUpdated?.Invoke(Kills, damageMultiplier, speedMultiplier);
    }

    public void StartRun()
    {
        if (IsRunActive) return;
        IsRunActive = true;
        OnRunStarted?.Invoke();
    }

    public void ApplyHarvestDrop(PlunderPickup.DropType dropType, float bonusMaxHp, float bonusSpeedMult, float bonusDamageMult)
    {
        switch (dropType)
        {
            case PlunderPickup.DropType.BioOrgan_Vitality:
                maxHealth += bonusMaxHp;
                currentHealth = Mathf.Min(maxHealth, currentHealth + bonusMaxHp);
                break;
            case PlunderPickup.DropType.CyberGraft_Kinetic:
                speedMultiplier += bonusSpeedMult;
                break;
            case PlunderPickup.DropType.RunicTech_Core:
                damageMultiplier += bonusDamageMult;
                break;
        }

        OnPlunderUpdated?.Invoke(Kills, damageMultiplier, speedMultiplier);
    }

    public void AddOverclockStack()
    {
        int previous = HungerOverclockStacks;
        HungerOverclockStacks = Mathf.Min(maxOverclockStacks, HungerOverclockStacks + 1);
        if (HungerOverclockStacks != previous)
            OnOverclockChanged?.Invoke(HungerOverclockStacks);
    }

    public void TakeDamage(float amount)
    {
        float appliedDamage = Mathf.Min(currentHealth, Mathf.Max(0f, amount));
        if (appliedDamage <= 0f) return;

        currentHealth = Mathf.Max(0f, currentHealth - appliedDamage);
        OnDamageTaken?.Invoke(appliedDamage);
        if (currentHealth <= 0f)
        {
            ResetRun();
        }
    }

    public void ResetRun()
    {
        Scene active = SceneManager.GetActiveScene();
        SceneManager.LoadScene(active.buildIndex);
    }
}
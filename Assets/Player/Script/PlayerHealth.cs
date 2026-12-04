using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Player HP. Stored as a whole number in tenths of a heart-point (HealthScale = 10): the Inspector's maxHealth 10 and
/// the bed's +10 bonuses are in HP, MaxHealth / CurrentHealth are in tenths (10 HP = 100), and the UI shows the tenths
/// as they are (85 / 100). Damage is worked out in HP as a float and rounded to tenths only when it is taken off.
/// A hit: base damage (attack power - defense, at least 1, or a fixed base such as the gang's 2) -> evasion may ignore
/// it -> from base damage 2 up, each defense point takes 0.5 off (never below 0) -> rounded to tenths.
/// </summary>
[RequireComponent(typeof(PlayerControlLock))]
public sealed class PlayerHealth : MonoBehaviour
{
    /// <summary>Tenths per HP: MaxHealth, CurrentHealth, RestoreHealth and RestoreSavedHealth use this unit.</summary>
    public const int HealthScale = 10;

    [SerializeField, Min(1)] private int maxHealth = 10;
    [SerializeField, Min(0)] private int defense = 11;
    [SerializeField, Min(0f)] private float invincibilityDuration = .2f;

    private readonly Dictionary<string, int> maxHealthBonuses = new();
    /// <summary>In tenths (10 HP = 100). The base and the bonuses are kept in HP.</summary>
    public int MaxHealth { get { int total = maxHealth; foreach (int bonus in maxHealthBonuses.Values) total += bonus; return Mathf.Max(1, total) * HealthScale; } }
    public int Defense => defense;
    public int CurrentHealth { get; private set; }
    public bool IsDead => CurrentHealth <= 0;
    public event Action<int, int> HealthChanged;
    public event Action Died;
    public event Action Damaged;

    private PlayerControlLock playerControlLock;
    private float invincibilityEndTime;
    private static readonly Color EvadeColor = new(.75f, .92f, 1f);

    private void Awake()
    {
        playerControlLock = GetComponent<PlayerControlLock>();
        CurrentHealth = StartingHealth;
    }

    /// <summary>HP a new game / a revive starts with: half the maximum (100 tenths -> 50).</summary>
    public int StartingHealth => PercentOfMax(StartPercent);
    private const int StartPercent = 50;

    /// <summary>percent of MaxHealth in tenths, rounded up, worked out in whole numbers. Float maths gave one tenth
    /// too many (100 * .6f = 60.0000024, rounded up to 61), so a new game showed 61 and, after the first 1-HP hit, 51.</summary>
    public int PercentOfMax(int percent) => (MaxHealth * percent + 99) / 100;

    public void ReviveAfterSceneRestart()
    {
        if (!IsDead) return;
        CurrentHealth = StartingHealth;
        invincibilityEndTime = 0f;
        GetComponent<PlayerMovement2D>()?.ResetAfterRevive();
        playerControlLock.Release();
        HealthChanged?.Invoke(CurrentHealth, MaxHealth);
    }

    /// <summary>A hit with an attack power: base damage = attack power - this component's defense, at least 1.</summary>
    public void TakeDamage(int attackPower)
    {
        if (attackPower <= 0) return;
        TakeBaseDamage(Mathf.Max(1, attackPower - defense));
    }

    /// <summary>A hit whose base damage (in HP) is already known, e.g. the gang's fixed 2.</summary>
    public void TakeBaseDamage(int baseDamage)
    {
        if (baseDamage <= 0 || IsDead || Time.time < invincibilityEndTime) return;
        float damage = baseDamage;
        if (TryGetComponent(out PlayerStats stats)) // personal stats (inventory stat window); without them nothing changes
        {
            float ignore = stats.MonsterAttackIgnoreChance;
            if (ignore > 0f && (ignore >= 1f || UnityEngine.Random.value < ignore))
            {
                // Evasion: the hit never lands — no HP loss, invincibility, flash or hurt sound.
                MonsterDamageNumbers.ShowLabel(transform.position + new Vector3(0f, 1.7f, 0f), "회피", EvadeColor, .9f);
                return;
            }
            // Defense: a fixed amount per point, only on hits of 2 or more (a 1-damage hit stays 1).
            if (baseDamage >= PlayerStats.DefenseMinimumHit) damage = Mathf.Max(0f, damage - stats.DamageReduction);
        }

        int lost = (int)Math.Round(damage * HealthScale, MidpointRounding.AwayFromZero);
        CurrentHealth = Mathf.Max(0, CurrentHealth - lost);
        invincibilityEndTime = Time.time + invincibilityDuration;
        PrototypeScreenEffects.TriggerDamageFlash();
        GameSoundService.PlayPlayerDamage();
        HealthChanged?.Invoke(CurrentHealth, MaxHealth);

        Damaged?.Invoke();
        if (!IsDead) return;
        playerControlLock.Acquire();
        Died?.Invoke();
    }

    /// <summary>Bonus in HP (the bed's +10 is 10 HP = 100 tenths).</summary>
    public void SetMaxHealthBonus(string source, int amount)
    {
        if (maxHealthBonuses.TryGetValue(source, out int previous) && previous == amount) return;
        maxHealthBonuses[source] = Mathf.Max(0, amount);
        CurrentHealth = Mathf.Min(CurrentHealth, MaxHealth);
        HealthChanged?.Invoke(CurrentHealth, MaxHealth);
    }

    /// <summary>amount and the result are in tenths.</summary>
    public int RestoreHealth(int amount)
    {
        if (IsDead || amount <= 0) return 0;
        int restored = Mathf.Min(amount, MaxHealth - CurrentHealth);
        if (restored <= 0) return 0;
        CurrentHealth += restored;
        HealthChanged?.Invoke(CurrentHealth, MaxHealth);
        return restored;
    }

    // Save adapters restore current HP separately from the base maximum and growth sources. amount is in tenths.
    public void RestoreSavedHealth(int amount)
    {
        CurrentHealth = Mathf.Clamp(amount, 0, MaxHealth);
        HealthChanged?.Invoke(CurrentHealth, MaxHealth);
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(PlayerControlLock))]
public sealed class PlayerHealth : MonoBehaviour
{
    [SerializeField, Min(1)] private int maxHealth = 10;
    [SerializeField, Min(0)] private int defense = 11;
    [SerializeField, Min(0f)] private float invincibilityDuration = .2f;

    private readonly Dictionary<string, int> maxHealthBonuses = new();
    public int MaxHealth { get { int total = maxHealth; foreach (int bonus in maxHealthBonuses.Values) total += bonus; return Mathf.Max(1, total); } }
    public int Defense => defense;
    public int CurrentHealth { get; private set; }
    public bool IsDead => CurrentHealth <= 0;
    public event Action<int, int> HealthChanged;
    public event Action Died;
    public event Action Damaged;

    private PlayerControlLock playerControlLock;
    private float invincibilityEndTime;
    private double defenseCarry;
    private static readonly Color EvadeColor = new(.75f, .92f, 1f);

    private void Awake()
    {
        playerControlLock = GetComponent<PlayerControlLock>();
        CurrentHealth = Mathf.CeilToInt(MaxHealth * .6f);
    }

    public void ReviveAfterSceneRestart()
    {
        if (!IsDead) return;
        CurrentHealth = Mathf.CeilToInt(MaxHealth * .6f);
        invincibilityEndTime = 0f;
        GetComponent<PlayerMovement2D>()?.ResetAfterRevive();
        playerControlLock.Release();
        HealthChanged?.Invoke(CurrentHealth, MaxHealth);
    }

    public void TakeDamage(int attackPower)
    {
        if (attackPower <= 0 || IsDead || Time.time < invincibilityEndTime) return;
        int damage = Mathf.Max(1, attackPower - defense);
        if (TryGetComponent(out PlayerStats stats)) // personal stats (inventory stat window); without them nothing changes
        {
            float ignore = stats.MonsterAttackIgnoreChance;
            if (ignore > 0f && (ignore >= 1f || UnityEngine.Random.value < ignore))
            {
                // Evasion: the hit never lands — no HP loss, invincibility, flash or hurt sound.
                MonsterDamageNumbers.ShowLabel(transform.position + new Vector3(0f, 1.7f, 0f), "회피", EvadeColor, .9f);
                return;
            }
            float reduction = stats.DamageReduction;
            if (reduction > 0f)
            {
                // Defense: the fractional part carries over between hits so small hits are reduced on average too.
                // Rounded: float percentages (.01f is 0.0099999998) would otherwise drift the carry over many hits.
                defenseCarry += damage * Math.Round(reduction, 6);
                int cut = (int)Math.Floor(defenseCarry + 1e-9);
                defenseCarry -= cut;
                damage = Mathf.Max(1, damage - cut);
            }
        }

        CurrentHealth = Mathf.Max(0, CurrentHealth - damage);
        invincibilityEndTime = Time.time + invincibilityDuration;
        PrototypeScreenEffects.TriggerDamageFlash();
        GameSoundService.PlayPlayerDamage();
        HealthChanged?.Invoke(CurrentHealth, MaxHealth);

        Damaged?.Invoke();
        if (!IsDead) return;
        playerControlLock.Acquire();
        Died?.Invoke();
    }

    public void SetMaxHealthBonus(string source, int amount)
    {
        if (maxHealthBonuses.TryGetValue(source, out int previous) && previous == amount) return;
        maxHealthBonuses[source] = Mathf.Max(0, amount);
        CurrentHealth = Mathf.Min(CurrentHealth, MaxHealth);
        HealthChanged?.Invoke(CurrentHealth, MaxHealth);
    }

    public int RestoreHealth(int amount)
    {
        if (IsDead || amount <= 0) return 0;
        int restored = Mathf.Min(amount, MaxHealth - CurrentHealth);
        if (restored <= 0) return 0;
        CurrentHealth += restored;
        HealthChanged?.Invoke(CurrentHealth, MaxHealth);
        return restored;
    }

    // Save adapters restore current HP separately from the base maximum and growth sources.
    public void RestoreSavedHealth(int amount)
    {
        CurrentHealth = Mathf.Clamp(amount, 0, MaxHealth);
        HealthChanged?.Invoke(CurrentHealth, MaxHealth);
    }
}

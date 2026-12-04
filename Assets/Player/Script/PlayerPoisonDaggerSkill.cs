using System;
using BehindTheGear.HideOut;
using UnityEngine;

[DisallowMultipleComponent, RequireComponent(typeof(PlayerInputReader), typeof(PlayerSkills))]
/// <summary>E: throw one of five poison flasks (5/5). Each throw spends a flask; they do not refill on their own,
/// exactly like the grenades. The count is part of the save (extension key "player_poison_flasks_v1").</summary>
public sealed class PlayerPoisonDaggerSkill : MonoBehaviour, IHideOutSaveParticipant
{
    public const int FlaskCapacity = 5;
    private const float ThrowInterval = .45f; // short gap between throws, same as the grenades
    private int remainingFlasks = FlaskCapacity;
    public int Remaining => remainingFlasks;
    public int Capacity => FlaskCapacity;
    /// <summary>Restocks the flasks (for a future refill point, e.g. Selena or the base).</summary>
    public void Refill(int amount = FlaskCapacity) => remainingFlasks = Mathf.Clamp(remainingFlasks + Mathf.Max(0, amount), 0, FlaskCapacity);
    [SerializeField] private PoisonDaggerSettings settings;
    private PlayerSkills skills;
    private PlayerMeleeAttack melee;
    private PlayerSpriteFacing facing;
    private PlayerInputReader input;
    private Collider2D ownerCollider;
    private float readyAt;
    public PoisonDaggerSettings Settings
    {
        get { if (settings == null) settings = Resources.Load<PoisonDaggerSettings>(PoisonDaggerSettings.ResourcePath); return settings; }
        set => settings = value;
    }
    public float Cooldown => ThrowInterval;
    public float CooldownRemaining => Mathf.Max(0, readyAt - Time.unscaledTime);
    public int ManaCost => Mathf.CeilToInt((GetComponent<PlayerMana>()?.MaxMana ?? 100) * .1f);
    public bool CanUse => isActiveAndEnabled && Settings != null && skills != null && skills.CanUseSkills;
    private void Awake()
    {
        if (settings == null) settings = Resources.Load<PoisonDaggerSettings>(PoisonDaggerSettings.ResourcePath);
        skills = GetComponent<PlayerSkills>(); melee = GetComponent<PlayerMeleeAttack>();
        facing = GetComponent<PlayerSpriteFacing>(); input = GetComponent<PlayerInputReader>(); ownerCollider = GetComponent<Collider2D>();
    }
    public bool TryThrow()
    {
        if (!CanUse || CooldownRemaining > 0 || remainingFlasks <= 0) return false; // the flask sprite is built in code
        if (GetComponent<PlayerMana>() is not PlayerMana mana || !mana.TrySpend(ManaCost)) return false;
        Vector2 direction = facing != null ? facing.AimDirection : input.AimDirection;
        if (direction.sqrMagnitude < .001f) direction = Vector2.right;
        direction.Normalize();
        Vector2 center = ownerCollider != null ? ownerCollider.bounds.center : transform.position;
        Vector2 origin = center + direction * settings.spawnOffset;
        int attack = melee != null ? melee.SkillBaseDamage : 10;
        int direct = Snapshot(attack, settings.hitDamageMultiplier), poison = Snapshot(attack, settings.poisonDamageMultiplier);
        readyAt = Time.unscaledTime + ThrowInterval;
        remainingFlasks--;
        skills.BreakStealth();
        PlayerPoisonDaggerProjectile.Launch(origin + direction * settings.centerLeadDistance, direction, gameObject, settings, direct, poison);
        return true;
    }
    [Serializable] private sealed class FlaskSave { public int version = 1; public int remaining; }
    public string SaveKey => "player_poison_flasks_v1";
    public string CaptureJson() => JsonUtility.ToJson(new FlaskSave { remaining = remainingFlasks });
    public void ValidateJson(string json)
    {
        var data = JsonUtility.FromJson<FlaskSave>(json);
        if (data == null || data.version != 1 || data.remaining < 0 || data.remaining > FlaskCapacity)
            throw new ArgumentException("독약병 저장 개수가 올바르지 않습니다.");
    }
    public void RestoreJson(string json) { ValidateJson(json); remainingFlasks = JsonUtility.FromJson<FlaskSave>(json).remaining; }
    private static int Snapshot(int attack, float multiplier) => multiplier <= 0 ? 0 : Mathf.Max(1, Mathf.RoundToInt(attack * multiplier));
}

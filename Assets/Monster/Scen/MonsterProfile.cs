using UnityEngine;

public enum MonsterRank { Common = 0, Elite = 1, MiniBoss = 2, Boss = 3, Swarm = 4 }

/// <summary>
/// Per-monster tuning data applied to a MonsterFollowController (HP, attack, speed, lunge, animation, body size).
/// The first profile is Resources/Monsters/Wildcat (살쾡이): fast, fragile, weak, attacks often and comes in packs.
/// </summary>
/// <summary>One 잡화 (misc material) a monster can drop. Higher weight = picked more often among the profile's entries.</summary>
[System.Serializable]
public sealed class MonsterLootEntry
{
    public InventoryItemDefinition item;
    [Min(0f)] public float weight = 1f;
}

[CreateAssetMenu(menuName = "BehindTheGear/Monster Profile", fileName = "MonsterProfile")]
public sealed class MonsterProfile : ScriptableObject
{
    [Tooltip("Name shown in logs and test messages.")]
    public string displayName = "Monster";

    [Tooltip("잡몹(Common) / 중간 몹(Elite) / 중간 보스(MiniBoss) / 보스(Boss): picks the reward row in Resources/Monsters/RewardTable.")]
    public MonsterRank rank = MonsterRank.Common;

    [Tooltip("Hit / death voice set (DarkSoundCues): Gang, Wildcat or Volt.")]
    public MonsterSoundSet soundSet = MonsterSoundSet.Gang;

    [Header("Stats")]
    [Min(1)] public int maxHealth = 20;
    [Tooltip("0 = use maxHealth. Above 0: HP = the player's current melee damage x this, set when the monster is placed "
        + "(the Forest gang uses x2 through ConfigureOpeningHealth; the lieutenant uses x8).")]
    [Min(0)] public int playerHitsToKill;
    [Min(1)] public int attackPower = 8;
    [Min(0f)] public float moveSpeed = 5.5f;
    [Tooltip("Pause after the attack animation before the next attack (GangB uses 0.7).")]
    [Min(.01f)] public float attackRecovery = .6f;

    [Header("Lunge (no wind-up dash toward the player)")]
    public bool lunge = true;
    [Tooltip("Start a lunge when the player is within this horizontal distance.")]
    [Min(0f)] public float lungeTriggerDistance = 4.5f;
    [Min(0f)] public float lungeSpeed = 12f;
    [Min(0f)] public float lungeDuration = .22f;
    [Min(0f)] public float lungeCooldown = 2.5f;

    [Header("Look and Body")]
    [Tooltip("Override controller that keeps the shared Idle/Walk/Attack/Damaged/Dead state names.")]
    public RuntimeAnimatorController animatorController;
    [Tooltip("Multiplies the cloned monster's scale (the Forest monster is 0.9). Colliders shrink with it.")]
    [Min(.1f)] public float visualScale = 1f;
    [Tooltip("Show a small HP bar above the monster (MonsterHealthBar).")]
    public bool showHealthBar;
    [Tooltip("HP bar length in sprite pixels (11 px = 1 unit). 0 = keep the bar's own setting (12).")]
    [Min(0)] public int healthBarWidthPixels;
    [Tooltip("HP bar thickness in sprite pixels. 0 = keep the bar's own setting (1).")]
    [Min(0)] public int healthBarHeightPixels;
    [Tooltip("Brass diamond in front of the bar: marks a 중간 몹 (elite).")]
    public bool healthBarRankMark;
    [Tooltip("SpriteRenderer sorting order. Smaller monsters use higher numbers so they draw in front (GangB in the scenes is 1).")]
    public int sortingOrder = 1;

    [Header("Crowding")]
    [Tooltip("Do not push through other monsters: wait behind a monster that is closer to the player instead of overlapping it.")]
    public bool keepSpacing;
    [Tooltip("Minimum horizontal gap to another monster ahead (world units).")]
    [Min(0f)] public float spacing = 1.6f;
    public Vector2 bodySize = new(2.6f, 1.8f);
    public Vector2 bodyOffset = new(0f, -1.1f);
    public Vector2 attackRangeSize = new(4f, 3f);
    public Vector2 attackRangeOffset = new(0f, -.6f);

    [Header("Field placement (WildcatFieldSpawner)")]
    [Tooltip("How many are placed in the Forest when combat starts. 0 = none.")]
    [Min(0)] public int fieldCount = 5;
    [Tooltip("Random horizontal distance from the story monster each one is placed next to.")]
    [Min(0f)] public float fieldSpread = 3f;
    [Tooltip("Never placed closer than this to the player.")]
    [Min(0f)] public float fieldMinPlayerDistance = 5f;

    [Header("Pack (development test spawn)")]
    [Min(1)] public int packSize = 3;
    [Min(0f)] public float packSpacing = .9f;
    [Tooltip("Each pack member moves at moveSpeed x (1 +/- this), so they do not stack on one pixel.")]
    [Range(0f, .5f)] public float speedJitter = .1f;

    [Header("Loot: 잡화 (facility upgrade materials)")]
    [Tooltip("What this kind of monster drops (살쾡이: 털뭉치, 가죽). How often and how many comes from the rank row in "
        + "Resources/Monsters/RewardTable (miscChance, miscCount). Empty = 붉은 천조각, the gang's drop.")]
    public MonsterLootEntry[] miscLoot = System.Array.Empty<MonsterLootEntry>();
}

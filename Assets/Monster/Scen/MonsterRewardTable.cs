using System;
using System.Linq;
using UnityEngine;

/// <summary>Monster EXP rewards and the player level curve, tuned in Resources/Monsters/RewardTable.</summary>
[CreateAssetMenu(menuName = "BehindTheGear/Monster Reward Table", fileName = "RewardTable")]
public sealed class MonsterRewardTable : ScriptableObject
{
    public const string ResourcePath = "Monsters/RewardTable";

    [Serializable]
    public sealed class Entry
    {
        public MonsterRank rank;
        [Tooltip("Experience (EXP) dropped (min..max, inclusive). (0, 0) = no EXP. Negative (-1, -1) = the built-in amount for the rank.")]
        public Vector2Int experience = new(-1, -1);
    }

    [Tooltip("Large EXP amounts are split over at most this many EXP pickups.")]
    [Min(1)] public int maxExperiencePickups = 5;

    [Header("Player level (read by PlayerLevel)")]
    [Tooltip("EXP needed to go from level 1 to level 2.")]
    [Min(1)] public int firstLevelExperience = 20;
    [Tooltip("Every further level needs this much more EXP than the one before.")]
    [Min(0)] public int experiencePerLevel = 12;
    [Tooltip("Every further level also multiplies the first-level amount by this (1 = no extra growth).")]
    [Min(1f)] public float experienceGrowth = 1.12f;
    [Min(1)] public int maxLevel = 30;
    [Tooltip("Action points (AP) granted for each level gained.")]
    [Min(0)] public int actionPointsPerLevel = 1;

    public Entry[] entries =
    {
        new() { rank = MonsterRank.Swarm },
        new() { rank = MonsterRank.Common },
        new() { rank = MonsterRank.Elite },
        new() { rank = MonsterRank.MiniBoss },
        new() { rank = MonsterRank.Boss },
    };

    public Entry For(MonsterRank rank) => entries?.FirstOrDefault(e => e != null && e.rank == rank) ?? entries?.FirstOrDefault();

    /// <summary>EXP range of an entry. Negative (the field default, also for a table saved before EXP existed) uses the
    /// rank default; (0, 0) means the rank drops no EXP.</summary>
    public Vector2Int ExperienceFor(Entry entry)
    {
        if (entry == null) return Vector2Int.zero;
        if (entry.experience.x < 0 && entry.experience.y < 0) return DefaultExperience(entry.rank);
        return new Vector2Int(Mathf.Max(0, entry.experience.x), Mathf.Max(0, entry.experience.y));
    }

    /// <summary>Weak monsters give little EXP; each rank above gives clearly more.</summary>
    public static Vector2Int DefaultExperience(MonsterRank rank) => rank switch
    {
        MonsterRank.Swarm => new Vector2Int(2, 3),
        MonsterRank.Common => new Vector2Int(6, 8),
        MonsterRank.Elite => new Vector2Int(20, 26),
        MonsterRank.MiniBoss => new Vector2Int(60, 80),
        MonsterRank.Boss => new Vector2Int(180, 240),
        _ => new Vector2Int(6, 8),
    };

    /// <summary>EXP needed to leave `level` (1-based). 0 once the maximum level is reached.</summary>
    public int ExperienceToNext(int level)
    {
        if (level >= maxLevel) return 0;
        int steps = Mathf.Max(0, level - 1);
        double need = firstLevelExperience * Math.Pow(Mathf.Max(1f, experienceGrowth), steps) + (double)experiencePerLevel * steps;
        return (int)Math.Min(1_000_000d, Math.Max(1d, Math.Round(need)));
    }
}

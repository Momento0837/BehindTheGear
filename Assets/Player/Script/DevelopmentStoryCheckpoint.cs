#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Reflection;
using UnityEngine;

/// <summary>
/// Development scene shortcuts (Ctrl+1/2/3, F5, the network travel helper) put the player where the story would have
/// them at that point, so a skipped part still counts: e.g. Ctrl+2 to the garbage yard without fighting in the Forest
/// still arrives at Lv 2 with the 1 AP the Forest fight gives (and the AP guide shows), and Ctrl+1 back to the Forest
/// starts like a new game again (full start HP, Lv 1, no AP, empty bag) instead of keeping the wounds and loot.
///
/// The EXP of each story fight is the average drop of its monsters in Resources/Monsters/RewardTable (gang = Common,
/// wildcat = Swarm), run through the real level curve: Forest #1 (3 gang + the wildcat field count) and #6 숲
/// (10 wildcats + 2 gang). AP from levels only: the chance-based AP drops of single monsters are not added.
/// Memory only: no save slot is read or written.
/// </summary>
public static class DevelopmentStoryCheckpoint
{
    public enum Point
    {
        NewGame,       // Forest #1 before the fight (Ctrl+1)
        AfterForest,   // garbage yard (Ctrl+2), the base (Ctrl+3) and the network up to #6 before its fight
        AfterForestSix // 녹슨 제재소 (F5): #6 숲 cleared
    }

    public static string Apply(Point point)
    {
        var current = PlayerTargetRegistry.Current;
        var inventory = current != null ? current.GetComponentInParent<PlayerInventory>() : null;
        if (inventory == null) inventory = UnityEngine.Object.FindFirstObjectByType<PlayerInventory>();
        if (inventory == null) return "";
        var owner = inventory.gameObject;
        var table = PlayerLevel.Table;

        float experience = 0f;
        if (point >= Point.AfterForest)
        {
            var wildcat = Resources.Load<MonsterProfile>(WildcatFieldSpawner.ProfilePath);
            experience += Average(table, MonsterRank.Common) * StorySceneFlow.ForestOneGang
                + Average(table, MonsterRank.Swarm) * (wildcat != null ? wildcat.fieldCount : 0);
        }
        if (point >= Point.AfterForestSix)
            experience += Average(table, MonsterRank.Swarm) * StorySceneFlow.ForestSixWildcats
                + Average(table, MonsterRank.Common) * StorySceneFlow.ForestSixGang;
        int exp = Mathf.RoundToInt(experience), level = 1;
        while (true)
        {
            int need = table.ExperienceToNext(level);
            if (need <= 0 || exp < need) break;
            exp -= need;
            level++;
        }
        int points = (level - 1) * Mathf.Max(0, table.actionPointsPerLevel);

        // Level without the level-up fanfare (the same path a loaded save takes), then the stats: all 0, AP to spend.
        PlayerLevel.EnsureOn(owner).RestoreJson("{\"version\":1,\"level\":" + level + ",\"experience\":" + exp + "}");
        SetStats(inventory.Stats != null ? inventory.Stats : owner.GetComponent<PlayerStats>(), points);
        GameStartGuide.ResetStatPointsGuide();

        if (point == Point.NewGame)
        {
            // A new game's bag: nothing carried, nothing worn, no quick slots.
            inventory.ClearForRestore();
            inventory.RestoreEquipmentAndQuickSlots(new InventoryItemDefinition[6], new InventoryItemDefinition[inventory.QuickSlotCount]);
            inventory.NotifyContentsChanged();
        }
        if (point != Point.AfterForestSix)
        {
            // Start HP and full MP. Later points keep the body as it is (the base / the network own it by then).
            var health = owner.GetComponent<PlayerHealth>();
            if (health != null) health.RestoreSavedHealth(health.StartingHealth);
            var mana = owner.GetComponent<PlayerMana>();
            if (mana != null) mana.RestoreMana(mana.MaxMana);
        }
        return " (진행: Lv " + level + ", AP " + points + ")";
    }

    private static float Average(MonsterRewardTable table, MonsterRank rank)
    {
        var range = table.ExperienceFor(table.For(rank));
        return (range.x + range.y) * .5f;
    }

    // PlayerStats has no setter for a checkpoint (only +1 / -1 by the player); set its fields and raise Changed.
    private static readonly string[] StatFields = { "evasion", "stealth", "attack", "defense", "persuasion" };

    private static void SetStats(PlayerStats stats, int points)
    {
        if (stats == null) return;
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(PlayerStats);
        foreach (string name in StatFields) type.GetField(name, Flags)?.SetValue(stats, 0);
        type.GetField("availablePoints", Flags)?.SetValue(stats, Mathf.Max(0, points));
        (type.GetField("Changed", Flags)?.GetValue(stats) as Action)?.Invoke();
    }
}
#endif

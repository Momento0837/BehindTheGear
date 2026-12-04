using UnityEngine;

/// <summary>Rolls MonsterRewardTable for a defeated monster and scatters the pickups. Called from MonsterFollowController.Die.</summary>
public static class MonsterRewards
{
    private static MonsterRewardTable table;

    public static void Drop(Vector3 position, MonsterRank rank)
    {
        if (table == null) table = Resources.Load<MonsterRewardTable>(MonsterRewardTable.ResourcePath);
        var entry = table != null ? table.For(rank) : null;
        if (entry == null) return;

        // EXP drops with the same pop-and-fall as coins; the amount depends on the monster's rank.
        // A player already at the maximum level gets none (it could never be used).
        var playerLevel = Object.FindFirstObjectByType<PlayerLevel>();
        if (playerLevel == null || !playerLevel.IsMaxLevel) Scatter(RewardPickup.Kind.Experience, Roll(table.ExperienceFor(entry)), position, table.maxExperiencePickups, 2);
        if (Random.value < entry.coinChance)
            Scatter(RewardPickup.Kind.Coin, Roll(entry.coins), position, table.maxCoinPickups);
        // AP only comes from levelling up now (it buys personal stats); monsters no longer drop it. The table's
        // actionPointChance / actionPoints stay in the asset, unused.
        if (table.basePart != null && Random.value < entry.basePartChance)
        {
            // Same path as the existing monster loot: an inventory item pickup.
            var drop = new GameObject("Monster Loot");
            drop.transform.position = position + new Vector3(Random.Range(-.4f, .4f), .5f, 0f);
            drop.AddComponent<WorldItemPickup>().Configure(table.basePart, Roll(entry.baseParts));
        }
    }

    /// <summary>
    /// 잡화 drop of a defeated monster: one roll of the rank's miscChance, then miscCount items picked by weight from
    /// the monster's own loot list (털뭉치·가죽 for 살쾡이). Monsters without a list drop 붉은 천조각 (the gang).
    /// Only 잡화 drops for now; consumables and equipment from the design sheet are not rolled yet.
    /// </summary>
    public static void DropMisc(Vector3 position, MonsterRank rank, MonsterLootEntry[] loot)
    {
        if (table == null) table = Resources.Load<MonsterRewardTable>(MonsterRewardTable.ResourcePath);
        var entry = table != null ? table.For(rank) : null;
        float chance = entry != null ? entry.miscChance : .6f;
        if (Random.value >= chance) return;
        int count = Mathf.Max(0, Roll(entry != null ? entry.miscCount : new Vector2Int(1, 2)));
        if (count == 0) return;

        var items = new System.Collections.Generic.List<InventoryItemDefinition>();
        var weights = new System.Collections.Generic.List<float>();
        float total = 0f;
        foreach (var candidate in loot ?? System.Array.Empty<MonsterLootEntry>())
        {
            if (candidate == null || candidate.item == null || candidate.weight <= 0f) continue;
            items.Add(candidate.item); weights.Add(candidate.weight); total += candidate.weight;
        }
        if (items.Count == 0)
        {
            var cloth = Resources.Load<InventoryItemDefinition>("Story/RedCloth");
            if (cloth == null) { Debug.LogError("Missing monster drop: Resources/Story/RedCloth"); return; }
            items.Add(cloth); weights.Add(1f); total = 1f;
        }

        var amounts = new int[items.Count];
        for (int i = 0; i < count; i++)
        {
            float pick = Random.value * total;
            int index = 0;
            while (index < items.Count - 1 && pick >= weights[index]) { pick -= weights[index]; index++; }
            amounts[index]++;
        }
        // One pickup per kind (it carries the amount), spread a little so two kinds do not sit on one spot.
        int placed = 0;
        for (int i = 0; i < items.Count; i++)
        {
            if (amounts[i] <= 0) continue;
            var drop = new GameObject("Monster Loot");
            drop.transform.position = position + new Vector3(placed * .45f, .5f, 0f);
            drop.AddComponent<WorldItemPickup>().Configure(items[i], amounts[i]);
            placed++;
        }
    }

    private static int Roll(Vector2Int range) => Random.Range(Mathf.Min(range.x, range.y), Mathf.Max(range.x, range.y) + 1);

    // Splits `total` over up to `maxPickups` pickups that pop up and fall around the monster.
    // `minimumValue` keeps tiny amounts together (2-3 EXP from a weak monster is one shard, not three).
    private static void Scatter(RewardPickup.Kind kind, int total, Vector3 position, int maxPickups, int minimumValue = 1)
    {
        if (total <= 0) return;
        int count = Mathf.Clamp(total / Mathf.Max(1, minimumValue), 1, Mathf.Max(1, maxPickups));
        for (int i = 0; i < count; i++)
        {
            int value = total / count + (i < total % count ? 1 : 0);
            var velocity = new Vector2(Random.Range(-2.2f, 2.2f), Random.Range(5f, 7.5f));
            RewardPickup.Spawn(kind, value, position + new Vector3(0f, .6f, 0f), velocity);
        }
    }
}

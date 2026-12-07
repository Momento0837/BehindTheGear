using UnityEngine;

/// <summary>Scatters the rank's EXP among pickups at the defeated monster.</summary>
public static class MonsterRewards
{
    public static void Drop(Vector3 position, MonsterRank rank)
    {
        var player = PlayerTargetRegistry.Current;
        if (player != null && player.GetComponentInParent<PlayerLevel>() is PlayerLevel level && level.IsMaxLevel) return;
        var table = PlayerLevel.Table;
        var range = table.ExperienceFor(table.For(rank));
        int total = Random.Range(Mathf.Min(range.x, range.y), Mathf.Max(range.x, range.y) + 1);
        if (total <= 0) return;

        // A 2–3 EXP reward stays together. Larger rewards share their full value over at most five pickups.
        int count = Mathf.Clamp(total / 2, 1, Mathf.Max(1, table.maxExperiencePickups));
        for (int i = 0; i < count; i++)
        {
            int value = total / count + (i < total % count ? 1 : 0);
            var velocity = new Vector2(Random.Range(-2.2f, 2.2f), Random.Range(5f, 7.5f));
            RewardPickup.Spawn(value, position + new Vector3(0f, .6f, 0f), velocity);
        }
    }
}

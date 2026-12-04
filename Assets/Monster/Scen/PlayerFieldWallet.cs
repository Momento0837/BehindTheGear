using BehindTheGear.HideOut;
using UnityEngine;

/// <summary>
/// Coins picked up in the field. They are added to the base state (HideOutPlayerBridge.State) through the bridge's
/// normal memory transaction as soon as an initialized bridge is on the player (the direct-run sandbox too); until then
/// (e.g. chapter 1 before the first base visit) they wait here. Nothing is written to disk: the bed save keeps them.
/// AP is not a base currency any more: it is paid at once as personal stat points (PlayerStats.AvailablePoints, spent
/// in the inventory's stat window and saved with the other stats), so facilities never ask for it.
/// The wallet lives on the player, so starting a new game / returning to the menu (which disposes the player) clears it.
/// </summary>
[DisallowMultipleComponent]
public sealed class PlayerFieldWallet : MonoBehaviour
{
    public int PendingCoins { get; private set; }

    private HideOutPlayerBridge bridge;

    public void Add(RewardPickup.Kind kind, int amount)
    {
        if (amount <= 0) return;
        // EXP is not base currency: RewardPickup hands it to PlayerLevel, which pays level-up AP through this wallet.
        if (kind == RewardPickup.Kind.Coin) PendingCoins += amount;
        else if (kind == RewardPickup.Kind.ActionPoint)
        {
            var inventory = GetComponent<PlayerInventory>();
            var stats = inventory != null && inventory.Stats != null ? inventory.Stats : GetComponent<PlayerStats>();
            if (stats == null) stats = gameObject.AddComponent<PlayerStats>();
            stats.AddPoints(amount);
        }
    }

    private void LateUpdate()
    {
        if (PendingCoins == 0) return;
        if (bridge == null) bridge = GetComponent<HideOutPlayerBridge>();
        if (bridge == null || !bridge.Initialized || bridge.IsSaving) return;

        int coins = PendingCoins;
        // Change refuses a second command in the same frame; anything not applied simply waits for the next frame.
        bool applied = bridge.Change(s =>
        {
            s.coins = checked(s.coins + coins);
            return $"필드 보상 · 코인 +{coins}";
        });
        if (!applied) return;
        PendingCoins -= coins;
    }
}

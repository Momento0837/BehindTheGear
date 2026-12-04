using System;
using System.Collections.Generic;

namespace BehindTheGear.HideOut
{
    public enum Facility { Clinic, Bed, Dummy, Storage, Potions, Gym, Dining, Workshop }

    [Serializable] public sealed class ItemStack
    {
        public string id = "";
        public int count;
        public ItemStack() { }
        public ItemStack(string id, int count) { this.id = id; this.count = count; }
        public bool Empty => string.IsNullOrEmpty(id) || count <= 0;
    }
    [Serializable] public sealed class MaterialCost { public string itemId = "hideout_scrap"; public int amount = 2; }
    [Serializable] public sealed class UpgradeCost
    {
        public int coins = 10, actionPoints = 1;
        public MaterialCost[] materials = { new MaterialCost() };
    }
    [Serializable] public sealed class FacilityDefinition
    {
        public Facility facility;
        public string title;
        public UpgradeCost[] upgrades = Array.Empty<UpgradeCost>();
    }
    [Serializable] public sealed class HideOutRules
    {
        public int baseHealing = 5, baseStorageSlots = 10, bedHPPerLevel = 10;
        public int inventorySlotsPerLevel = 2, storageSlotsPerLevel = 5;
        public double clinicCooldown = 600, potionCooldown = 900, potionReduction = 30, minimumPotionCooldown = 60;
        public float clinicPercentPerLevel = .01f, gymPercentPerLevel = .01f;
        public int baseMana = 100, potionCount = 2;
        public string potionId = "health_potion";
        public bool offlineCooldown = true;
        public FacilityDefinition[] facilities = Array.Empty<FacilityDefinition>();
        // Treatment booth "time reduction" stat: each level shortens the clinic cooldown (applies from the next heal).
        // Kept outside Facility/levels so the 8-facility save structure and its validation stay unchanged.
        public double clinicCooldownReduction = 30, minimumClinicCooldown = 60;
        public UpgradeCost[] clinicSpeedUpgrades = Array.Empty<UpgradeCost>();
        // Lowering a treatment booth stat by one level returns this share of that level's coins and materials
        // (rounded down). Action points are not returned.
        public float downgradeRefundRate = .5f;
    }
    [Serializable] public sealed class ExtensionState { public string key, json; }
    [Serializable] public sealed class WeaponDummyBonus
    {
        public string weaponId = "";
        public int bonus;
        public WeaponDummyBonus() { }
        public WeaponDummyBonus(string weaponId, int bonus) { this.weaponId = weaponId; this.bonus = bonus; }
    }
    [Serializable] public sealed class QuestProgress
    {
        public string questId;
        public int stage; // 1 accepted, 2 ready to report, 3 completed
        public int[] amounts;
        public bool rewardClaimed;
    }
    [Serializable] public sealed class FacilityProgress
    {
        public string facilityId;
        public bool unlocked;
        public int level;
    }
    [Serializable] public sealed class HideOutSave
    {
        public int version = 2;
        public List<FacilityProgress> facilities = new();
        public List<QuestProgress> quests = new();
        public FieldReturnState fieldReturn;
        public int[] levels = new int[8];
        public List<ItemStack> storage = new();
        public List<ItemStack> inventory = new();
        public List<ItemStack> questInventory = new();
        public string[] equipment = new string[6], quickSlots = new string[3];
        public string inventoryConfiguration, playerStats, healthConfiguration;
        public int hp = 10, coins, actionPoints, baseMana = 100, mana = 100;
        public int baseInventorySlots = 15;
        public bool selenaRecruited;
        public bool baseTutorialComplete;
        public bool baseFirstTreatmentComplete;
        public bool baseTreatmentDialogueComplete;
        public bool baseFirstPotionReceived;
        public bool baseBedDialogueComplete;
        public bool baseBedTutorialComplete;
        public int clinicSpeedLevel; // Treatment booth time-reduction level; missing in older saves -> 0.
        public double clinicReadyAt, potionsReadyAt, activeClock;
        public List<ExtensionState> extensions = new();
        // PlayerInventory currently identifies equipment by definition ItemId, not by a per-copy instance ID.
        // Keeping this record separate from the facility level prevents the bonus moving to another weapon type.
        public List<WeaponDummyBonus> dummyWeaponBonuses = new();
    }
    public interface IHideOutItems
    {
        int MaxStack(string id);
        string Name(string id);
    }

    // Pure transaction logic: callers validate a candidate before publishing it in memory.
    public static class HideOutModel
    {
        // Old saves recorded successful potion delivery only through its nonzero cooldown timestamp.
        // This migrates the receipt in memory; dialogue/save completion still require the new tutorial steps.
        public static void NormalizeBaseTutorialProgress(HideOutSave s)
        {
            if (s.baseTreatmentDialogueComplete && s.potionsReadyAt > 0) s.baseFirstPotionReceived = true;
        }
        public static void Normalize(HideOutSave s, HideOutRules rules)
        {
            NormalizeBaseTutorialProgress(s);
            if (s.levels == null) s.levels = new int[8];
            if (s.levels.Length < 8) Array.Resize(ref s.levels, 8);
            for (int i = 0; i < s.levels.Length; i++) s.levels[i] = Math.Max(0, s.levels[i]);
            s.storage ??= new(); s.inventory ??= new(); s.questInventory ??= new(); s.extensions ??= new();
            s.dummyWeaponBonuses ??= new();
            s.clinicSpeedLevel = Math.Max(0, s.clinicSpeedLevel);
            Resize(s.storage, rules.baseStorageSlots + s.levels[3] * rules.storageSlotsPerLevel);
            Resize(s.inventory, s.baseInventorySlots + s.levels[3] * rules.inventorySlotsPerLevel);
            if (s.equipment == null) s.equipment = new string[6];
            if (s.quickSlots == null) s.quickSlots = new string[3];
            if (s.equipment.Length != 6) Array.Resize(ref s.equipment, 6);
            if (s.quickSlots.Length != 3) Array.Resize(ref s.quickSlots, 3);
        }
        public static void Resize(List<ItemStack> slots, int capacity)
        {
            // Only remove empty tail slots, including when loading a save with changed settings.
            while (slots.Count > capacity && slots[slots.Count - 1].Empty) slots.RemoveAt(slots.Count - 1);
            while (slots.Count < capacity) slots.Add(new ItemStack());
        }
        public static int Tier(int level) => Math.Min(3, Math.Max(0, level) / 2);
        public static int DummyBonus(HideOutSave s, string weaponId)
        {
            if (s == null || string.IsNullOrEmpty(weaponId) || s.dummyWeaponBonuses == null) return 0;
            foreach (var record in s.dummyWeaponBonuses)
                if (record != null && record.weaponId == weaponId) return Math.Max(0, record.bonus);
            return 0;
        }
        public static int Healing(HideOutSave s, HideOutRules r) => Math.Max(1, (int)Math.Ceiling(r.baseHealing * (1d + s.levels[0] * (double)r.clinicPercentPerLevel)));
        public static int MaxMana(HideOutSave s, HideOutRules r) => s.baseMana + (int)Math.Floor(s.baseMana * s.levels[5] * (double)r.gymPercentPerLevel + .00001d);
        // Level 0 equals the previous Math.Max(1, clinicCooldown); reductions never go below minimumClinicCooldown.
        public static double ClinicCooldown(HideOutSave s, HideOutRules r)
        {
            double floor = Math.Max(1, Math.Min(r.clinicCooldown, r.minimumClinicCooldown));
            return Math.Max(floor, r.clinicCooldown - Math.Max(0, s.clinicSpeedLevel) * r.clinicCooldownReduction);
        }
        public static double PotionCooldown(HideOutSave s, HideOutRules r) => Math.Max(Math.Max(1, r.minimumPotionCooldown), r.potionCooldown - s.levels[4] * r.potionReduction);
        public static bool IsExhibition(Facility facility) => facility == Facility.Dining || facility == Facility.Workshop;
        public static bool Locked(HideOutSave s, Facility facility) => IsExhibition(facility) || facility == Facility.Potions && !s.selenaRecruited;
        // Story visibility is separate from the legacy upgrade-capability flags stored in v2 saves.
        public static bool StoryUnlocked(HideOutSave s, Facility facility) => facility switch
        {
            Facility.Bed or Facility.Dining => true,
            Facility.Clinic => s.baseTutorialComplete,
            Facility.Potions => s.baseTutorialComplete && s.baseTreatmentDialogueComplete,
            _ => false
        };
        public static int Count(List<ItemStack> slots, string id)
        {
            int result = 0; foreach (var slot in slots) if (!slot.Empty && slot.id == id) result += slot.count; return result;
        }
        public static int Space(List<ItemStack> slots, string id, IHideOutItems items)
        {
            int max = items.MaxStack(id), result = 0;
            if (max <= 0) return 0;
            foreach (var slot in slots) if (slot.Empty) result += max; else if (slot.id == id) result += Math.Max(0, max - slot.count);
            return result;
        }
        public static int Add(List<ItemStack> slots, string id, int amount, IHideOutItems items)
        {
            int remaining = Math.Max(0, amount), max = items.MaxStack(id);
            if (max <= 0) return 0;
            foreach (var slot in slots)
            {
                if (slot.Empty || slot.id != id) continue;
                int n = Math.Min(remaining, Math.Max(0, max - slot.count)); slot.count += n; remaining -= n;
            }
            foreach (var slot in slots)
            {
                if (remaining == 0) break;
                if (!slot.Empty) continue;
                int n = Math.Min(remaining, max); slot.id = id; slot.count = n; remaining -= n;
            }
            return amount - remaining;
        }
        public static int Move(List<ItemStack> source, List<ItemStack> target, int index, IHideOutItems items)
        {
            if (ReferenceEquals(source, target) || index < 0 || index >= source.Count || source[index].Empty) return 0;
            var slot = source[index];
            int moved = Add(target, slot.id, slot.count, items);
            slot.count -= moved; if (slot.count == 0) slot.id = "";
            return moved;
        }
        public static int DepositExisting(HideOutSave s, IHideOutItems items)
        {
            var ids = new HashSet<string>();
            foreach (var slot in s.storage) if (!slot.Empty) ids.Add(slot.id);
            int moved = 0;
            for (int i = 0; i < s.inventory.Count; i++) if (ids.Contains(s.inventory[i].id)) moved += Move(s.inventory, s.storage, i, items);
            return moved;
        }
        public static void Sort(List<ItemStack> slots, IHideOutItems items)
        {
            slots.Sort((a, b) =>
            {
                if (a.Empty) return b.Empty ? 0 : 1;
                if (b.Empty) return -1;
                int byName = string.Compare(items.Name(a.id), items.Name(b.id), StringComparison.CurrentCulture);
                return byName != 0 ? byName : string.Compare(a.id, b.id, StringComparison.Ordinal);
            });
        }
        public static UpgradeCost Next(HideOutSave s, HideOutRules rules, Facility f)
        {
            foreach (var definition in rules.facilities)
                if (definition.facility == f && definition.upgrades != null && s.levels[(int)f] < definition.upgrades.Length)
                    return definition.upgrades[s.levels[(int)f]];
            return null;
        }
        public static UpgradeCost NextClinicSpeed(HideOutSave s, HideOutRules rules) =>
            rules.clinicSpeedUpgrades != null && s.clinicSpeedLevel < rules.clinicSpeedUpgrades.Length ? rules.clinicSpeedUpgrades[s.clinicSpeedLevel] : null;
        public static bool Upgrade(HideOutSave s, HideOutRules rules, Facility f, out string message)
        {
            if (Locked(s, f)) { message = "잠겨 있거나 추후 구현할 시설입니다."; return false; }
            var cost = Next(s, rules, f);
            if (cost == null) { message = "최대 강화 단계입니다."; return false; }
            if (!Pay(s, cost, out message)) return false;
            s.levels[(int)f]++;
            Normalize(s, rules);
            message = "강화 완료"; return true;
        }
        // Same transaction shape as Upgrade: validate the whole cost, pay once, level +1.
        public static bool UpgradeClinicSpeed(HideOutSave s, HideOutRules rules, out string message)
        {
            var cost = NextClinicSpeed(s, rules);
            if (cost == null) { message = "최대 강화 단계입니다."; return false; }
            if (!Pay(s, cost, out message)) return false;
            s.clinicSpeedLevel++;
            Normalize(s, rules);
            message = "강화 완료"; return true;
        }
        // Cost paid for the current treatment booth level (null at level 0).
        public static UpgradeCost PaidClinic(HideOutSave s, HideOutRules rules)
        {
            int level = s.levels[(int)Facility.Clinic];
            foreach (var definition in rules.facilities)
                if (definition != null && definition.facility == Facility.Clinic && definition.upgrades != null && level > 0 && level <= definition.upgrades.Length)
                    return definition.upgrades[level - 1];
            return null;
        }
        public static UpgradeCost PaidClinicSpeed(HideOutSave s, HideOutRules rules) =>
            rules.clinicSpeedUpgrades != null && s.clinicSpeedLevel > 0 && s.clinicSpeedLevel <= rules.clinicSpeedUpgrades.Length
                ? rules.clinicSpeedUpgrades[s.clinicSpeedLevel - 1] : null;
        public static int RefundAmount(int paid, HideOutRules rules) =>
            (int)Math.Floor(Math.Max(0, paid) * (double)Math.Clamp(rules.downgradeRefundRate, 0f, 1f) + 1e-6);
        // Treatment booth "-": recovery amount level -1 with a partial refund. Runs on a candidate like Upgrade.
        public static bool DowngradeClinic(HideOutSave s, HideOutRules rules, IHideOutItems items, out string message)
        {
            var paid = PaidClinic(s, rules);
            if (paid == null) { message = "더 낮출 강화 단계가 없습니다."; return false; }
            if (!Refund(s, rules, paid, items, out message)) return false;
            s.levels[(int)Facility.Clinic]--;
            Normalize(s, rules);
            message = "강화 단계 하향 · " + message; return true;
        }
        public static bool DowngradeClinicSpeed(HideOutSave s, HideOutRules rules, IHideOutItems items, out string message)
        {
            var paid = PaidClinicSpeed(s, rules);
            if (paid == null) { message = "더 낮출 강화 단계가 없습니다."; return false; }
            if (!Refund(s, rules, paid, items, out message)) return false;
            s.clinicSpeedLevel--;
            Normalize(s, rules);
            message = "강화 단계 하향 · " + message; return true;
        }
        // Coins and materials only; materials go to the bag first, then storage. When neither has room the
        // caller's candidate is discarded (nothing is published).
        private static bool Refund(HideOutSave s, HideOutRules rules, UpgradeCost paid, IHideOutItems items, out string message)
        {
            var parts = new List<string>();
            foreach (var material in paid.materials ?? Array.Empty<MaterialCost>())
            {
                if (material == null || string.IsNullOrEmpty(material.itemId)) continue;
                int amount = RefundAmount(material.amount, rules);
                if (amount <= 0) continue;
                int added = Add(s.inventory, material.itemId, amount, items);
                if (added < amount) added += Add(s.storage, material.itemId, amount - added, items);
                if (added < amount) { message = "가방과 창고에 돌려받을 공간이 없습니다."; return false; }
                parts.Add($"{items.Name(material.itemId)} {amount}");
            }
            int coins = RefundAmount(paid.coins, rules);
            s.coins = checked(s.coins + coins);
            if (coins > 0) parts.Insert(0, $"코인 {coins}");
            message = parts.Count > 0 ? string.Join(" · ", parts) + " 반환" : "반환 없음";
            return true;
        }
        // Validates the full cost first, then deducts coins and materials exactly once.
        // UpgradeCost.actionPoints remains for save/data compatibility; AP is reserved for personal stats.
        private static bool Pay(HideOutSave s, UpgradeCost cost, out string message)
        {
            if (cost.coins < 0) { message = "강화 비용 설정 오류"; return false; }
            var required = new Dictionary<string, int>();
            foreach (var material in cost.materials ?? Array.Empty<MaterialCost>())
            {
                if (material == null || string.IsNullOrEmpty(material.itemId) || material.amount < 0) { message = "재료 설정 오류"; return false; }
                required.TryGetValue(material.itemId, out int previous); required[material.itemId] = checked(previous + material.amount);
            }
            if (s.coins < cost.coins) { message = "코인이 부족합니다."; return false; }
            foreach (var pair in required) if (Count(s.inventory, pair.Key) < pair.Value) { message = "강화 재료가 부족합니다."; return false; }
            foreach (var pair in required)
            {
                int left = pair.Value;
                foreach (var slot in s.inventory)
                {
                    if (slot.id != pair.Key) continue;
                    int n = Math.Min(left, slot.count); slot.count -= n; left -= n;
                    if (slot.count == 0) slot.id = "";
                }
            }
            s.coins -= cost.coins;
            message = null; return true;
        }
        public static bool UpgradeDummy(HideOutSave s, HideOutRules rules, string weaponId, out string message)
        {
            if (string.IsNullOrEmpty(weaponId)) { message = "장착된 무기가 없습니다."; return false; }
            if (!Upgrade(s, rules, Facility.Dummy, out message)) return false;

            var record = s.dummyWeaponBonuses.Find(x => x != null && x.weaponId == weaponId);
            if (record == null)
            {
                record = new WeaponDummyBonus(weaponId, 0);
                s.dummyWeaponBonuses.Add(record);
            }
            record.bonus = checked(record.bonus + 1);
            message = $"허수아비 강화 완료 · 무기 데미지 +{record.bonus}";
            return true;
        }
        public static bool Heal(HideOutSave s, HideOutRules rules, int maxHP, double now, out string message)
        {
            if (s.hp <= 0 || s.hp >= maxHP) { message = "회복할 수 없는 상태이거나 HP가 가득 찼습니다."; return false; }
            if (now < s.clinicReadyAt) { message = "치료 부스 쿨타임 중입니다."; return false; }
            int restored = Math.Min(maxHP - s.hp, Healing(s, rules));
            s.hp += restored; s.clinicReadyAt = now + ClinicCooldown(s, rules);
            if (s.baseTutorialComplete) s.baseFirstTreatmentComplete = true;
            message = $"HP {restored} 회복"; return true;
        }
        public static bool ReceivePotions(HideOutSave s, HideOutRules rules, IHideOutItems items, double now, out string message)
        {
            if (!s.selenaRecruited) { message = "셀레나 영입이 필요합니다."; return false; }
            if (items.MaxStack(rules.potionId) <= 0) { message = "물약 아이템 정의 설정이 누락되었습니다."; return false; }
            if (now < s.potionsReadyAt) { message = "배송 쿨타임 중입니다."; return false; }
            if (rules.potionCount <= 0 || Space(s.inventory, rules.potionId, items) < rules.potionCount)
            { message = "물약을 모두 받을 공간이 없습니다. 수령 기회는 유지됩니다."; return false; }
            Add(s.inventory, rules.potionId, rules.potionCount, items);
            s.potionsReadyAt = now + PotionCooldown(s, rules);
            if (s.baseTreatmentDialogueComplete) s.baseFirstPotionReceived = true;
            message = "물약 수령 완료"; return true;
        }
    }
}

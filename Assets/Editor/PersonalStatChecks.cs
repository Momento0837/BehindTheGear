using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using BehindTheGear.HideOut;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>
/// Play Mode checks for the personal stats (inventory stat window): evasion, defense and attack reach the game,
/// stealth / persuasion are disabled for the prototype, and the development menu grants test points that survive a
/// save and load. Nothing in the project is saved: saves go to project Temp, the play-mode start scene is restored.
///
/// Run: menu Tools/Checks/Personal Stats, or create Temp/PersonalStatValidation/run.flag while the editor is open.
/// Results: Temp/PersonalStatValidation/result.txt (last line "RESULT ...").
/// </summary>
[InitializeOnLoad]
public static class PersonalStatChecks
{
    private const string Folder = "Temp/PersonalStatValidation/";
    private const string Key = "BTG.PersonalStatChecks";
    private const string MenuScene = "Assets/Scenes/Controls/ControlSchemeSelect.unity";
    private const string FieldScene = "PlayerMovementDemo";
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    private static readonly StringBuilder report = new();
    private static IEnumerator routine;
    private static double waitUntil, deadline;
    private static int passed, failed, unityErrors;

    static PersonalStatChecks()
    {
        EditorApplication.update -= Tick;
        EditorApplication.update += Tick;
    }

    [MenuItem("Tools/Checks/Personal Stats")]
    public static void Run()
    {
        if (Application.unityVersion != "6000.3.23f1") throw new InvalidOperationException("Requires Unity 6000.3.23f1.");
        if (EditorApplication.isPlayingOrWillChangePlaymode) { Debug.LogWarning("[PersonalStatChecks] Stop Play Mode first."); return; }
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Folder + "result.txt", "RUNNING\n");
        SessionState.SetString(Key + ".startScene", AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
        EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(MenuScene);
        SessionState.SetBool(Key, true);
        routine = null;
        EditorApplication.isPlaying = true;
    }

    private static void Tick()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        if (File.Exists(Folder + "run.flag") && !SessionState.GetBool(Key, false) && !EditorApplication.isPlayingOrWillChangePlaymode)
        {
            File.Delete(Folder + "run.flag");
            Run();
            return;
        }
        if (!SessionState.GetBool(Key, false)) return;
        if (!EditorApplication.isPlaying)
        {
            if (routine != null) Finish();
            return;
        }
        if (routine == null)
        {
            report.Clear(); passed = failed = unityErrors = 0;
            report.AppendLine("Unity " + Application.unityVersion + " · " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            Application.logMessageReceived -= Observe;
            Application.logMessageReceived += Observe;
            Application.runInBackground = true;
            ManualSaveStore.UseValidationDirectory(Path.GetFullPath(Folder + "slot-" + Guid.NewGuid().ToString("N")));
            deadline = EditorApplication.timeSinceStartup + 120;
            waitUntil = 0;
            routine = Steps();
        }
        if (EditorApplication.timeSinceStartup > deadline) { Fail("Timed out after 120 s"); EditorApplication.isPlaying = false; return; }
        if (EditorApplication.timeSinceStartup < waitUntil) return;
        try
        {
            if (!routine.MoveNext()) { EditorApplication.isPlaying = false; return; }
            if (routine.Current is float seconds) waitUntil = EditorApplication.timeSinceStartup + seconds;
        }
        catch (Exception exception)
        {
            Fail("Check crashed: " + exception);
            EditorApplication.isPlaying = false;
        }
    }

    private static void Finish()
    {
        Application.logMessageReceived -= Observe;
        string start = SessionState.GetString(Key + ".startScene", "");
        EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(start) ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(start);
        ManualSaveStore.UseValidationDirectory(null);
        try { foreach (var dir in Directory.GetDirectories(Folder, "slot-*")) Directory.Delete(dir, true); } catch (Exception) { }
        try { foreach (var file in Directory.GetFiles(Folder, "bridge-*.json")) File.Delete(file); } catch (Exception) { }
        if (unityErrors > 0) { failed++; report.AppendLine($"FAIL {unityErrors} Unity error(s)/exception(s) were logged during the run (listed above as UNITY)"); }
        report.AppendLine($"RESULT {(failed == 0 ? "PASS" : "FAIL")} · passed {passed} · failed {failed}");
        File.WriteAllText(Folder + "result.txt", report.ToString());
        Debug.Log("[PersonalStatChecks]\n" + report);
        SessionState.EraseBool(Key);
        routine = null;
    }

    private static void Observe(string text, string trace, LogType type)
    {
        if (type != LogType.Error && type != LogType.Exception && type != LogType.Assert) return;
        unityErrors++;
        report.AppendLine("UNITY " + type + ": " + text.Split('\n')[0]);
    }

    private static void Check(bool ok, string message)
    {
        if (ok) { passed++; report.AppendLine("PASS " + message); }
        else Fail(message);
        File.WriteAllText(Folder + "result.txt", report + "RUNNING\n");
    }

    private static void Fail(string message) { failed++; report.AppendLine("FAIL " + message); }
    private static void Info(string message) => report.AppendLine("INFO " + message);
    private static object Read(object target, string field) => target.GetType().GetField(field, Any)?.GetValue(target);
    private static void Write(object target, string field, object value) => target.GetType().GetField(field, Any).SetValue(target, value);

    private static void SetStats(PlayerStats stats, int evasion = 0, int stealth = 0, int attack = 0, int defense = 0, int persuasion = 0)
    {
        Write(stats, "evasion", evasion); Write(stats, "stealth", stealth); Write(stats, "attack", attack);
        Write(stats, "defense", defense); Write(stats, "persuasion", persuasion);
    }

    /// <summary>One hit straight into PlayerHealth.TakeDamage with invincibility cleared; returns the HP lost (0 = ignored).</summary>
    private static int Hit(PlayerHealth health, int attackPower)
    {
        Write(health, "invincibilityEndTime", 0f);
        health.RestoreSavedHealth(health.MaxHealth);
        int before = health.CurrentHealth;
        health.TakeDamage(attackPower);
        return before - health.CurrentHealth;
    }

    private static IEnumerator Steps()
    {
        yield return 1f;
        var menu = Object.FindFirstObjectByType<ManualSaveMenu>();
        var settings = menu != null ? Read(menu, "settings") as HideOutSettings : null;
        Check(settings != null, "HideOut settings found on the save menu (for the save/load check)");

        SceneManager.LoadScene(FieldScene);
        yield return 2f;
        var inventory = Object.FindFirstObjectByType<PlayerInventory>();
        Check(inventory != null, "Player with PlayerInventory exists in " + FieldScene);
        if (inventory == null) yield break;
        var owner = inventory.gameObject;
        var stats = inventory.Stats;
        var health = owner.GetComponent<PlayerHealth>();
        var melee = owner.GetComponent<PlayerMeleeAttack>();
        Check(stats != null && health != null && melee != null && stats.gameObject == melee.gameObject,
            "PlayerStats, PlayerHealth and PlayerMeleeAttack are on the same player object");
        if (stats == null || health == null || melee == null) yield break;
        var bridge = owner.GetComponent<HideOutPlayerBridge>();
        Info("HideOutPlayerBridge in the field: " + (bridge == null ? "none" : bridge.Initialized ? "initialized" : "not initialized"));
        Info("Equipped stat bonuses: " + string.Join(", ", Enum.GetValues(typeof(PersonalStatType)).Cast<PersonalStatType>()
            .Select(t => $"{t} {stats.GetValue(t) - stats.GetBaseValue(t)}")));
        health.SetMaxHealthBonus("PersonalStatChecks", 1000000);
        int armor = health.Defense;

        // ---------------- Evasion ----------------
        report.AppendLine("== Evasion");
        SetStats(stats, evasion: 0);
        int damagedEvents = 0; Action onDamaged = () => damagedEvents++;
        health.Damaged += onDamaged;
        int ignored = 0;
        for (int i = 0; i < 500; i++) if (Hit(health, armor + 5) == 0) ignored++;
        Check(stats.Evasion == 0 && ignored == 0 && damagedEvents == 500, $"Evasion 0: 0 of 500 hits ignored ({ignored}), every hit raised Damaged ({damagedEvents})");

        SetStats(stats, evasion: 200);
        damagedEvents = 0; ignored = 0;
        for (int i = 0; i < 500; i++)
        {
            Write(health, "invincibilityEndTime", 0f);
            if (Hit(health, armor + 5) == 0 && (float)Read(health, "invincibilityEndTime") == 0f) ignored++;
        }
        Check(Mathf.Approximately(stats.MonsterAttackIgnoreChance, 1f) && ignored == 500 && damagedEvents == 0,
            $"Evasion 200 (100%): all 500 hits ignored ({ignored}) with no HP loss, no invincibility and no Damaged event ({damagedEvents})");
        var label = Object.FindObjectsByType<TMPro.TMP_Text>(FindObjectsSortMode.None).FirstOrDefault(t => t.text == "회피");
        Check(label != null, "A \"회피\" label pops up when a hit is ignored");

        SetStats(stats, evasion: 20); // 10%
        ignored = 0;
        for (int i = 0; i < 4000; i++) if (Hit(health, armor + 5) == 0) ignored++;
        Check(ignored > 320 && ignored < 480, $"Evasion 20 (10%): {ignored} of 4000 hits ignored (expected about 400)");
        health.Damaged -= onDamaged;
        yield return null;

        // ---------------- Defense ----------------
        report.AppendLine("== Defense");
        foreach (int level in new[] { 0, 1 })
        {
            SetStats(stats, defense: level); Write(health, "defenseCarry", 0d);
            bool same = true;
            foreach (int power in new[] { 1, armor, armor + 1, armor + 7, armor + 120 })
                same &= Hit(health, power) == Mathf.Max(1, power - armor);
            Check(stats.DamageReduction == 0f && same, $"Defense {level}: every hit is the same as before (max(1, power - {armor}))");
        }
        foreach (int level in new[] { 2, 10, 40 })
            foreach (int baseDamage in new[] { 3, 37, 200 })
            {
                SetStats(stats, defense: level); Write(health, "defenseCarry", 0d);
                const int hits = 2000;
                long total = 0; int lowest = int.MaxValue;
                for (int i = 0; i < hits; i++) { int lost = Hit(health, armor + baseDamage); total += lost; lowest = Mathf.Min(lowest, lost); }
                double expected = hits * baseDamage * (1 - level * .005);
                Check(Math.Abs(total - expected) < 1.0 && lowest >= 1,
                    $"Defense {level} ({level * .5f:0.#}%), base damage {baseDamage}: average {total / (double)hits:0.####} = {(double)baseDamage * (1 - level * .005):0.####} expected (total {total} vs {expected:0.##}), minimum hit {lowest}");
            }
        SetStats(stats, defense: 40); Write(health, "defenseCarry", 0d);
        bool minimum = true;
        for (int i = 0; i < 200; i++) minimum &= Hit(health, armor + 1) == 1;
        Check(minimum, "Defense never lowers a 1-damage hit below 1");
        SetStats(stats);
        Write(health, "defenseCarry", 0d);
        yield return null;

        // ---------------- Attack ----------------
        report.AppendLine("== Attack");
        SetStats(stats, attack: 0);
        int plain = melee.ResolvedDamage, plainSkill = melee.SkillBaseDamage;
        SetStats(stats, attack: 3);
        Check(melee.ResolvedDamage == plain + 3, $"Attack 3 in the field (bridge {(bridge != null && bridge.Initialized ? "initialized" : "not initialized")}): melee {plain} -> {melee.ResolvedDamage} (+3)");
        Check(melee.SkillBaseDamage == plainSkill && plainSkill == plain, $"Skills ignore the attack stat (skill base {melee.SkillBaseDamage} = {plainSkill})");
        var skills = owner.GetComponent<PlayerSkills>();
        if (skills != null)
        {
            int shockwave = skills.ShockwaveDamage;
            SetStats(stats, attack: 0);
            Check(skills.ShockwaveDamage == shockwave, $"Shockwave damage unchanged by the attack stat ({shockwave})");
            SetStats(stats, attack: 3);
        }
        if (settings != null && (bridge == null || !bridge.Initialized))
        {
            if (bridge == null) bridge = owner.AddComponent<HideOutPlayerBridge>();
            bridge.InitializeForValidation(settings, Path.GetFullPath(Folder + "bridge-" + Guid.NewGuid().ToString("N") + ".json"));
            int dummy = bridge.EquippedWeaponDummyBonus;
            Check(bridge.Initialized && melee.ResolvedDamage == plain + 3 + dummy,
                $"With an initialized HideOutPlayerBridge the attack stat still counts once: {melee.ResolvedDamage} = {plain} + 3 + dummy {dummy}");
        }
        SetStats(stats);
        int capacity = inventory.Capacity;
        Write(stats, "availablePoints", 10);
        stats.TryUpgrade(PersonalStatType.Attack, out _);
        Check(inventory.Capacity == capacity + 2, $"Attack +1 adds 2 inventory slots ({capacity} -> {inventory.Capacity})");
        Check(stats.GetEffectSummary(PersonalStatType.Attack) == $"공격력 +{stats.AttackPowerBonus}, 인벤토리 +{stats.Attack * 2}칸",
            "Attack description: " + stats.GetEffectSummary(PersonalStatType.Attack));
        yield return null;

        // ---------------- Stealth / persuasion disabled, spread limit ----------------
        report.AppendLine("== Disabled stats");
        SetStats(stats); Write(stats, "availablePoints", 20);
        bool stealth = stats.TryUpgrade(PersonalStatType.Stealth, out string stealthMessage);
        bool persuasion = stats.TryUpgrade(PersonalStatType.Persuasion, out _);
        Check(!stealth && !persuasion && stats.AvailablePoints == 20 && stats.Stealth == 0 && stats.Persuasion == 0,
            $"Stealth and persuasion cannot be raised and cost no points ({stealthMessage})");
        int raised = 0;
        for (int i = 0; i < 8; i++) if (stats.TryUpgrade(PersonalStatType.Attack, out _)) raised++;
        Check(raised == 5, $"Spread limit 5 counts only evasion/attack/defense: attack raised {raised} times from 0 with the others at 0");
        Check(stats.GetEffectSummary(PersonalStatType.Stealth).Contains("추후 구현") && stats.GetEffectSummary(PersonalStatType.Persuasion).Contains("추후 구현"),
            "Stealth and persuasion descriptions say they come later");
        SetStats(stats, evasion: 10, defense: 1);
        Check(stats.GetEffectSummary(PersonalStatType.Evasion) == "몬스터 공격 무시 +5%" && stats.GetEffectSummary(PersonalStatType.Defense) == "2부터 피해 경감 적용",
            $"Evasion 10 / defense 1 descriptions: {stats.GetEffectSummary(PersonalStatType.Evasion)} · {stats.GetEffectSummary(PersonalStatType.Defense)}");
        SetStats(stats, defense: 4);
        Check(stats.GetEffectSummary(PersonalStatType.Defense) == "받는 피해 -2%", "Defense 4 description: " + stats.GetEffectSummary(PersonalStatType.Defense));
        SetStats(stats);

        var ui = owner.GetComponent<InventoryUI>();
        if (ui != null)
        {
            ui.OpenInventory();
            yield return .3f;
            var rows = (TMPro.TMP_Text[])Read(ui, "statRows");
            var plus = (Button[])Read(ui, "statUpgradeButtons");
            bool designed = (bool)Read(ui, "usesDesignedCanvas");
            var type = typeof(InventoryUI).GetMethod("GetUiStatType", Any);
            bool ok = rows != null && plus != null;
            string seen = "";
            for (int i = 0; ok && i < rows.Length; i++)
            {
                var stat = (PersonalStatType)type.Invoke(ui, new object[] { i });
                var row = designed ? rows[i].transform.parent : rows[i].transform;
                var group = row.GetComponent<CanvasGroup>();
                float alpha = group != null ? group.alpha : 1f;
                bool active = PlayerStats.IsActiveInPrototype(stat);
                ok &= plus[i] == null || plus[i].interactable == active;
                ok &= active ? alpha > .99f : alpha < .5f;
                seen += $"{stat} {(active ? "on" : "grey")} a{alpha:0.##} ";
            }
            Check(ok, "Stat window greys stealth/persuasion and disables their \"+\": " + seen);
            if (!Application.isBatchMode)
            {
                ScreenCapture.CaptureScreenshot(Path.GetFullPath(Folder + "stat-window.png"));
                yield return .4f;
                Info("screenshot " + Folder + "stat-window.png");
            }
            typeof(InventoryUI).GetMethod("CloseAllWindows", Any).Invoke(ui, null);
            yield return .2f;
        }
        else Info("No InventoryUI on the player: stat window not checked");

        // ---------------- Development points + save / load ----------------
        report.AppendLine("== Development points");
        var dev = owner.GetComponent<PlayerSkillDevelopmentMenu>();
        Check(dev != null, "PlayerSkillDevelopmentMenu is on the player");
        if (dev != null)
        {
            int before = stats.AvailablePoints;
            bool opened = dev.Open();
            yield return null;
            var button = owner.GetComponentsInChildren<Button>(true).FirstOrDefault(b => b.name == "Stat points");
            Check(opened && button != null, "Development menu opens and has the \"스탯 포인트 +5\" button");
            button?.onClick.Invoke();
            Check(stats.AvailablePoints == before + 5, $"\"스탯 포인트 +5\" adds 5 points ({before} -> {stats.AvailablePoints})");
            dev.Close();
            yield return null;

            if (bridge != null && bridge.Initialized)
            {
                health.SetMaxHealthBonus("PersonalStatChecks", 0); // the test HP bonus is not a saveable state
                health.RestoreSavedHealth(health.MaxHealth);
                int saved = stats.AvailablePoints;
                SetStats(stats, evasion: 2, attack: 1, defense: 3);
                bool wrote = bridge.Save();
                Check(wrote, "Saved through HideOutPlayerBridge (" + bridge.Message + ")");
                yield return null;
                stats.AddPoints(9); SetStats(stats);
                bridge.Load();
                Check(stats.AvailablePoints == saved && stats.Evasion - (stats.GetValue(PersonalStatType.Evasion) - stats.GetBaseValue(PersonalStatType.Evasion)) == 2
                      && stats.GetBaseValue(PersonalStatType.Attack) == 1 && stats.GetBaseValue(PersonalStatType.Defense) == 3,
                    $"Points and stats survive save and load ({stats.AvailablePoints} points, eva {stats.GetBaseValue(PersonalStatType.Evasion)} atk {stats.GetBaseValue(PersonalStatType.Attack)} def {stats.GetBaseValue(PersonalStatType.Defense)}; {bridge.Message})");
            }
            else Fail("No initialized HideOutPlayerBridge for the save/load check");
        }
        health.SetMaxHealthBonus("PersonalStatChecks", 0);
    }
}

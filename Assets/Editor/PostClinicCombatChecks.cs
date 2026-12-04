#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using BehindTheGear.HideOut;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object = UnityEngine.Object;

// Opt-in runtime verification. Never saves editor scenes, assets, or a production player slot.
[InitializeOnLoad]
public static class PostClinicCombatChecks
{
    private const string Folder = "Logs/Validation/PostClinicCombat";
    private const string Key = "BTG.PostClinicCombatChecks";
    private static bool VisualOnly => SessionState.GetBool(Key + ".visualOnly", false);
    private static bool SkipOnly => SessionState.GetBool(Key + ".skipOnly", false);
    private static bool BedOnly => SessionState.GetBool(Key + ".bedOnly", false);
    private static bool PortalOnly => SessionState.GetBool(Key + ".portalOnly", false);
    private static string Result => Folder + (BedOnly ? "/bed-result.txt" : PortalOnly ? "/portal-result.txt" : SkipOnly ? "/skip-result.txt" : VisualOnly ? "/visual-result.txt" : "/result.txt");
    private static bool Active => SessionState.GetBool(Key, false);
    private static bool DeathIsRunning => (bool)typeof(PlayerDeathRestart).Assembly.GetType("DeathFadeTransition")
        .GetProperty("IsRunning", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
    private static readonly Stack<IEnumerator> routines = new();
    private static bool finishing, originalRunInBackground;
    private static float originalTimeScale;
    private static int lastFrame = -1;
    private static double deadline;
    private static string runtimeError, waitStatus;
    private static HideOutSettings settings;
    [Serializable] private sealed class Snapshot { public string[] scenes, saves; public Entry[] files; }
    [Serializable] private sealed class Entry { public string path, hash; }

    static PostClinicCombatChecks()
    {
        EditorApplication.update += Tick;
        EditorApplication.playModeStateChanged += OnPlayMode;
        if (Active) Subscribe();
    }
    private static void Subscribe()
    {
        SceneManager.sceneLoaded -= PrepareScene;
        SceneManager.sceneLoaded += PrepareScene;
        Application.logMessageReceived -= OnLog;
        Application.logMessageReceived += OnLog;
    }
    private static void Tick()
    {
        if (!Active)
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling && !EditorApplication.isUpdating
                && File.Exists(Folder + "/refresh.request"))
            {
                File.Delete(Folder + "/refresh.request");
                AssetDatabase.Refresh();
                return;
            }
            bool bed = File.Exists(Folder + "/bed.request");
            bool portal = File.Exists(Folder + "/portal.request");
            bool skip = File.Exists(Folder + "/skip.request");
            bool visual = File.Exists(Folder + "/visual.request");
            if ((!bed && !portal && !skip && !visual && !File.Exists(Folder + "/play.request")) || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            SessionState.SetBool(Key + ".bedOnly", bed);
            SessionState.SetBool(Key + ".portalOnly", portal);
            SessionState.SetBool(Key + ".skipOnly", skip);
            SessionState.SetBool(Key + ".visualOnly", visual);
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Waiting("WAITING: user Play mode is active; no playback changed."); return; }
            var scenes = Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt).ToArray();
            if (scenes.Any(scene => scene.isDirty || string.IsNullOrEmpty(scene.path)))
            { Waiting("WAITING: open editor scenes must be saved and clean; nothing was saved or changed."); return; }
            File.Delete(Folder + (bed ? "/bed.request" : portal ? "/portal.request" : skip ? "/skip.request" : visual ? "/visual.request" : "/play.request"));
            Begin(scenes);
            return;
        }
        if (!EditorApplication.isPlaying || EditorApplication.isCompiling || EditorApplication.isPaused || finishing) return;
        try
        {
            if (runtimeError != null) throw new InvalidOperationException(runtimeError);
            if (routines.Count == 0)
            {
                originalTimeScale = Time.timeScale;
                originalRunInBackground = Application.runInBackground;
                Application.runInBackground = true;
                deadline = EditorApplication.timeSinceStartup + 120;
                routines.Push(BedOnly ? BedChecks() : PortalOnly ? PortalChecks() : SkipOnly ? SkipChecks() : VisualOnly ? VisualChecks() : Checks());
            }
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Post-clinic verification exceeded 120 seconds.");
            if (lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            while (routines.Count != 0)
            {
                var current = routines.Peek();
                if (!current.MoveNext()) { (current as IDisposable)?.Dispose(); routines.Pop(); continue; }
                if (current.Current is IEnumerator child) { routines.Push(child); continue; }
                return;
            }
            Finish(null);
        }
        catch (Exception error) { Finish(error); }
    }
    private static void Waiting(string value)
    {
        if (waitStatus == value) return;
        waitStatus = value;
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Result, value + "\n");
    }
    private static void Begin(Scene[] scenes)
    {
        Directory.CreateDirectory(Folder);
        if (Application.unityVersion != "6000.3.23f1")
        { File.WriteAllText(Result, "RESULT: NOT RUN; requires Unity 6000.3.23f1\n"); return; }
        string[] paths = scenes.Select(s => s.path).Concat(new[]
        { "Assets/Scenes/Main/Forest.unity", "Assets/Scenes/Main/Market.unity" }).Distinct().ToArray();
        string[] saves = SaveFiles();
        var files = AssetDatabase.GetDependencies(paths, true).Where(path => path.EndsWith(".unity") || path.EndsWith(".prefab")
            || path.EndsWith(".asset") || path.EndsWith(".json")).Concat(paths).Concat(saves).Distinct();
        string[] protectedFiles = files.SelectMany(path => path.StartsWith("Assets/", StringComparison.Ordinal) ? new[] { path, path + ".meta" } : new[] { path }).Distinct().ToArray();
        var snapshot = new Snapshot { scenes = SceneSignature(), saves = saves,
            files = protectedFiles.Select(path => new Entry { path = path, hash = Hash(path) }).ToArray() };
        SessionState.SetString(Key + ".snapshot", JsonUtility.ToJson(snapshot));
        SessionState.SetString(Key + ".isolation", Path.GetFullPath("Temp/PostClinicCombatChecks/" + Guid.NewGuid().ToString("N")));
        SessionState.SetBool(Key + ".restore", false);
        SessionState.SetBool(Key, true);
        settings = null; runtimeError = null; finishing = false; lastFrame = -1; routines.Clear();
        originalTimeScale = Time.timeScale;
        originalRunInBackground = Application.runInBackground;
        foreach (string shot in BedOnly ? new[] { "bed-restored", "bed-boss-retry" } : PortalOnly ? new[] { "portal-world-w" } : SkipOnly ? new[] { "ctrl-skip-hint", "ctrl-choice-stop" } : VisualOnly ? new[] { "visual-wildcat-idle", "visual-volt-idle", "visual-volt-portrait" } : new[] { "completion", "map4-wildcat", "map6-gangb", "map7-volt" })
            if (File.Exists(Folder + "/" + shot + ".png")) File.Delete(Folder + "/" + shot + ".png");
        File.WriteAllText(Result, "Unity " + Application.unityVersion + "\nRequested post-clinic combat verification.\n");
        Subscribe();
        EditorApplication.EnterPlaymode();
    }
    private static void OnPlayMode(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode && Active)
        { Subscribe(); PrepareScene(SceneManager.GetActiveScene(), LoadSceneMode.Single); }
        if (state == PlayModeStateChange.ExitingPlayMode && Active && !finishing)
            Finish(new OperationCanceledException("Play was stopped before verification completed."));
        if (state != PlayModeStateChange.EnteredEditMode || !SessionState.GetBool(Key + ".restore", false)) return;
        SessionState.SetBool(Key + ".restore", false);
        ManualSaveStore.UseValidationDirectory(null);
        try
        {
            var before = JsonUtility.FromJson<Snapshot>(SessionState.GetString(Key + ".snapshot", "{}"));
            Require(before.scenes.SequenceEqual(SceneSignature()), "Original editor scene setup and dirty flags restored");
            Require(before.saves.SequenceEqual(SaveFiles()), "Production save file list unchanged");
            foreach (var entry in before.files) Require(Hash(entry.path) == entry.hash, "Authored/save file unchanged: " + entry.path);
            string isolated = SessionState.GetString(Key + ".isolation", "");
            Require(BedOnly || !Directory.Exists(isolated) || Directory.GetFiles(isolated, "*", SearchOption.AllDirectories).Length == 0,
                "No validation save was written");
            Append("PASS editor scenes, authored files and production saves preserved");
            Append("RESULT: " + (SessionState.GetBool(Key + ".passed", false) ? "PASS" : "FAIL"));
        }
        catch (Exception error) { Append("FAIL restoration: " + error); Append("RESULT: FAIL"); }
    }
    private static void PrepareScene(Scene scene, LoadSceneMode mode)
    {
        if (!Active || !Application.isPlaying) return;
        ManualSaveStore.UseValidationDirectory(SessionState.GetString(Key + ".isolation", ""));
        if (scene.name != "Forest" && scene.name != "Market") return;
        try
        {
            settings ??= AssetDatabase.FindAssets("t:HideOutSettings").Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadAssetAtPath<HideOutSettings>).FirstOrDefault(item => item != null);
            var player = Object.FindFirstObjectByType<PlayerMovement2D>();
            Require(settings != null && player != null, "Authored field player and settings exist");
            var bridge = player.GetComponent<HideOutPlayerBridge>() ?? player.gameObject.AddComponent<HideOutPlayerBridge>();
            if (!bridge.Initialized) bridge.InitializeForValidation(settings, BedOnly ? ManualSaveStore.SlotPath : Path.Combine(SessionState.GetString(Key + ".isolation", ""), "player.json"));
            bridge.State.baseTutorialComplete = bridge.State.baseFirstTreatmentComplete = bridge.State.baseTreatmentDialogueComplete = true;
            typeof(PlayerHealth).GetField("invincibilityEndTime", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(player.GetComponent<PlayerHealth>(), float.PositiveInfinity);
            Append("PREPARE in-memory clinic-complete fixture: " + scene.name);
        }
        catch (Exception error) { runtimeError = "Fixture preparation: " + error; }
    }
    private static IEnumerator Checks()
    {
        if (SceneManager.GetActiveScene().name != "Market")
            EditorSceneManager.LoadSceneInPlayMode("Assets/Scenes/Main/Market.unity", new LoadSceneParameters(LoadSceneMode.Single));
        yield return WaitFor(() => Flow() != null && Flow().CurrentWorldMapId != 0 && !SceneFadeTransition.IsRunning, 20, "Market network activated");
        var flow = Flow();
        Select(flow, 2);
        yield return null;
        var map = StoryWorldMap.Discover(flow.gameObject.scene).Single(m => m.Id == 2);
        map.EnsureFloor();
        var player = Object.FindFirstObjectByType<PlayerMovement2D>();
        var bounds = player.GetComponent<PlayerMapBounds2D>();
        Require(bounds.HasHorizontalBounds && (bounds.HorizontalBounds - map.Bounds).sqrMagnitude < .001f,
            "Garbage uses the full authored artwork bounds");
        Require(ActiveMonsters().Length == 0, "No active monsters in post-clinic Garbage");
        var points = flow.gameObject.scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>(true))
            .Where(t => t.name == "Interaction" && t.position.x < 30f).ToArray();
        Require(points.Length > 0 && points.All(t => !t.gameObject.activeInHierarchy), "Garbage interaction point and child lights hidden");
        var marker = map.GetMarker("Portal", -1, false);
        var portal = marker.GetComponentInChildren<ScenePortal2D>(true);
        Require(portal != null && portal.isActiveAndEnabled && Mathf.Abs(portal.transform.position.x
            - Mathf.Clamp(marker.position.x, map.Bounds.x + .5f, map.Bounds.y - .5f)) < .001f,
            "Garbage portal follows the authored moved marker");
        Append("PASS Garbage: no monsters or tutorial point; full bounds=" + map.Bounds + "; portal marker=" + marker.position);
        Select(flow, 3);
        yield return null;
        Require(ActiveMonsters().Length == 0, "Market contains no accidental combat actors");
        EditorSceneManager.LoadSceneInPlayMode("Assets/Scenes/Main/Forest.unity", new LoadSceneParameters(LoadSceneMode.Single));
        yield return WaitFor(() => Flow() != null && Flow().CurrentWorldMapId == 4 && !SceneFadeTransition.IsRunning, 20, "Forest network activated on map 4");
        flow = Flow();
        CheckThreeSpawns(flow, 4, "Wildcat");
        yield return Capture("map4-wildcat");
        var cat = ActiveMonsters()[0];
        int health = cat.CurrentHealth;
        Require(health > 1, "Wildcat retains combat health, not tutorial one-hit protection settings");
        cat.TakeMeleeDamage(1, 1);
        Require(cat.CurrentHealth == health - 1, "Imported Wildcat receives real melee damage");
        Select(flow, 6);
        yield return null;
        CheckThreeSpawns(flow, 6, null);
        yield return Capture("map6-gangb");
        int count = Object.FindObjectsByType<MonsterFollowController>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        Select(flow, 4); yield return null;
        Select(flow, 6); yield return null;
        Require(ActiveMonsters().Length == 3 && Object.FindObjectsByType<MonsterFollowController>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == count,
            "Re-entering maps does not duplicate encounters");
        yield return EnterBossThroughPortal(flow);
        flow = Flow();
        Require(ActiveMonsters().Length == 1, "Map 7 contains exactly one boss");
        Require(!Object.FindObjectsByType<ScenePortal2D>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Any(p => p.IsNetworkPortal && p.isActiveAndEnabled),
            "Boss encounter closes all usable portals");
        var boss = ActiveMonsters().Single();
        yield return AdvanceBossDialogue(boss);
        yield return Capture("map7-volt");
        int originalBossHealth = boss.CurrentHealth;
        Require(originalBossHealth > 1, "Boss retains authored combat health");
        player = Object.FindFirstObjectByType<PlayerMovement2D>();
        var playerHealth = player.GetComponent<PlayerHealth>();
        typeof(PlayerHealth).GetField("invincibilityEndTime", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(playerHealth, 0f);
        playerHealth.TakeDamage(1000000);
        Require(playerHealth.IsDead, "Actual player damage starts death and retry");
        var previousFlow = flow;
        yield return WaitFor(() => Flow() != null && Flow() != previousFlow && Flow().CurrentWorldMapId == 7
            && Object.FindFirstObjectByType<PlayerHealth>() != null && !Object.FindFirstObjectByType<PlayerHealth>().IsDead,
            25, "Boss arena reloads after real player death");
        flow = Flow();
        player = Object.FindFirstObjectByType<PlayerMovement2D>();
        typeof(PlayerHealth).GetField("invincibilityEndTime", BindingFlags.Instance | BindingFlags.NonPublic)
            .SetValue(player.GetComponent<PlayerHealth>(), float.PositiveInfinity);
        Require(ActiveMonsters().Length == 1, "Retry creates one boss without old encounter duplicates");
        boss = ActiveMonsters().Single();
        Require(boss.CurrentHealth == originalBossHealth, "Retry restores the boss health");
        Require(!Object.FindObjectsByType<ScenePortal2D>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).Any(p => p.IsNetworkPortal && p.isActiveAndEnabled),
            "Retry keeps the arena portals locked");
        yield return AdvanceBossDialogue(boss);
        Append("PASS real player death: same map 7 returns, player revived, boss restored, portal locked and dialogue/combat resumed");
        boss.TakeDamage(boss.CurrentHealth);
        yield return WaitFor(() => EndingText() != null, 2, "Boss defeat immediately creates completion overlay");
        var label = EndingText();
        var ending = label.GetComponentInParent<Canvas>();
        Require(ending != null && ending.renderMode == RenderMode.ScreenSpaceOverlay, "Completion is a screen overlay");
        Require(label.font == Resources.Load<TMP_FontAsset>("UI/Fonts/PFStardustNormal"), "Completion uses PFStardust Normal");
        Require(label.alignment == TextAlignmentOptions.Center && label.color.r > .99f && label.color.g > .99f && label.color.b > .99f,
            "Completion text is white and centered");
        yield return null; yield return null;
        Canvas.ForceUpdateCanvases();
        var center = RectTransformUtility.WorldToScreenPoint(null, label.rectTransform.TransformPoint(label.rectTransform.rect.center));
        var corners = new Vector3[4]; label.rectTransform.GetWorldCorners(corners);
        var rootCorners = new Vector3[4]; ((RectTransform)ending.transform).GetWorldCorners(rootCorners);
        Append("COMPLETION LAYOUT screen=" + Screen.width + "x" + Screen.height + "; canvasPixelRect=" + ending.pixelRect
            + "; labelCenter=" + center + "; labelRect=" + label.rectTransform.rect + "; anchored=" + label.rectTransform.anchoredPosition
            + "; labelWorld=" + string.Join(",", corners.Select(v => v.ToString("F2"))) + "; canvasWorld=" + string.Join(",", rootCorners.Select(v => v.ToString("F2"))));
        bool screenCentered = Vector2.Distance(center, new Vector2(Screen.width, Screen.height) * .5f) < 2f;
        var black = ending.GetComponentsInChildren<Image>(true).FirstOrDefault(i => i.color.r < .001f && i.color.g < .001f && i.color.b < .001f);
        Require(black != null, "Full-screen black background exists");
        bool sawPartialBlack = false, sawPartialText = false;
        double until = EditorApplication.timeSinceStartup + 8;
        while (EditorApplication.timeSinceStartup < until)
        {
            float backgroundAlpha = black.color.a * black.canvasRenderer.GetAlpha();
            float textAlpha = label.color.a * label.canvasRenderer.GetAlpha();
            sawPartialBlack |= backgroundAlpha > 0f && backgroundAlpha < .99f;
            sawPartialText |= textAlpha > 0f && textAlpha < .99f;
            if (backgroundAlpha > .99f && textAlpha > .99f) break;
            yield return null;
        }
        Require(black.color.a * black.canvasRenderer.GetAlpha() > .99f && label.color.a * label.canvasRenderer.GetAlpha() > .99f,
            "Black and completion text both finish fading in");
        Require(sawPartialBlack && sawPartialText, "Both black background and text use gradual fades");
        Require(Object.FindFirstObjectByType<PlayerMovement2D>().GetComponent<PlayerControlLock>().IsLocked, "Completion locks gameplay input");
        ScreenCapture.CaptureScreenshot(Folder + "/completion.png");
        yield return WaitFor(() => File.Exists(Folder + "/completion.png"), 8, "Completion screenshot saved");
        Require(screenCentered, "Completion rect is centered on the actual screen");
        ending.gameObject.SetActive(false);
        yield return null;
        Require(Time.timeScale > .99f && !player.GetComponent<PlayerControlLock>().IsLocked && player.GetComponent<InventoryUI>().enabled,
            "Disabling completion presentation releases its pause and input leases");
        Append("PASS Forest 4/6 three-point spawns, melee damage, repeat entry, boss dialogue, death retry, portal lock and defeat completion screen");
        Append("Scope: live isolated field fixture, direct map selection through the production selector, real damage and death callbacks. Actual 6 to 7 portal departure/fade/arrival is exercised; full player combat balance and all other route traversals are not tested.");
    }
    private static IEnumerator BedChecks()
    {
        if (SceneManager.GetActiveScene().name != "Forest")
            EditorSceneManager.LoadSceneInPlayMode("Assets/Scenes/Main/Forest.unity", new LoadSceneParameters(LoadSceneMode.Single));
        yield return WaitFor(() => Flow() != null && Flow().CurrentWorldMapId == 4 && !SceneFadeTransition.IsRunning,
            20, "Bed restore fixture ready");
        foreach (var actor in ActiveMonsters()) PauseForPortrait(actor);
        var player = Object.FindFirstObjectByType<PlayerMovement2D>();
        var bridge = player.GetComponent<HideOutPlayerBridge>();
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Player/SavePlayerRig.prefab");
        Require(prefab != null && bridge.SavePath == ManualSaveStore.SlotPath
            && ManualSaveStore.SlotPath.StartsWith(SessionState.GetString(Key + ".isolation", ""), StringComparison.OrdinalIgnoreCase),
            "Death fixture uses only the isolated bed slot");
        SaveGameSession.Configure(settings, prefab);
        Require(!ManualSaveStore.Exists && !SaveGameSession.TryContinueFromBedCheckpoint(null, out _) && !SaveGameSession.IsContinuing,
            "Missing checkpoint safely declines restoration without starting a transition");
        var beforeMissingRetry = Flow();
        typeof(PlayerHealth).GetField("invincibilityEndTime", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(bridge.Health, 0f);
        bridge.Health.TakeDamage(1000000);
        yield return WaitFor(() => Flow() != null && Flow() != beforeMissingRetry && Flow().CurrentWorldMapId == 4
            && Object.FindFirstObjectByType<PlayerHealth>() != null && !Object.FindFirstObjectByType<PlayerHealth>().IsDead
            && !DeathIsRunning, 30, "Missing save falls back to the same map after actual death");
        Require(!ManualSaveStore.Exists, "Missing save fallback never creates or overwrites a checkpoint");
        player = Object.FindFirstObjectByType<PlayerMovement2D>();
        bridge = player.GetComponent<HideOutPlayerBridge>();
        foreach (var actor in ActiveMonsters()) PauseForPortrait(actor);
        Append("PASS actual ordinary-map death without a save retains safe map 4 retry");
        bridge.State.coins = 137;
        bridge.State.fieldReturn = FieldReturnState.Capture(player.gameObject, SceneManager.GetActiveScene());
        var item = settings.Find("health_potion");
        Require(item != null, "Save fixture item exists");
        bridge.Inventory.Add(item, 2);
        bridge.Health.RestoreSavedHealth(Mathf.Max(1, bridge.Health.MaxHealth - 2));
        yield return null;
        Require(bridge.Save(), "Existing bed-save backend writes isolated checkpoint");
        var saved = ManualSaveStore.ReadSlot();
        string checkpointHash = Hash(ManualSaveStore.SlotPath);
        int savedItems = InventoryCount(bridge.Inventory, item.ItemId);
        byte[] checkpointBytes = File.ReadAllBytes(ManualSaveStore.SlotPath);
        File.WriteAllText(ManualSaveStore.SlotPath, "{broken");
        string corruptHash = Hash(ManualSaveStore.SlotPath);
        Require(!SaveGameSession.TryContinueFromBedCheckpoint(null, out _) && !SaveGameSession.IsContinuing
            && Hash(ManualSaveStore.SlotPath) == corruptHash, "Corrupt isolated checkpoint is preserved and safely declined");
        File.WriteAllBytes(ManualSaveStore.SlotPath, checkpointBytes);
        bridge.State.coins = 913;
        bridge.Inventory.Add(item, 3);
        bridge.Health.RestoreSavedHealth(bridge.Health.MaxHealth);
        Require(Hash(ManualSaveStore.SlotPath) == checkpointHash, "Unsaved changes do not alter checkpoint");
        var dying = bridge.Health;
        typeof(PlayerHealth).GetField("invincibilityEndTime", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(dying, 0f);
        dying.TakeDamage(1000000);
        Require(dying.IsDead, "General map death uses real damage callback");
        yield return WaitFor(() => SceneManager.GetActiveScene().path == settings.scenePath
            && Object.FindFirstObjectByType<HideOutPlayerBridge>() != null
            && Object.FindFirstObjectByType<HideOutPlayerBridge>() != bridge && !SceneFadeTransition.IsRunning,
            30, "Death restores last bed checkpoint in the base");
        bridge = Object.FindFirstObjectByType<HideOutPlayerBridge>();
        yield return null; yield return null;
        Require(bridge.Initialized && !bridge.Sandbox && bridge.State.coins == saved.coins
            && bridge.Health.CurrentHealth == saved.hp && InventoryCount(bridge.Inventory, item.ItemId) == savedItems,
            "Saved coins, HP and inventory replace unsaved progress on a fresh production rig");
        Require(!bridge.Health.IsDead && !DeathIsRunning && Time.timeScale > .99f,
            "Restored base releases death overlay and gameplay pause");
        Require(Hash(ManualSaveStore.SlotPath) == checkpointHash, "Death reload leaves the last bed save byte-identical");
        yield return Capture("bed-restored");
        Append("PASS ordinary map death restores last bed checkpoint: coins=" + bridge.State.coins
            + ", HP=" + bridge.Health.CurrentHealth + ", itemCount=" + savedItems);
        // Exercise the existing return-to-field callback so the boss exception is checked with a real saved slot present.
        double until = EditorApplication.timeSinceStartup + 12;
        while (DialoguePresentation.IsActive && EditorApplication.timeSinceStartup < until)
        {
            foreach (var speech in Object.FindObjectsByType<ConversationDialogue>(FindObjectsSortMode.None).Where(d => d.IsPlaying))
                speech.GetType().GetMethod("RequestAdvance", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(speech, null);
            yield return null;
        }
        var view = Object.FindFirstObjectByType<HideOutScene>();
        yield return WaitFor(() => view != null && typeof(HideOutScene).GetField("player", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(view) != null,
            10, "Base UI binds the restored player");
        typeof(HideOutScene).GetMethod("ExitHideOutNow", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(view, null);
        yield return WaitFor(() => Flow() != null && Flow().CurrentWorldMapId == 4 && !SceneFadeTransition.IsRunning,
            20, "Restored base can return to saved field");
        Select(Flow(), 7);
        var boss = ActiveMonsters().Single();
        yield return AdvanceBossDialogue(boss);
        var previous = Flow();
        var health = Object.FindFirstObjectByType<PlayerHealth>();
        typeof(PlayerHealth).GetField("invincibilityEndTime", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(health, 0f);
        health.TakeDamage(1000000);
        yield return WaitFor(() => Flow() != null && Flow() != previous && Flow().CurrentWorldMapId == 7
            && Object.FindFirstObjectByType<PlayerHealth>() != null && !Object.FindFirstObjectByType<PlayerHealth>().IsDead,
            30, "Boss death retains arena retry despite saved checkpoint");
        Require(SceneManager.GetActiveScene().name == "Forest" && Hash(ManualSaveStore.SlotPath) == checkpointHash,
            "Boss exception does not load base or modify bed checkpoint");
        yield return AdvanceBossDialogue(ActiveMonsters().Single());
        Require(!DeathIsRunning && !Object.FindFirstObjectByType<PlayerMovement2D>().GetComponent<PlayerControlLock>().IsLocked,
            "Boss retry resumes controls after introduction");
        Append("PASS map 7 retains its existing retry while the same bed save exists");
        Append("Scope: isolated Temp slot and real death callbacks. Production saves, scene assets and editor setup are protected by hashes.");
    }
    private static int InventoryCount(PlayerInventory inventory, string itemId) => Enumerable.Range(0, inventory.Capacity)
        .Select(inventory.GetSlot).Where(slot => slot.Item != null && slot.Item.ItemId == itemId).Sum(slot => slot.Amount);
    private static IEnumerator PortalChecks()
    {
        if (SceneManager.GetActiveScene().name != "Forest")
            EditorSceneManager.LoadSceneInPlayMode("Assets/Scenes/Main/Forest.unity", new LoadSceneParameters(LoadSceneMode.Single));
        yield return WaitFor(() => Flow() != null && Flow().CurrentWorldMapId == 4 && !SceneFadeTransition.IsRunning,
            20, "World portal fixture ready");
        foreach (var actor in ActiveMonsters()) PauseForPortrait(actor);
        var flow = Flow();
        var portal = Object.FindObjectsByType<ScenePortal2D>(FindObjectsSortMode.None)
            .Where(p => p.IsNetworkPortal && p.ExitDirection > 0).OrderByDescending(p => p.transform.position.x).First();
        yield return WaitFor(() => portal.WorldHint != null, 5, "Active map owns its world W renderer");
        var hint = portal.WorldHint;
        Require(hint.GetComponent<Canvas>() == null && hint.GetComponent<RectTransform>() == null
            && hint.GetComponent<Image>() == null && hint.Visual != null, "Portal W prefab uses world sprite without overlay UI components");
        var player = Object.FindFirstObjectByType<PlayerMovement2D>();
        var body = player.GetComponent<Rigidbody2D>();
        bool simulated = body.simulated;
        body.linearVelocity = Vector2.zero; body.simulated = false;
        try
        {
            PlaceForPortalDistance(player, portal, 3.5f);
            yield return Delay(.35f);
            Require(hint.Alpha < .01f && !hint.Visual.enabled, "W is hidden outside the approach range");
            PlaceForPortalDistance(player, portal, .25f);
            yield return null;
            yield return WaitFor(() => hint.Alpha > 0f && hint.Alpha < .99f, 1, "W has gradual fade-in");
            yield return WaitFor(() => hint.Alpha > .99f, 2, "W reaches full visibility near the portal");
            var camera = Camera.main;
            var area = portal.GetComponent<Collider2D>().bounds;
            Require(Mathf.Abs(hint.Visual.bounds.center.x - area.center.x) < .02f
                && hint.Visual.bounds.center.y > player.GetComponent<Collider2D>().bounds.max.y,
                "W stays centered over the portal above player collision height");
            float expected = hint.ReferenceWidth * Mathf.Min(Screen.width / 1920f, Screen.height / 1080f);
            float normalWidth = ProjectedHintWidth(camera, hint.Visual);
            Require(Mathf.Abs(hint.ReferenceWidth - 84.942f) < .02f && Mathf.Abs(normalWidth - expected) < 1.5f,
                "World W retains the authored 84.942 reference-pixel width");
            Append("PORTAL normalProjected=" + normalWidth + "; expected=" + expected + "; alpha=" + hint.Alpha);
            yield return Capture("portal-world-w");
            var follow = camera.GetComponent<PlayerCameraFollow2D>();
            bool followEnabled = follow != null && follow.enabled;
            float originalFov = camera.fieldOfView, originalSize = camera.orthographicSize;
            try
            {
                if (follow != null) follow.enabled = false;
                if (camera.orthographic) camera.orthographicSize *= .7f; else camera.fieldOfView *= .7f;
                yield return null; yield return null;
                float zoomWidth = ProjectedHintWidth(camera, hint.Visual);
                Require(Mathf.Abs(zoomWidth - expected) < 1.5f, "Camera zoom preserves W screen size");
                Append("PORTAL zoomProjected=" + zoomWidth);
            }
            finally
            {
                camera.fieldOfView = originalFov; camera.orthographicSize = originalSize;
                if (follow != null) follow.enabled = followEnabled;
            }
            PlaceForPortalDistance(player, portal, 1.75f);
            yield return Delay(.35f);
            Require(hint.Alpha > .45f && hint.Alpha < .55f, "Mid-distance has partial opacity");
            PlaceForPortalDistance(player, portal, .25f);
            yield return Delay(.35f);
            portal.CompleteHint();
            yield return WaitFor(() => hint.Alpha < .95f, 1, "Using W temporarily hides its prompt");
            yield return WaitFor(() => hint.Alpha > .99f, 2, "W becomes visible again after use instead of permanent dismissal");
            var interaction = portal.GetComponent<Interactable2D>();
            interaction.enabled = false;
            yield return Delay(.35f);
            Require(hint.Alpha < .01f, "Disabled portal interaction also hides W");
            interaction.enabled = true;
            Select(flow, 6);
            yield return null; yield return null;
            Require(hint == null || !hint.gameObject.activeInHierarchy || hint.Alpha < .01f,
                "Leaving a map removes that map's W prompt");
            Select(flow, 4);
            PlaceForPortalDistance(player, portal, .25f);
            yield return WaitFor(() => portal.WorldHint != null && portal.WorldHint.Alpha > .99f, 3,
                "Returning to map 4 restores the nearby W prompt");
            Append("PASS portal world sprite: distance fade, original projected width, zoom stability, interaction availability and map scoping/revisit");
        }
        finally { if (body != null) body.simulated = simulated; }
    }
    private static float ProjectedHintWidth(Camera camera, SpriteRenderer sprite)
    {
        var bounds = sprite.bounds;
        return Mathf.Abs(camera.WorldToScreenPoint(new Vector3(bounds.max.x, bounds.center.y, bounds.center.z)).x
            - camera.WorldToScreenPoint(new Vector3(bounds.min.x, bounds.center.y, bounds.center.z)).x);
    }
    private static void PlaceForPortalDistance(PlayerMovement2D player, ScenePortal2D portal, float distance)
    {
        var position = player.transform.position;
        position.x = portal.GetComponent<Collider2D>().bounds.min.x - distance;
        player.transform.position = position;
        player.GetComponent<Rigidbody2D>().position = position;
        Physics2D.SyncTransforms();
    }
    private static IEnumerator SkipChecks()
    {
        if (SceneManager.GetActiveScene().name != "Forest")
            EditorSceneManager.LoadSceneInPlayMode("Assets/Scenes/Main/Forest.unity", new LoadSceneParameters(LoadSceneMode.Single));
        yield return WaitFor(() => Flow() != null && Flow().CurrentWorldMapId == 4 && !SceneFadeTransition.IsRunning,
            20, "Ctrl fixture ready");
        foreach (var actor in ActiveMonsters()) PauseForPortrait(actor);
        var source = Object.FindObjectsByType<ConversationDialogue>(FindObjectsInactive.Include, FindObjectsSortMode.None).First();
        var speech = source.CreateTutorialPresentation(null);
        speech.gameObject.name = "Validation Ctrl Dialogue";
        var player = Object.FindFirstObjectByType<PlayerMovement2D>();
        speech.BindPlayer(player.GetComponent<PlayerControlLock>());
        var originalKeyboard = Keyboard.current;
        var keyboard = InputSystem.AddDevice<Keyboard>("Validation Ctrl Keyboard");
        keyboard.MakeCurrent();
        var originalInputSettings = InputSystem.settings;
        var originalSettingsFlags = originalInputSettings.hideFlags;
        // InputManager destroys old settings when flags equal HideAndDontSave; retain this runtime default explicitly.
        originalInputSettings.hideFlags = HideFlags.DontUnloadUnusedAsset;
        var validationInputSettings = Object.Instantiate(originalInputSettings);
        InputSystem.settings = validationInputSettings;
        InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        KeyboardState keyboardState = new KeyboardState();
        int dynamicInputs = 0, dynamicDown = 0;
        Action feedKeyboard = () =>
        {
            if (InputState.currentUpdateType != InputUpdateType.Dynamic) return;
            dynamicInputs++;
            keyboard.MakeCurrent();
            InputState.Change(keyboard, keyboardState);
        };
        InputSystem.onAfterUpdate += feedKeyboard;
        Action afterKeyboard = () => { if (InputState.currentUpdateType == InputUpdateType.Dynamic && keyboard.leftCtrlKey.isPressed) dynamicDown++; };
        InputSystem.onAfterUpdate += afterKeyboard;
        int lines = 0, choices = 0;
        speech.LineRevealStarted += () => lines++;
        string repeated = new string('가', 160);
        string content = "{\"lines\":[" + string.Join(",", Enumerable.Range(1, 10).Select(i =>
            "{\"speaker\":\"Ethan\",\"text\":\"검증 " + i + " " + repeated + "\"}")) + "]}";
        try
        {
            speech.Play(new TextAsset(content));
            yield return null;
            var skip = speech.GetComponent<DialogueHoldSkip>();
            Require(skip != null, "Dialogue attaches Ctrl hold component");
            keyboardState = new KeyboardState(UnityEngine.InputSystem.Key.LeftCtrl);
            yield return WaitFor(() => (float)typeof(DialogueHoldSkip).GetField("held", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(skip) > 0f, 2, "Virtual LeftCtrl applied");
            yield return Delay(.3f);
            Require(lines == 1 && !(bool)typeof(DialogueHoldSkip).GetField("skipping", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(skip),
                "Left Ctrl does not skip before 0.6 seconds");
            yield return WaitFor(() => lines >= 3, 4, "Left Ctrl advances repeated lines after hold threshold");
            keyboardState = new KeyboardState();
            yield return WaitFor(() => (float)typeof(DialogueHoldSkip).GetField("held", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(skip) == 0f, 2, "LeftCtrl released");
            yield return null;
            int releasedAt = lines;
            yield return Delay(.35f);
            Require(lines == releasedAt, "Releasing Ctrl stops repeated line advancement");
            Require(!skip.ConsumeStep(), "Release clears pending skip step");
            var hint = speech.GetComponentsInChildren<TMP_Text>(true).FirstOrDefault(t => t.name == "Hold Ctrl Skip Hint");
            Require(hint != null && hint.text.Contains("Ctrl") && !hint.raycastTarget,
                "Ctrl hint is displayed without blocking pointer input");
            yield return Capture("ctrl-skip-hint");
            keyboardState = new KeyboardState(UnityEngine.InputSystem.Key.RightCtrl);
            yield return WaitFor(() => !speech.IsPlaying, 8, "Right Ctrl skips remaining dialogue");
            keyboardState = new KeyboardState();
            yield return Delay(.1f);
            speech.PlayWithChoices(new TextAsset("{\"lines\":[{\"speaker\":\"Ethan\",\"text\":\"선택지 자동 확정 방지 검증.\"}]}"),
                "수락", "거절", accepted => choices++);
            keyboardState = new KeyboardState(UnityEngine.InputSystem.Key.RightCtrl);
            yield return WaitFor(() => speech.IsChoosing, 4, "Ctrl reaches choice safely");
            yield return Delay(.8f);
            Require(speech.IsChoosing && speech.IsPlaying && choices == 0 && !skip.ConsumeStep(),
                "Holding Ctrl at choices neither accepts, rejects nor advances");
            yield return Capture("ctrl-choice-stop");
            Append("PASS real Input System virtual keyboard: left/right Ctrl, 0.6s threshold, repeated advance, release stop and choice safety");
            Append("Scope: isolated runtime keyboard device; no OS input injection, scene writes or production saves. Existing combat result retained.");
        }
        finally
        {
            var component = speech != null ? speech.GetComponent<DialogueHoldSkip>() : null;
            Append("CTRL FINAL lines=" + lines + "; keyboardCurrent=" + (Keyboard.current == keyboard)
                + "; held=" + (component == null ? "missing" : typeof(DialogueHoldSkip).GetField("held", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(component).ToString()));
            Append("CTRL STATE dynamicInputs=" + dynamicInputs + "; dynamicDown=" + dynamicDown + "; playing=" + speech.IsPlaying
                + "; choosing=" + speech.IsChoosing + "; active=" + speech.gameObject.activeInHierarchy + "; componentEnabled=" + (component != null && component.enabled)
                + "; updateMode=" + InputSystem.settings.updateMode + "; focused=" + Application.isFocused + "; leftEditor=" + keyboard.leftCtrlKey.isPressed);
            InputSystem.onAfterUpdate -= feedKeyboard;
            InputSystem.onAfterUpdate -= afterKeyboard;
            InputSystem.settings = originalInputSettings;
            originalInputSettings.hideFlags = originalSettingsFlags;
            Require(InputSystem.settings == originalInputSettings && originalInputSettings.hideFlags == originalSettingsFlags, "Input settings object and original flags restored");
            Object.Destroy(validationInputSettings);
            if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            if (originalKeyboard != null && originalKeyboard.added) originalKeyboard.MakeCurrent();
            if (speech != null) Object.Destroy(speech.gameObject);
        }
    }
    private static IEnumerator Delay(float seconds)
    {
        float until = Time.unscaledTime + seconds;
        while (Time.unscaledTime < until) yield return null;
    }
    private static IEnumerator VisualChecks()
    {
        if (SceneManager.GetActiveScene().name != "Forest")
            EditorSceneManager.LoadSceneInPlayMode("Assets/Scenes/Main/Forest.unity", new LoadSceneParameters(LoadSceneMode.Single));
        yield return WaitFor(() => Flow() != null && Flow().CurrentWorldMapId == 4 && !SceneFadeTransition.IsRunning, 20, "Forest visual fixture ready");
        var flow = Flow();
        var cat = ActiveMonsters().OrderBy(m => m.transform.position.x).ElementAt(1);
        foreach (var actor in ActiveMonsters()) PauseForPortrait(actor);
        MoveVisualPlayerNear(cat, 4);
        yield return Capture("visual-wildcat-idle");
        Append("PASS imported Wildcat idle sprite visible with grounded collision; AI paused only in this test fixture");
        Select(flow, 7);
        var boss = ActiveMonsters().Single();
        MoveVisualPlayerNear(boss, 7);
        yield return WaitFor(() => Object.FindObjectsByType<ConversationDialogue>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .Any(d => d.IsPlaying && d.CurrentSpeaker == "???"), 10, "Boss introduction first speaker");
        var speech = Object.FindObjectsByType<ConversationDialogue>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .Single(d => d.IsPlaying && d.CurrentSpeaker == "???");
        var portrait = (Image)typeof(ConversationDialogue).GetField("portraitImage", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(speech);
        Require(portrait != null && portrait.sprite != null && portrait.enabled && portrait.gameObject.activeInHierarchy,
            "Boss dialogue displays its imported non-null portrait sprite");
        Append("PORTRAIT sprite=" + portrait.sprite.name + "; texture=" + portrait.sprite.texture.name + "; rect=" + portrait.rectTransform.rect);
        yield return Capture("visual-volt-portrait");
        yield return AdvanceBossDialogue(boss);
        PauseForPortrait(boss);
        MoveVisualPlayerNear(boss, 7);
        yield return Capture("visual-volt-idle");
        Append("PASS boss portrait and idle feet captured; production code, scene assets and save files not changed");
        Append("Scope: visual-only runtime fixture. Actors use first Idle frame with AI/physics paused; player placed nearby for normal camera composition. Existing full integration result is retained separately.");
    }
    private static void PauseForPortrait(MonsterFollowController actor)
    {
        actor.enabled = false;
        var rifle = actor.GetComponent<MonsterRifleTactics>();
        if (rifle != null) rifle.enabled = false;
        var body = actor.GetComponent<Rigidbody2D>();
        body.linearVelocity = Vector2.zero; body.simulated = false;
        var animator = actor.GetComponent<Animator>();
        animator.Play("Idle", 0, 0f); animator.Update(0f); animator.speed = 0f;
    }
    private static void MoveVisualPlayerNear(MonsterFollowController actor, int mapId)
    {
        var map = StoryWorldMap.Discover(Flow().gameObject.scene).Single(m => m.Id == mapId);
        map.EnsureFloor();
        var player = Object.FindFirstObjectByType<PlayerMovement2D>();
        var position = new Vector3(actor.transform.position.x - 3f, map.FloorTop + 3f, 0f);
        player.transform.position = position;
        var body = player.GetComponent<Rigidbody2D>(); body.position = position; body.linearVelocity = Vector2.zero;
        Physics2D.SyncTransforms();
        Require(player.SettleOnGround(12f), "Visual fixture player is grounded");
        player.GetComponent<PlayerSpriteFacing>()?.FaceAttack(1);
        var follow = Camera.main.GetComponent<PlayerCameraFollow2D>();
        follow.SetWorldMapVerticalOffset(map.VerticalOffset);
        follow.SetStoryBounds(map.Bounds);
    }
    private static IEnumerator EnterBossThroughPortal(StorySceneFlow flow)
    {
        Require(flow.CurrentWorldMapId == 6, "Boss travel starts on map 6");
        var map = StoryWorldMap.Discover(flow.gameObject.scene).Single(m => m.Id == 6);
        map.EnsureFloor();
        var link = StoryWorldNetwork.Links.Single(l => l.From == 6 && l.To == 7);
        var portal = map.GetMarker(link.Marker, link.Direction, false).GetComponentInChildren<ScenePortal2D>();
        Require(portal != null && portal.isActiveAndEnabled, "Map 6 right portal is usable");
        var player = Object.FindFirstObjectByType<PlayerMovement2D>();
        var body = player.GetComponent<Rigidbody2D>();
        var position = new Vector3(portal.transform.position.x, map.FloorTop + 3f, 0f);
        player.transform.position = position; body.position = position; body.linearVelocity = Vector2.zero;
        Physics2D.SyncTransforms();
        Require(player.SettleOnGround(12f), "Portal source floor is reachable");
        yield return null;
        Require(portal.ContainsPlayer(player.gameObject) && ScenePortal2D.FindInRange(player.gameObject) == portal,
            "Actual range lookup selects the map 6 right portal");
        portal.GetComponent<Interactable2D>().Interact(player.gameObject);
        Require(player.GetComponent<PlayerControlLock>().IsLocked, "Departure takes the input lock immediately");
        bool sawDeparture = player.IsCinematicWalking, sawFade = SceneFadeTransition.IsRunning, sawArrival = false;
        double until = EditorApplication.timeSinceStartup + 25;
        while (EditorApplication.timeSinceStartup < until)
        {
            sawDeparture |= Flow() != null && Flow().CurrentWorldMapId == 6 && player.IsCinematicWalking;
            sawFade |= SceneFadeTransition.IsRunning;
            sawArrival |= Flow() != null && Flow().CurrentWorldMapId == 7 && PortalArrival.IsEntering;
            if (Flow() != null && Flow().CurrentWorldMapId == 7 && !SceneFadeTransition.IsRunning
                && !PortalArrival.IsEntering && !player.IsCinematicWalking) break;
            yield return null;
        }
        Require(Flow() != null && Flow().CurrentWorldMapId == 7 && sawDeparture && sawFade && sawArrival
            && !SceneFadeTransition.IsRunning && !PortalArrival.IsEntering && !player.IsCinematicWalking,
            "Real map 6 to 7 portal finishes departure, fade and arrival before the introduction");
        Append("PASS actual map 6 right portal: interaction range, departure lock/walk, black fade and map 7 walk-in complete");
    }
    private static IEnumerator Capture(string name)
    {
        double until = EditorApplication.timeSinceStartup + .8;
        while (EditorApplication.timeSinceStartup < until) yield return null;
        string file = Folder + "/" + name + ".png";
        if (name.StartsWith("visual-", StringComparison.Ordinal)) LogVisualMetrics(name);
        ScreenCapture.CaptureScreenshot(file);
        yield return null;
        yield return null;
        yield return WaitFor(() => File.Exists(file), 8, "Screenshot captured: " + name);
        Append("CAPTURE " + file);
    }
    private static void LogVisualMetrics(string capture)
    {
        var player = Object.FindFirstObjectByType<PlayerMovement2D>();
        var targets = ActiveMonsters().Select(m => m.GetComponent<SpriteRenderer>()).Append(player.GetComponent<SpriteRenderer>());
        foreach (var renderer in targets)
        {
            if (renderer == null || renderer.sprite == null) continue;
            var sprite = renderer.sprite;
            var body = renderer.GetComponent<BoxCollider2D>();
            var material = renderer.sharedMaterial;
            var flash = renderer.GetComponentsInChildren<SpriteRenderer>(true).FirstOrDefault(r => r.name == "White Hit Flash");
            Append("MATERIAL " + capture + " actor=" + renderer.name + " material=" + (material == null ? "null" : material.name)
                + " shader=" + (material == null ? "null" : material.shader.name)
                + " neutralMask=" + (material != null && material.HasProperty("_MaskTex") && material.GetTexture("_MaskTex") == Texture2D.blackTexture)
                + " flashEnabled=" + (flash != null && flash.enabled));
            Append("METRICS " + capture + " actor=" + renderer.name + " asset=" + AssetDatabase.GetAssetPath(sprite.texture)
                + " sprite=" + sprite.name + " rect=" + sprite.rect.ToString("F6") + " pivot=" + sprite.pivot.ToString("F6")
                + " ppu=" + sprite.pixelsPerUnit.ToString("F6") + " world=" + renderer.transform.position.ToString("F6")
                + " scale=" + renderer.transform.lossyScale.ToString("F6") + " flipY=" + renderer.flipY
                + " boxSize=" + (body == null ? "null" : body.size.ToString("F6"))
                + " boxOffset=" + (body == null ? "null" : body.offset.ToString("F6")));
        }
        var map = StoryWorldMap.Discover(Flow().gameObject.scene).Single(m => m.Id == Flow().CurrentWorldMapId);
        Append("METRICS floor=" + map.FloorTop.ToString("F6") + " map=" + map.Id);
    }
    private static IEnumerator AdvanceBossDialogue(MonsterFollowController boss)
    {
        double until = EditorApplication.timeSinceStartup + 30;
        bool sawDialogue = false, sampledCamera = false, sawOutbound = false, sawReturn = false, sawBossFramed = false;
        bool outboundWasPending = false;
        float orthographicSize = 0f, fieldOfView = 0f;
        Vector3 lastCameraPosition = Vector3.zero;
        var camera = Camera.main;
        var follow = camera.GetComponent<PlayerCameraFollow2D>();
        var player = Object.FindFirstObjectByType<PlayerMovement2D>();
        while (EditorApplication.timeSinceStartup < until)
        {
            var speech = Object.FindObjectsByType<ConversationDialogue>(FindObjectsInactive.Exclude, FindObjectsSortMode.None).FirstOrDefault(d => d.IsPlaying);
            if (follow.IsBossIntroductionActive)
            {
                if (!sampledCamera)
                {
                    sampledCamera = true;
                    orthographicSize = camera.orthographicSize;
                    fieldOfView = camera.fieldOfView;
                    lastCameraPosition = camera.transform.position;
                    outboundWasPending = !follow.BossIntroductionPanComplete && !sawDialogue && speech == null;
                }
                Require(Mathf.Abs(camera.orthographicSize - orthographicSize) < .001f
                    && Mathf.Abs(camera.fieldOfView - fieldOfView) < .001f,
                    "Boss intro holds both lens values throughout outbound pan, both dialogues and return");
                Require(player.GetComponent<PlayerControlLock>().IsLocked && !boss.enabled,
                    "Boss and player stay locked until the camera returns");
                float displacement = Mathf.Abs(camera.transform.position.x - lastCameraPosition.x);
                sawOutbound |= !sawDialogue && speech == null && displacement > .001f && !follow.BossIntroductionPanComplete;
                sawReturn |= sawDialogue && speech == null && displacement > .001f && !follow.BossIntroductionPanComplete;
                lastCameraPosition = camera.transform.position;
            }
            if (speech != null)
            {
                sawDialogue = true;
                var bossViewport = camera.WorldToViewportPoint(boss.GetComponent<SpriteRenderer>().bounds.center);
                sawBossFramed |= follow.IsBossIntroductionActive && follow.BossIntroductionPanComplete
                    && bossViewport.x > .1f && bossViewport.x < .9f && bossViewport.y > 0f && bossViewport.y < 1f;
                speech.GetType().GetMethod("RequestAdvance", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(speech, null);
            }
            if (sawDialogue && !DialoguePresentation.IsActive && boss.enabled) break;
            yield return null;
        }
        Require(sawDialogue && !DialoguePresentation.IsActive && boss.enabled, "Imported boss dialogue completes before combat");
        Require(sampledCamera && sawBossFramed && (!outboundWasPending || sawOutbound) && sawReturn
            && !follow.IsBossIntroductionActive, "Boss intro pans through intermediate frames to the boss and back without zooming");
        Vector2 offset = (Vector2)typeof(PlayerCameraFollow2D).GetField("followOffset", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(follow);
        float expectedX = (float)typeof(PlayerCameraFollow2D).GetMethod("ClampHorizontalPosition", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(follow, new object[] { player.transform.position.x + offset.x + follow.StoryLookOffset });
        Require(Mathf.Abs(camera.transform.position.x - expectedX) < .05f
            && Mathf.Abs(camera.orthographicSize - orthographicSize) < .001f && Mathf.Abs(camera.fieldOfView - fieldOfView) < .001f,
            "Boss intro returns to the clamped player-follow position with its original lens before combat");
        Require(!player.GetComponent<PlayerControlLock>().IsLocked && player.GetComponent<InventoryUI>().enabled,
            "Arrival and introduction release movement/inventory input for the boss fight");
        Append("PASS boss camera: fixed ortho=" + orthographicSize + ", FOV=" + fieldOfView
            + "; smooth outbound=" + sawOutbound + "; boss visible=" + sawBossFramed + "; smooth return=" + sawReturn);
    }
    private static void CheckThreeSpawns(StorySceneFlow flow, int id, string controllerName)
    {
        var actors = ActiveMonsters().OrderBy(m => m.transform.position.x).ToArray();
        Require(actors.Length == 3, "Map " + id + " has exactly three active enemies");
        var map = StoryWorldMap.Discover(flow.gameObject.scene).Single(m => m.Id == id);
        map.EnsureFloor();
        float width = map.Bounds.y - map.Bounds.x;
        Require(actors[0].transform.position.x > map.Bounds.x + 1f && actors[0].transform.position.x < map.Bounds.x + width * .3f
            && Mathf.Abs(actors[1].transform.position.x - (map.Bounds.x + map.Bounds.y) * .5f) < width * .1f
            && actors[2].transform.position.x > map.Bounds.y - width * .3f && actors[2].transform.position.x < map.Bounds.y - 1f,
            "Map " + id + " enemies are inset at both ends and in the center");
        foreach (var actor in actors)
        {
            var solid = actor.GetComponentsInChildren<Collider2D>().Where(c => c.enabled && !c.isTrigger).ToArray();
            Require(solid.Length > 0 && Mathf.Abs(solid.Min(c => c.bounds.min.y) - map.FloorTop) < .06f,
                "Enemy ground collider aligns with map " + id + " floor: " + actor.name);
            var animator = actor.GetComponent<Animator>();
            Require(animator != null && animator.runtimeAnimatorController != null, "Enemy animator is connected");
            if (controllerName != null) Require(animator.runtimeAnimatorController.name.IndexOf(controllerName, StringComparison.OrdinalIgnoreCase) >= 0,
                "Map " + id + " uses imported " + controllerName + " animation");
        }
        Append("PASS map " + id + " actor positions: " + string.Join(", ", actors.Select(m => m.transform.position.ToString("F2"))));
    }
    private static StorySceneFlow Flow() => Object.FindFirstObjectByType<StorySceneFlow>();
    private static MonsterFollowController[] ActiveMonsters() => Object.FindObjectsByType<MonsterFollowController>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
        .Where(m => m.gameObject.activeInHierarchy && m.CurrentHealth > 0).ToArray();
    private static TMP_Text EndingText() => Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
        .FirstOrDefault(t => t.text == "프로토타입을 플레이해주셔서 감사합니다.");
    private static void Select(StorySceneFlow flow, int map) => typeof(StorySceneFlow).GetMethod("SelectWorldMap", BindingFlags.NonPublic | BindingFlags.Instance)
        .Invoke(flow, new object[] { map, null, null });
    private static IEnumerator WaitFor(Func<bool> ready, double seconds, string label)
    {
        double until = EditorApplication.timeSinceStartup + seconds;
        while (!ready()) { if (EditorApplication.timeSinceStartup > until) throw new TimeoutException(label); yield return null; }
    }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void Append(string text) => File.AppendAllText(Result, text + "\n");
    private static void OnLog(string message, string trace, LogType type)
    { if (Active && !finishing && (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)) runtimeError = message + "\n" + trace; }
    private static void Finish(Exception error)
    {
        if (finishing) return;
        finishing = true;
        while (routines.Count != 0) { try { (routines.Pop() as IDisposable)?.Dispose(); } catch { } }
        Time.timeScale = originalTimeScale;
        Application.runInBackground = originalRunInBackground;
        if (error != null) Append("FAIL " + error);
        SessionState.SetBool(Key + ".passed", error == null);
        SessionState.SetBool(Key + ".restore", true);
        SessionState.SetBool(Key, false);
        SceneManager.sceneLoaded -= PrepareScene;
        Application.logMessageReceived -= OnLog;
        Append("Leaving test Play mode; checking restoration next.");
        if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
    }
    private static string[] SceneSignature() => Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt)
        .Select(scene => scene.path + "|" + scene.isLoaded + "|" + (scene == SceneManager.GetActiveScene()) + "|" + scene.isDirty).ToArray();
    private static string[] SaveFiles()
    {
        string folder = Path.Combine(Application.persistentDataPath, "HideOutPrototype");
        return Directory.Exists(folder) ? Directory.GetFiles(folder, "*", SearchOption.AllDirectories).OrderBy(path => path).ToArray() : Array.Empty<string>();
    }
    private static string Hash(string path)
    {
        if (!File.Exists(path)) return "missing";
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(path);
        return Convert.ToBase64String(sha.ComputeHash(stream));
    }
}
#endif

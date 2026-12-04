#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using BehindTheGear.HideOut;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;
using Object = UnityEngine.Object;

// Explicit request only. Uses an isolated runtime player, never opens/saves an editor scene or player slot.
[InitializeOnLoad]
public static class BaseEconomyPotionChecks
{
    private const string Folder = "Logs/Validation/BaseEconomyPotion";
    private const string Key = "BTG.BaseEconomyPotionChecks";
    private const string PrefabPath = "Assets/Resources/UI/Treatment/SelenaLive2D.prefab";
    private static bool BedTutorialOnly => SessionState.GetBool(Key + ".bedtutorial", false);
    private static string Result => Folder + (BedTutorialOnly ? "/bed-tutorial-result.txt" : SessionState.GetBool(Key + ".shortcuts", false) ? "/shortcut-result.txt" : SessionState.GetBool(Key + ".clinic", false) ? "/clinic-result.txt" : SessionState.GetBool(Key + ".visual", false) ? "/visual-result.txt" : "/result.txt");
    private static bool Active => SessionState.GetBool(Key, false);
    private static readonly Stack<IEnumerator> routines = new();
    private static bool finishing;
    private static int lastFrame = -1;
    private static double deadline;
    private static string runtimeError, waitStatus;
    private const string BasePath = "Assets/!UI/Base/Base_Test.unity";
    private static HideOutScene view;
    private static HideOutPlayerBridge bridge;
    private static readonly string[] MaterialIds = { "red_cloth", "wildcat_fur", "wildcat_hide", "hideout_scrap" };
    private static float originalTimeScale;
    private static bool originalRunInBackground;

    [Serializable] private sealed class Snapshot { public string[] scenes, saves; public Entry[] files; }
    [Serializable] private sealed class Entry { public string path, hash; }

    static BaseEconomyPotionChecks()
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
            bool bedTutorialOnly = File.Exists(Folder + "/bed-tutorial.request");
            bool shortcutsOnly = File.Exists(Folder + "/shortcut.request");
            bool clinicOnly = File.Exists(Folder + "/clinic.request");
            bool visual = File.Exists(Folder + "/visual.request");
            if (!bedTutorialOnly && !shortcutsOnly && !clinicOnly && !visual && !File.Exists(Folder + "/play.request")) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Waiting("WAITING: user Play mode is active; no input or playback was changed."); return; }
            var scenes = Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt).ToArray();
            if (scenes.Any(scene => scene.isDirty || string.IsNullOrEmpty(scene.path)))
            { Waiting("WAITING: open editor scenes must be saved and clean; no scene was saved or changed."); return; }
            SessionState.SetBool(Key + ".bedtutorial", bedTutorialOnly);
            SessionState.SetBool(Key + ".shortcuts", shortcutsOnly);
            SessionState.SetBool(Key + ".clinic", clinicOnly);
            SessionState.SetBool(Key + ".visual", visual);
            File.Delete(Folder + (bedTutorialOnly ? "/bed-tutorial.request" : shortcutsOnly ? "/shortcut.request" : clinicOnly ? "/clinic.request" : visual ? "/visual.request" : "/play.request"));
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
                deadline = EditorApplication.timeSinceStartup + 150;
                routines.Push(Checks());
            }
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Treatment portrait verification exceeded 150 seconds.");
            if (lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            while (routines.Count != 0)
            {
                IEnumerator current = routines.Peek();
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
        var paths = new HashSet<string>(scenes.Select(scene => scene.path))
        { BasePath, PotionRoomScene.ScenePath, TreatmentRoomScene.ScenePath, PrefabPath, PrefabPath + ".meta", "Assets/Editor/ProjectStartupScene.cs",
            "Assets/!Animation/Selena/Selena_Live2D/TestScene.unity",
            "Assets/!Animation/Selena/Selena_Live2D/Character_Idle.webm.meta",
            "Assets/!Animation/Selena/Selena_Live2D/RT_Character_Idle.renderTexture",
            "Assets/Player/SavePlayerRig.prefab" };
        foreach (string asset in AssetDatabase.GetDependencies(new[] { BasePath, PotionRoomScene.ScenePath, PrefabPath }, true))
            if (File.Exists(asset)) paths.Add(asset);
        if (BedTutorialOnly)
        {
            paths.Add("Assets/Resources/Dialogue/Hideout/base_bed_tutorial.json");
            paths.Add("Assets/Resources/Dialogue/Hideout/base_bed_tutorial.json.meta");
        }
        string[] saves = SaveFiles();
        foreach (string save in saves) paths.Add(save);
        var snapshot = new Snapshot { scenes = SceneSignature(), saves = saves,
            files = paths.Select(path => new Entry { path = path, hash = Hash(path) }).ToArray() };
        SessionState.SetString(Key + ".snapshot", JsonUtility.ToJson(snapshot));
        SessionState.SetString(Key + ".isolation", Path.GetFullPath("Temp/BaseEconomyPotionChecks/" + Guid.NewGuid().ToString("N")));
        SessionState.SetBool(Key + ".restore", false);
        SessionState.SetBool(Key, true);
        view = null; bridge = null; runtimeError = null; finishing = false; lastFrame = -1; routines.Clear();
        File.WriteAllText(Result, "Unity " + Application.unityVersion + "\nRequested base economy and potion room verification.\n");
        Subscribe();
        EditorApplication.EnterPlaymode();
    }

    private static void OnPlayMode(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode && Active)
        {
            Subscribe();
            PrepareScene(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }
        if (state == PlayModeStateChange.ExitingPlayMode && Active && !finishing)
            Finish(new OperationCanceledException("Play was stopped before portrait verification completed."));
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
            Require(BedTutorialOnly || !Directory.Exists(isolated) || Directory.GetFiles(isolated, "*", SearchOption.AllDirectories).Length == 0,
                "No validation save was written");
            Append("PASS editor scenes, authored files and production save files preserved");
            Append("RESULT: " + (SessionState.GetBool(Key + ".passed", false) ? "PASS" : "FAIL"));
        }
        catch (Exception error) { Append("FAIL restoration: " + error); Append("RESULT: FAIL"); }
    }

    private static void PrepareScene(Scene scene, LoadSceneMode mode)
    {
        if (!Active || !Application.isPlaying) return;
        ManualSaveStore.UseValidationDirectory(SessionState.GetString(Key + ".isolation", ""));
        if (scene.path != BasePath || bridge != null) return;
        try
        {
            view = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<HideOutScene>(true)).Single();
            var rig = Object.Instantiate(view.trainingPlayerPrefab);
            var inventory = rig.GetComponentInChildren<PlayerInventory>();
            Require(inventory != null, "Authored base player prefab contains inventory");
            bridge = inventory.GetComponent<HideOutPlayerBridge>() ?? inventory.gameObject.AddComponent<HideOutPlayerBridge>();
            bridge.Initialize(view.settings, false);
            bridge.State.selenaRecruited = true;
            bridge.State.baseTutorialComplete = bridge.State.baseFirstTreatmentComplete = bridge.State.baseTreatmentDialogueComplete = true;
            bridge.State.clinicReadyAt = bridge.State.potionsReadyAt = 0;
            if (!BedTutorialOnly) bridge.State.baseFirstPotionReceived = bridge.State.baseBedDialogueComplete = bridge.State.baseBedTutorialComplete = true;
            Require(!bridge.Sandbox && Path.GetFullPath(bridge.SavePath).StartsWith(
                SessionState.GetString(Key + ".isolation", ""), StringComparison.OrdinalIgnoreCase), "Real player uses only isolated Temp save directory");
            Append("PASS fresh non-sandbox player; no production slot loaded or saved");
        }
        catch (Exception error) { runtimeError = "Fixture preparation: " + error; }
    }

    private static IEnumerator Checks()
    {
        if (bridge == null || SceneManager.GetActiveScene().path != BasePath)
            EditorSceneManager.LoadSceneInPlayMode(BasePath, new LoadSceneParameters(LoadSceneMode.Single));
        yield return WaitFor(() => view != null && view.TrainingPlayer == bridge && bridge.Initialized, 20, "Base runtime player bound");
        yield return WaitFor(() => FindButton(view, "Grant Base Resources") != null && !SceneFadeTransition.IsRunning
            && !Read<HideOutCameraController>(view, "cameraController").IsMoving, 20, "Base UI ready");
        double settle = EditorApplication.timeSinceStartup + 7;
        while (EditorApplication.timeSinceStartup < settle) yield return null;
        Require(!BaseArrivalTutorial.IsShowing && !SelenaBaseDialogue.IsShowing, "Completed tutorial fixture does not replay initial dialogue");
        if (BedTutorialOnly) { yield return BedTutorialChecks(); yield break; }
        if (SessionState.GetBool(Key + ".shortcuts", false)) { yield return ShortcutChecks(); yield break; }
        if (!SessionState.GetBool(Key + ".clinic", false))
        {
        var grant = FindButton(view, "Grant Base Resources");
        Require(grant.gameObject.activeInHierarchy && grant.IsInteractable(), "Resource grant button active and interactable");
        Require(grant.GetComponentsInChildren<TMPro.TMP_Text>(true).Any(label => label.text.Contains("재화 수급받기")), "Resource grant Korean label installed");
        Require(!view.GetComponentsInChildren<TMPro.TMP_Text>().Any(label => label.text.Contains("전체 해금") || label.text.Contains("다시 잠금")), "Unlock-all labels removed from active UI");
        Require(!Read<bool>(view, "testFacilitiesUnlocked"), "All-facility unlock override remains off");
        if (!SessionState.GetBool(Key + ".visual", false))
        {
        Require(bridge.Change(state => { state.coins = 0; state.actionPoints = 0; foreach (var slot in state.inventory) { slot.id = ""; slot.count = 0; } return "Validation zero resources"; }), "Zero-resource fixture applied");
        yield return null;
        int initialLevel = bridge.State.levels[(int)Facility.Bed];
        bridge.Upgrade(Facility.Bed);
        yield return null;
        Require(bridge.State.coins == 0 && bridge.State.actionPoints == 0 && bridge.State.levels[(int)Facility.Bed] == initialLevel
            && MaterialIds.All(id => Count(id) == 0), "Insufficient coins/materials reject upgrade without partial mutation");
        string unaffected = OtherState(bridge.State);
        Click(grant, true);
        yield return null;
        Require(bridge.State.coins == 1000 && MaterialIds.All(id => Count(id) == 50), "Actual grant button adds 1000 coins and all four upgrade materials x50");
        Require(bridge.State.actionPoints == 0 && OtherState(bridge.State) == unaffected && !Read<bool>(view, "testFacilitiesUnlocked"),
            "Grant preserves HP, equipment, quests, unlocks, cooldowns, levels and AP");
        yield return Capture("base-resources");
        UpgradeCost cost = HideOutModel.Next(bridge.State, bridge.Settings.rules, Facility.Bed);
        Require(cost != null && cost.materials.Length > 0, "Bed upgrade has authored coin/material cost");
        int previousCoins = bridge.State.coins;
        var counts = MaterialIds.ToDictionary(id => id, Count);
        bridge.Upgrade(Facility.Bed);
        yield return null;
        Require(bridge.State.levels[(int)Facility.Bed] == initialLevel + 1 && bridge.State.coins == previousCoins - cost.coins
            && bridge.State.actionPoints == 0, "Upgrade succeeds at AP zero, deducts exact coins, and leaves AP unchanged");
        foreach (string id in MaterialIds)
            Require(Count(id) == counts[id] - cost.materials.Where(material => material.itemId == id).Sum(material => material.amount), "Exact material cost deducted: " + id);
        Append("PASS resource grant, insufficient-resource rejection, AP-free coin/material upgrade, no unlock side effects");

        var restore = Clone(bridge.State);
        string fullBagItemId = bridge.Settings.rules.potionId;
        Require(bridge.Change(state => { foreach (var slot in state.inventory) { slot.id = fullBagItemId; slot.count = bridge.Settings.MaxStack(fullBagItemId); } return "Validation full bag"; }), "Full bag fixture applied");
        yield return null;
        string fullBag = JsonUtility.ToJson(bridge.State.inventory);
        int fullCount = Count(fullBagItemId), fullCoins = bridge.State.coins;
        Require(!bridge.GrantBaseResources(), "Full bag supply request declined");
        yield return null;
        Require(bridge.State.coins == fullCoins && Count(fullBagItemId) == fullCount && MaterialIds.All(id => Count(id) == 0), "Full bag failure grants neither coins nor partial materials");
        bridge.RestoreSnapshot(restore);
        yield return null;
        Append("PASS full-bag grant atomically rejected; isolated state restored");

        }
        else
        {
            int beforeCoins = bridge.State.coins;
            var beforeMaterials = MaterialIds.ToDictionary(id => id, Count);
            string beforeOther = OtherState(bridge.State);
            Click(grant, true);
            yield return null;
            Require(bridge.State.coins == beforeCoins + 1000 && MaterialIds.All(id => Count(id) == beforeMaterials[id] + 50)
                && OtherState(bridge.State) == beforeOther && !Read<bool>(view, "testFacilitiesUnlocked"), "Authored Base_Canvas resource button grants exact resources without unlock side effects");
            yield return Capture("base-resources");
        }
        string potionId = bridge.Settings.rules.potionId;
        var facilities = Read<Dictionary<Facility, Button>>(view, "facilityButtons");
        Click(facilities[Facility.Potions], false);
        yield return WaitFor(() => Object.FindFirstObjectByType<PotionRoomScene>() != null && !SceneFadeTransition.IsRunning, 20, "Actual potion facility button enters PotionScene");
        var room = Object.FindFirstObjectByType<PotionRoomScene>();
        yield return WaitFor(() => room.Player == bridge && Read<Button>(room, "actionButton") != null && !SceneFadeTransition.IsRunning, 10, "Potion room bound to the same player");
        var receive = Read<Button>(room, "actionButton");
        Require(Read<RectTransform>(room, "readyGroup").gameObject.activeInHierarchy && !Read<RectTransform>(room, "waitGroup").gameObject.activeInHierarchy && receive.IsInteractable(), "Potion ready UI visible with receive enabled");
        yield return WaitFor(() => Read<CanvasGroup>(room, "panelGroup").alpha > .999f, 8, "Potion tags finish their authored entrance fade");
        yield return Capture("potion-ready");
        int beforePotions = Count(potionId);
        Click(receive, true);
        yield return null;
        Require(Count(potionId) == beforePotions + bridge.Settings.rules.potionCount && bridge.State.potionsReadyAt > bridge.Now,
            "Actual receive button adds configured potions and starts cooldown");
        Require(!Read<RectTransform>(room, "readyGroup").gameObject.activeInHierarchy && Read<RectTransform>(room, "waitGroup").gameObject.activeInHierarchy && !receive.IsInteractable(), "Waiting UI replaces ready UI and disables repeated receive");
        double readyAt = bridge.State.potionsReadyAt;
        room.ReceivePotions();
        yield return null;
        Require(Count(potionId) == beforePotions + bridge.Settings.rules.potionCount && bridge.State.potionsReadyAt == readyAt, "Cooldown prevents a duplicate receive transaction");
        yield return Capture("potion-waiting");
        Click(FindButton(room, "Back to base"), true);
        yield return WaitFor(() => Object.FindFirstObjectByType<PotionRoomScene>() == null && view != null && view.gameObject.activeInHierarchy
            && !SceneFadeTransition.IsRunning && !Read<HideOutCameraController>(view, "cameraController").IsMoving, 20, "Actual close button returns to base");
        Require(view.TrainingPlayer == bridge && Count(potionId) == beforePotions + bridge.Settings.rules.potionCount, "Potion room close preserves player and received items");
        Append("PASS actual facility entry, potion receive, cooldown UI, duplicate prevention and return to base");

        }
        var clinicShortcut = Read<Dictionary<Facility, Button>>(view, "shortcutButtons")[Facility.Clinic];
        yield return WaitFor(() => clinicShortcut.gameObject.activeInHierarchy && clinicShortcut.IsInteractable()
            && !Read<HideOutCameraController>(view, "cameraController").IsMoving, 10, "Base refresh re-enables clinic shortcut after return fade");
        Click(clinicShortcut, true);
        yield return WaitFor(() => Object.FindFirstObjectByType<TreatmentRoomScene>() != null && !SceneFadeTransition.IsRunning, 20, "Existing clinic facility still enters treatment room");
        var clinic = Object.FindFirstObjectByType<TreatmentRoomScene>();
        yield return WaitFor(() => clinic.GetComponentInChildren<TreatmentPortraitVideo>(true) != null, 10, "Existing Live2D instantiated");
        var portrait = clinic.GetComponentInChildren<TreatmentPortraitVideo>(true);
        yield return WaitFor(() => portrait.GetComponent<RawImage>().enabled && portrait.GetComponent<VideoPlayer>()?.isPlaying == true
            && portrait.GetComponent<VideoPlayer>().frame > 0, 25, "Existing Live2D decodes and plays");
        var authored = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath).GetComponentInChildren<TreatmentPortraitVideo>(true);
        Require(clinic.Player == bridge && portrait.clip == authored.clip && portrait.renderTextureTemplate == authored.renderTextureTemplate
            && !portrait.GetComponent<RawImage>().raycastTarget, "Original Live2D clip/render target and UI input preserved");
        yield return WaitFor(() => Read<CanvasGroup>(clinic, "portraitGroup").alpha > .999f && Read<CanvasGroup>(clinic, "dialogueGroup").alpha > .999f, 12, "Clinic portrait and dialogue finish appearing");
        yield return Capture("clinic-preserved");
        Require(typeof(SaveGameSession).GetMethod("TryContinueFromBedCheckpoint", BindingFlags.Public | BindingFlags.Static) != null
            && AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Player/SavePlayerRig.prefab") != null, "Recent bed checkpoint restore API and player prefab preserved");
        Append("PASS clinic Live2D preserved; bed checkpoint restore API/prefab retained");
    }

    private static IEnumerator BedTutorialChecks()
    {
        Require(Object.FindObjectsByType<ConversationDialogue>(FindObjectsInactive.Include, FindObjectsSortMode.None).Any(item => item.BodyText != null), "Existing Dialogue presentation template is available");
        var shortcuts = Read<Dictionary<Facility, Button>>(view, "shortcutButtons");
        var bed = Read<Dictionary<Facility, Button>>(view, "facilityButtons")[Facility.Bed];
        Click(shortcuts[Facility.Potions], true);
        yield return WaitFor(() => Object.FindFirstObjectByType<PotionRoomScene>() != null && !SceneFadeTransition.IsRunning, 20, "Actual potion shortcut opens room");
        var room = Object.FindFirstObjectByType<PotionRoomScene>();
        yield return WaitFor(() => room.Player == bridge && Read<Button>(room, "actionButton") != null && !SceneFadeTransition.IsRunning, 8, "Room ready for first receipt");
        var receive = Read<Button>(room, "actionButton");
        var back = FindButton(room, "Back to base");
        var initial = Clone(bridge.State);
        Require(bridge.Change(state => { foreach (var slot in state.inventory) { slot.id = "hideout_scrap"; slot.count = bridge.Settings.MaxStack("hideout_scrap"); } return "Isolated full bag"; }), "Full bag fixture created");
        yield return null;
        Click(receive, true);
        yield return null;
        Require(!bridge.State.baseFirstPotionReceived && !bridge.State.baseBedDialogueComplete && bridge.State.potionsReadyAt == 0
            && !BaseArrivalTutorial.IsShowing, "Failed receipt does not trigger Ethan dialogue or advance tutorial");
        Require(bridge.Change(state => { state.inventory = initial.inventory; return "Restore isolated bag"; }), "Original bag restored through the validated transaction");
        yield return null;
        int beforePotions = Count(bridge.Settings.rules.potionId);
        var raycasters = room.GetComponentsInChildren<GraphicRaycaster>(true).Where(item => item.enabled).ToArray();
        Click(receive, true);
        yield return WaitFor(() => BaseArrivalTutorial.IsShowing, 8, "First actual receipt starts Ethan Dialogue");
        var speech = (ConversationDialogue)typeof(BaseArrivalTutorial).GetField("active", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
        yield return WaitFor(() => speech.CurrentSpeaker == "Ethan" && speech.BodyText.text.Length > 0, 8, "Ethan speaks through existing Dialogue UI");
        Require(bridge.State.baseFirstPotionReceived && !bridge.State.baseBedDialogueComplete && !bridge.State.baseBedTutorialComplete
            && Count(bridge.Settings.rules.potionId) == beforePotions + bridge.Settings.rules.potionCount, "Successful first receipt adds potions once and starts only the dialogue stage");
        Require(raycasters.All(item => !item.enabled) && !HasHighlight(bed), "Dialogue blocks previous room UI and does not highlight Bed early");
        yield return Capture("bed-tutorial-ethan");
        double end = EditorApplication.timeSinceStartup + 15;
        while (BaseArrivalTutorial.IsShowing)
        {
            Require(EditorApplication.timeSinceStartup < end, "Ethan tutorial dialogue completes");
            if (speech != null && speech.IsPlaying) typeof(ConversationDialogue).GetMethod("RequestAdvance", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(speech, null);
            yield return null;
        }
        yield return WaitFor(() => bridge.State.baseBedDialogueComplete && HasHighlight(back), 8, "After dialogue, back-to-base button is highlighted");
        Require(raycasters.All(item => item.enabled), "Dialogue releases the previous room UI raycasters");
        int afterPotions = Count(bridge.Settings.rules.potionId);
        room.ReceivePotions();
        yield return null;
        Require(Count(bridge.Settings.rules.potionId) == afterPotions && !BaseArrivalTutorial.IsShowing, "Repeated receipt during cooldown does not replay Ethan or duplicate items");
        Click(back, true);
        yield return WaitFor(() => Object.FindFirstObjectByType<PotionRoomScene>() == null && !SceneFadeTransition.IsRunning && HasHighlight(bed), 20, "Returning to base highlights Bed after dialogue");
        yield return VisibleHighlight(bed);
        yield return Capture("bed-tutorial-bed");
        yield return WaitFor(() => shortcuts[Facility.Potions].IsInteractable(), 8, "Potion shortcut available for re-entry");
        Click(shortcuts[Facility.Potions], true);
        yield return WaitFor(() => Object.FindFirstObjectByType<PotionRoomScene>() != null && !SceneFadeTransition.IsRunning, 20, "Potion room re-entry");
        room = Object.FindFirstObjectByType<PotionRoomScene>();
        yield return null;
        Require(!BaseArrivalTutorial.IsShowing && !BaseArrivalTutorial.NeedsBedDialogue(bridge.State), "Re-entry cannot replay completed Ethan dialogue");
        Click(FindButton(room, "Back to base"), true);
        yield return WaitFor(() => Object.FindFirstObjectByType<PotionRoomScene>() == null && !SceneFadeTransition.IsRunning && HasHighlight(bed), 20, "Bed tutorial resumes after re-entry");
        Click(bed, true);
        var saveButton = Read<Button>(view, "useFacilityButton");
        yield return WaitFor(() => HasHighlight(saveButton) && saveButton.IsInteractable(), 10, "Bed panel highlights the real save button");
        yield return VisibleHighlight(saveButton);
        yield return Capture("bed-tutorial-save");
        string slot = Path.GetFullPath(bridge.SavePath);
        Require(slot.StartsWith(SessionState.GetString(Key + ".isolation", ""), StringComparison.OrdinalIgnoreCase), "Real Save writes only inside isolated Temp fixture");
        string blocker = slot + ".tmp";
        Directory.CreateDirectory(blocker);
        try
        {
            Click(saveButton, true);
            yield return null;
            Require(!bridge.State.baseBedTutorialComplete && HasHighlight(saveButton) && !File.Exists(slot), "Failed save retains incomplete tutorial and save highlight");
        }
        finally { if (Directory.Exists(blocker)) Directory.Delete(blocker); }
        yield return null;
        Click(saveButton, true);
        yield return WaitFor(() => bridge.State.baseBedTutorialComplete && File.Exists(slot) && !HasHighlight(saveButton), 8, "Successful real save completes tutorial and dismisses highlight");
        var saved = ManualSaveStore.Read(slot);
        Require(saved.baseFirstPotionReceived && saved.baseBedDialogueComplete && saved.baseBedTutorialComplete, "Completion is included in the actual saved snapshot");
        Require(!BaseArrivalTutorial.NeedsBedDialogue(saved), "Reloaded save cannot replay the completed tutorial dialogue");
        if (initial.fieldReturn == null) saved.fieldReturn = null; // Unity expands null inline records in JSON.
        bridge.RestoreSnapshot(saved);
        Require(bridge.State.baseBedTutorialComplete && !BaseArrivalTutorial.NeedsBedDialogue(bridge.State), "Actual saved snapshot restores completed progress");
        var legacy = new HideOutSave { baseTreatmentDialogueComplete = true, potionsReadyAt = 1 };
        HideOutModel.NormalizeBaseTutorialProgress(legacy);
        Require(legacy.baseFirstPotionReceived && !legacy.baseBedDialogueComplete && !legacy.baseBedTutorialComplete, "Legacy cooldown infers receipt only, preserving new dialogue/save steps");
        Require(!BaseArrivalTutorial.IsShowing && raycasters.All(item => item == null || item.enabled), "No tutorial input lock remains");
        Append("PASS failed/first/repeated receipt, Ethan Dialogue, back/Bed/save highlights, re-entry without repeat, failed save retention, actual save success and persisted completion");
    }
    private static IEnumerator VisibleHighlight(Button button)
    {
        TutorialButtonHighlight hint = null;
        Image border = null;
        yield return WaitFor(() =>
        {
            hint = Object.FindObjectsByType<TutorialButtonHighlight>(FindObjectsSortMode.None).FirstOrDefault(item => item.Target == button);
            border = hint != null ? Read<Image>(hint, "border") : null;
            return border != null && border.enabled && border.color.a > .8f
                && Mathf.Abs(border.rectTransform.localScale.x - 1f) < .001f;
        }, 5, "White border is visible at its aligned size: " + button.name);
        Canvas.ForceUpdateCanvases();
        var sourceCanvas = button.GetComponentInParent<Canvas>();
        Camera camera = sourceCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : sourceCanvas.worldCamera;
        var targetCorners = new Vector3[4];
        var borderCorners = new Vector3[4];
        ((RectTransform)button.transform).GetWorldCorners(targetCorners);
        border.rectTransform.GetWorldCorners(borderCorners);
        for (int index = 0; index < 4; index++)
            Require(Vector2.Distance(RectTransformUtility.WorldToScreenPoint(camera, targetCorners[index]),
                RectTransformUtility.WorldToScreenPoint(null, borderCorners[index])) < 1f,
                "Visible white border aligns with real button bounds: " + button.name);
        Require(!border.raycastTarget && Read<Image[]>(hint, "dim").All(image => !image.raycastTarget)
            && Read<Canvas>(hint, "canvas").GetComponentsInChildren<GraphicRaycaster>(true).Length == 0,
            "White border and dimming do not intercept mouse input: " + button.name);
        Append("PASS visible white border, alpha=" + border.color.a.ToString("F3")
            + ", scale=" + border.rectTransform.localScale.x.ToString("F3")
            + ", bounds within 1 screen pixel and no raycast interception: " + button.name);
    }
    private static bool HasHighlight(Button button) => Object.FindObjectsByType<TutorialButtonHighlight>(FindObjectsSortMode.None).Any(item => item.Target == button);

    private static IEnumerator ShortcutChecks()
    {
        var canvas = Read<HideOutCanvasView>(view, "boundCanvas");
        var shortcuts = Read<Dictionary<Facility, Button>>(view, "shortcutButtons");
        Require(canvas != null && shortcuts.Count == 8 && canvas.facilities.Length == 8, "Authored Base_Canvas binds eight distinct facility shortcuts");
        Require(canvas.GetComponentsInChildren<ScrollRect>(true).Length == 0, "Base_Canvas contains no ScrollRect");
        Require(!canvas.GetComponentsInChildren<Button>().Any(button => button.name == "Previous Facilities" || button.name == "Next Facilities"), "No visible left/right facility scroll buttons");
        var bedRect = shortcuts[Facility.Bed].GetComponent<RectTransform>();
        Require(Vector2.Distance(bedRect.rect.size, new Vector2(165f, 88f)) < .1f, "Authored Bed template remains 165 x 88");
        var bedIcon = bedRect.Find("WorldIcon") as RectTransform;
        Require(bedIcon != null, "Bed WorldIcon source retained");
        var positions = new List<Rect>();
        var worldCorners = new Vector3[4];
        var rootCanvas = canvas.GetComponent<Canvas>();
        Camera projectionCamera = rootCanvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : rootCanvas.worldCamera;
        foreach (var pair in shortcuts)
        {
            var rect = pair.Value.GetComponent<RectTransform>();
            Require(pair.Value.gameObject.activeInHierarchy && Vector2.Distance(rect.rect.size, bedRect.rect.size) < .1f, "Shortcut visible and matches Bed size: " + pair.Key);
            var icon = rect.Find("WorldIcon") as RectTransform;
            Require(icon != null && Vector2.Distance(icon.rect.size, bedIcon.rect.size) < .1f
                && Vector2.Distance(icon.anchoredPosition, bedIcon.anchoredPosition) < .1f
                && Vector3.Distance(icon.localScale, bedIcon.localScale) < .001f,
                "Shortcut WorldIcon matches Bed size, scale and position: " + pair.Key);
            Require(pair.Value.GetComponentsInChildren<Button>(true).Length == 1, "Only the root shortcut owns click input: " + pair.Key);
            rect.GetWorldCorners(worldCorners);
            var screen = worldCorners.Select(point => RectTransformUtility.WorldToScreenPoint(projectionCamera, point)).ToArray();
            var bounds = Rect.MinMaxRect(screen.Min(point => point.x), screen.Min(point => point.y), screen.Max(point => point.x), screen.Max(point => point.y));
            Require(bounds.xMin >= -.5f && bounds.xMax <= Screen.width + .5f && bounds.yMin >= -.5f && bounds.yMax <= Screen.height + .5f, "Shortcut fully inside screen: " + pair.Key);
            positions.Add(bounds);
            Append("PASS " + pair.Key + " screen bounds " + bounds);
        }
        var sorted = positions.OrderBy(rect => rect.xMin).ToArray();
        Require(sorted.All(rect => Mathf.Abs(rect.center.y - sorted[0].center.y) < 1f), "All eight shortcuts share one horizontal row");
        for (int index = 1; index < sorted.Length; index++) Require(sorted[index - 1].xMax <= sorted[index].xMin + .5f, "Adjacent shortcuts do not overlap");
        Require(Mathf.Abs((float)Screen.width / Screen.height - 16f / 9f) < .01f, "Captured Game view uses 16:9");
        var originalPositions = shortcuts.ToDictionary(pair => pair.Key, pair => pair.Value.transform.position);
        var pointer = new PointerEventData(EventSystem.current) { position = positions[0].center, delta = new Vector2(240f, 0f), scrollDelta = new Vector2(1f, 0f) };
        foreach (var pair in shortcuts)
        {
            ExecuteEvents.ExecuteHierarchy(pair.Value.gameObject, pointer, ExecuteEvents.scrollHandler);
            ExecuteEvents.ExecuteHierarchy(pair.Value.gameObject, pointer, ExecuteEvents.beginDragHandler);
            ExecuteEvents.ExecuteHierarchy(pair.Value.gameObject, pointer, ExecuteEvents.dragHandler);
            ExecuteEvents.ExecuteHierarchy(pair.Value.gameObject, pointer, ExecuteEvents.endDragHandler);
        }
        yield return null;
        Require(shortcuts.All(pair => Vector3.Distance(pair.Value.transform.position, originalPositions[pair.Key]) < .01f), "Horizontal wheel and drag events do not move shortcuts");
        yield return Capture("base-shortcuts");

        bool treatmentRoom = view.useTreatmentRoom, potionRoom = view.usePotionRoom;
        var camera = Read<HideOutCameraController>(view, "cameraController");
        string beforeState = JsonUtility.ToJson(bridge.State);
        try
        {
            // Limit this check to shortcut callbacks; room travel was already verified separately.
            view.useTreatmentRoom = false; view.usePotionRoom = false;
            foreach (var pair in shortcuts)
            {
                yield return WaitFor(() => !camera.IsMoving && !SceneFadeTransition.IsRunning, 8, "Overview settled before shortcut click");
                if (pair.Value.IsInteractable())
                {
                    Click(pair.Value, true);
                    Require(Read<bool>(view, "hasSelection") && Read<Facility>(view, "selected") == pair.Key, "Shortcut click selects its own facility: " + pair.Key);
                    yield return WaitFor(() => !camera.IsMoving, 8, "Facility camera settled");
                    double dialogueDeadline = EditorApplication.timeSinceStartup + 8;
                    while (SelenaBaseDialogue.IsShowing)
                    {
                        Require(EditorApplication.timeSinceStartup < dialogueDeadline, "Inline clinic greeting completes");
                        var speech = (ConversationDialogue)typeof(SelenaBaseDialogue).GetField("active", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
                        if (speech != null && speech.IsPlaying)
                            typeof(ConversationDialogue).GetMethod("RequestAdvance", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(speech, null);
                        yield return null;
                    }
                    typeof(HideOutScene).GetMethod("ReturnToOverview", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(view, null);
                    yield return WaitFor(() => !camera.IsMoving && !Read<bool>(view, "hasSelection"), 8, "Returned to overview");
                }
                else
                {
                    pair.Value.onClick.Invoke();
                    Require(!Read<bool>(view, "hasSelection"), "Locked shortcut preserves existing interaction block: " + pair.Key);
                }
                yield return null;
            }
        }
        finally { view.useTreatmentRoom = treatmentRoom; view.usePotionRoom = potionRoom; }
        Require(JsonUtility.ToJson(bridge.State) == beforeState, "Shortcut inspection does not change player, resources or unlock state");
        Append("PASS eight shortcut bindings, 16:9 one-row layout, no scrolling, normal unlocked/locked click behavior");
    }

    private static int Count(string id) => Enumerable.Range(0, bridge.Inventory.Capacity).Select(bridge.Inventory.GetSlot)
        .Where(slot => slot.Item != null && slot.Item.ItemId == id).Sum(slot => slot.Amount);
    private static HideOutSave Clone(HideOutSave state)
    { var copy = JsonUtility.FromJson<HideOutSave>(JsonUtility.ToJson(state)); if (state.fieldReturn == null) copy.fieldReturn = null; return copy; }
    private static string OtherState(HideOutSave state)
    { var copy = Clone(state); copy.coins = 0; copy.inventory.Clear(); copy.facilities.Clear(); return JsonUtility.ToJson(copy); }
    private static Button FindButton(Component root, string name) => root.GetComponentsInChildren<Button>(true).FirstOrDefault(button => button.name == name);
    private static void Click(Button button, bool checkRaycast)
    {
        Require(button != null && button.gameObject.activeInHierarchy && button.IsInteractable(), "Button reachable: " + (button != null ? button.name : "missing"));
        if (checkRaycast)
        {
            Canvas.ForceUpdateCanvases();
            var rect = button.GetComponent<RectTransform>();
            var canvas = button.GetComponentInParent<Canvas>();
            Vector2 point = RectTransformUtility.WorldToScreenPoint(canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera, rect.TransformPoint(rect.rect.center));
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, hits);
            Require(hits.Count > 0 && (hits[0].gameObject == button.gameObject || hits[0].gameObject.transform.IsChildOf(button.transform)), "Real raycast reaches " + button.name);
        }
        button.onClick.Invoke();
    }
    private static IEnumerator Capture(string name)
    {
        yield return null;
        string path = Folder + "/" + name + ".png";
        if (File.Exists(path)) File.Delete(path);
        ScreenCapture.CaptureScreenshot(path);
        yield return WaitFor(() => File.Exists(path), 8, "Screenshot " + name);
        Append("PASS screenshot " + path);
    }

    private static IEnumerator WaitFor(Func<bool> ready, double seconds, string label)
    {
        double until = EditorApplication.timeSinceStartup + seconds;
        while (!ready())
        {
            if (EditorApplication.timeSinceStartup > until) throw new TimeoutException(label);
            yield return null;
        }
    }
    private static T Read<T>(object owner, string field) => (T)owner.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(owner);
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

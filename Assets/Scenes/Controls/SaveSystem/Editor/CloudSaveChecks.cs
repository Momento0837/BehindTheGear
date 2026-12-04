using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BehindTheGear.HideOut;
using UnityEditor.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEditor;
using UnityEngine;

/// <summary>Offline checks for the account cloud save (no network, no save files touched).</summary>
[InitializeOnLoad]
public static class CloudSaveChecks
{
    private static int passed, failed;
    private static readonly List<string> lines = new();

    private const string RequestPath = "Temp/CloudSaveValidation/request.txt";

    static CloudSaveChecks() => EditorApplication.update += Poll;

    private static void Poll()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating
            || !File.Exists(RequestPath)) return;
        File.Delete(RequestPath);
        Run();
    }

    [MenuItem("Tools/Cloud Save/Run offline checks")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Run offline checks in Edit mode.");
        passed = failed = 0; lines.Clear();
        DecisionTable();
        CloudValueValidation();
        CredentialRules();
        try { LatestSaveAndMenuIntegration(); }
        catch (Exception error) { Check(false, "offline integration: " + error); }
        Check(System.Text.RegularExpressions.Regex.IsMatch(CloudSaveConfig.SlotKey, "^[A-Za-z0-9_-]{1,255}$"), "slot key is a valid Cloud Save key");
        Check(!string.IsNullOrEmpty(CloudSaveConfig.ProjectId), "Unity Cloud project ID is available (Project Settings > Services)");

        string summary = $"[Cloud Save Checks] {passed} passed, {failed} failed";
        string report = summary + "\n" + string.Join("\n", lines);
        Directory.CreateDirectory("Temp/CloudSaveValidation");
        File.WriteAllText("Temp/CloudSaveValidation/offline-checks.txt", report);
        if (failed == 0) Debug.Log(report); else Debug.LogError(report);
    }

    [MenuItem("Tools/Cloud Save/Open account data folder")]
    public static void OpenFolder()
    {
        string path = Path.Combine(Application.persistentDataPath, "CloudAccount");
        Directory.CreateDirectory(path);
        EditorUtility.RevealInFinder(path);
    }

    private static void DecisionTable()
    {
        const string A = "hashA", B = "hashB", C = "hashC";
        Expect(false, false, null, false, false, null, null, CloudSyncAction.Nothing, "nothing anywhere");
        Expect(false, false, null, true, true, A, null, CloudSyncAction.Download, "new PC downloads the account save");
        Expect(false, false, null, true, true, A, A, CloudSyncAction.AskUser, "slot deleted on this PC is not resurrected silently");
        Expect(true, true, A, false, false, null, null, CloudSyncAction.Upload, "first link uploads this PC's save");
        Expect(true, true, A, false, false, null, A, CloudSyncAction.AskUser, "account copy deleted elsewhere asks");
        Expect(true, true, A, true, true, A, null, CloudSyncAction.Nothing, "identical saves need nothing");
        Expect(true, true, A, true, true, B, A, CloudSyncAction.Download, "only the account moved on: download");
        Expect(true, true, B, true, true, A, A, CloudSyncAction.Upload, "only this PC moved on: upload");
        Expect(true, true, B, true, true, C, A, CloudSyncAction.AskUser, "both moved on: ask");
        Expect(true, true, A, true, true, B, null, CloudSyncAction.AskUser, "unknown history with two saves: ask");
        Expect(true, false, null, true, true, A, null, CloudSyncAction.AskUser, "corrupt/legacy local with account save: ask");
        Expect(true, false, null, false, false, null, null, CloudSyncAction.Nothing, "corrupt/legacy local alone is left untouched");
        Expect(true, true, A, true, false, null, A, CloudSyncAction.AskUser, "corrupt account copy is never downloaded");
        Expect(false, false, null, true, false, null, null, CloudSyncAction.Nothing, "corrupt account copy alone: nothing");
    }

    private static void Expect(bool le, bool lu, string ls, bool ce, bool cu, string cs, string last, CloudSyncAction expected, string label)
    {
        var actual = CloudSaveSync.Decide(le, lu, ls, ce, cu, cs, last);
        Check(actual == expected, $"{label} (expected {expected}, got {actual})");
    }

    private static void CloudValueValidation()
    {
        string payload = "{\"version\":2}";
        var good = new CloudSaveSync.CloudSlotValue { formatVersion = 2, payload = payload, sha256 = CloudSaveSync.Hash(payload), savedAtUnixMs = 1 };
        Check(CloudSaveSync.ValidateCloudValue(good) == null, "valid cloud value accepted");
        var tampered = new CloudSaveSync.CloudSlotValue { formatVersion = 2, payload = payload + " ", sha256 = good.sha256 };
        Check(CloudSaveSync.ValidateCloudValue(tampered) != null, "tampered payload rejected by hash");
        var future = new CloudSaveSync.CloudSlotValue { formatVersion = 3, payload = payload, sha256 = good.sha256 };
        Check(CloudSaveSync.ValidateCloudValue(future) != null, "unsupported format version rejected");
        var schema = new CloudSaveSync.CloudSlotValue { schema = 2, formatVersion = 2, payload = payload, sha256 = good.sha256 };
        Check(CloudSaveSync.ValidateCloudValue(schema) != null, "unsupported cloud schema rejected");
        Check(CloudSaveSync.ValidateCloudValue(null) != null, "missing value rejected");
        string json = JsonUtility.ToJson(good);
        var roundTrip = JsonUtility.FromJson<CloudSaveSync.CloudSlotValue>(json);
        Check(roundTrip != null && CloudSaveSync.ValidateCloudValue(roundTrip) == null && roundTrip.payload == payload, "cloud value survives JSON round trip");
    }

    private static void CredentialRules()
    {
        Check(CloudAccountService.NormalizeUsername("  Eden_01 ") == "eden_01", "username trimmed and lower-cased");
        Check(CloudAccountService.ValidateUsername("ab") != null, "username shorter than 3 rejected");
        Check(CloudAccountService.ValidateUsername("eden 01") != null, "username with space rejected");
        Check(CloudAccountService.ValidateUsername("eden.player@gear") == null, "username with . @ accepted");
        Check(CloudAccountService.ValidatePassword("Gear2026!") == null, "strong password accepted");
        Check(CloudAccountService.ValidatePassword("gear2026!") != null, "password without uppercase rejected");
        Check(CloudAccountService.ValidatePassword("Gear!") != null, "short password rejected");
        Check(CloudAccountService.ValidatePassword("GearGear2026") != null, "password without symbol rejected");
    }

    [Serializable] private sealed class Envelope { public int formatVersion; public string payload, sha256; }

    private static void LatestSaveAndMenuIntegration()
    {
        var rootField = typeof(ManualSaveStore).GetField("validationRoot", BindingFlags.Static | BindingFlags.NonPublic);
        string previousRoot = (string)rootField.GetValue(null);
        string productionPath = CloudSaveSync.ProductionSlotPath;
        string productionHash = File.Exists(productionPath) ? CloudSaveSync.Hash(File.ReadAllText(productionPath)) : null;
        string sessionPath = Path.Combine(Application.persistentDataPath, "CloudAccount", "session.json");
        string sessionHash = File.Exists(sessionPath) ? CloudSaveSync.Hash(File.ReadAllText(sessionPath)) : null;
        string testRoot = Path.GetFullPath("Temp/CloudSaveValidation/roundtrip");
        Directory.CreateDirectory(testRoot);
        GameObject uiRoot = null;
        Scene preview = default;
        var selected = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        try
        {
            ManualSaveStore.UseValidationDirectory(testRoot); // Set BEFORE creating any account UI.
            Check(!CloudSaveSync.ProductionSlotActive, "isolated validation slot disables cloud operations");
            for (int complete = 0; complete <= 1; complete++)
            {
                bool done = complete == 1;
                var save = new HideOutSave
                {
                    version = 2, hp = 60,
                    baseTutorialComplete = done, baseFirstTreatmentComplete = done, baseTreatmentDialogueComplete = done,
                    baseFirstPotionReceived = done, baseBedDialogueComplete = done, baseBedTutorialComplete = done,
                    fieldReturn = new FieldReturnState
                    {
                        scenePath = "Assets/Scenes/Main/Forest.unity", position = new Vector3(124, -2, 0),
                        hasBounds = true, bounds = new Vector2(100, 150), questName = "복귀 퀘스트", objective = "저장한 진행",
                        story = new StoryFieldState { worldMapId = 6, chapter = 0, garbageCollected = true }
                    }
                };
                string payload = JsonUtility.ToJson(save);
                var value = new CloudSaveSync.CloudSlotValue { formatVersion = 2, payload = payload, sha256 = CloudSaveSync.Hash(payload) };
                var downloaded = JsonUtility.FromJson<CloudSaveSync.CloudSlotValue>(JsonUtility.ToJson(value));
                Check(CloudSaveSync.ValidateCloudValue(downloaded) == null, "latest gameplay snapshot passes cloud integrity: complete=" + done);
                File.WriteAllText(ManualSaveStore.SlotPath, JsonUtility.ToJson(new Envelope
                    { formatVersion = downloaded.formatVersion, payload = downloaded.payload, sha256 = downloaded.sha256 }));
                var restored = ManualSaveStore.ReadSlot();
                Check(restored.baseTutorialComplete == done && restored.baseFirstTreatmentComplete == done
                    && restored.baseTreatmentDialogueComplete == done && StoryWorldNetwork.IsUnlocked(restored) == done,
                    "treatment tutorial and world-network gate survive cloud round trip: complete=" + done);
                Check(restored.baseFirstPotionReceived == done && restored.baseBedDialogueComplete == done && restored.baseBedTutorialComplete == done,
                    "potion/bed tutorial flags survive cloud round trip: complete=" + done);
                restored.fieldReturn.Validate();
                Check(restored.fieldReturn.story.worldMapId == 6 && restored.fieldReturn.position == save.fieldReturn.position
                    && restored.fieldReturn.bounds == save.fieldReturn.bounds && restored.fieldReturn.questName == "복귀 퀘스트",
                    "map, spawn, bounds and quest survive cloud round trip: complete=" + done);
            }

            preview = EditorSceneManager.NewPreviewScene();
            uiRoot = new GameObject("Cloud Offline UI Check", typeof(RectTransform), typeof(Canvas));
            uiRoot.hideFlags = HideFlags.HideAndDontSave;
            SceneManager.MoveGameObjectToScene(uiRoot, preview);
            var panel = uiRoot.AddComponent<CloudAccountPanel>();
            panel.Build(null, uiRoot.transform, null, null);
            var account = panel.CornerButton;
            var accountRect = (RectTransform)account.transform;
            float top = -accountRect.anchoredPosition.y;
            Check(top >= 614f && top + accountRect.sizeDelta.y <= 718f,
                "account button fits between the existing Delete button and guidance");
            Check(account.GetComponent<SaveSlotButtonStyle>() != null, "account button uses compatible slot styling");
            account.onClick.Invoke();
            Check(panel.IsOpen, "account action opens its modal without connecting to a service");
            var overlay = uiRoot.transform.Find("Cloud Account Dialog");
            Check(overlay != null && overlay.GetComponent<Image>().raycastTarget
                && overlay.GetSiblingIndex() == uiRoot.transform.childCount - 1, "account modal blocks underlying clicks");
            var buttons = overlay.GetComponentsInChildren<Button>(true);
            Check(Array.Exists(buttons, b => b.name == "로그인") && Array.Exists(buttons, b => b.name == "계정 만들기")
                && Array.Exists(buttons, b => b.name == "계정 기록 사용") && Array.Exists(buttons, b => b.name == "이 PC 기록 사용"),
                "sign-in, sign-up and explicit conflict choices are connected");
            panel.Close();
            Check(!panel.IsOpen, "account modal closes without changing the save");
        }
        finally
        {
            if (uiRoot != null) UnityEngine.Object.DestroyImmediate(uiRoot);
            if (preview.IsValid()) EditorSceneManager.ClosePreviewScene(preview);
            ManualSaveStore.UseValidationDirectory(previousRoot);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(selected);
        }
        Check((File.Exists(productionPath) ? CloudSaveSync.Hash(File.ReadAllText(productionPath)) : null) == productionHash,
            "production save is unchanged by offline checks");
        Check((File.Exists(sessionPath) ? CloudSaveSync.Hash(File.ReadAllText(sessionPath)) : null) == sessionHash,
            "account session is unchanged by offline checks");
    }

    private static void Check(bool condition, string label)
    {
        if (condition) passed++; else failed++;
        lines.Add((condition ? "PASS " : "FAIL ") + label);
    }
}

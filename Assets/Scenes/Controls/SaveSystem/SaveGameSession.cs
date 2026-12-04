using System;
using System.Linq;
using BehindTheGear.HideOut;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class SaveGameSession
{
    public static HideOutSettings Settings { get; private set; }
    public static bool Expedition { get; private set; }
    public static string MenuMessage { get; private set; }
    private static HideOutSave pending;
    private static GameObject pendingPlayer;
    private static GameObject continuePlayerPrefab;
    private static FieldReturnState pendingFieldReturn;
    public static bool IsContinuing => pending != null;
    public static void Configure(HideOutSettings settings, GameObject playerPrefab = null)
    {
        Settings = settings;
        if (playerPrefab != null) continuePlayerPrefab = playerPrefab;
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        Settings = null; pending = null; pendingPlayer = null; continuePlayerPrefab = null; pendingFieldReturn = null; Expedition = false; MenuMessage = null;
        SceneManager.sceneLoaded -= SceneLoaded; SceneManager.sceneLoaded += SceneLoaded;
    }
    public static void BeginNewGame()
    {
        StorySceneFlow.RestartAtCombat = false;
        StorySceneFlow.ResetWorldNetworkSession();
        pendingFieldReturn = null;
        MenuMessage = null; DisposePlayer(); pending = null; pendingPlayer = null; Expedition = false;
        HideOutTravel.ClearSession(); RoomDropCache.Clear(); QuestTracker.Reset(); QuestJournal.Clear();
    }
    // Reads the last manual bed slot without modifying it. Invalid/missing saves keep the caller's retry path.
    public static bool TryContinueFromBedCheckpoint(Action whenBlack, out string reason)
    {
        reason = null;
        if (SceneFadeTransition.IsRunning || pending != null)
        {
            reason = "다른 화면 전환이 진행 중입니다.";
            return false;
        }
        try
        {
            if (Settings == null || continuePlayerPrefab == null)
                throw new InvalidOperationException("침대 저장 복원 설정이 준비되지 않았습니다.");
            if (!Application.CanStreamedLevelBeLoaded(Settings.scenePath))
                throw new InvalidOperationException("저장한 기지 씬을 열 수 없습니다.");
            var save = ManualSaveStore.ReadSlot();
            HideOutPlayerBridge.ValidateSnapshot(save, Settings);
            if (save.hp <= 0) throw new InvalidOperationException("저장된 플레이어의 HP가 0입니다.");
            Continue(save, Settings, continuePlayerPrefab, whenBlack);
            return true;
        }
        catch (Exception error)
        {
            reason = error.Message;
            return false;
        }
    }
    public static void Continue(HideOutSave save, HideOutSettings settings, GameObject playerPrefab, Action whenBlack = null)
    {
        if (SceneFadeTransition.IsRunning || pending != null) return;
        if (playerPrefab == null) throw new InvalidOperationException("이어하기 플레이어 프리팹이 연결되지 않았습니다.");
        if (settings == null || !Application.CanStreamedLevelBeLoaded(settings.scenePath))
            throw new InvalidOperationException("기지 씬을 열 수 없습니다. 저장 파일은 유지됩니다.");
        HideOutPlayerBridge.ValidateSnapshot(save, settings);
        StorySceneFlow.ResetWorldNetworkSession();
        MenuMessage = null; Settings = settings; pending = save; pendingPlayer = playerPrefab;
        continuePlayerPrefab = playerPrefab; pendingFieldReturn = null;
        SceneFadeTransition.LoadScene(settings.scenePath, .4f, success =>
        {
            if (!success) { pending = null; pendingPlayer = null; MenuMessage = "기지 씬을 열지 못했습니다."; }
        }, whenBlack: whenBlack, beforeActivation: DisposePlayer);
    }
    private static void SceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (pending == null || Settings == null || scene.path != Settings.scenePath) return;
        var snapshot = pending; var prefab = pendingPlayer;
        pending = null; pendingPlayer = null; // Consume exactly once, before any callbacks.
        GameObject rig = null;
        try
        {
            DisposePlayer(); RoomDropCache.Clear(); HideOutTravel.ClearSession();
            rig = UnityEngine.Object.Instantiate(prefab);
            var bridge = rig.GetComponentInChildren<HideOutPlayerBridge>()
                ?? rig.GetComponentInChildren<PlayerInventory>().gameObject.AddComponent<HideOutPlayerBridge>();
            bridge.Initialize(Settings, false);
            bridge.RestoreSnapshot(snapshot);
            Expedition = true;
            bridge.SetMessage("이어하기 완료 · 기지 내부");
            SelenaGameState.MarkContinued(); // HideOutScene greets once (Selena "welcome back") after the fade.
        }
        catch (Exception error)
        {
            if (rig != null) { rig.SetActive(false); UnityEngine.Object.Destroy(rig); }
            MenuMessage = "불러오기 실패 · 저장 파일 유지: " + error.Message;
            SceneManager.LoadScene("ControlSchemeSelect");
        }
    }
    // whenBlack runs once the outgoing scene is fully covered (e.g. restoring suspended field HUDs).
    public static void StartExpedition(string sceneName = "Forest", Action whenBlack = null)
    {
        Expedition = true; RoomDropCache.Clear();
        SceneFadeTransition.LoadScene(sceneName, .4f, whenBlack: whenBlack);
    }
    public static void ReturnToField(FieldReturnState state, Action whenBlack = null)
    {
        if (SceneFadeTransition.IsRunning || state == null) return;
        state.Validate();
        pendingFieldReturn = state;
        SceneFadeTransition.LoadScene(state.scenePath, .4f, success =>
        {
            if (!success) pendingFieldReturn = null;
        }, whenBlack: whenBlack);
    }
    public static FieldReturnState TakeFieldReturn(string scenePath)
    {
        if (pendingFieldReturn == null || pendingFieldReturn.scenePath != scenePath) return null;
        var state = pendingFieldReturn; pendingFieldReturn = null;
        return state;
    }
    public static void ReturnToMenu()
    {
        if (SceneFadeTransition.IsRunning) return;
        pendingFieldReturn = null;
        RoomDropCache.Clear(); HideOutTravel.ClearSession(); pending = null; pendingPlayer = null;
        DisposePlayer(); QuestTracker.Reset(); QuestJournal.Clear(); Expedition = false;
        SceneFadeTransition.LoadScene("ControlSchemeSelect", .4f);
    }
    private static void DisposePlayer()
    {
        foreach (var player in UnityEngine.Object.FindObjectsByType<PersistentPlayer2D>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            // All roots in this game's persistent player scene belong to this play session.
            foreach (var root in player.gameObject.scene.GetRootGameObjects())
            {
                if (root.GetComponent<SceneFadeTransition>() != null || root.GetComponent<DeathFadeTransition>() != null
                    || root.GetComponent<WindowsQuitOnEscape>() != null
                    || root.GetComponent<GameSoundService>() != null) continue;
                root.SetActive(false); UnityEngine.Object.Destroy(root);
            }
        }
    }
}

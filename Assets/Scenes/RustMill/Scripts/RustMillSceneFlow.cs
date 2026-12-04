using System.Collections;
using System.Linq;
using UnityEngine;

/// <summary>
/// 녹슨 제재소 진행 (거주구역 #5 동쪽 -> #6 숲, #6 몬스터 처치 후 #6 동쪽 포털 -> 제재소): 도착 -> 혼잣말 -> 안으로 걸어 들어가면 볼트 등장 컷씬과 1:1 (ForestVoltEncounter, 그대로) -> 처치 후
/// 혼잣말 -> 들어온 서쪽 포털만 열린다 (오른쪽으로는 이어지지 않는다). 볼트에게 죽으면 이 씬을 다시 불러 같은 자리에서
/// 짧은 등장으로 재대결. 이긴 뒤 다시 오면 조용하고 포털이 바로 열려 있다.
/// StorySceneFlow 의 월드 맵 연결(포털 이동·도착 연출·위치 표시·드롭 보존)을 그대로 쓰기 위해 그 partial 로 둔다.
/// </summary>
public sealed partial class StorySceneFlow
{
    private bool IsRustMill => gameObject.scene.name == RustMillScene.SceneName;

    // #6 숲 -> 제재소 portal: closed while #6's own monsters are alive. Once they are down it stays open for the session,
    // and for good once 볼트 has been met (that progress is saved), so coming back from the mill never finds it shut.
    private static bool rustMillEntryOpened;
    private bool rustMillEntryGuarded;

    private IEnumerator GuardRustMillEntry()
    {
        // Only the scene that holds #6 (Forest) has this portal; elsewhere (Market) there is nothing to guard.
        if (worldMaps == null || !worldMaps.Any(m => m.Id == RustMillScene.EntryMap)) yield break;
        string name = "Portal to " + StoryWorldNetwork.MapName(RustMillScene.MapId);
        var wait = new WaitForSeconds(.25f);
        ScenePortal2D entry = null; // found once (the portal lives as long as this scene), not searched every tick
        while (true)
        {
            EnsureForestSixPack(); // first visit to #6: the pack that guards the way (StorySceneFlow.ForestSix.cs)
            if (entry == null) entry = InScene<ScenePortal2D>().FirstOrDefault(p => p.name == name);
            if (entry != null)
            {
                bool open = rustMillEntryOpened || ForestVoltEncounter.Engaged || ForestVoltEncounter.Defeated
                    || (worldMapId == RustMillScene.EntryMap && !networkActors.Any(pair => pair.Value == RustMillScene.EntryMap
                        && pair.Key != null && pair.Key.TryGetComponent(out MonsterFollowController monster) && monster.CurrentHealth > 0));
                if (open) rustMillEntryOpened = true;
                if (entry.gameObject.activeSelf != open) entry.gameObject.SetActive(open);
                if (open) yield break; // the way stays open for good: nothing left to watch
            }
            yield return wait;
        }
    }

    private IEnumerator RustMillFlow()
    {
        bool retry = ForestVoltEncounter.ConsumeRetry();
        var map = worldMaps.First(m => m.Id == RustMillScene.MapId);
        float duelX = Mathf.Clamp(map.Bounds.x + RustMillScene.DuelTriggerFromWest, map.Bounds.x + 1f, map.Bounds.y - 1f);
        if (retry)
        {
            // Died to him: revive where the duel began (not at the gate: its portal light made him glare). The death
            // screen stays black: his short entrance sets the shot up behind it and lifts it slowly (ShortEntrance).
            var body = player.GetComponent<Rigidbody2D>();
            Vector3 at = new(duelX, map.FloorTop + 3f, 0f);
            player.transform.position = at;
            if (body != null) { body.position = at; body.linearVelocity = Vector2.zero; }
            Physics2D.SyncTransforms();
            player.SettleOnGround(12f);
            player.GetComponent<PlayerSpriteFacing>()?.FaceAttack(1);
            player.GetComponent<PlayerHealth>()?.ReviveAfterSceneRestart();
            StartCoroutine(RevealIfStillBlack(6f)); // safety: never left on a black screen if the entrance cannot run
        }
        if (ForestVoltEncounter.Defeated) { SetRustMillExit(true); DeathFadeTransition.RevealCheckpoint(); yield break; }
        SetRustMillExit(true);
        while (SceneFadeTransition.IsRunning || pendingWorldTravel != null) yield return null;
        var talk = dialogue != null ? dialogue : InScene<ConversationDialogue>().FirstOrDefault();
        if (!retry && !ForestVoltEncounter.Engaged && talk != null && player != null)
            yield return SayLocked(talk, RustMillScene.ArrivalLine);
        if (!retry)
            while (player != null && player.transform.position.x < duelX) yield return null;
        if (player == null) yield break;
        var template = InScene<MonsterFollowController>().FirstOrDefault(m => !GangLieutenantSpawner.IsLieutenant(m));
        SetRustMillExit(false);
        ForestVoltEncounter.SetRange(new Vector2(map.Bounds.x + .7f, map.Bounds.y - .7f));
        yield return ForestVoltEncounter.Run(new ForestVoltEncounter.Context
        {
            Player = player, Dialogue = talk, Template = template, Volt = null, Loot = sceneLoot, Scene = gameObject.scene,
            RevealLines = RustMillScene.RevealLines,
        });
        if (ForestVoltEncounter.Defeated && talk != null && player != null)
            yield return SayLocked(talk, RustMillScene.AfterVoltLine);
        SetRustMillExit(true);
    }

    private static IEnumerator RevealIfStillBlack(float seconds)
    {
        yield return new WaitForSecondsRealtime(seconds);
        if (DeathFadeTransition.Covering) yield return DeathFadeTransition.RevealCheckpointSlowly(.6f);
    }

    private IEnumerator SayLocked(ConversationDialogue talk, string line)
    {
        dialogue = talk;
        var controls = player.GetComponent<PlayerControlLock>();
        dialogue.BindPlayer(controls);
        controls?.Acquire();
        try { yield return Say(line); }
        finally { controls?.Release(); }
    }

    // The mill's only way out: the runtime network portal back to #6 숲 (hung under the west gate marker).
    private void SetRustMillExit(bool open)
    {
        foreach (var exit in InScene<ScenePortal2D>())
            if (exit.name == "Portal to " + StoryWorldNetwork.MapName(RustMillScene.EntryMap)) exit.gameObject.SetActive(open);
    }

#if UNITY_EDITOR
    /// <summary>Editor shortcut (Assets/Editor/ForestVoltDevShortcut.cs): in RustMill, plays 볼트's full entrance now.</summary>
    public static string DevPlayVoltCutscene()
    {
        var flow = FindObjectsByType<StorySceneFlow>(FindObjectsSortMode.None).FirstOrDefault(f => f.IsRustMill);
        if (flow == null || flow.player == null || flow.worldMaps == null)
            return "녹슨 제재소(RustMill) 씬이 아닙니다 (#6 숲 동쪽 포털로 들어가거나 'RustMill로 바로 이동' 사용)";
        if (ForestVoltEncounter.Running) return "볼트 연출·전투가 이미 진행 중입니다";
        flow.StopAllCoroutines();
        ForestVoltEncounter.ResetProgress();
        flow.busy = false;
        flow.StartCoroutine(flow.RustMillFlow());
        return "볼트 등장 컷씬 시작 (안쪽으로 걸어 들어가면 시작)";
    }

    /// <summary>Editor shortcut (F5): travels to RustMill the way #6 숲's east portal does (fade, arrival walk-in
    /// at the west gate), from any field scene. Progress is not touched.</summary>
    public static string DevGoToRustMill() => DevTravelLink(RustMillScene.EntryMap, RustMillScene.MapId, "녹슨 제재소로 이동");

    /// <summary>Editor test helper: travels along the network link from -> to as its portal would.</summary>
    public static string DevTravelLink(int from, int to, string done = null)
    {
        var flow = FindObjectsByType<StorySceneFlow>(FindObjectsSortMode.None).FirstOrDefault(f => f.player != null);
        if (flow == null) return "Forest·Market 같은 필드 씬에서 사용하세요 (플레이어가 있어야 합니다)";
        if (pendingWorldTravel != null || SceneFadeTransition.IsRunning) return "이미 이동 중입니다";
        var link = StoryWorldNetwork.Links.FirstOrDefault(l => l.From == from && l.To == to);
        if (link == null) return "연결 없음: " + from + " -> " + to;
        string unlocked = DevUnlockNetwork(flow.player);
        // Arrive with the story's progress: 녹슨 제재소 comes after #6 숲's fight, every other network map after the Forest.
        string progress = DevelopmentStoryCheckpoint.Apply(to == RustMillScene.MapId
            ? DevelopmentStoryCheckpoint.Point.AfterForestSix : DevelopmentStoryCheckpoint.Point.AfterForest);
        flow.player.StartCoroutine(DevTravel(flow.player, flow, link));
        return (done ?? ("이동 " + from + " -> " + to)) + unlocked + progress;
    }

    /// <summary>The way back from RustMill only works on the post-clinic network: with the clinic not done (a new game,
    /// a test scene) the neighborhood replays its opening story and starts in the garbage yard. So the shortcut turns
    /// the clinic flags on in memory, like Tools/Checks/Post Clinic World Network Play. A bed save afterwards keeps them.</summary>
    private static string DevUnlockNetwork(PlayerMovement2D actor)
    {
        var bridge = actor.GetComponent<BehindTheGear.HideOut.HideOutPlayerBridge>();
        if (bridge == null)
        {
            var settings = SaveGameSession.Settings;
            if (settings == null)
                foreach (string guid in UnityEditor.AssetDatabase.FindAssets("t:HideOutSettings"))
                    if ((settings = UnityEditor.AssetDatabase.LoadAssetAtPath<BehindTheGear.HideOut.HideOutSettings>(
                        UnityEditor.AssetDatabase.GUIDToAssetPath(guid))) != null) break;
            if (settings == null) return " (기지 설정을 찾지 못해 연결을 열지 못함)";
            bridge = actor.gameObject.AddComponent<BehindTheGear.HideOut.HideOutPlayerBridge>();
            bridge.Initialize(settings, false); // in memory: neither reads nor writes a save slot
        }
        if (StoryWorldNetwork.IsUnlocked(bridge.State)) return "";
        bridge.State.baseTutorialComplete = bridge.State.baseFirstTreatmentComplete = bridge.State.baseTreatmentDialogueComplete = true;
        replayOpeningStory = false;
        return " (테스트: 치료 완료 상태를 메모리에서 켬)";
    }

    private static IEnumerator DevTravel(PlayerMovement2D actor, StorySceneFlow source, StoryWorldNetwork.Link link)
    {
        var request = new WorldTravel { Link = link };
        try { yield return TransferWorld(actor, source, request); }
        finally
        {
            request.Arrival?.Dispose();
            if (ReferenceEquals(pendingWorldTravel, request)) pendingWorldTravel = null;
        }
    }
#endif
}

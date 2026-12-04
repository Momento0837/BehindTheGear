using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Video;

/// <summary>Prototype story wiring, limited to the two main story scenes.</summary>
public sealed partial class StorySceneFlow : MonoBehaviour
{
    private const float GarbagePortalLeft = -8f;

    private ConversationDialogue dialogue;
    private CutsceneVideoSequence cutscene;
    private PlayerMovement2D player;
    private GameObject portal;
    private bool ready;
    private bool busy;
    private bool marketMap;
    private PlayerInventory inventory;
    private MonsterFollowController[] monsters;
    private LocationHUD locationHud;
    private MarketNpcBubble marketBubble;
    private bool marketNpcSpoken;
    public static bool RestartAtCombat { get; set; }
    /// <summary>Development shortcut (Ctrl+1): the next Forest story start skips the opening video and goes straight
    /// to the quest reveal and the start guide. Consumed by the next scene start, whichever flow it takes.</summary>
    public static bool SkipOpeningVideoOnce { get; set; }
    private bool skipOpeningVideo;
    private InventoryItemDefinition[] sceneLoot;
    private ControlTutorialUI controlTutorial;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        RestartAtCombat = false;
        SkipOpeningVideoOnce = false;
        GarbageArrivalOwnsMotion = false;
        pendingArrival = StoryArrival.None;
        travellingSelena = null;
        ResetWorldNetworkSession();
        SceneManager.sceneLoaded -= Attach;
        SceneManager.sceneLoaded += Attach;
    }

    private static void Attach(Scene scene, LoadSceneMode mode)
    {
        if (scene.path != "Assets/Scenes/Main/Forest.unity" &&
            scene.path != "Assets/Scenes/Main/Market.unity" &&
            scene.path != RustMillScene.ScenePath) return;
        var root = new GameObject("Story Scene Flow");
        SceneManager.MoveGameObjectToScene(root, scene);
        var flow = root.AddComponent<StorySceneFlow>();
        // Stop the portal's deferred OnEnable presentation before Start selects a story stage.
        // Hiding only the lights allows that coroutine to switch them back on during arrival.
        foreach (var exit in scene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<ScenePortal2D>(true)))
            exit.gameObject.SetActive(false);
        foreach (var candidate in scene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<Transform>(true)))
            if (StoryWorldMap.IsPortalMarker(candidate)) candidate.gameObject.SetActive(false);
        var placedItems = scene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<WorldItemPickup>(true)).ToArray();
        flow.sceneLoot = placedItems.Select(pickup => pickup.Definition).Where(item => item != null).Distinct().ToArray();
        foreach (var pickup in placedItems) pickup.gameObject.SetActive(false);
    }

    private T[] InScene<T>() where T : Component =>
        FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(c => c.gameObject.scene == gameObject.scene).ToArray();

    private IEnumerator Start()
    {
        skipOpeningVideo = SkipOpeningVideoOnce;
        SkipOpeningVideoOnce = false;
        // Wait for duplicate persistent players to be destroyed after scene loading.
        yield return null;
        player = FindFirstObjectByType<PlayerMovement2D>();
        if (player == null) yield break;
        var fieldReturn = SaveGameSession.TakeFieldReturn(gameObject.scene.path);
        if (TryActivatePostClinicNetwork(fieldReturn)) yield break;
        SelectAuthoredStoryMap(gameObject.scene.name == "Forest" ? 1 : 2);
        if (SaveGameSession.Expedition && !replayOpeningStory && pendingArrival == StoryArrival.None && fieldReturn == null)
        {
            player.GetComponent<PlayerHealth>()?.ReviveAfterSceneRestart();
            yield return FreeRoam(); yield break;
        }
        locationHud = LocationHUD.Create();
        SceneManager.MoveGameObjectToScene(locationHud.gameObject, gameObject.scene);
        player.GetComponent<PlayerHealth>()?.ReviveAfterSceneRestart();
        var inventoryUi = player.GetComponent<InventoryUI>();
        inventoryUi?.PreserveCanvasForScene(gameObject.scene);
        player.GetComponent<PlayerHealthHUD>()?.PreserveHud();
        player.GetComponent<PlayerInteractionController>()?.PreservePrompt();
        dialogue = InScene<ConversationDialogue>().FirstOrDefault(d => d.GetComponent<BlackMarkerNpc>() != null)
            ?? InScene<ConversationDialogue>().FirstOrDefault(d => d.name == "BlackMarker" || d.name == "Quest Giver NPC");
        cutscene = InScene<CutsceneVideoSequence>().FirstOrDefault();
        var oldPortal = InScene<ScenePortal2D>().FirstOrDefault(exit => !exit.IsNetworkPortal);
        if (dialogue == null || oldPortal == null)
        {
            Debug.LogError("[Story] Missing dialogue or portal scene references.", this);
            yield break;
        }
        dialogue.gameObject.SetActive(true);
        dialogue.BindPlayer(player.GetComponent<PlayerControlLock>());
        if (cutscene != null)
        {
            cutscene.gameObject.SetActive(true);
            cutscene.BindPlayer(player.GetComponent<PlayerControlLock>());
            cutscene.IncludeUi(locationHud.CanvasRoot);
            if (inventoryUi != null) cutscene.IncludeUi(inventoryUi.SceneCanvas != null ? inventoryUi.SceneCanvas.gameObject : null);
            var video = cutscene.GetComponent<VideoPlayer>();
            if (video != null) video.targetCamera = Camera.main;
            foreach (var collider in cutscene.GetComponents<Collider2D>()) collider.enabled = false;
        }
        foreach (var npc in InScene<QuestGiver2D>())
        {
            npc.enabled = false;
            foreach (var collider in npc.GetComponents<Collider2D>()) collider.enabled = false;
            foreach (var renderer in npc.GetComponentsInChildren<SpriteRenderer>(true)) renderer.enabled = false;
        }
        dialogue.GetComponent<BlackMarkerNpc>()?.SetMapVisible(false);
        if (gameObject.scene.name == "Forest")
        {
            // Forest dialogue and video are driven by the story, never by NPC interaction.
            foreach (var interactable in InScene<Interactable2D>())
            {
                if (interactable.GetComponent<ScenePortal2D>() != null) continue;
                if (interactable.GetComponent<QuestGiver2D>() != null
                    || interactable.GetComponent<ConversationDialogue>() != null
                    || interactable.GetComponent<CutsceneVideoSequence>() != null)
                    interactable.enabled = false;
            }
        }
        portal = oldPortal.gameObject;
        portal.AddComponent<StoryInteraction2D>().Activated = UsePortal;
        monsters = InScene<MonsterFollowController>();
        foreach (var monster in monsters) monster.BindPlayer(player.transform);
        if (fieldReturn != null)
        {
            yield return RestoreFieldState(fieldReturn);
            yield break;
        }
        if (pendingArrival != StoryArrival.None)
        {
            var arrival = pendingArrival;
            pendingArrival = StoryArrival.None;
            yield return EnterLaterChapter(arrival);
            yield break;
        }
        if (gameObject.scene.name == "Forest") yield return Forest();
        else yield return Garbage();
    }

    private IEnumerator FreeRoam()
    {
        // Expeditions start at a safe fixed entrance; saved field position/combat are never replayed.
        marketMap = gameObject.scene.name == "Market";
        SelectAuthoredStoryMap(marketMap ? 3 : 1);
        PlacePlayer(marketMap ? new Vector3(49f, -2.5f, 0) : new Vector3(-4.44f, -.36f, 0));
        RoomDropCache.SetCurrent(gameObject.scene.path + (marketMap ? "#market" : ""));
        // Expeditions revisit the map without replaying its first-arrival dialogue.
        if (marketMap) GameSoundService.StartMarketMusic();
        locationHud = LocationHUD.Create();
        SceneManager.MoveGameObjectToScene(locationHud.gameObject, gameObject.scene);
        dialogue = InScene<ConversationDialogue>().FirstOrDefault(d => d.GetComponent<BlackMarkerNpc>() != null);
        cutscene = InScene<CutsceneVideoSequence>().FirstOrDefault();
        if (cutscene != null) { cutscene.gameObject.SetActive(true); cutscene.BindPlayer(player.GetComponent<PlayerControlLock>()); }
        var questGivers = InScene<QuestGiver2D>();
        foreach (var npc in questGivers)
        {
            npc.enabled = true;
            if (!marketMap)
            {
                npc.enabled = false;
                npc.GetComponent<ConversationDialogue>()?.BindPlayer(player.GetComponent<PlayerControlLock>());
                foreach (var renderer in npc.GetComponentsInChildren<SpriteRenderer>(true)) renderer.enabled = true;
                foreach (var collider in npc.GetComponents<Collider2D>()) collider.enabled = true;
                npc.GetComponent<Interactable2D>().enabled = true;
            }
            if (marketMap)
            {
                npc.transform.position = new Vector3(65f, -2.5f, 0);
                npc.enabled = false;
                foreach (var renderer in npc.GetComponentsInChildren<SpriteRenderer>(true)) renderer.enabled = true;
                foreach (var collider in npc.GetComponents<Collider2D>()) collider.enabled = true;
                npc.GetComponent<Interactable2D>().enabled = true;
                npc.GetComponent<ConversationDialogue>()?.BindPlayer(player.GetComponent<PlayerControlLock>());
                npc.GetComponent<BlackMarkerNpc>()?.SetMapVisible(true);
            }
        }
        var exit = InScene<ScenePortal2D>().FirstOrDefault(candidate => !candidate.IsNetworkPortal);
        if (exit != null)
        {
            exit.SetArea(marketMap ? 91f : -26.5f, marketMap ? 97.6f : -20.5f, lightFacesRight: !marketMap);
            var action = exit.GetComponent<StoryInteraction2D>() ?? exit.gameObject.AddComponent<StoryInteraction2D>();
            portal = exit.gameObject;
            action.Activated = UsePortal;
            ready = !marketMap;
            if (marketMap && dialogue != null) PrepareMarket();
            exit.gameObject.SetActive(true);
        }
        monsters = InScene<MonsterFollowController>();
        foreach (var monster in monsters)
        {
            monster.BindPlayer(player.transform); monster.ConfigureLoot(sceneLoot); monster.SetTutorialProtection(false);
        }
        QuestJournal.Publish();
        yield break;
    }

    private IEnumerator Forest()
    {
        player.GetComponent<InventoryUI>()?.SetTutorialInventoryUnlocked(false);
        // New game: the "포레스트" notice waits until the start guide is over (it used to show at spawn and again
        // after the video, both before or under the guide). A retry after dying has no guide and shows it as before.
        holdLocationNotice = !RestartAtCombat;
        PlacePlayer(new Vector3(-4.44f, -.36f, 0));
        ShowGuide("forest_combat");
        portal.GetComponent<ScenePortal2D>().SetArea(-26.5f, -20.5f);
        portal.SetActive(false);
        // Preserve the supplied monster; add two instances to match the three map markers (ForestOneGang).
        if (monsters.Length == 1)
        {
            var template = monsters[0];
            var second = Instantiate(template, new Vector3(-11f, -2.5f, 0), Quaternion.identity);
            var third = Instantiate(template, new Vector3(12f, -2.5f, 0), Quaternion.identity);
            monsters = new[] { template, second, third };
            foreach (var monster in monsters) monster.BindPlayer(player.transform);
        }
        foreach (var monster in monsters) monster.enabled = false;
        var questHud = FindObjectsByType<InGameQuestHUD>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .FirstOrDefault(hud => hud.CanPresentOpening);
        if (cutscene != null && questHud != null)
            cutscene.EndingTransition = reveal => questHud.PresentOpeningQuest(reveal, playQuestSound: true);
        foreach (var monster in monsters)
        {
            monster.ConfigureLoot(sceneLoot);
            monster.ConfigureOpeningHealth(player.GetComponent<PlayerMeleeAttack>().ResolvedDamage);
        }
        // Gang lieutenant "볼트": built hidden now, revealed by a cutscene once the gang and the wildcats are down
        // (FinishForestCombat -> ForestVoltEncounter). Plan: Docs/ForestVoltEntrance_Music_Sfx_Plan.md §A.
        bool voltRetry = PrepareForestVolt();
        bool freshStart = !RestartAtCombat; // a retry after dying skips the start guide
        if (RestartAtCombat)
        {
            RestartAtCombat = false;
            var controls = player.GetComponent<PlayerControlLock>();
            controls?.Acquire();
            try
            {
                if (questHud != null) yield return questHud.PresentOpeningQuest(DeathFadeTransition.RevealCheckpoint, playQuestSound: true);
                else DeathFadeTransition.RevealCheckpoint();
            }
            finally { controls?.Release(); }
        }
        else if (skipOpeningVideo)
        {
            // Development shortcut (Ctrl+1): no video; the quest appears as it does after the video, then the guide.
            var controls = player.GetComponent<PlayerControlLock>();
            controls?.Acquire();
            try
            {
                if (questHud != null) yield return questHud.PresentOpeningQuest(() => { });
            }
            finally { controls?.Release(); }
        }
        else yield return PlayVideo();
        // Also cover direct scene starts without the authored opening HUD/video.
        if (!ControlHintAnimation.TutorialsLoaded)
            yield return SceneFadeTransition.FadeThrough(ControlHintAnimation.PreloadTutorials());
        // Click-through 시작 안내 (new game only). Its last page lights up the nearest monster; the guide closes with a
        // short paused beat, and the monsters start right after it returns.
        if (freshStart) yield return GameStartGuide.Play(gameObject, player, monsters);
        if (holdLocationNotice) { holdLocationNotice = false; ShowLocation(); }
        controlTutorial = gameObject.AddComponent<ControlTutorialUI>();
        controlTutorial.Begin(player);
        // Died to 볼트: straight back to him (short entrance), then the monologue and the portal.
        if (voltRetry && ForestVoltEncounter.ConsumeRetry()) { yield return FinishForestCombat(); yield break; }
        foreach (var monster in monsters) if (monster != null) monster.enabled = true;
        if (monsters.Length == 0)
        {
            Debug.LogError("[Story] Forest has no encounter monsters; portal remains locked.", this);
            yield break;
        }
        yield return WaitForestCleared(); // the gang and the wildcats (the monologue used to start with a wildcat left)
        yield return FinishForestCombat();
    }

    private IEnumerator Garbage(bool resumeCollected = false, bool restoring = false)
    {
        RoomDropCache.SetCurrent(gameObject.scene.path + "#garbage");
        foreach (var monster in monsters) monster.gameObject.SetActive(false);
        PlacePlayer(new Vector3(23f, -2.5f, 0));
        portal.GetComponent<ScenePortal2D>().SetArea(GarbagePortalLeft, -2f);
        portal.SetActive(false);
        dialogue.transform.position = new Vector3(65f, -2.5f, 0);
        inventory = player.GetComponent<PlayerInventory>();
        if (inventory == null)
        {
            Debug.LogError("[Story] Player needs an inventory for the equipment tutorial.", this);
            yield break;
        }
        var tutorialGear = Resources.Load<InventoryItemDefinition>("Story/TutorialGear");
        var searchPoint = InScene<Transform>().FirstOrDefault(t => t.name == "Interaction" && t.position.x < 30f);
        if (tutorialGear == null || searchPoint == null)
        {
            Debug.LogError("[Story] Missing Garbage Interaction or TutorialGear.", this);
            yield break;
        }
        player.GetComponent<InventoryUI>()?.SetTutorialInventoryUnlocked(resumeCollected);
        bool collected = resumeCollected;
        garbageCollected = collected;
        searchPoint.gameObject.layer = LayerMask.NameToLayer("Interactable");
        var trigger = searchPoint.GetComponent<BoxCollider2D>();
        if (trigger == null) trigger = searchPoint.gameObject.AddComponent<BoxCollider2D>();
        trigger.isTrigger = true;
        trigger.size = new Vector2(2f, 3f);
        foreach (var pulse in searchPoint.GetComponentsInChildren<InteractionLightPulse>(true))
            pulse.BindProximity(player.transform, trigger);
        var interactable = searchPoint.GetComponent<Interactable2D>();
        if (interactable == null) interactable = searchPoint.gameObject.AddComponent<Interactable2D>();
        interactable.AllowFromEitherSide = true;
        if (searchPoint.GetComponent<WorldInteractionHint>() == null)
            searchPoint.gameObject.AddComponent<WorldInteractionHint>();
        var action = searchPoint.GetComponent<StoryInteraction2D>();
        if (action == null) action = searchPoint.gameObject.AddComponent<StoryInteraction2D>();
        action.Activated = user =>
        {
            if (collected || user != player.gameObject || SceneFadeTransition.IsRunning) return;
            var pen = Resources.Load<InventoryItemDefinition>("Story/OldBallpointPen");
            if (pen == null || !inventory.CanAddAny(pen) || !inventory.CanAddAny(tutorialGear)) return;
            if (inventory.Add(tutorialGear, 1) != 1) return;
            inventory.Add(pen, 1);
            collected = true;
            garbageCollected = true;
            interactable.enabled = false;
            trigger.enabled = false;
            searchPoint.gameObject.SetActive(false);
            LocationHUD.ShowAcquired(tutorialGear, 1);
            LocationHUD.ShowAcquired(pen, 1);
        };
        if (collected)
        {
            interactable.enabled = false;
            trigger.enabled = false;
            searchPoint.gameObject.SetActive(false);
            if (!ready) player.GetComponent<InventoryUI>()?.BeginEquipmentHint(tutorialGear);
        }
        if (!collected) searchPoint.gameObject.SetActive(false);
        if (!restoring) yield return GarbageArrival();
        // Reveal the objective only after the incoming black screen has cleared.
        while (SceneFadeTransition.IsRunning) yield return null;
        // Begin immediately after the monologue, independent of movement or distance to the pickup.
        if (!collected) StartCoroutine(RevealGarbagePoint(searchPoint));
        if (!restoring) ShowGuide("garbage_search");
        while (BehindTheGear.HideOut.HideOutTravel.IsVisiting || !collected) yield return null;
        if (!resumeCollected)
        {
            AdvanceGuide("equipment_tutorial");
            var inventoryUi = player.GetComponent<InventoryUI>();
            // 인벤토리 · 퀵슬롯 안내 (moved here from the Forest start guide): show the bag icon first so the card can
            // point at the real icon, then hand over to the existing icon / equipment highlights.
            inventoryUi?.SetTutorialInventoryUnlocked(true);
            yield return null;
            yield return GameStartGuide.PlayInventory(gameObject, player);
            inventoryUi?.BeginEquipmentHint(tutorialGear);
        }
        while (BehindTheGear.HideOut.HideOutTravel.IsVisiting || inventory.GetEquipped(tutorialGear.Slot) != tutorialGear)
            yield return null;
        player.GetComponent<InventoryUI>()?.EndEquipmentHint();
        if (!restoring || currentGuide == "equipment_tutorial") yield return GarbagePursuit();
        ready = true;
        portal.SetActive(true);
        if (currentGuide != "garbage_exit") AdvanceGuide("garbage_exit");
    }

    private void UsePortal(GameObject interactor)
    {
        if (busy || interactor != player.gameObject || dialogue.IsPlaying || (marketBubble != null && marketBubble.IsPresenting)) return;
        if (marketMap && !ready)
        {
            StartCoroutine(RemindMarketConversation());
            return;
        }
        if (!ready) return;
        portal.GetComponent<ScenePortal2D>()?.CompleteHint();
        busy = true;
        controlTutorial?.CompletePortal();
        player.StartCoroutine(BeginPortalTravel());
    }

    private IEnumerator BeginPortalTravel()
    {
        if (marketMap) yield return Say("Market/market_monologue");
        yield return PortalDeparture.Travel(player, portal.GetComponent<ScenePortal2D>(), ContinuePortalTravel);
    }

    private IEnumerator ContinuePortalTravel()
    {
        if (gameObject.scene.name == "Forest")
        {
            bool finished = false;
            SceneFadeTransition.LoadScene("Market", .8f, success => { finished = true; if (!success && this != null) busy = false; });
            while (!finished) yield return null;
        }
        else if (!marketMap) yield return EnterMarket();
        else yield return FinalCutscene();
    }

    private IEnumerator EnterMarket()
    {
        ready = false;
        portal.SetActive(false);
        var controlLock = player.GetComponent<PlayerControlLock>();
        controlLock?.Acquire();
        PortalArrival arrival = null;
        try
        {
            yield return SceneFadeTransition.FadeThrough(() =>
            {
                PrepareMarket();
                PortalDeparture.ResumeCameraForArrival(player);
                arrival = PortalArrival.Prepare(player);
            });
            if (arrival != null) yield return arrival.Enter();
            // Show the arrival objective once the character has entered the map.
            ShowGuide("market_arrival");
            yield return MarketPursuit();
        }
        finally
        {
            arrival?.Dispose();
            controlLock?.Release();
            busy = false;
        }
    }

    private void PrepareMarket()
    {
        SelectAuthoredStoryMap(3);
        var drops = RoomDropCache.Prepare(gameObject.scene.path + "#market");
        marketMap = true;
        RoomDropCache.Commit(drops, gameObject.scene);
        PlacePlayer(new Vector3(49f, -2.5f, 0));
        QuestTracker.Complete(this);
        dialogue.GetComponent<BlackMarkerNpc>()?.SetMapVisible(true);
        marketBubble = dialogue.gameObject.AddComponent<MarketNpcBubble>();
        marketBubble.Configure(dialogue, player.transform, Resources.Load<TextAsset>("Dialogue/Market/quest_offer"));
        marketBubble.Finished += () =>
        {
            if (!marketNpcSpoken) ShowGuide("market_talk");
            var hint = dialogue.GetComponent<WorldInteractionHint>();
            if (hint == null) hint = dialogue.gameObject.AddComponent<WorldInteractionHint>();
            hint.ShowUntilDismissed = true;
        };
        portal.GetComponent<ScenePortal2D>().SetArea(91f, 97.6f, lightFacesRight: false);
        portal.SetActive(true);
        var npcCollider = dialogue.GetComponents<Collider2D>();
        foreach (var collider in npcCollider) collider.enabled = true;
        dialogue.GetComponent<Interactable2D>().enabled = true;
        dialogue.GetComponent<Interactable2D>().AllowFromEitherSide = true;
        var interaction = dialogue.gameObject.AddComponent<StoryInteraction2D>();
        interaction.Activated = _ => { if (!busy && !ready && !marketBubble.IsPresenting) StartCoroutine(TalkToMarketNpc()); };
    }

    private IEnumerator RemindMarketConversation()
    {
        busy = true;
        try { yield return Say("Market/market_talk_reminder"); }
        finally { busy = false; }
    }

    private IEnumerator TalkToMarketNpc()
    {
        busy = true;
        int startLine = 3;
        if (marketBubble == null || !marketBubble.HasPresented)
        {
            dialogue.PlayFromLine(Resources.Load<TextAsset>("Dialogue/Market/quest_offer"), startLine);
            while (dialogue.IsPlaying) yield return null;
            busy = false;
            yield break;
        }
        dialogue.GetComponent<WorldInteractionHint>()?.Dismiss();
        if (!marketNpcSpoken) ShowGuide("market_talk");
        marketNpcSpoken = true;
        if (marketBubble != null) marketBubble.Dismiss();
        bool? accepted = null;
        var offer = Resources.Load<TextAsset>("Dialogue/Market/quest_offer");
        if (offer == null)
        {
            Debug.LogError("[Story] Missing dialogue: quest_offer", this);
            busy = false;
            yield break;
        }
        dialogue.PlayWithChoices(offer, "수락", "거절", choice =>
        {
            accepted = choice;
            if (choice) AdvanceGuide("market_quest");
        }, startLine);
        while (!accepted.HasValue) yield return null;
        yield return Say(accepted.Value ? "Market/quest_accepted" : "Market/quest_rejected");
        if (!accepted.Value)
        {
            ShowGuide("market_retry");
            busy = false;
            yield break;
        }
        ready = true;
        portal.SetActive(true);
        busy = false;
    }

    private IEnumerator FinalCutscene()
    {
        ready = false;
        portal.SetActive(false);
        if (cutscene == null)
        {
            TravelToChapter("Forest", StoryArrival.ForestFour);
            yield break;
        }
        // Natural completion and skip both hold the video frame while this transition runs.
        cutscene.EndingTransition = LeaveFinalCutscene;
        yield return SceneFadeTransition.FadeThrough(() => cutscene.PlayFromInteraction());
        while (cutscene.IsPlaying) yield return null;
    }

    private IEnumerator LeaveFinalCutscene(System.Action revealGameplay)
    {
        pendingArrival = StoryArrival.ForestFour;
        bool finished = false;
        SceneFadeTransition.LoadScene("Forest", .8f, success =>
        {
            finished = true;
            if (!success)
            {
                pendingArrival = StoryArrival.None;
                if (this != null) { busy = false; ready = true; portal.SetActive(true); }
            }
        }, whenBlack: revealGameplay);
        // The persistent fade owns loading; unloading this scene may stop this coroutine safely.
        while (!finished) yield return null;
    }

    private IEnumerator PlayVideo()
    {
        if (cutscene == null) yield break;
        cutscene.PlayFromInteraction();
        // Arm before video reveal: its visible surface disappears before IsPlaying becomes false.
        if (cutscene.IsPlaying) GameSoundService.PrepareOpeningForestAmbience();
        while (cutscene.IsPlaying) yield return null;
        ShowLocation();
    }

    private IEnumerator Say(string resource)
    {
        var content = Resources.Load<TextAsset>("Dialogue/" + resource);
        if (content == null)
        {
            Debug.LogError("[Story] Missing dialogue: " + resource, this);
            yield break;
        }
        dialogue.Play(content);
        if (resource == "Market/market_pursuit_monologue") GameSoundService.StartMarketMusic();
        while (dialogue.IsPlaying) yield return null;
    }

    private void PlacePlayer(Vector3 position)
    {
        player.transform.position = position;
        var body = player.GetComponent<Rigidbody2D>();
        if (body != null) { body.position = position; body.linearVelocity = Vector2.zero; }
        // The opening cinematic pauses physics before gravity can settle the spawn.
        if (gameObject.scene.name == "Forest" && !player.SettleOnGround())
            Debug.LogWarning("[Story] No floor below the Forest spawn.", player);
        Vector2 mapBounds = marketMap ? new Vector2(44.92f, 97.28f) : new Vector2(-26.18f, 26.18f);
        if (!marketMap && gameObject.scene.name == "Market") mapBounds.x = GarbagePortalLeft;
        var movementBounds = player.GetComponent<PlayerMapBounds2D>();
        if (movementBounds == null) movementBounds = player.gameObject.AddComponent<PlayerMapBounds2D>();
        movementBounds.SetHorizontalBounds(mapBounds);
        foreach (var camera in InScene<PlayerCameraFollow2D>())
            camera.SetStoryBounds(mapBounds);
        Physics2D.SyncTransforms();
        ShowLocation();
    }

    private bool holdLocationNotice; // Forest new game only: see Forest()
    private void ShowLocation()
    {
        if (holdLocationNotice) return;
        locationHud?.SetLocation(gameObject.scene.name == "Forest" ? "포레스트" : marketMap ? "마켓" : "가베지");
    }

    // Story/tutorial objectives are assigned automatically; NPC requests still require acceptance.
    private void ShowGuide(string definition)
    {
        currentGuide = definition;
        QuestTracker.Accept(this, Resources.Load<TextAsset>("Quests/" + definition));
    }

    private void AdvanceGuide(string definition)
    {
        currentGuide = definition;
        QuestTracker.Advance(this, Resources.Load<TextAsset>("Quests/" + definition));
    }
}

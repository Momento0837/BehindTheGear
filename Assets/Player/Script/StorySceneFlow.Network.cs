using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BehindTheGear.HideOut;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed partial class StorySceneFlow
{
    private int worldMapId;
    private List<StoryWorldMap> worldMaps;
    private bool worldPortalsCreated;
    private readonly Dictionary<GameObject, int> networkActors = new();
    private sealed class WorldTravel
    {
        public StoryWorldNetwork.Link Link;
        public bool Ready;
        public PortalArrival Arrival;
    }
    private static WorldTravel pendingWorldTravel;
    private static bool replayOpeningStory;
    public static void ResetWorldNetworkSession() { pendingWorldTravel = null; replayOpeningStory = false; rustMillEntryOpened = false; retryWorldMap = 0; }
    public int CurrentWorldMapId => worldMapId;

    // Also called after returning from the additive base: there is no scene-loaded event then.
    public bool TryActivatePostClinicNetwork(FieldReturnState saved, bool fromBaseExit = false)
    {
        // RustMill has no opening story of its own: it always runs as network map #8.
        bool rustMill = IsRustMill;
        // A death in #6 reloads this scene straight back into #6 (TryBeginWorldMapRetry): it was already unlocked.
        int retryMap = ConsumeWorldMapRetry(gameObject.scene.name);
        if (RestartAtCombat && retryMap == 0) replayOpeningStory = true;
        if (fromBaseExit) replayOpeningStory = false;
        if (replayOpeningStory && !rustMill && retryMap == 0) return false;
        if (player == null) player = FindFirstObjectByType<PlayerMovement2D>();
        var bridge = player != null ? player.GetComponent<HideOutPlayerBridge>() : null;
        if (!rustMill && retryMap == 0 && !StoryWorldNetwork.IsUnlocked(bridge != null ? bridge.State : null)) return false;
        // 볼트 waits in RustMill now: his progress comes back with the field state (base visit, bed save).
        if (saved?.story != null) ForestVoltEncounter.RestoreProgress(saved.story.rustMillVoltEngaged, saved.story.rustMillVoltDefeated);
        worldMaps ??= StoryWorldMap.Discover(gameObject.scene);
        if (worldMaps.Count == 0) throw new InvalidOperationException("[World Network] No authored maps in " + gameObject.scene.path);
        var request = pendingWorldTravel;
        bool arriving = request != null && StoryWorldNetwork.SceneName(request.Link.To) == gameObject.scene.name;
        int id = arriving ? request.Link.To : saved?.story?.worldMapId ?? worldMapId;
        if (id == 0 && saved?.story != null)
            id = saved.story.chapter == 2 ? 5 : saved.story.chapter == 1 ? 4
                : gameObject.scene.name == "Market" ? (saved.story.marketMap ? 3 : 2) : 1;
        if (id == 0) id = gameObject.scene.name == "Forest" ? 4 : 5;
        if (rustMill) id = RustMillScene.MapId;
        if (retryMap != 0) id = retryMap;
        if (!worldMaps.Any(m => m.Id == id)) throw new InvalidOperationException("[World Network] Map is not in this scene: " + id);

        if (locationHud == null)
        {
            locationHud = LocationHUD.Create();
            SceneManager.MoveGameObjectToScene(locationHud.gameObject, gameObject.scene);
        }
        player.GetComponent<PlayerHealthHUD>()?.PreserveHud();
        player.GetComponent<PlayerInteractionController>()?.PreservePrompt();
        var inventoryUi = player.GetComponent<InventoryUI>();
        if (inventoryUi != null)
        {
            inventoryUi.SetTutorialInventoryUnlocked(true);
            inventoryUi.PreserveCanvasForScene(gameObject.scene);
        }
        if (!worldPortalsCreated) CreateWorldPortals();
        ready = false;
        pendingArrival = StoryArrival.None;
        if (controlTutorial != null)
        {
            controlTutorial.ClearPresentation();
            Destroy(controlTutorial); controlTutorial = null;
        }
        SelectWorldMap(id, arriving ? request.Link.ArrivalMarker : retryMap != 0 ? ForestSixRetryMarker : null, arriving || retryMap != 0 ? null : saved);
        if (retryMap != 0) ReviveForWorldMapRetry();
        if (arriving)
        {
            PortalDeparture.ResumeCameraForArrival(player);
            var destination = StoryWorldNetwork.Links.FirstOrDefault(l => l.From == id && l.Marker == request.Link.ArrivalMarker);
            // Central doors fade in place. Edge doors keep the established walk-in presentation.
            if (destination == null || destination.Direction != 0) request.Arrival = PortalArrival.Prepare(player);
            else player.SetCinematicWalking(false);
            request.Ready = true;
        }
        if (rustMill) StartCoroutine(RustMillFlow());
        else if (!rustMillEntryGuarded) { rustMillEntryGuarded = true; StartCoroutine(GuardRustMillEntry()); }
        return true;
    }

    private void SelectAuthoredStoryMap(int id)
    {
        worldMaps ??= StoryWorldMap.Discover(gameObject.scene);
        var exits = gameObject.scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<ScenePortal2D>(true))
            .Where(exit => !exit.IsNetworkPortal).ToArray();
        foreach (var exit in exits) exit.gameObject.SetActive(false);
        foreach (var map in worldMaps) map.SetActive(map.Id == id);
        var selected = worldMaps.FirstOrDefault(map => map.Id == id);
        var storyExit = portal != null ? portal.GetComponent<ScenePortal2D>() : exits.FirstOrDefault();
        if (storyExit != null)
            storyExit.BindAuthoredLight(selected?.GetMarker("Portal", 0, false), selected?.Root);
    }

    private void CreateWorldPortals()
    {
        foreach (var old in InScene<ScenePortal2D>()) old.gameObject.SetActive(false);
        foreach (var map in worldMaps) map.EnsureFloor();
        // Resolve the explicitly allowed missing anchors before adding interactive children.
        // Authored map lights stay in place and are never borrowed by another exit.
        foreach (var link in StoryWorldNetwork.Links)
        {
            var map = worldMaps.FirstOrDefault(m => m.Id == link.From);
            map?.GetMarker(link.Marker, link.Direction, true);
        }
        worldMaps.FirstOrDefault(m => m.Id == 2)?.GetMarker("Network Arrival From Forest", 1, true);
        foreach (var actor in InScene<MonsterFollowController>())
        {
            var owner = NearestWorldMap(actor.transform.position);
            if (owner != null) networkActors[actor.gameObject] = owner.Id;
            actor.BindPlayer(player.transform);
            actor.SetTutorialProtection(false);
            actor.ConfigureLoot(sceneLoot);
        }
        foreach (var link in StoryWorldNetwork.Links)
        {
            var map = worldMaps.FirstOrDefault(m => m.Id == link.From);
            if (map == null) continue;
            var exit = CreateWorldPortal(map, link);
            var node = exit.gameObject;
            var action = node.AddComponent<StoryInteraction2D>();
            var route = link;
            action.Activated = actor =>
            {
                if (actor != player.gameObject || busy || SceneFadeTransition.IsRunning || worldMapId != route.From) return;
                busy = true;
                exit.CompleteHint();
                player.StartCoroutine(TravelWorldMap(player, this, route, exit));
            };
            node.SetActive(true);
        }
        worldPortalsCreated = true;
    }

    // Keep the authored light exactly where the artist placed it. The usable trigger is inset
    // slightly when that light lies beyond the player's map limit.
    public static ScenePortal2D CreateWorldPortal(StoryWorldMap map, StoryWorldNetwork.Link link)
    {
        var marker = map.GetMarker(link.Marker, link.Direction, false);
        if (marker == null) throw new InvalidOperationException("[World Network] Missing marker " + map.Id + ":" + link.Marker);
        var node = new GameObject("Portal to " + StoryWorldNetwork.MapName(link.To));
        node.SetActive(false);
        node.transform.SetParent(marker, false);
        node.transform.rotation = Quaternion.identity;
        float x = Mathf.Clamp(marker.position.x, map.Bounds.x + .5f, map.Bounds.y - .5f);
        node.transform.position = new Vector3(x, map.FloorTop + 1.75f, 0f);
        var scale = marker.lossyScale;
        node.transform.localScale = new Vector3(1f / Mathf.Max(.001f, Mathf.Abs(scale.x)), 1f / Mathf.Max(.001f, Mathf.Abs(scale.y)), 1f);
        node.layer = LayerMask.NameToLayer("Interactable");
        var area = node.AddComponent<BoxCollider2D>();
        area.isTrigger = true; area.size = new Vector2(3.5f, 5.5f);
        var exit = node.AddComponent<ScenePortal2D>();
        exit.ConfigureNetworkPortal(link.Direction, map.Root);
        return exit;
    }
    private StoryWorldMap NearestWorldMap(Vector3 position) => worldMaps
        .OrderBy(map => Mathf.Pow(position.y - (map.Root.position.y - 3f), 2)
            + Mathf.Pow(position.x - Mathf.Clamp(position.x, map.Bounds.x, map.Bounds.y), 2)).FirstOrDefault();

    private void SelectWorldMap(int id, string arrivalMarker, FieldReturnState saved)
    {
        var map = worldMaps.Single(m => m.Id == id);
        worldMapId = id;
        currentChapter = id == 4 ? StoryArrival.ForestFour : id == 5 ? StoryArrival.NeighborhoodFive : StoryArrival.None;
        marketMap = id == 3;
        foreach (var candidate in worldMaps) candidate.SetActive(candidate.Id == id);
        foreach (var candidate in worldMaps)
            foreach (var link in StoryWorldNetwork.Links.Where(l => l.From == candidate.Id))
                candidate.GetMarker(link.Marker, link.Direction, false)?.gameObject.SetActive(candidate.Id == id);
        foreach (var pair in networkActors)
            if (pair.Key != null) pair.Key.SetActive(pair.Value == id && id != 1);
        foreach (var npc in InScene<BlackMarkerNpc>())
        {
            npc.SetMapVisible(id == 3);
            var talk = npc.GetComponent<Interactable2D>();
            if (talk != null) talk.enabled = false; // The completed offer must not restart the opening story.
            var bubble = npc.GetComponent<MarketNpcBubble>();
            if (bubble != null) bubble.enabled = false;
        }
        // The field encounter belongs to the opening story. Once the clinic unlocks this
        // network, remove its runtime NPC entirely; the base's Selena lives in another scene.
        foreach (var npc in InScene<Transform>().Where(t => t.name.TrimStart('/') == "Selena"))
        {
            npc.gameObject.SetActive(false);
            if (selena == npc) selena = null;
            if (travellingSelena == npc) travellingSelena = null;
            Destroy(npc.gameObject);
        }
        foreach (var entrance in InScene<HideOutEntrance>()) entrance.gameObject.SetActive(id == 5);
        map.EnsureFloor();
        var limit = player.GetComponent<PlayerMapBounds2D>() ?? player.gameObject.AddComponent<PlayerMapBounds2D>();
        limit.ClearHorizontalBounds();
        limit.enabled = true;
        var body = player.GetComponent<Rigidbody2D>();
        body.simulated = true; body.linearVelocity = Vector2.zero;
        if (saved != null)
        {
            player.transform.position = saved.position;
            body.position = saved.position;
            player.GetComponent<PlayerSpriteFacing>()?.FaceAttack(saved.facing);
            saved.RestoreQuest(this);
        }
        else if (arrivalMarker != null)
        {
            var target = map.GetMarker(arrivalMarker, 1, false);
            if (target == null) throw new InvalidOperationException("[World Network] Missing arrival " + arrivalMarker);
            var route = StoryWorldNetwork.Links.FirstOrDefault(l => l.From == id && l.Marker == arrivalMarker);
            int side = route?.Direction ?? 1;
            float x = target.position.x - side * 2.1f;
            Vector3 position = new(Mathf.Clamp(x, map.Bounds.x + 1f, map.Bounds.y - 1f), map.FloorTop + 3f, 0);
            player.transform.position = position; body.position = position;
            Physics2D.SyncTransforms(); player.SettleOnGround(12f);
            player.GetComponent<PlayerSpriteFacing>()?.FaceAttack(side == 0 ? 1 : -side);
        }
        else if ((player.transform.position.x < map.Bounds.x || player.transform.position.x > map.Bounds.y) || Mathf.Abs(player.transform.position.y - map.FloorTop) > 8f)
        {
            Vector3 position = new((map.Bounds.x + map.Bounds.y) * .5f, map.FloorTop + 3f, 0);
            player.transform.position = position; body.position = position;
            Physics2D.SyncTransforms(); player.SettleOnGround(12f);
        }
        Physics2D.SyncTransforms();
        limit.SetHorizontalBounds(map.Bounds);
        foreach (var camera in InScene<PlayerCameraFollow2D>())
        {
            camera.SetWorldMapVerticalOffset(map.VerticalOffset);
            camera.SetStoryBounds(map.Bounds);
        }
        RoomDropCache.SetCurrent(WorldRoom(id));
        locationHud?.SetLocation(id == 2 ? "쓰레기장" : id == 3 ? "마켓" : id == 5 ? "거주구역"
            : id == RustMillScene.MapId ? RustMillScene.LocationName : "포레스트");
    }

    private static string WorldRoom(int id) => StoryWorldNetwork.ScenePath(id) + "#world" + id;
    public static string PendingWorldRoom(string scene)
    {
        var route = pendingWorldTravel?.Link;
        return route != null && (scene == StoryWorldNetwork.SceneName(route.To) || scene == StoryWorldNetwork.ScenePath(route.To)) ? WorldRoom(route.To) : null;
    }
    public static string CurrentWorldRoom(Scene scene)
    {
        var flow = scene.IsValid() && scene.isLoaded ? scene.GetRootGameObjects()
            .SelectMany(r => r.GetComponentsInChildren<StorySceneFlow>(true)).FirstOrDefault(f => f.worldMapId != 0) : null;
        return flow != null ? WorldRoom(flow.worldMapId) : null;
    }
    public static string WorldRoomAt(Scene scene, Vector3 position)
    {
        var flow = scene.IsValid() && scene.isLoaded ? scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<StorySceneFlow>(true))
            .FirstOrDefault(f => f.worldMapId != 0 && f.worldMaps != null) : null;
        var map = flow?.NearestWorldMap(position);
        return map != null ? WorldRoom(map.Id) : null;
    }

    private static IEnumerator TravelWorldMap(PlayerMovement2D actor, StorySceneFlow source, StoryWorldNetwork.Link link, ScenePortal2D exit)
    {
        var controls = actor.GetComponent<PlayerControlLock>();
        var inventory = actor.GetComponent<InventoryUI>();
        bool inventoryEnabled = inventory != null && inventory.enabled;
        bool ownControlLock = link.Direction == 0;
        if (ownControlLock) controls?.Acquire();
        if (inventory != null) inventory.enabled = false;
        var request = new WorldTravel { Link = link };
        try
        {
            if (link.Direction == 0) yield return TransferWorld(actor, source, request);
            else yield return PortalDeparture.Travel(actor, exit, () => TransferWorld(actor, source, request));
        }
        finally
        {
            request.Arrival?.Dispose();
            if (ReferenceEquals(pendingWorldTravel, request)) pendingWorldTravel = null;
            if (source != null) source.busy = false;
            if (inventory != null) inventory.enabled = inventoryEnabled;
            if (ownControlLock) controls?.Release();
        }
    }

    private static IEnumerator TransferWorld(PlayerMovement2D actor, StorySceneFlow source, WorldTravel request)
    {
        pendingWorldTravel = request;
        if (StoryWorldNetwork.SceneName(request.Link.To) == source.gameObject.scene.name)
        {
            var drops = RoomDropCache.Prepare(WorldRoom(request.Link.To));
            yield return SceneFadeTransition.FadeThrough(() =>
            {
                source.SelectWorldMap(request.Link.To, request.Link.ArrivalMarker, null);
                RoomDropCache.Commit(drops, source.gameObject.scene);
                PortalDeparture.ResumeCameraForArrival(actor);
                var destination = StoryWorldNetwork.Links.FirstOrDefault(l => l.From == request.Link.To && l.Marker == request.Link.ArrivalMarker);
                if (destination == null || destination.Direction != 0) request.Arrival = PortalArrival.Prepare(actor);
                else actor.SetCinematicWalking(false);
                request.Ready = true;
            }, .65f);
        }
        else
        {
            SceneFadeTransition.LoadScene(StoryWorldNetwork.SceneName(request.Link.To), .65f,
                readyToReveal: () => request.Ready);
            while (SceneFadeTransition.IsRunning) yield return null;
        }
        if (request.Arrival != null) yield return request.Arrival.Enter();
    }
}

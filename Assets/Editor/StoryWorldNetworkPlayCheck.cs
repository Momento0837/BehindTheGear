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
using UnityEngine.SceneManagement;
using UnityEngine.Rendering.Universal;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>Opt-in live portal traversal. Never saves scenes, assets, preferences or a player slot.</summary>
[InitializeOnLoad]
public static class StoryWorldNetworkPlayCheck
{
    private const string Folder = "Logs/Validation/StoryWorldNetwork";
    private const string Key = "BTG.WorldNetworkPlayCheck";
    private const string Result = Folder + "/play-result.txt";
    private static readonly Stack<IEnumerator> routines = new();
    private static int lastFrame = -1;
    private static double deadline;
    private static string runtimeError;
    private static bool finishing;
    private static HideOutSettings settings;
    private static Mouse validationMouse, previousMouse;
    private static Vector2 pointerPosition = new(-1000f, -1000f);
    private static bool pointerPressed;
    private static InputSettings originalInputSettings, validationInputSettings;
    private static string originalInputSettingsJson, lastGameInputState;
    private static bool originalInputSettingsDirty, lastGameMousePressed;
    private static HideFlags originalInputSettingsFlags;
    private static int dynamicPointerFeeds, fixedPointerFeeds, editorPointerUpdates;
    private static bool Active => SessionState.GetBool(Key, false);
    private static bool PortalsOnly => SessionState.GetBool(Key + ".portalsOnly", false);

    [Serializable] private sealed class Snapshot { public Entry[] entries; public string[] scenes; }
    [Serializable] private sealed class Entry { public string path, hash; }

    static StoryWorldNetworkPlayCheck()
    {
        EditorApplication.update += Tick;
        EditorApplication.playModeStateChanged += OnPlayMode;
        if (Active) SubscribeRuntime();
    }

    private static void SubscribeRuntime()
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
            if (!EditorApplication.isCompiling && !EditorApplication.isUpdating && !EditorApplication.isPlayingOrWillChangePlaymode
                && File.Exists(Folder + "/play.request"))
            {
                bool portalsOnly = File.ReadAllText(Folder + "/play.request").Trim() == "portals-only";
                File.Delete(Folder + "/play.request");
                Begin(portalsOnly);
            }
            return;
        }
        if (!EditorApplication.isPlaying || EditorApplication.isCompiling || EditorApplication.isPaused || finishing) return;
        try
        {
            if (runtimeError != null) throw new InvalidOperationException("Runtime exception: " + runtimeError);
            if (routines.Count == 0)
            {
                deadline = EditorApplication.timeSinceStartup + 240;
                routines.Push(Checks());
            }
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Live portal checks exceeded 240 seconds.");
            if (lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            // Only these verification enumerators are stepped here. Production fades, departure,
            // arrival and story coroutines run normally on their real runtime owners.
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

    [MenuItem("Tools/Checks/Post Clinic World Network Play")]
    public static void Begin() => Begin(false);

    private static void Begin(bool portalsOnly)
    {
        Directory.CreateDirectory(Folder);
        if (Active || EditorApplication.isPlayingOrWillChangePlaymode) return;
        var scenes = Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt).ToArray();
        if (scenes.Any(scene => scene.isDirty || string.IsNullOrEmpty(scene.path)))
        {
            File.WriteAllText(Result, "RESULT: NOT RUN\nRequires all open scenes to be saved and clean in Edit mode. No scene was saved or changed.\n");
            return;
        }
        var state = new Snapshot
        {
            scenes = SceneSignature(),
            entries = CaptureFiles(scenes.Select(scene => scene.path)).ToArray()
        };
        SessionState.SetString(Key + ".snapshot", JsonUtility.ToJson(state));
        SessionState.SetString(Key + ".isolation", Path.GetFullPath("Temp/StoryWorldNetworkPlayCheck/" + Guid.NewGuid().ToString("N")));
        SessionState.SetBool(Key + ".restore", false);
        SessionState.SetBool(Key + ".prepared", false);
        SessionState.SetBool(Key + ".openingForestPrepared", false);
        SessionState.SetBool(Key + ".portalsOnly", portalsOnly);
        SessionState.SetBool(Key, true);
        File.WriteAllText(Result, "Unity " + Application.unityVersion + "\nLive portal verification requested.\n");
        routines.Clear(); lastFrame = -1; runtimeError = null; finishing = false;
        SubscribeRuntime();
        // Do not open or save any editor scene. Unity restores the existing scene setup on exit.
        EditorApplication.EnterPlaymode();
    }

    private static void OnPlayMode(PlayModeStateChange state)
    {
        if (Active) Append("EVENT PlayMode=" + state + " applicationPlaying=" + Application.isPlaying + " frame=" + Time.frameCount);
        if (state == PlayModeStateChange.EnteredPlayMode && Active)
        {
            SubscribeRuntime();
            if (!SessionState.GetBool(Key + ".prepared", false)) PrepareScene(SceneManager.GetActiveScene(), LoadSceneMode.Single);
        }
        if (state == PlayModeStateChange.ExitingPlayMode && Active && !finishing)
            Finish(new OperationCanceledException("Play was stopped before the live route checks finished."));
        if (state != PlayModeStateChange.EnteredEditMode || !SessionState.GetBool(Key + ".restore", false)) return;
        SessionState.SetBool(Key + ".restore", false);
        ManualSaveStore.UseValidationDirectory(null);
        try
        {
            var before = JsonUtility.FromJson<Snapshot>(SessionState.GetString(Key + ".snapshot", "{}"));
            Require(before.scenes.SequenceEqual(SceneSignature()), "Original editor scene setup and dirty flags restored");
            foreach (var file in before.entries) Require(Hash(file.path) == file.hash, "File unchanged: " + file.path);
            string production = Path.Combine(Application.persistentDataPath, "HideOutPrototype");
            var originalSaves = before.entries.Where(entry => entry.path.StartsWith(production, StringComparison.OrdinalIgnoreCase))
                .Select(entry => entry.path).OrderBy(path => path).ToArray();
            string[] finalSaves = Directory.Exists(production) ? Directory.GetFiles(production, "*", SearchOption.AllDirectories).OrderBy(path => path).ToArray() : Array.Empty<string>();
            Require(originalSaves.SequenceEqual(finalSaves), "No production save files created or deleted");
            string isolation = SessionState.GetString(Key + ".isolation", "");
            Require(!Directory.Exists(isolation) || Directory.GetFiles(isolation, "*", SearchOption.AllDirectories).Length == 0, "No validation save operation occurred");
            Append("PASS original editor scenes and authored files restored; production save files unchanged; no save or PlayerPrefs API called");
            Append("RESULT: " + (SessionState.GetBool(Key + ".passed", false) ? "PASS" : "FAIL"));
        }
        catch (Exception error) { Append("FAIL restoration: " + error); Append("RESULT: FAIL"); }
    }

    private static void PrepareScene(Scene scene, LoadSceneMode mode)
    {
        if (Active) Append("EVENT SceneLoaded name=" + scene.name + " path=" + scene.path + " mode=" + mode + " playing=" + Application.isPlaying + " frame=" + Time.frameCount);
        if (!Active || !Application.isPlaying || (scene.name != "Forest" && scene.name != "Market")) return;
        try
        {
            ManualSaveStore.UseValidationDirectory(SessionState.GetString(Key + ".isolation", ""));
            settings ??= AssetDatabase.FindAssets("t:HideOutSettings").Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadAssetAtPath<HideOutSettings>).FirstOrDefault(item => item != null);
            Require(settings != null, "Authored HideOutSettings exists");
            Append("PREPARE settings=" + AssetDatabase.GetAssetPath(settings) + " scene=" + scene.path);
            var player = PlayerTargetRegistry.Current != null ? PlayerTargetRegistry.Current.GetComponent<PlayerMovement2D>()
                : Object.FindFirstObjectByType<PlayerMovement2D>();
            Require(player != null, "Scene player exists before StorySceneFlow.Start");
            var bridge = player.GetComponent<HideOutPlayerBridge>() ?? player.gameObject.AddComponent<HideOutPlayerBridge>();
            // Initialize explicitly documents that it neither reads nor writes a disk slot.
            if (!bridge.Initialized) bridge.Initialize(settings, false);
            bool openingForest = scene.name == "Forest" && !SessionState.GetBool(Key + ".openingForestPrepared", false);
            bridge.State.baseTutorialComplete = bridge.State.baseFirstTreatmentComplete = bridge.State.baseTreatmentDialogueComplete = !openingForest;
            if (openingForest)
            {
                // sceneLoaded runs after StorySceneFlow.Register resets its static session state.
                // Let the real Start/EnterLaterChapter path create the first Selena encounter.
                var arrival = typeof(StorySceneFlow).GetField("pendingArrival", BindingFlags.Static | BindingFlags.NonPublic);
                Require(arrival != null, "Opening story arrival field exists");
                arrival.SetValue(null, Enum.Parse(arrival.FieldType, "ForestFour"));
                SessionState.SetBool(Key + ".openingForestPrepared", true);
            }
            var health = player.GetComponent<PlayerHealth>();
            typeof(PlayerHealth).GetField("invincibilityEndTime", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(health, float.PositiveInfinity);
            foreach (var monster in Object.FindObjectsByType<MonsterFollowController>(FindObjectsInactive.Include, FindObjectsSortMode.None)) monster.enabled = false;
            SessionState.SetBool(Key + ".prepared", true);
            AppendSnapshot("scene state prepared");
        }
        catch (Exception error) { Append("PREPARE FAILED " + error); runtimeError = error.ToString(); }
    }

    private static IEnumerator Checks()
    {
        AppendSnapshot("checks started");
        if (SceneManager.GetActiveScene().name != "Forest")
        {
            // Respect the user's editor scene and configured Play Mode Start Scene. The fixture
            // is loaded only during Play; Unity restores the original scene setup when it exits.
            Append("PREPARE runtime Forest load from Play start scene: " + SceneManager.GetActiveScene().path);
            SceneFadeTransition.LoadScene("Forest", .1f);
        }
        yield return WaitFor(() => SceneManager.GetActiveScene().name == "Forest" && Flow() != null
            && Convert.ToString(ReadPrivate<object>(Flow(), "currentChapter")) == "ForestFour"
            && ReadPrivate<Transform>(Flow(), "selena") != null && !SceneFadeTransition.IsRunning,
            20, "real opening Forest map 4 Selena encounter");
        Require(SessionState.GetBool(Key + ".prepared", false) && SessionState.GetBool(Key + ".openingForestPrepared", false),
            "In-memory opening-story fixture prepared before story startup");
        var player = Object.FindFirstObjectByType<PlayerMovement2D>();
        var bridge = player.GetComponent<HideOutPlayerBridge>();
        var flow = Flow();
        Require(!bridge.State.baseTutorialComplete && !bridge.State.baseFirstTreatmentComplete && !bridge.State.baseTreatmentDialogueComplete,
            "Initial Selena encounter starts before all three clinic completion flags");
        for (int frame = 0; frame < 8; frame++)
        {
            yield return null;
            Require(flow.CurrentWorldMapId == 0 && ReadPrivate<Transform>(flow, "selena").gameObject.activeInHierarchy,
                "Opening Selena encounter remains active before the clinic unlock");
            CheckPortalVisibility(flow, 4, false, "opening Selena frame " + frame);
        }
        Append("PASS real opening Selena encounter: eight frames with no portal lights, triggers or orphan hints; map 4 environment lights remain enabled");
        var saved = FieldReturnState.Capture(player.gameObject, flow.gameObject.scene);
        saved.story.worldMapId = 4;
        for (int missing = 0; missing < 3; missing++)
        {
            bridge.State.baseTutorialComplete = missing != 0;
            bridge.State.baseFirstTreatmentComplete = missing != 1;
            bridge.State.baseTreatmentDialogueComplete = missing != 2;
            Require(!flow.TryActivatePostClinicNetwork(saved, fromBaseExit: true),
                "Base exit remains gated with clinic completion flag " + missing + " missing");
            CheckPortalVisibility(flow, 4, false, "incomplete clinic gate " + missing);
        }
        bridge.State.baseTutorialComplete = bridge.State.baseFirstTreatmentComplete = bridge.State.baseTreatmentDialogueComplete = true;
        Require(flow.TryActivatePostClinicNetwork(saved, fromBaseExit: true), "Base exit activates the network after the complete treatment tutorial");
        Append("PASS live base-exit gate: each incomplete clinic state stays hidden, complete treatment activates the network without loading or saving the base");
        yield return null; yield return null;
        CheckRestored(4, "initial map 4");
        if (!PortalsOnly) yield return CheckInventoryCycle("initial Forest map 4");
        int[] route = { 4, 6, 7, 6, 5, 3, 2, 3, 5, 4, 5, 6, 4 };
        var traversals = route.Zip(route.Skip(1), (from, to) => from + ">" + to).ToArray();
        Require(traversals.Distinct().Count() == 12 && traversals.OrderBy(value => value).SequenceEqual(
            StoryWorldNetwork.Links.Where(link => link.From != 1).Select(link => link.From + ">" + link.To).OrderBy(value => value)),
            "Live itinerary covers each of the twelve reversible routes exactly once");
        for (int i = 1; i < route.Length; i++) yield return Traverse(route[i - 1], route[i]);
        Append("PASS twelve live portal routes: 4→6→7→6→5→3→2→3→5→4→5→6→4; every reversible route and requested arrival side covered");
        if (!PortalsOnly) yield return CheckDuplicateSaveRig();
        Append("Scope: real first Selena encounter and clinic-state portal gating, actual Interactable2D portal callbacks, live scene loads/fades, departure/arrival, map/portal/hint isolation, physics and control restoration. "
            + (PortalsOnly ? "Focused portal mode: inventory pointer clicks and duplicate SavePlayerRig cleanup are not replayed. "
                : "Inventory HUD/filter/close clicks use a temporary Mouse device through the live EventSystem; duplicate SavePlayerRig cleanup is exercised after travel. ")
            + "Combat disabled; base entry/clinic UI and a disk-backed Continue are not replayed.");
    }

    private static IEnumerator Traverse(int from, int to)
    {
        var flow = Flow();
        Require(flow != null && flow.CurrentWorldMapId == from, "Starting map " + from);
        var link = StoryWorldNetwork.Links.Single(item => item.From == from && item.To == to);
        var expectedArrival = StoryWorldNetworkChecks.ExpectedArrival(from, to);
        Require(link.ArrivalMarker == expectedArrival.Marker, "Requested arrival marker: " + from + "→" + to);
        var map = StoryWorldMap.Discover(flow.gameObject.scene).Single(item => item.Id == from);
        var marker = map.GetMarker(link.Marker, link.Direction, false);
        var portal = marker != null ? marker.GetComponentInChildren<ScenePortal2D>() : null;
        Require(portal != null && portal.isActiveAndEnabled, "Active source portal " + from + "→" + to);
        var player = Object.FindFirstObjectByType<PlayerMovement2D>();
        var body = player.GetComponent<Rigidbody2D>();
        var controls = player.GetComponent<PlayerControlLock>();
        body.simulated = true; body.linearVelocity = Vector2.zero;
        Vector3 sourcePosition = new Vector3(portal.transform.position.x, map.FloorTop + 3f, 0f);
        player.transform.position = sourcePosition; body.position = sourcePosition;
        Physics2D.SyncTransforms(); Require(player.SettleOnGround(12f), "Portal source has reachable floor");
        var follow = Camera.main.GetComponent<PlayerCameraFollow2D>();
        follow.SetWorldMapVerticalOffset(map.VerticalOffset);
        follow.SetStoryBounds(map.Bounds);
        yield return null;
        Require(portal.ContainsPlayer(player.gameObject), "Player overlaps actual portal trigger");
        Require(ScenePortal2D.FindInRange(player.gameObject) == portal, "Actual W-key range lookup resolves the intended portal");
        portal.GetComponent<Interactable2D>().Interact(player.gameObject);
        Require(controls.IsLocked, "Portal immediately locks player input");
        bool sawWalk = player.IsCinematicWalking, sawArrival = false, sawCentralFade = false;
        float previousArrivalX = 0f;
        float until = Time.realtimeSinceStartup + 20f;
        while (true)
        {
            var current = Flow();
            if (current != null && current.CurrentWorldMapId == from && !PortalArrival.IsEntering)
                sawWalk |= player.IsCinematicWalking;
            if (current != null && current.CurrentWorldMapId == to && expectedArrival.Side == 0 && SceneFadeTransition.IsRunning)
            {
                Require(!player.IsCinematicWalking && !PortalArrival.IsEntering,
                    "Central destination clears the departure pose before its fade reveals: " + from + "→" + to);
                sawCentralFade = true;
            }
            if (current != null && current.CurrentWorldMapId == to && PortalArrival.IsEntering)
            {
                Require(expectedArrival.Side != 0, "Central destination must not start an edge arrival: " + from + "→" + to);
                var destination = StoryWorldMap.Discover(current.gameObject.scene).Single(candidate => candidate.Id == to);
                var target = destination.GetMarker(expectedArrival.Marker, expectedArrival.Side, false);
                Require(target != null, "Requested arrival anchor exists during the transition");
                float x = player.transform.position.x;
                if (!sawArrival)
                    Require(expectedArrival.Side * (x - target.position.x) > -.25f,
                        "Arrival begins on the requested side of its destination marker: " + from + "→" + to);
                else
                    Require(expectedArrival.Side * (x - previousArrivalX) <= .1f,
                        "Arrival walks inward from the requested side: " + from + "→" + to);
                previousArrivalX = x;
                sawArrival = true;
            }
            bool ready = current != null && current.CurrentWorldMapId == to && !SceneFadeTransition.IsRunning
                && !PortalArrival.IsEntering && !controls.IsLocked && !player.IsCinematicWalking;
            if (ready) break;
            if (Time.realtimeSinceStartup > until) throw new TimeoutException("Portal " + from + "→" + to + " did not restore controls within 20 seconds");
            yield return null;
        }
        if (link.Direction != 0) Require(sawWalk, "Edge portal played its departure walking motion");
        Require(sawArrival == (expectedArrival.Side != 0), "Only edge destinations play arrival walking: " + from + "→" + to);
        Require(expectedArrival.Side != 0 || sawCentralFade, "Central arrival was verified during the live fade: " + from + "→" + to);
        yield return null; yield return null;
        CheckRestored(to, from + "→" + to);
        CheckArrivalPlacement(Flow(), link, player);
        if (!PortalsOnly) yield return CheckInventoryCycle(from + "→" + to);
        Append("PASS live " + from + "→" + to + ": correct map, floor, camera height/bounds, input, inventory, body and arrival cleanup");
    }

    private static void CheckArrivalPlacement(StorySceneFlow flow, StoryWorldNetwork.Link link, PlayerMovement2D player)
    {
        var expected = StoryWorldNetworkChecks.ExpectedArrival(link.From, link.To);
        var map = StoryWorldMap.Discover(flow.gameObject.scene).Single(candidate => candidate.Id == link.To);
        var marker = map.GetMarker(expected.Marker, expected.Side, false);
        var portal = marker != null ? marker.GetComponentInChildren<ScenePortal2D>() : null;
        Require(portal != null && portal.isActiveAndEnabled, "Arrival resolves the requested return portal: " + link.From + "→" + link.To);
        float x = player.transform.position.x, middle = (map.Bounds.x + map.Bounds.y) * .5f;
        Require(Mathf.Abs(x - portal.transform.position.x) <= 4f,
            "Arrival lands beside the requested destination marker: " + link.From + "→" + link.To);
        if (expected.Side == 0)
            Require(Mathf.Abs(x - marker.position.x) < .25f,
                "Central arrival stays at the center marker without edge walk-in: " + link.From + "→" + link.To);
        else
            Require(expected.Side * (x - middle) > 0f && expected.Side * (x - portal.transform.position.x) < .5f,
                "Edge arrival lands inward of the requested left/right exit: " + link.From + "→" + link.To);
    }

    private static void CheckRestored(int id, string label)
    {
        var flow = Flow();
        Require(flow != null && flow.CurrentWorldMapId == id && flow.gameObject.scene.name == StoryWorldNetwork.SceneName(id), label + ": destination scene/map");
        var player = Object.FindFirstObjectByType<PlayerMovement2D>();
        var body = player.GetComponent<Rigidbody2D>();
        var bounds = player.GetComponent<PlayerMapBounds2D>();
        var map = StoryWorldMap.Discover(flow.gameObject.scene).Single(item => item.Id == id);
        var camera = Camera.main;
        var follow = camera != null ? camera.GetComponent<PlayerCameraFollow2D>() : null;
        Require(player.enabled && !player.GetComponent<PlayerControlLock>().IsLocked, label + ": movement/input restored");
        Require(player.GetComponent<InventoryUI>().enabled, label + ": inventory input restored");
        Require(body.simulated && !player.IsCinematicWalking && !PortalArrival.IsEntering, label + ": body/cinematic restored");
        Require(bounds.enabled && bounds.HasHorizontalBounds && (bounds.HorizontalBounds - map.Bounds).sqrMagnitude < .001f, label + ": bounds restored");
        Require(player.transform.position.x >= map.Bounds.x - .1f && player.transform.position.x <= map.Bounds.y + .1f, label + ": player inside destination");
        Require(player.IsGroundedForStory && Mathf.Abs(player.transform.position.y - map.FloorTop) < 5f, label + ": landed on destination floor");
        Require(follow != null && follow.enabled, label + ": destination follow enabled");
        float baselineY = (float)typeof(PlayerCameraFollow2D).GetField("defaultFallingCameraY", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(follow);
        Require(Mathf.Abs(camera.transform.position.y - (baselineY + map.VerticalOffset)) < .15f, label + ": camera follows destination height");
        Require(Mathf.Abs(player.transform.position.x - body.position.x) < .1f, label + ": body/transform agree");
        CheckPortalVisibility(flow, id, true, label);
    }

    private static void CheckPortalVisibility(StorySceneFlow flow, int id, bool network, string label)
    {
        var scene = flow.gameObject.scene;
        var maps = StoryWorldMap.Discover(scene);
        var selected = maps.Single(map => map.Id == id);
        var links = StoryWorldNetwork.Links.Where(link => network && link.From == id).ToArray();
        Require(maps.Select(map => map.Lights).Distinct().Count() == maps.Count, label + ": light groups have one map owner each");
        var markerOwners = new Dictionary<Transform, int>();
        foreach (var map in maps)
            foreach (var marker in map.GetPortalMarkers())
            {
                Require(!markerOwners.ContainsKey(marker), label + ": a portal marker cannot be shared across maps");
                markerOwners.Add(marker, map.Id);
            }
        var visibleMarkers = new HashSet<Transform>();
        foreach (var map in maps)
        {
            bool active = map.Id == id;
            Require(map.Root.gameObject.activeSelf == active && map.Root.gameObject.activeInHierarchy == active,
                label + ": only current map root is active (map " + map.Id + ")");
            Require(map.Lights != null && map.Lights.gameObject.activeSelf == active && map.Lights.gameObject.activeInHierarchy == active,
                label + ": only current map light group is active (map " + map.Id + ")");
            foreach (var marker in map.GetPortalMarkers())
            {
                bool visible = active && links.Any(link => link.Marker == marker.name);
                Require(marker.gameObject.activeSelf == visible && marker.gameObject.activeInHierarchy == visible,
                    label + ": portal marker visibility is scoped to unlocked routes (map " + map.Id + ", " + marker.name + ")");
                if (visible) visibleMarkers.Add(marker);
            }
        }
        Require(visibleMarkers.Count == links.Length, label + ": visible marker count matches current map routes");
        var portals = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<ScenePortal2D>(true)).ToArray();
        var activePortals = portals.Where(portal => portal.isActiveAndEnabled).ToArray();
        Require(activePortals.Length == links.Length && activePortals.All(portal => portal.IsNetworkPortal
            && visibleMarkers.Any(marker => portal.transform.IsChildOf(marker))),
            label + ": only current map route triggers are active");
        var player = Object.FindFirstObjectByType<PlayerMovement2D>();
        Require(portals.Where(portal => !portal.isActiveAndEnabled).All(portal => !portal.ContainsPlayer(player.gameObject)),
            label + ": hidden portals cannot contain the player");
        if (!network)
        {
            var environment = selected.Lights.GetComponentsInChildren<Light2D>(true)
                .Where(light => !light.GetComponentsInParent<Transform>(true).Any(StoryWorldMap.IsPortalMarker));
            Require(environment.Any(light => light.isActiveAndEnabled), label + ": opening map environment lighting remains enabled");
        }
        var tutorials = Object.FindObjectsByType<ControlTutorialUI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var tutorial in tutorials)
        {
            var target = ReadPrivate<GameObject>(tutorial, "portal");
            if (target == null) continue;
            bool current = activePortals.Any(portal => portal.gameObject == target);
            Require(current || (!tutorial.IsPortalHintVisible && (tutorial.PresentationRoot == null || !tutorial.PresentationRoot.activeInHierarchy)),
                label + ": no previous-map or hidden-portal hint survives");
        }
        foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(canvas => canvas.name == "Control Tutorial"))
            Require(tutorials.Any(tutorial => tutorial.PresentationRoot == canvas.gameObject), label + ": no orphan control tutorial canvas survives");
    }

    private static IEnumerator CheckInventoryCycle(string label)
    {
        var player = Object.FindFirstObjectByType<PlayerMovement2D>();
        var ui = player.GetComponent<InventoryUI>();
        CheckInventoryCanvas(ui, false, label + " before open");
        Canvas originalCanvas = ui.SceneCanvas;
        var controls = player.GetComponent<PlayerControlLock>();
        Require(!controls.IsLocked && player.enabled, label + ": gameplay initially available");
        EnsureValidationPointer();
        yield return null;
        CheckInputModule(label + " before HUD/open");
        var shortcuts = Object.FindObjectsByType<Button>(FindObjectsSortMode.None)
            .Where(button => button.isActiveAndEnabled && (button.name == "Inventory_Icon" || button.name == "Inventory Icon")).ToArray();
        Require(shortcuts.Length == 1, label + ": exactly one active HUD inventory icon has a Button (found " + shortcuts.Length + ")");
        yield return ClickThroughInput(shortcuts[0], label + " HUD inventory icon");
        Require(ui.IsOpen && ui.Window.activeInHierarchy && controls.IsLocked,
            label + ": real HUD mouse click opens the bound window and holds input");
        yield return WaitFor(() => ui != null && !ui.IsOpening, 4f, label + " inventory entrance completes");
        CheckInventoryCanvas(ui, true, label + " open");
        Require(ui.SceneCanvas == originalCanvas, label + ": opening uses the original canvas");
        var filters = ReadPrivate<Button[]>(ui, "filterButtons");
        int beforeFilter = Convert.ToInt32(ReadPrivate<object>(ui, "currentFilter"));
        int targetFilter = beforeFilter == 1 ? 2 : 1; // Authored tabs: Misc=1, Consumable=2.
        Require(filters != null && filters.Length >= 2, label + ": authored category buttons exist");
        yield return ClickThroughInput(filters[targetFilter - 1], label + " category filter");
        Require(Convert.ToInt32(ReadPrivate<object>(ui, "currentFilter")) == targetFilter,
            label + ": pointer press/release actually changes the selected category");
        yield return ClickThroughInput(ReadPrivate<Button>(ui, "closeButton"), label + " inventory close");
        yield return WaitFor(() => !ui.IsOpen, 4f, label + " close-button animation completes");
        CheckInventoryCanvas(ui, false, label + " after close");
        Require(!controls.IsLocked && player.enabled && ui.enabled, label + ": closing restores movement and inventory input");
        Append("PASS inventory " + label + ": one designed canvas, no legacy canvas, all 35 bound slots, closed on arrival, live HUD/filter/close mouse clicks and controls restored; name=" + ui.SceneCanvas.name);
    }

    private static void CheckInventoryCanvas(InventoryUI ui, bool open, string label)
    {
        Require(ui != null && ui.isActiveAndEnabled, label + ": live inventory owner exists");
        Require(ReadPrivate<bool>(ui, "ready") && ReadPrivate<bool>(ui, "usesDesignedCanvas"), label + ": designed binding completed");
        Require(ui.SceneCanvas != null && ui.Window != null && IsDesignedInventoryCanvas(ui.SceneCanvas), label + ": bound authored canvas is recognized structurally");
        var canvases = Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(canvas => canvas.gameObject.scene.IsValid() && canvas.gameObject.scene.isLoaded).ToArray();
        Require(!canvases.Any(canvas => canvas.name.TrimStart('/').Trim() == "Inventory Canvas"), label + ": no legacy Inventory Canvas, including inactive roots");
        Canvas[] designed = canvases.Where(IsDesignedInventoryCanvas).ToArray();
        Require(designed.Length == 1 && designed[0] == ui.SceneCanvas,
            label + ": exactly one designed canvas and it belongs to the persistent UI (found " + string.Join(", ", designed.Select(canvas => canvas.name + "@" + canvas.gameObject.scene.name)) + ")");
        var owners = Object.FindObjectsByType<InventoryUI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        Require(owners.Length == 1 && owners[0] == ui, label + ": no duplicate InventoryUI owner survives");
        var slots = ReadPrivate<InventorySlotUI[]>(ui, "slots");
        Require(slots != null && slots.Length == 35 && slots.Distinct().Count() == 35, label + ": 35 unique authored slots");
        for (int i = 0; i < slots.Length; i++)
        {
            var slot = slots[i];
            Require(slot != null && slot.transform.IsChildOf(ui.Window.transform), label + ": slot " + i + " belongs to the actual window");
            Require(ReadPrivate<InventoryUI>(slot, "owner") == ui && ReadPrivate<int>(slot, "index") == i,
                label + ": slot " + i + " is bound to the persistent controller");
            Require(ReadPrivate<UnityEngine.UI.Image>(slot, "icon") != null && ReadPrivate<TMPro.TMP_Text>(slot, "amount") != null,
                label + ": slot " + i + " image/amount references survive scene travel");
        }
        Require(ui.IsOpen == open && ui.Window.activeSelf == open && ui.Window.activeInHierarchy == open,
            label + ": window visibility matches explicit open state");
        if (open) Require(ui.SceneCanvas.enabled && ui.SceneCanvas.gameObject.activeInHierarchy, label + ": opened canvas is renderable");
        else
        {
            var dimmer = ReadPrivate<UnityEngine.UI.Image>(ui, "inventoryDimmer");
            Require(dimmer == null || !dimmer.gameObject.activeInHierarchy, label + ": closed inventory cannot leave a screen-covering dimmer");
        }
    }

    private static IEnumerator CheckDuplicateSaveRig()
    {
        var player = Object.FindFirstObjectByType<PlayerMovement2D>();
        var ui = player.GetComponent<InventoryUI>();
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Player/SavePlayerRig.prefab");
        Require(prefab != null, "Saved-player rig prefab exists");
        Require(!prefab.GetComponentsInChildren<Canvas>(true).Any(canvas => canvas.name.TrimStart('/').Trim() == "Inventory Canvas"),
            "Saved-player rig asset contains no legacy inventory canvas");
        Canvas originalCanvas = ui.SceneCanvas;
        GameObject originalWindow = ui.Window;
        ui.OpenInventory();
        yield return WaitFor(() => !ui.IsOpening, 4f, "inventory opens before duplicate rig test");
        CheckInventoryCanvas(ui, true, "before duplicate rig");
        GameObject duplicate = null;
        try
        {
            // Instantiate the real Continue rig while an authoritative persistent player already exists.
            // The production duplicate-rejection path must dispose its complete root, including UI siblings.
            duplicate = Object.Instantiate(prefab);
            yield return null; yield return null;
            Require(duplicate == null, "Duplicate SavePlayerRig root and its UI siblings were destroyed");
            Require(player != null && ui != null && ui.SceneCanvas == originalCanvas && ui.Window == originalWindow,
                "Duplicate rig leaves the original player, UI controller and canvas references intact");
            var players = Object.FindObjectsByType<PersistentPlayer2D>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Require(players.Length == 1 && players[0] == player.GetComponent<PersistentPlayer2D>(), "Only the original persistent player survives duplicate instantiation");
            CheckInventoryCanvas(ui, true, "after duplicate rig");
            Require(player.GetComponent<PlayerControlLock>().IsLocked, "Duplicate cleanup cannot release the original open inventory's lock");
            yield return ClickThroughInput(ReadPrivate<Button>(ui, "closeButton"), "close after duplicate SavePlayerRig");
            yield return WaitFor(() => !ui.IsOpen, 4f, "close after duplicate rig animation completes");
            CheckInventoryCanvas(ui, false, "duplicate test closed");
            Require(!player.GetComponent<PlayerControlLock>().IsLocked && player.enabled, "Original inventory still closes and restores control after duplicate cleanup");
            Append("PASS duplicate SavePlayerRig: no orphan rig/UI, original open inventory and 35 bindings preserved, original controls restored on close");
        }
        finally { if (duplicate != null) Object.Destroy(duplicate); }
    }

    private static void EnsureValidationPointer()
    {
        if (validationMouse != null && validationMouse.added) return;
        originalInputSettings = InputSystem.settings;
        originalInputSettingsJson = JsonUtility.ToJson(originalInputSettings);
        originalInputSettingsDirty = EditorUtility.IsDirty(originalInputSettings);
        originalInputSettingsFlags = originalInputSettings.hideFlags;
        validationInputSettings = Object.Instantiate(originalInputSettings);
        validationInputSettings.name = "WorldNetworkValidationInputSettings";
        validationInputSettings.hideFlags = HideFlags.HideAndDontSave;
        validationInputSettings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        validationInputSettings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        // InputManager destroys replaced HideAndDontSave defaults; preserve the original until restoration.
        if (originalInputSettings.hideFlags == HideFlags.HideAndDontSave)
            originalInputSettings.hideFlags = HideFlags.DontSave;
        InputSystem.settings = validationInputSettings;
        Append("INPUT FIXTURE temporary settings clone; original=" + AssetDatabase.GetAssetPath(originalInputSettings)
            + " background=" + originalInputSettings.backgroundBehavior + " routing=" + originalInputSettings.editorInputBehaviorInPlayMode
            + " clone=AllDeviceInputAlwaysGoesToGameView/IgnoreFocus; original asset untouched");
        dynamicPointerFeeds = fixedPointerFeeds = editorPointerUpdates = 0; lastGameInputState = "none"; lastGameMousePressed = false;
        previousMouse = Mouse.current;
        validationMouse = InputSystem.AddDevice<Mouse>("WorldNetworkValidationMouse");
        pointerPosition = new Vector2(-1000f, -1000f);
        pointerPressed = false;
        InputSystem.onBeforeUpdate -= FeedValidationPointer;
        InputSystem.onBeforeUpdate += FeedValidationPointer;
        InputSystem.onAfterUpdate -= CaptureValidationPointerState;
        InputSystem.onAfterUpdate += CaptureValidationPointerState;
    }
    private static void FeedValidationPointer()
    {
        if (validationMouse == null || !validationMouse.added) return;
        var update = InputState.currentUpdateType;
        if (update == InputUpdateType.Editor) { editorPointerUpdates++; return; }
        if (update != InputUpdateType.Dynamic && update != InputUpdateType.Fixed) return;
        if (update == InputUpdateType.Dynamic) dynamicPointerFeeds++; else fixedPointerFeeds++;
        validationMouse.MakeCurrent();
        InputSystem.QueueStateEvent(validationMouse, new MouseState { position = pointerPosition, buttons = (ushort)(pointerPressed ? 1 : 0) });
    }
    private static void ReleaseValidationPointer()
    {
        InputSystem.onBeforeUpdate -= FeedValidationPointer;
        InputSystem.onAfterUpdate -= CaptureValidationPointerState;
        if (validationMouse != null && validationMouse.added) InputSystem.RemoveDevice(validationMouse);
        validationMouse = null; pointerPressed = false;
        if (previousMouse != null && previousMouse.added) previousMouse.MakeCurrent();
        previousMouse = null;
        if (originalInputSettings != null)
        {
            InputSystem.settings = originalInputSettings;
            originalInputSettings.hideFlags = originalInputSettingsFlags;
            bool unchanged = JsonUtility.ToJson(originalInputSettings) == originalInputSettingsJson
                && EditorUtility.IsDirty(originalInputSettings) == originalInputSettingsDirty;
            Append((unchanged ? "PASS" : "FAIL") + " original InputSettings reference/content/dirty flag restored after temporary input fixture");
            if (!unchanged) SessionState.SetBool(Key + ".passed", false);
        }
        if (validationInputSettings != null) Object.Destroy(validationInputSettings);
        originalInputSettings = validationInputSettings = null;
    }
    private static void CaptureValidationPointerState()
    {
        if (validationMouse == null || !validationMouse.added) return;
        var update = InputState.currentUpdateType;
        if (update != InputUpdateType.Dynamic && update != InputUpdateType.Fixed) return;
        var module = EventSystem.current != null ? EventSystem.current.currentInputModule as InputSystemUIInputModule : null;
        lastGameMousePressed = validationMouse.leftButton.isPressed;
        lastGameInputState = "type=" + update + " frame=" + Time.frameCount + " mouseEnabled=" + validationMouse.enabled
            + " background=" + validationMouse.canRunInBackground + " mousePressed=" + lastGameMousePressed
            + " mousePos=" + validationMouse.position.ReadValue()
            + " clickAction=" + (module?.leftClick?.action != null ? module.leftClick.action.ReadValue<float>().ToString() : "missing")
            + " clickPhase=" + (module?.leftClick?.action != null ? module.leftClick.action.phase.ToString() : "missing")
            + " pointAction=" + (module?.point?.action != null ? module.point.action.ReadValue<Vector2>().ToString() : "missing")
            + " activeControl=" + (module?.leftClick?.action?.activeControl != null ? module.leftClick.action.activeControl.path : "none");
    }
    private static void AppendPointerState(string label) => Append("INPUT STATE " + label + " editorReaderType=" + InputState.currentUpdateType
        + " feeds=" + dynamicPointerFeeds + "D/" + fixedPointerFeeds + "F/" + editorPointerUpdates + "E lastPlayerUpdate=" + lastGameInputState);

    private static void CheckInputModule(string label)
    {
        AppendInputContext(label);
        var events = EventSystem.current;
        Require(events != null && events.isActiveAndEnabled, label + ": active EventSystem exists before inventory is opened");
        var module = events.currentInputModule as InputSystemUIInputModule;
        Require(module != null && module.isActiveAndEnabled,
            label + ": currentInputModule must be an active InputSystemUIInputModule, not null after scene travel");
        Require(module.point != null && module.point.action != null && module.point.action.enabled
            && module.leftClick != null && module.leftClick.action != null && module.leftClick.action.enabled,
            label + ": pointer-position and mouse-click actions are bound and enabled");
    }
    private static IEnumerator ClickThroughInput(Button button, string label)
    {
        Require(button != null && button.isActiveAndEnabled && button.IsInteractable(), label + ": button is interactable");
        CheckInputModule(label);
        EnsureValidationPointer();
        Canvas.ForceUpdateCanvases();
        var rect = button.targetGraphic != null ? button.targetGraphic.rectTransform : button.transform as RectTransform;
        var canvas = button.GetComponentInParent<Canvas>();
        Camera eventCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        Vector2 point = RectTransformUtility.WorldToScreenPoint(eventCamera, rect.TransformPoint(rect.rect.center));
        Require(point.x >= 0f && point.x <= Screen.width && point.y >= 0f && point.y <= Screen.height,
            label + ": button center is inside the game viewport at " + point);
        pointerPosition = point; pointerPressed = false;
        yield return null; yield return null;
        var events = EventSystem.current;
        var data = new PointerEventData(events) { position = point, button = PointerEventData.InputButton.Left };
        var hits = new List<RaycastResult>();
        events.RaycastAll(data, hits);
        var target = hits.Count != 0 ? ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject) : null;
        Append("POINTER " + label + " position=" + point + " top=" + (hits.Count != 0 ? hits[0].gameObject.name : "none")
            + " clickTarget=" + (target != null ? target.name : "none") + " mouse=" + (Mouse.current != null ? Mouse.current.name : "none"));
        Require(target == button.gameObject, label + ": EventSystem raycast reaches the intended button without an overlay intercepting it");
        // Observe production event delivery without invoking the button or dispatching UI events.
        int observedClicks = 0;
        UnityEngine.Events.UnityAction clicked = () => { observedClicks++; Append("OBSERVED onClick " + label + " frame=" + Time.frameCount); };
        var module = events.currentInputModule as InputSystemUIInputModule;
        var clickAction = module.leftClick.action;
        Action<InputAction.CallbackContext> actionObserved = context =>
        {
            if (context.control?.device == validationMouse)
                Append("OBSERVED mouse action " + label + " phase=" + context.phase + " value=" + context.ReadValue<float>()
                    + " update=" + InputState.currentUpdateType + " frame=" + Time.frameCount);
        };
        button.onClick.AddListener(clicked);
        clickAction.performed += actionObserved;
        clickAction.canceled += actionObserved;
        try
        {
            AppendPointerState(label + " before press");
            pointerPressed = true;
            yield return null; yield return null;
            AppendPointerState(label + " pressed");
            Require(lastGameMousePressed, label + ": mouse press reached a player input update");
            pointerPressed = false;
            yield return null; yield return null;
            AppendPointerState(label + " released");
            Require(!lastGameMousePressed, label + ": mouse release reached a player input update");
            Require(observedClicks == 1, label + ": exactly one actual Button.onClick was delivered by EventSystem (observed " + observedClicks + ")");
        }
        finally
        {
            pointerPressed = false;
            if (button != null) button.onClick.RemoveListener(clicked);
            clickAction.performed -= actionObserved;
            clickAction.canceled -= actionObserved;
        }
    }
    private static void AppendInputContext(string label)
    {
        var current = EventSystem.current;
        Append("INPUT " + label + " current=" + (current != null ? current.name + "@" + current.gameObject.scene.name : "none")
            + " currentInputModule=" + (current != null && current.currentInputModule != null ? current.currentInputModule.GetType().Name : "null")
            + " eventFocus=" + (current != null && current.isFocused) + " applicationFocus=" + Application.isFocused);
        foreach (var events in Object.FindObjectsByType<EventSystem>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            Append("  EventSystem " + events.name + " scene=" + events.gameObject.scene.name + " active=" + events.isActiveAndEnabled
                + " modules=" + string.Join(",", events.GetComponents<BaseInputModule>().Select(module => module.GetType().Name + ":" + module.isActiveAndEnabled)));
    }

    private static bool IsDesignedInventoryCanvas(Canvas canvas)
    {
        var method = typeof(InventoryCanvasAdapter).GetMethod("IsDesignedCanvas", BindingFlags.Public | BindingFlags.Static);
        Require(method != null, "InventoryCanvasAdapter.IsDesignedCanvas is available for structure-based detection");
        return canvas != null && (bool)method.Invoke(null, new object[] { canvas });
    }
    private static T ReadPrivate<T>(object target, string field)
    {
        var member = target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic);
        Require(member != null, target.GetType().Name + "." + field + " exists");
        return (T)member.GetValue(target);
    }

    private static StorySceneFlow Flow() => Object.FindObjectsByType<StorySceneFlow>(FindObjectsSortMode.None)
        .FirstOrDefault(flow => flow.gameObject.scene == SceneManager.GetActiveScene());
    private static IEnumerator WaitFor(Func<bool> done, float seconds, string label)
    {
        float until = Time.realtimeSinceStartup + seconds;
        float nextDiagnostic = Time.realtimeSinceStartup;
        while (!done())
        {
            if (Time.realtimeSinceStartup >= nextDiagnostic) { AppendSnapshot("waiting: " + label); nextDiagnostic = Time.realtimeSinceStartup + 5f; }
            if (Time.realtimeSinceStartup > until) throw new TimeoutException(label);
            yield return null;
        }
    }
    private static void OnLog(string message, string stack, LogType type)
    {
        if (!Active || finishing) return;
        if (type == LogType.Exception || type == LogType.Assert || type == LogType.Error)
        {
            Append("RUNTIME " + type + ": " + message + "\n" + stack);
            runtimeError = message + "\n" + stack;
        }
    }
    private static void Finish(Exception error)
    {
        if (finishing) return;
        finishing = true;
        while (routines.Count != 0) { try { (routines.Pop() as IDisposable)?.Dispose(); } catch { } }
        if (error != null) { AppendSnapshot("failure"); Append("FAIL " + error); }
        SessionState.SetBool(Key + ".passed", error == null);
        SessionState.SetBool(Key + ".restore", true);
        SessionState.SetBool(Key, false);
        SceneManager.sceneLoaded -= PrepareScene;
        Application.logMessageReceived -= OnLog;
        ReleaseValidationPointer();
        Append("Leaving Play mode; checking restoration next.");
        if (EditorApplication.isPlaying) EditorApplication.ExitPlaymode();
    }
    private static void AppendSnapshot(string label)
    {
        try
        {
            string Field(object target, string name) => target == null ? "null" :
                Convert.ToString(target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(target)) ?? "null";
            string Static(string name) => Convert.ToString(typeof(StorySceneFlow).GetField(name, BindingFlags.Static | BindingFlags.NonPublic)?.GetValue(null)) ?? "null";
            Append("STATE " + label + " frame=" + Time.frameCount + " time=" + Time.realtimeSinceStartup + " scale=" + Time.timeScale
                + " active=" + SceneManager.GetActiveScene().path + " prepared=" + SessionState.GetBool(Key + ".prepared", false)
                + " fade=" + SceneFadeTransition.IsRunning + " restart=" + StorySceneFlow.RestartAtCombat
                + " replay=" + Static("replayOpeningStory") + " garbageMotion=" + StorySceneFlow.GarbageArrivalOwnsMotion);
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene scene = SceneManager.GetSceneAt(i);
                Append("  scene " + scene.name + " path=" + scene.path + " loaded=" + scene.isLoaded + " roots=" + scene.rootCount);
            }
            AppendInputContext(label);
            var flows = Object.FindObjectsByType<StorySceneFlow>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            Append("  flows=" + flows.Length);
            foreach (var flow in flows)
                Append("  flow id=" + flow.GetInstanceID() + " scene=" + flow.gameObject.scene.path + " active=" + flow.gameObject.activeInHierarchy
                    + " enabled=" + flow.enabled + " world=" + flow.CurrentWorldMapId + " ready=" + Field(flow, "ready")
                    + " busy=" + Field(flow, "busy") + " player=" + Field(flow, "player") + " portals=" + Field(flow, "worldPortalsCreated"));
            foreach (var ui in Object.FindObjectsByType<InventoryUI>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var slots = typeof(InventoryUI).GetField("slots", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(ui) as InventorySlotUI[];
                Append("  inventory owner=" + ui.GetInstanceID() + " active=" + ui.gameObject.activeInHierarchy + " enabled=" + ui.enabled
                    + " ready=" + Field(ui, "ready") + " designed=" + Field(ui, "usesDesignedCanvas") + " slots=" + (slots?.Length ?? 0)
                    + " canvas=" + (ui.SceneCanvas != null ? ui.SceneCanvas.name + "#" + ui.SceneCanvas.GetInstanceID() : "null")
                    + " window=" + (ui.Window != null ? ui.Window.name + "/active=" + ui.Window.activeInHierarchy : "null") + " open=" + ui.IsOpen);
            }
            foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(canvas => canvas.name.IndexOf("Inventory", StringComparison.OrdinalIgnoreCase) >= 0))
                Append("  inventory canvas=" + canvas.name + " id=" + canvas.GetInstanceID() + " scene=" + canvas.gameObject.scene.name
                    + " activeSelf=" + canvas.gameObject.activeSelf + " active=" + canvas.gameObject.activeInHierarchy + " enabled=" + canvas.enabled);
            foreach (var player in Object.FindObjectsByType<PlayerMovement2D>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                var bridge = player.GetComponent<HideOutPlayerBridge>();
                var state = bridge != null ? bridge.State : null;
                var body = player.GetComponent<Rigidbody2D>();
                var controls = player.GetComponent<PlayerControlLock>();
                Append("  player " + player.name + " id=" + player.GetInstanceID() + " scene=" + player.gameObject.scene.name
                    + " active=" + player.gameObject.activeInHierarchy + " enabled=" + player.enabled + " position=" + player.transform.position
                    + " body=" + (body != null && body.simulated) + " lock=" + (controls != null && controls.IsLocked)
                    + " bridge=" + (bridge != null) + " initialized=" + (bridge != null && bridge.Initialized)
                    + " flags=" + (state == null ? "null" : state.baseTutorialComplete + "/" + state.baseFirstTreatmentComplete + "/" + state.baseTreatmentDialogueComplete)
                    + " unlocked=" + StoryWorldNetwork.IsUnlocked(state));
            }
        }
        catch (Exception error) { Append("DIAGNOSTIC FAILED " + error.Message); }
    }
    private static string[] SceneSignature() => Enumerable.Range(0, SceneManager.sceneCount).Select(i => SceneManager.GetSceneAt(i))
        .Select(scene => scene.path + "|" + scene.isLoaded + "|" + (scene == SceneManager.GetActiveScene()) + "|" + scene.isDirty).ToArray();
    private static IEnumerable<Entry> CaptureFiles(IEnumerable<string> scenes)
    {
        var paths = new HashSet<string>(scenes.Concat(new[] { "Assets/Scenes/Main/Forest.unity", "Assets/Scenes/Main/Market.unity", "Assets/Player/SavePlayerRig.prefab", "Assets/Player/SavePlayerRig.prefab.meta" }));
        string inputSettingsPath = AssetDatabase.GetAssetPath(InputSystem.settings);
        if (!string.IsNullOrEmpty(inputSettingsPath)) paths.Add(inputSettingsPath);
        string production = Path.Combine(Application.persistentDataPath, "HideOutPrototype");
        if (Directory.Exists(production)) foreach (string path in Directory.GetFiles(production, "*", SearchOption.AllDirectories)) paths.Add(path);
        foreach (string path in paths) yield return new Entry { path = path, hash = Hash(path) };
    }
    private static string Hash(string path)
    {
        if (!File.Exists(path)) return "missing";
        using var sha = SHA256.Create();
        using var stream = File.OpenRead(path);
        return Convert.ToBase64String(sha.ComputeHash(stream));
    }
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void Append(string message) => File.AppendAllText(Result, message + "\n");
}
#endif
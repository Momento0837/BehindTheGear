#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using BehindTheGear.HideOut;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>Opt-in checks of saved map geometry, route gates and save compatibility in disposable preview scenes.</summary>
[InitializeOnLoad]
public static class StoryWorldNetworkChecks
{
    private const string Folder = "Logs/Validation/StoryWorldNetwork";
    private static readonly string[] ScenePaths =
    {
        "Assets/Scenes/Main/Forest.unity", "Assets/Scenes/Main/Market.unity"
    };
    private static bool running;

    static StoryWorldNetworkChecks() => EditorApplication.update += Poll;

    private static void Poll()
    {
        if (running || EditorApplication.isCompiling || EditorApplication.isUpdating
            || EditorApplication.isPlayingOrWillChangePlaymode || !File.Exists(Folder + "/request")) return;
        File.Delete(Folder + "/request");
        Run();
    }

    [MenuItem("Tools/Checks/Post Clinic World Network")]
    public static void Run()
    {
        if (running || EditorApplication.isCompiling || EditorApplication.isUpdating
            || EditorApplication.isPlayingOrWillChangePlaymode) return;
        running = true;
        Directory.CreateDirectory(Folder);
        var report = new StringBuilder("Unity " + Application.unityVersion + "\n");
        var scenes = Enumerable.Range(0, SceneManager.sceneCount)
            .Select(i => new SceneSnapshot(SceneManager.GetSceneAt(i))).ToArray();
        int activeHandle = SceneManager.GetActiveScene().handle;
        var previews = new List<Scene>();
        var files = new Dictionary<string, string>();
        Exception failure = null;
        try
        {
            // Geometry comes from the saved assets; never save, replace or reload the user's open scene.
            var dependencies = AssetDatabase.GetDependencies(ScenePaths, true)
                .Where(path => path.EndsWith(".unity", StringComparison.OrdinalIgnoreCase)
                    || path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)
                    || path.EndsWith(".asset", StringComparison.OrdinalIgnoreCase));
            foreach (string path in dependencies.Concat(ScenePaths).Distinct())
            {
                RememberFile(path, files);
                RememberFile(path + ".meta", files);
            }
            CheckGraphAndGates(report);
            CheckSaveRoundTrip(report);
            var maps = new Dictionary<int, StoryWorldMap>();
            foreach (string path in ScenePaths)
            {
                Scene preview = EditorSceneManager.OpenPreviewScene(path);
                previews.Add(preview);
                Require(preview.IsValid() && preview.isLoaded && EditorSceneManager.IsPreviewScene(preview),
                    "Isolated preview failed: " + path);
                var found = StoryWorldMap.Discover(preview);
                int[] expected = path.Contains("Forest") ? new[] { 1, 4, 6, 7 } : new[] { 2, 3, 5 };
                Require(found.Select(map => map.Id).OrderBy(id => id).SequenceEqual(expected),
                    "Authored maps match the scene: " + path + "; actual=" + string.Join(",", found.Select(map => map.Id)));
                foreach (var map in found)
                {
                    Require(!maps.ContainsKey(map.Id), "Map IDs are unique: " + map.Id);
                    maps.Add(map.Id, map);
                    CheckMapFloor(map, report);
                }
            }
            Require(maps.Count == 7, "All seven maps discovered");
            CheckHeightOffsets(maps, report);
            CheckMarkers(maps, report);
            CheckDeathRestartGate(previews[0], report);
        }
        catch (Exception error)
        {
            failure = error;
            report.AppendLine("FAIL " + error);
        }
        finally
        {
            foreach (var preview in previews)
            {
                try { if (preview.IsValid()) EditorSceneManager.ClosePreviewScene(preview); }
                catch (Exception error) { failure = failure ?? error; report.AppendLine("FAIL preview cleanup: " + error); }
            }
            try
            {
                Require(SceneManager.GetActiveScene().handle == activeHandle, "User active scene handle is unchanged");
                Require(SceneManager.sceneCount == scenes.Length, "User open scene count is unchanged");
                foreach (var scene in scenes) scene.Verify();
                foreach (var pair in files) Require(Hash(pair.Key) == pair.Value, "Authored file changed: " + pair.Key);
                report.AppendLine("PASS original scene handles, dirty flags, root IDs and transform states unchanged");
                report.AppendLine("PASS " + files.Count + " authored scene/prefab/config files and metadata hashes unchanged");
            }
            catch (Exception error)
            {
                failure = failure ?? error;
                report.AppendLine("FAIL preservation check: " + error);
            }
            report.AppendLine("Scope: actual map APIs, portal factory, ContainsPlayer and early restart gate in saved-scene previews; save validation. No Play mode, dialogue progression, scene saves or asset writes. Live input/transition playback is not exercised.");
            report.AppendLine("RESULT: " + (failure == null ? "PASS" : "FAIL"));
            try { File.WriteAllText(Folder + "/result.txt", report.ToString()); }
            finally { running = false; }
        }
        if (failure == null) Debug.Log("STORY_WORLD_NETWORK_CHECKS_PASS");
        else Debug.LogError("STORY_WORLD_NETWORK_CHECKS_FAIL\n" + failure);
    }

    private static void CheckGraphAndGates(StringBuilder report)
    {
        var expected = new[] { "1>2", "2>3", "3>2", "3>4", "4>3", "3>5", "5>3", "4>5", "5>4", "4>6", "6>4", "5>6", "6>5", "6>7", "7>6" };
        var links = StoryWorldNetwork.Links;
        Require(links.Length == 15 && links.Select(link => link.From + ">" + link.To).OrderBy(s => s)
            .SequenceEqual(expected.OrderBy(s => s)), "All 15 requested directed routes, including the extra 4/5 central connection");
        Require(!links.Any(link => link.From == 2 && link.To == 1), "Garbage cannot return to the first encounter");
        Require(links.Select(link => link.From + ":" + link.Marker).Distinct().Count() == links.Length,
            "Each map source marker has exactly one destination");
        foreach (var link in links)
        {
            Require(link.Direction >= -1 && link.Direction <= 1, "Valid portal direction: " + link.From + ">" + link.To);
            if (link.From == 1) continue;
            var reverse = links.SingleOrDefault(candidate => candidate.From == link.To && candidate.To == link.From);
            Require(reverse != null && reverse.Marker == link.ArrivalMarker && reverse.ArrivalMarker == link.Marker,
                "Reciprocal arrival markers: " + link.From + ">" + link.To);
        }
        var central = links.Single(link => link.From == 4 && link.To == 5);
        var centralReturn = links.Single(link => link.From == 5 && link.To == 4);
        Require(central.Marker == "Portal (2)" && central.ArrivalMarker == "Portal (3)"
            && central.Direction == 0 && centralReturn.Direction == 0, "Forest 4 center and Neighborhood Portal (3) connect in place");
        Require(!StoryWorldNetwork.IsUnlocked(null), "No save never unlocks the graph");
        for (int flags = 0; flags < 8; flags++)
        {
            var state = new HideOutSave
            {
                baseTutorialComplete = (flags & 1) != 0,
                baseFirstTreatmentComplete = (flags & 2) != 0,
                baseTreatmentDialogueComplete = (flags & 4) != 0
            };
            Require(StoryWorldNetwork.IsUnlocked(state) == (flags == 7), "Treatment completion gate flags=" + flags);
            var restored = JsonUtility.FromJson<HideOutSave>(JsonUtility.ToJson(state));
            Require(StoryWorldNetwork.IsUnlocked(restored) == (flags == 7), "Saved treatment gate flags=" + flags);
        }
        report.AppendLine("PASS 15 routes, 2-to-1 forbidden, reciprocal arrival markers, 4 center <-> 5 Portal (3), all eight live and saved tutorial flag combinations");
    }

    private static void CheckSaveRoundTrip(StringBuilder report)
    {
        for (int id = 0; id <= 7; id++)
        {
            string sceneName = id == 0 ? "Forest" : StoryWorldNetwork.SceneName(id);
            var state = new FieldReturnState
            {
                scenePath = "Assets/Scenes/Main/" + sceneName + ".unity",
                position = new Vector3(12.25f, -2.75f, 0), facing = -1,
                hasBounds = true, bounds = new Vector2(-20f, 40f),
                questName = "saved quest", objective = "saved objective", showObjective = true,
                story = new StoryFieldState { chapter = id == 4 ? 1 : id == 5 ? 2 : 0, worldMapId = id }
            };
            state.Validate();
            var copy = JsonUtility.FromJson<FieldReturnState>(JsonUtility.ToJson(state));
            copy.Validate();
            Require(copy.story.worldMapId == id && copy.story.chapter == state.story.chapter
                && copy.position == state.position && copy.facing == state.facing && copy.bounds == state.bounds
                && copy.questName == state.questName && copy.objective == state.objective && copy.showObjective,
                "Field return round trip preserves map, location, facing, bounds and quest: " + id);
        }
        var legacy = JsonUtility.FromJson<StoryFieldState>("{\"chapter\":2,\"marketMap\":false}");
        Require(legacy.worldMapId == 0 && legacy.chapter == 2, "Missing worldMapId preserves legacy story saves");
        foreach (int invalid in new[] { -1, 8 })
        {
            var state = new FieldReturnState
            {
                scenePath = ScenePaths[0], facing = 1,
                story = new StoryFieldState { worldMapId = invalid }
            };
            bool rejected = false;
            try { state.Validate(); } catch (InvalidDataException) { rejected = true; }
            Require(rejected, "Out-of-range saved map rejected: " + invalid);
        }
        report.AppendLine("PASS legacy map 0 and maps 1-7 save JSON round trip; original return location/quest preserved; invalid map IDs rejected");
    }

    private static void CheckMapFloor(StoryWorldMap map, StringBuilder report)
    {
        Require(map.Root != null && map.Root.name == StoryWorldNetwork.MapName(map.Id), "Correct authored map root: " + map.Id);
        Require(map.Lights != null, "Authored light group found: " + map.Id);
        Require(Finite(map.Bounds.x) && Finite(map.Bounds.y) && map.Bounds.y - map.Bounds.x > 5f,
            "Usable map bounds: " + map.Id + " " + map.Bounds);
        map.EnsureFloor();
        float firstTop = map.FloorTop;
        int firstCount = map.Root.gameObject.scene.rootCount;
        map.EnsureFloor();
        Require(Mathf.Abs(map.FloorTop - firstTop) < .001f && map.Root.gameObject.scene.rootCount == firstCount,
            "EnsureFloor is idempotent: " + map.Id);
        Require(Finite(map.FloorTop) && Mathf.Abs(map.FloorTop - (-3.73f + map.VerticalOffset)) < 2.001f,
            "Floor follows the authored map vertical offset: " + map.Id + " top=" + map.FloorTop);
        int ground = LayerMask.NameToLayer("Ground");
        var floors = map.Root.gameObject.scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<Collider2D>(true))
            .Where(collider => collider.enabled && !collider.isTrigger && collider.gameObject.layer == ground)
            .Select(ColliderBounds).Where(bounds => bounds.min.x <= map.Bounds.x + 1f
                && bounds.max.x >= map.Bounds.y - 1f && Mathf.Abs(bounds.max.y - map.FloorTop) < .01f).ToArray();
        Require(floors.Length > 0, "A solid Ground collider covers the map at FloorTop: " + map.Id);
        report.AppendLine("PASS map " + map.Id + " bounds=" + map.Bounds.ToString("F3") + " floorTop="
            + map.FloorTop.ToString("F3") + " verticalOffset=" + map.VerticalOffset.ToString("F3")
            + " lights=" + map.Lights.name + "; floor present and repeat-safe");
    }

    private static void CheckHeightOffsets(Dictionary<int, StoryWorldMap> maps, StringBuilder report)
    {
        foreach (int id in new[] { 6, 7 })
        {
            var map = maps[id];
            Require(Mathf.Abs(map.VerticalOffset - (map.Root.position.y - .6f)) < .001f,
                "Map " + id + " vertical offset uses its own authored root");
            float rootDelta = map.Root.position.y - maps[4].Root.position.y;
            Require(Mathf.Abs((map.VerticalOffset - maps[4].VerticalOffset) - rootDelta) < .001f,
                "Map " + id + " preserves vertical difference from Forest 4");
            report.AppendLine("PASS map " + id + " authored Y=" + map.Root.position.y.ToString("F3")
                + "; delta from Forest 4=" + rootDelta.ToString("F3") + "; own floor/camera offset retained");
        }
    }

    private static void CheckMarkers(Dictionary<int, StoryWorldMap> maps, StringBuilder report)
    {
        var authored = new Dictionary<Transform, Vector3>();
        foreach (var link in StoryWorldNetwork.Links)
        {
            var map = maps[link.From];
            var existing = map.GetMarker(link.Marker, link.Direction, false);
            if (existing != null && !authored.ContainsKey(existing)) authored.Add(existing, existing.position);
            var marker = map.GetMarker(link.Marker, link.Direction, true);
            Require(marker != null && marker.IsChildOf(map.Lights != null ? map.Lights : map.Root),
                "Marker belongs to its map's authored lights: " + link.From + ":" + link.Marker);
            Require(marker == map.GetMarker(link.Marker, link.Direction, true), "Marker generation is repeat-safe: " + link.From + ":" + link.Marker);
        }
        var arrivalOnly = maps[2].GetMarker("Network Arrival From Forest", 1, true);
        Require(arrivalOnly != null && arrivalOnly.GetComponentsInChildren<Light2D>(true).All(light => !light.enabled),
            "One-way arrival has no active return-portal light");
        var portals = StoryWorldNetwork.Links.ToDictionary(link => link,
            link => StorySceneFlow.CreateWorldPortal(maps[link.From], link));
        foreach (var portal in portals.Values) portal.gameObject.SetActive(true);
        Require(arrivalOnly.GetComponentsInChildren<ScenePortal2D>(true).Length == 0,
            "The one-way arrival does not acquire a usable reverse portal");
        foreach (var pair in authored) Require(pair.Key.position == pair.Value, "Authored marker position retained: " + pair.Key.name);

        var actor = EditorUtility.CreateGameObjectWithHideFlags("Network reachability check actor", HideFlags.HideAndDontSave,
            typeof(BoxCollider2D));
        var body = actor.GetComponent<BoxCollider2D>();
        body.size = new Vector2(1f, 2f);
        try
        {
            foreach (var map in maps.Values.OrderBy(map => map.Id))
            {
                // Match the map selector: only the current map and its authored portal lights are active.
                foreach (var candidate in maps.Values)
                {
                    candidate.SetActive(candidate.Id == map.Id);
                    foreach (var link in StoryWorldNetwork.Links.Where(link => link.From == candidate.Id))
                        candidate.GetMarker(link.Marker, link.Direction, false).gameObject.SetActive(candidate.Id == map.Id);
                }
                SceneManager.MoveGameObjectToScene(actor, map.Root.gameObject.scene);
                var links = StoryWorldNetwork.Links.Where(link => link.From == map.Id).ToArray();
                Physics2D.SyncTransforms();
                var traversable = new Bounds(new Vector3((map.Bounds.x + map.Bounds.y) * .5f, map.FloorTop + 1f, 0),
                    new Vector3(map.Bounds.y - map.Bounds.x, 2f, 1f));
                foreach (var link in links)
                {
                    var portal = portals[link];
                    var box = portal.GetComponent<BoxCollider2D>();
                    var marker = map.GetMarker(link.Marker, link.Direction, false);
                    var arrival = maps[link.To].GetMarker(link.ArrivalMarker, 0, false);
                    Require(arrival != null && Finite(arrival.position.x) && Finite(arrival.position.y),
                        "Authored arrival marker resolves: " + link.From + ">" + link.To);
                    Require(box != null && box.isTrigger && OverlapsXY(box.bounds, traversable),
                        "Actual portal trigger intersects the standing player's reachable map: " + map.Id + ":" + link.Marker);
                    Require(Mathf.Abs(box.bounds.size.x - 3.5f) < .01f && Mathf.Abs(box.bounds.size.y - 5.5f) < .01f,
                        "Actual portal collider retains world size despite light parent transforms: " + map.Id + ":" + link.Marker
                        + "; actualBoundsSize=" + box.bounds.size.ToString("F5") + "; localBoxSize=" + box.size.ToString("F5")
                        + "; nodeWorldEuler=" + portal.transform.eulerAngles.ToString("F5") + "; nodeLocalEuler=" + portal.transform.localEulerAngles.ToString("F5")
                        + "; nodeLossyScale=" + portal.transform.lossyScale.ToString("F5")
                        + "; markerWorldEuler=" + marker.eulerAngles.ToString("F5") + "; markerLossyScale=" + marker.lossyScale.ToString("F5")
                        + "; lightGroupWorldEuler=" + map.Lights.eulerAngles.ToString("F5") + "; lightGroupLossyScale=" + map.Lights.lossyScale.ToString("F5"));
                    foreach (float side in new[] { -.5f, .5f })
                    {
                        float x = Mathf.Clamp(box.bounds.center.x + side, map.Bounds.x + body.size.x * .5f,
                            map.Bounds.y - body.size.x * .5f);
                        actor.transform.position = new Vector3(x, map.FloorTop + body.size.y * .5f, 0f);
                        Physics2D.SyncTransforms();
                        Require(body.bounds.min.x >= map.Bounds.x - .01f && body.bounds.max.x <= map.Bounds.y + .01f,
                            "Reachability test player remains within actual map limits");
                        if (!portal.ContainsPlayer(actor))
                        {
                            var interaction = portal.GetComponent<Interactable2D>();
                            report.AppendLine("DIAGNOSTIC portal=" + portal.gameObject.scene.name + "/" + portal.gameObject.scene.handle
                                + " active=" + portal.isActiveAndEnabled + " triggerEnabled=" + box.enabled
                                + " interaction=" + (interaction != null && interaction.isActiveAndEnabled)
                                + " bounds=" + box.bounds.ToString("F5") + " boundsZ=" + box.bounds.center.z.ToString("R") + " sizeZ=" + box.bounds.size.z.ToString("R")
                                + " worldPos=" + portal.transform.position.ToString("F5") + " worldZ=" + portal.transform.position.z.ToString("R"));
                            report.AppendLine("DIAGNOSTIC actor=" + actor.scene.name + "/" + actor.scene.handle
                                + " active=" + actor.activeInHierarchy + " bodyEnabled=" + body.enabled
                                + " bounds=" + body.bounds.ToString("F5") + " boundsZ=" + body.bounds.center.z.ToString("R") + " sizeZ=" + body.bounds.size.z.ToString("R")
                                + " worldPos=" + actor.transform.position.ToString("F5") + " worldZ=" + actor.transform.position.z.ToString("R")
                                + " intersects=" + box.bounds.Intersects(body.bounds));
                            for (Transform parent = portal.transform; parent != null; parent = parent.parent)
                                report.AppendLine("DIAGNOSTIC ancestor=" + parent.name + " self=" + parent.gameObject.activeSelf
                                    + " hierarchy=" + parent.gameObject.activeInHierarchy + " scale=" + parent.lossyScale.ToString("F5"));
                        }
                        Require(portal.ContainsPlayer(actor), "Actual ContainsPlayer accepts grounded approach: "
                            + link.From + ">" + link.To + " side=" + side + " actorX=" + x);
                    }
                    // Sorting depth must never change a 2D interaction decision.
                    actor.transform.position += Vector3.forward * 3.25f;
                    Physics2D.SyncTransforms();
                    Require(portal.ContainsPlayer(actor), "Portal overlap ignores sprite sorting depth: " + link.From + ">" + link.To);
                    float farX = box.bounds.center.x < traversable.center.x ? map.Bounds.y - 1f : map.Bounds.x + 1f;
                    actor.transform.position = new Vector3(farX, map.FloorTop + 1f, 0f);
                    Physics2D.SyncTransforms();
                    Require(!portal.ContainsPlayer(actor), "Actual ContainsPlayer rejects outside the portal: " + link.From + ">" + link.To);
                    report.AppendLine("PASS route " + link.From + ">" + link.To + " " + link.Marker
                        + " authoredLightX=" + marker.position.x.ToString("F3") + " triggerX=" + box.bounds.center.x.ToString("F3")
                        + " -> " + link.ArrivalMarker + " x=" + arrival.position.x.ToString("F3")
                        + "; actual trigger reachable from both sides inside map bounds, sorting depth ignored, distant player rejected");
                }
                for (int i = 0; i < links.Length; i++)
                    for (int j = i + 1; j < links.Length; j++)
                    {
                        var a = portals[links[i]].GetComponent<BoxCollider2D>().bounds;
                        var b = portals[links[j]].GetComponent<BoxCollider2D>().bounds;
                        Require(!OverlapsXY(a, b), "Actual portal trigger volumes overlap on map " + map.Id
                            + ": " + links[i].Marker + " / " + links[j].Marker + "; x=" + a.center.x + "/" + b.center.x);
                    }
                map.SetActive(false);
                foreach (var link in links)
                {
                    actor.transform.position = new Vector3(portals[link].transform.position.x, map.FloorTop + 1f, 0f);
                    Physics2D.SyncTransforms();
                    Require(!portals[link].ContainsPlayer(actor), "Inactive map portal rejects the player at its trigger center: " + map.Id + ":" + link.Marker);
                }
            }
        }
        finally { if (actor != null) UnityEngine.Object.DestroyImmediate(actor); }
        foreach (var pair in authored) Require(pair.Key.position == pair.Value, "Authored light unchanged after portal construction: " + pair.Key.name);
        report.AppendLine("PASS all actual source portal boxes are reachable, disjoint within each map, and inactive outside their map; authored light positions unchanged");
    }

    private static void CheckDeathRestartGate(Scene preview, StringBuilder report)
    {
        var flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic;
        var replay = typeof(StorySceneFlow).GetField("replayOpeningStory", flags);
        var pending = typeof(StorySceneFlow).GetField("pendingWorldTravel", flags);
        Require(replay != null && pending != null, "Network restart state exists");
        object oldReplay = replay.GetValue(null), oldPending = pending.GetValue(null);
        bool oldRestart = StorySceneFlow.RestartAtCombat;
        GameObject host = null;
        try
        {
            host = EditorUtility.CreateGameObjectWithHideFlags("Network restart gate check", HideFlags.HideAndDontSave);
            host.SetActive(false);
            SceneManager.MoveGameObjectToScene(host, preview);
            var flow = host.AddComponent<StorySceneFlow>();
            StorySceneFlow.ResetWorldNetworkSession();
            StorySceneFlow.RestartAtCombat = true;
            Require(!flow.TryActivatePostClinicNetwork(null) && (bool)replay.GetValue(null),
                "Combat restart blocks graph activation before resolving the player");
            StorySceneFlow.RestartAtCombat = false;
            Require(!flow.TryActivatePostClinicNetwork(null) && (bool)replay.GetValue(null),
                "Opening-story replay stays active through subsequent legacy scenes");
            StorySceneFlow.ResetWorldNetworkSession();
            Require(!(bool)replay.GetValue(null) && pending.GetValue(null) == null,
                "Session reset clears replay and pending world travel");
            report.AppendLine("PASS combat restart blocks the unlocked network, legacy replay remains gated, new-session reset clears state");
        }
        finally
        {
            StorySceneFlow.RestartAtCombat = oldRestart;
            replay.SetValue(null, oldReplay);
            pending.SetValue(null, oldPending);
            if (host != null) UnityEngine.Object.DestroyImmediate(host);
        }
        Require(StorySceneFlow.RestartAtCombat == oldRestart && Equals(replay.GetValue(null), oldReplay)
            && ReferenceEquals(pending.GetValue(null), oldPending), "Original restart/travel static state restored");
        report.AppendLine("PASS original restart and pending-travel static values restored");
    }
    private static Bounds ColliderBounds(Collider2D collider)
    {
        if (collider is BoxCollider2D box)
        {
            Vector2 half = box.size * .5f;
            var bounds = new Bounds(box.transform.TransformPoint(box.offset - half), Vector3.zero);
            bounds.Encapsulate(box.transform.TransformPoint(box.offset + half));
            bounds.Encapsulate(box.transform.TransformPoint(box.offset + new Vector2(half.x, -half.y)));
            bounds.Encapsulate(box.transform.TransformPoint(box.offset + new Vector2(-half.x, half.y)));
            return bounds;
        }
        return collider.bounds;
    }

    private static bool OverlapsXY(Bounds a, Bounds b)
        => a.min.x <= b.max.x && a.max.x >= b.min.x && a.min.y <= b.max.y && a.max.y >= b.min.y;
    private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static void RememberFile(string path, Dictionary<string, string> files)
    {
        if (File.Exists(path) && !files.ContainsKey(path)) files.Add(path, Hash(path));
    }
    private static string Hash(string path)
    {
        using (var sha = SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(File.ReadAllBytes(path)));
    }

    private sealed class SceneSnapshot
    {
        private readonly Scene scene;
        private readonly bool dirty;
        private readonly int[] roots;
        private readonly Transform[] transforms;
        private readonly Vector3[] positions, scales;
        private readonly Quaternion[] rotations;
        private readonly bool[] active;
        public SceneSnapshot(Scene scene)
        {
            this.scene = scene;
            dirty = scene.isDirty;
            var objects = scene.GetRootGameObjects();
            roots = objects.Select(root => root.GetInstanceID()).ToArray();
            transforms = objects.SelectMany(root => root.GetComponentsInChildren<Transform>(true)).ToArray();
            positions = transforms.Select(t => t.localPosition).ToArray();
            rotations = transforms.Select(t => t.localRotation).ToArray();
            scales = transforms.Select(t => t.localScale).ToArray();
            active = transforms.Select(t => t.gameObject.activeSelf).ToArray();
        }
        public void Verify()
        {
            Require(scene.IsValid() && scene.isLoaded && scene.isDirty == dirty,
                "Original scene handle/load/dirty changed: " + scene.path);
            Require(scene.GetRootGameObjects().Select(root => root.GetInstanceID()).SequenceEqual(roots),
                "Original scene roots changed: " + scene.path);
            for (int i = 0; i < transforms.Length; i++)
            {
                var t = transforms[i];
                Require(t != null && t.localPosition == positions[i] && t.localRotation == rotations[i]
                    && t.localScale == scales[i] && t.gameObject.activeSelf == active[i],
                    "Original scene transform changed: " + scene.path + " index=" + i);
            }
        }
    }
}
#endif

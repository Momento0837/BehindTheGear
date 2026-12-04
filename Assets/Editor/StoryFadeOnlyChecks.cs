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
public static class StoryFadeOnlyChecks
{
    private const string Folder = "Logs/Validation/StoryFadeOnly";
    private const string Key = "BTG.StoryFadeOnlyChecks";
    private const string PrefabPath = "Assets/Resources/UI/Treatment/SelenaLive2D.prefab";
    private static bool SelenaOnly => SessionState.GetBool(Key + ".selena", false);
    private static string Result => Folder + (SelenaOnly ? "/selena-result.txt" : "/result.txt");
    private static readonly Dictionary<string, Texture2D> alphaTextures = new();
    private static bool Active => SessionState.GetBool(Key, false);
    private static readonly Stack<IEnumerator> routines = new();
    private static bool finishing;
    private static int lastFrame = -1;
    private static double deadline;
    private static string runtimeError, waitStatus;
    private static HideOutSettings settings;
    private static string phase;
    private static bool watchVideos, openingObserved, openingQuestForeground, opaqueChapterArrival;
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;
    private static float originalTimeScale;
    private static bool originalRunInBackground;

    [Serializable] private sealed class Snapshot { public string[] scenes, saves; public Entry[] files; }
    [Serializable] private sealed class Entry { public string path, hash; }

    static StoryFadeOnlyChecks()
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
            bool selenaOnly = File.Exists(Folder + "/selena.request");
            if (!selenaOnly && !File.Exists(Folder + "/play.request")) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Waiting("WAITING: user Play mode is active; no input or playback was changed."); return; }
            var scenes = Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt).ToArray();
            if (scenes.Any(scene => scene.isDirty || string.IsNullOrEmpty(scene.path)))
            { Waiting("WAITING: open editor scenes must be saved and clean; no scene was saved or changed."); return; }
            SessionState.SetBool(Key + ".selena", selenaOnly);
            File.Delete(Folder + (selenaOnly ? "/selena.request" : "/play.request"));
            Begin(scenes);
            return;
        }
        if (!EditorApplication.isPlaying || EditorApplication.isCompiling || EditorApplication.isPaused || finishing) return;
        try
        {
            if (runtimeError != null) throw new InvalidOperationException(runtimeError);
            if (watchVideos) ObservePresentation();
            if (routines.Count == 0)
            {
                originalTimeScale = Time.timeScale;
                originalRunInBackground = Application.runInBackground;
                Application.runInBackground = true;
                deadline = EditorApplication.timeSinceStartup + 120;
                routines.Push(SelenaOnly ? SelenaChecks() : Checks());
            }
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Story fade-only verification exceeded 120 seconds.");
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
        { "Assets/Scenes/Main/Forest.unity", "Assets/Scenes/Main/Market.unity",
            "Assets/Scenes/Controls/ControlSchemeSelectScene.cs", "Assets/Player/Script/GameSoundService.cs",
            "Assets/Scenes/HideOutSystemScene/TreatmentScene/TreatmentPortraitVideo.cs",
            TreatmentRoomScene.ScenePath, PrefabPath, PrefabPath + ".meta", "Assets/Editor/ProjectStartupScene.cs",
            "Assets/!Animation/Selena/Selena_Live2D/TestScene.unity",
            "Assets/!Animation/Selena/Selena_Live2D/Character_Idle.webm.meta",
            "Assets/!Animation/Selena/Selena_Live2D/RT_Character_Idle.renderTexture" };
        if (SelenaOnly)
        {
            foreach (string file in Directory.GetFiles("Assets/!Animation/Selena/Upscale", "*", SearchOption.AllDirectories)) paths.Add(file);
            foreach (string file in Directory.GetFiles("Assets/Resources/Story", "Selena*")) paths.Add(file);
        }
        string[] saves = SaveFiles();
        foreach (string save in saves) paths.Add(save);
        var snapshot = new Snapshot { scenes = SceneSignature(), saves = saves,
            files = paths.Select(path => new Entry { path = path, hash = Hash(path) }).ToArray() };
        SessionState.SetString(Key + ".snapshot", JsonUtility.ToJson(snapshot));
        SessionState.SetString(Key + ".isolation", Path.GetFullPath("Temp/StoryFadeOnlyChecks/" + Guid.NewGuid().ToString("N")));
        SessionState.SetBool(Key + ".restore", false);
        SessionState.SetBool(Key, true);
        settings = null; phase = "setup"; watchVideos = false; openingObserved = openingQuestForeground = opaqueChapterArrival = false; runtimeError = null; finishing = false; lastFrame = -1; routines.Clear();
        File.WriteAllText(Result, "Unity " + Application.unityVersion + "\nRequested story fade-only verification.\n");
        foreach (string image in SelenaOnly ? new[] { "selena-forest-idle.png", "selena-neighborhood-walk.png", "selena-neighborhood-idle.png" } : new[] { "opening-forest.png", "forest4-entry.png" })
            if (File.Exists(Folder + "/" + image)) File.Delete(Folder + "/" + image);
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
            Finish(new OperationCanceledException("Play was stopped before story fade-only verification completed."));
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
            Require(!Directory.Exists(isolated) || Directory.GetFiles(isolated, "*", SearchOption.AllDirectories).Length == 0,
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
        if (scene.name != "Forest" && scene.name != "Market") return;
        try
        {
            if (phase == "market-travel" && scene.name == "Forest")
            {
                var fade = Object.FindFirstObjectByType<SceneFadeTransition>();
                Require(fade != null && SceneFadeTransition.IsRunning && Read<Image>(fade, "fadeImage").color.a >= 1f,
                    "Forest 4 scene activation occurs only below fully opaque black");
                opaqueChapterArrival = true;
            }
            settings ??= AssetDatabase.FindAssets("t:HideOutSettings").Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadAssetAtPath<HideOutSettings>).FirstOrDefault(item => item != null);
            var player = Object.FindFirstObjectByType<PlayerMovement2D>();
            Require(settings != null && player != null, "Authored player and hideout settings exist");
            var bridge = player.GetComponent<HideOutPlayerBridge>() ?? player.gameObject.AddComponent<HideOutPlayerBridge>();
            if (!bridge.Initialized) bridge.InitializeForValidation(settings,
                Path.Combine(SessionState.GetString(Key + ".isolation", ""), "player.json"));
            bridge.State.baseTutorialComplete = bridge.State.baseFirstTreatmentComplete = bridge.State.baseTreatmentDialogueComplete = false;
            typeof(PlayerHealth).GetField("invincibilityEndTime", Flags).SetValue(player.GetComponent<PlayerHealth>(), float.PositiveInfinity);
        }
        catch (Exception error) { runtimeError = "Fixture preparation: " + error; }
    }

    private static void ObservePresentation()
    {
        foreach (var connection in Object.FindObjectsByType<CutsceneVideoSequence>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var video = connection.GetComponent<VideoPlayer>();
            Require(video == null || (!video.isPlaying && !video.isPrepared && (!connection.gameObject.activeInHierarchy || !video.enabled)),
                "Retired story VideoPlayer never prepares, plays or enables: " + connection.name);
            var skip = Read<GameObject>(connection, "skipRoot");
            var screen = Read<GameObject>(connection, "videoRoot");
            Require((skip == null || !skip.activeInHierarchy) && (screen == null || !screen.activeInHierarchy),
                "No movie surface or SPACE countdown is visible");
        }
        if (phase != "opening") return;
        var cover = Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
            .FirstOrDefault(canvas => canvas.name == "Opening Quest Black Screen");
        if (cover == null) return;
        var image = cover.GetComponentInChildren<Image>();
        openingObserved = true;
        if (SceneFadeTransition.IsRunning)
            Require(image != null && image.color.a >= 1f, "Opening quest holds black while incoming scene fade finishes");
        foreach (var hud in Object.FindObjectsByType<InGameQuestHUD>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            var root = Read<GameObject>(hud, "questRoot");
            var foreground = root != null ? root.GetComponent<Canvas>() : null;
            if (foreground == null || !foreground.overrideSorting || foreground.sortingOrder != 32501) continue;
            Require(!SceneFadeTransition.IsRunning, "Opening quest glyphs are revealed after the scene cover clears");
            openingQuestForeground = true;
        }
    }

    private static IEnumerator Checks()
    {
        SaveGameSession.BeginNewGame();
        yield return null;
        phase = "opening";
        watchVideos = true;
        SceneFadeTransition.LoadScene("Forest", .8f);
        yield return WaitFor(() => SceneManager.GetActiveScene().name == "Forest" && openingObserved, 30,
            "First Forest opening black cover appears without a movie");
        yield return WaitFor(() => !SceneFadeTransition.IsRunning && !CutsceneVideoSequence.IsAnyVisible
            && Object.FindFirstObjectByType<PlayerMovement2D>() is PlayerMovement2D p
            && !p.GetComponent<PlayerControlLock>().IsLocked && Object.FindFirstObjectByType<ControlTutorialUI>() != null,
            45, "Opening quest completes and the movement tutorial begins");
        var player = Object.FindFirstObjectByType<PlayerMovement2D>();
        Require(openingQuestForeground && QuestTracker.CurrentQuestName.Contains("추적자"),
            "Opening tracker quest is presented in the foreground");
        Require(Time.timeScale == 1f && player.GetComponent<Rigidbody2D>().simulated,
            "Opening releases time and player physics");
        Require(ControlHintAnimation.TutorialsLoaded, "Opening preloads the existing interaction/movement tutorials");
        Append("PASS first Forest: no video/skip surface; opaque handoff; quest reveal waits for the incoming fade; quest and controls continue");
        ScreenCapture.CaptureScreenshot(Folder + "/opening-forest.png");
        yield return null;
        foreach (var monster in Object.FindObjectsByType<MonsterFollowController>(FindObjectsSortMode.None)) monster.enabled = false;

        phase = "generic";
        var fixture = new GameObject("Fade-only legacy interaction check");
        var video = fixture.AddComponent<VideoPlayer>();
        video.playOnAwake = false;
        var adapter = fixture.AddComponent<CutsceneVideoSequence>();
        adapter.BindPlayer(player.GetComponent<PlayerControlLock>());
        // No clip is assigned: retired video assets must not be prerequisites for this path.
        adapter.PlayFromInteraction();
        Require(adapter.IsPlaying && player.GetComponent<PlayerControlLock>().IsLocked, "Generic legacy connection acquires its input lock");
        bool opaque = false;
        double timeout = EditorApplication.timeSinceStartup + 10;
        while (adapter.IsPlaying)
        {
            var fade = Object.FindFirstObjectByType<SceneFadeTransition>();
            if (fade != null && Read<Image>(fade, "fadeImage").color.a >= 1f) opaque = true;
            Require(EditorApplication.timeSinceStartup < timeout, "Generic fade completes without a video clip");
            yield return null;
        }
        Require(opaque && !player.GetComponent<PlayerControlLock>().IsLocked && Time.timeScale == 1f,
            "Generic fade reaches black and releases all input/time owners");
        Object.Destroy(fixture);
        Append("PASS generic interaction with no VideoClip: black fade in/out, no decoder, input/time restored");

        phase = "market-setup";
        SaveGameSession.StartExpedition("Market");
        yield return WaitFor(() => SceneManager.GetActiveScene().name == "Market" && !SceneFadeTransition.IsRunning
            && Object.FindFirstObjectByType<StorySceneFlow>() is StorySceneFlow f && Read<GameObject>(f, "portal") != null,
            25, "Market story field is ready");
        var flow = Object.FindFirstObjectByType<StorySceneFlow>();
        player = Object.FindFirstObjectByType<PlayerMovement2D>();
        foreach (var bubble in Object.FindObjectsByType<MarketNpcBubble>(FindObjectsInactive.Include, FindObjectsSortMode.None)) bubble.enabled = false;
        typeof(StorySceneFlow).GetField("ready", Flags).SetValue(flow, true);
        typeof(StorySceneFlow).GetField("marketNpcSpoken", Flags).SetValue(flow, true);
        var portal = Read<GameObject>(flow, "portal").GetComponent<ScenePortal2D>();
        portal.gameObject.SetActive(true);
        var body = player.GetComponent<Rigidbody2D>();
        var position = new Vector3(portal.GetComponent<Collider2D>().bounds.center.x, 0f, 0f);
        player.transform.position = position; body.position = position;
        Physics2D.SyncTransforms(); player.SettleOnGround(12f);
        Camera.main?.GetComponent<PlayerCameraFollow2D>()?.CenterStoryEntrance(player.transform.position.x);
        yield return null;
        Require(portal.ContainsPlayer(player.gameObject), "Player stands inside the Market exit trigger");
        phase = "market-travel";
        portal.GetComponent<StoryInteraction2D>().Interact(player.gameObject);
        double until = EditorApplication.timeSinceStartup + 40;
        bool sawMonologue = false;
        while (!opaqueChapterArrival || SceneFadeTransition.IsRunning || player.GetComponent<PlayerControlLock>().IsLocked)
        {
            foreach (var speech in Object.FindObjectsByType<ConversationDialogue>(FindObjectsSortMode.None).Where(d => d.IsPlaying))
            {
                sawMonologue = true;
                typeof(ConversationDialogue).GetMethod("RequestAdvance", Flags).Invoke(speech, null);
            }
            Require(EditorApplication.timeSinceStartup < until, "Market monologue and fade-only Forest 4 arrival complete");
            yield return null;
        }
        yield return null;
        flow = Object.FindFirstObjectByType<StorySceneFlow>();
        Require(sawMonologue && opaqueChapterArrival && SceneManager.GetActiveScene().name == "Forest"
            && Convert.ToInt32(Read<object>(flow, "currentChapter")) == 1,
            "Market monologue leads directly to the Selena Forest 4 chapter");
        Require(Time.timeScale == 1f && body.simulated && player.GetComponent<InventoryUI>().enabled
            && !player.GetComponent<PlayerControlLock>().IsLocked,
            "Forest 4 arrival restores movement, inventory and physics");
        Require(Object.FindObjectsByType<Transform>(FindObjectsSortMode.None).Any(t => t.name.TrimStart('/') == "Selena"),
            "Existing Selena encounter remains connected");
        Require(!Object.FindObjectsByType<ScenePortal2D>(FindObjectsSortMode.None).Any(p => p.isActiveAndEnabled),
            "Pre-clinic Forest 4 portal remains locked");
        Append("PASS actual Market exit: monologue preserved, next scene activates under opaque black, Forest 4/Selena quest continue, input restored");
        ScreenCapture.CaptureScreenshot(Folder + "/forest4-entry.png");
        yield return WaitFor(() => File.Exists(Folder + "/forest4-entry.png"), 8, "Forest 4 screenshot captured");
        Append("Scope: actual first Forest flow, generic no-clip adapter and accepted-Market portal route; acceptance state was arranged in memory. No editor scene or player save was written. Clinic Live2D and main intro source files are hash-protected, not playback-tested here.");
    }

    private static IEnumerator SelenaChecks()
    {
        SaveGameSession.BeginNewGame();
        yield return null;
        var pending = typeof(StorySceneFlow).GetField("pendingArrival", BindingFlags.Static | BindingFlags.NonPublic);
        pending.SetValue(null, Enum.ToObject(pending.FieldType, 1));
        SceneFadeTransition.LoadScene("Forest", .8f);
        yield return WaitFor(() => SceneManager.GetActiveScene().name == "Forest" && !SceneFadeTransition.IsRunning
            && Object.FindFirstObjectByType<StorySceneFlow>() is StorySceneFlow candidate && Read<Transform>(candidate, "selena") != null, 30, "Actual Forest4 Selena arrival");
        var flow = Object.FindFirstObjectByType<StorySceneFlow>();
        var actor = Read<Transform>(flow, "selena");
        var animator = actor.GetComponent<Animator>();
        var renderer = actor.GetComponent<SpriteRenderer>();
        Require(!animator.GetBool("IsMoving") && animator.GetCurrentAnimatorStateInfo(0).IsName("Idle"), "Selena starts in default Idle");
        yield return ObserveSelena(renderer, "forest-idle", "398b6b9de4e3323478ebab3ce40b5619", 3, 1.4);
        yield return SelenaCapture("selena-forest-idle");
        Vector3 idleScale = actor.lossyScale;
        float idleFoot = AlphaFoot(renderer);
        animator.SetBool("IsMoving", true);
        yield return WaitFor(() => animator.GetCurrentAnimatorStateInfo(0).IsName("Walk") && !animator.IsInTransition(0), 3, "IsMoving starts new Walk");
        yield return ObserveSelena(renderer, "forest-walk", "2126ecdfe8129a341b3f97e528f4a5a3", 6, 1.6);
        bool walkingFlip = renderer.flipX;
        float walkingFoot = AlphaFoot(renderer);
        renderer.flipX = !walkingFlip;
        yield return null;
        Require(Mathf.Abs(AlphaFoot(renderer) - walkingFoot) < .001f, "Walk horizontal flip preserves vertical foot placement");
        renderer.flipX = walkingFlip;
        animator.SetBool("IsMoving", false);
        yield return WaitFor(() => animator.GetCurrentAnimatorStateInfo(0).IsName("Idle") && !animator.IsInTransition(0), 3, "Stopping returns to Idle");
        Require(Vector3.Distance(actor.lossyScale, idleScale) < .0001f, "Idle/Walk retains the authored character scale");
        Append("TRANSITION forest Idle/Walk/Idle foot delta=" + (AlphaFoot(renderer) - idleFoot).ToString("F6"));
        bool originalFlip = renderer.flipX;
        float originalFoot = AlphaFoot(renderer);
        renderer.flipX = !originalFlip;
        yield return null;
        Require(Mathf.Abs(AlphaFoot(renderer) - originalFoot) < .001f, "Horizontal flip preserves vertical foot placement");
        renderer.flipX = originalFlip;
        var player = Object.FindFirstObjectByType<PlayerMovement2D>();
        actor.GetComponent<StoryInteraction2D>().Interact(player.gameObject);
        double until = EditorApplication.timeSinceStartup + 55;
        while (SceneManager.GetActiveScene().name != "Market" || SceneFadeTransition.IsRunning)
        {
            foreach (var speech in Object.FindObjectsByType<ConversationDialogue>(FindObjectsSortMode.None).Where(item => item.IsPlaying))
                typeof(ConversationDialogue).GetMethod("RequestAdvance", Flags).Invoke(speech, null);
            Require(EditorApplication.timeSinceStartup < until, "Selena conversation and actual Neighborhood travel complete");
            yield return null;
        }
        flow = Object.FindFirstObjectByType<StorySceneFlow>();
        Require(Convert.ToInt32(Read<object>(flow, "currentChapter")) == 2 && Read<Transform>(flow, "selena") == actor, "Same Selena is transferred into Neighborhood5");
        yield return ObserveSelena(renderer, "neighborhood-walk", "2126ecdfe8129a341b3f97e528f4a5a3", 1, .3);
        yield return SelenaCapture("selena-neighborhood-walk");
        yield return WaitFor(() => !animator.GetBool("IsMoving") && !player.GetComponent<PlayerControlLock>().IsLocked, 35, "Automatic walk reaches hideout and restores controls");
        yield return WaitFor(() => animator.GetCurrentAnimatorStateInfo(0).IsName("Idle") && !animator.IsInTransition(0), 3, "Neighborhood ends with new Idle");
        yield return ObserveSelena(renderer, "neighborhood-idle", "398b6b9de4e3323478ebab3ce40b5619", 3, 1.4);
        yield return SelenaCapture("selena-neighborhood-idle");
        Require(Vector3.Distance(actor.lossyScale, idleScale) < .0001f, "Scene transfer keeps authored character scale");
        Append("PASS new 3-frame Idle / 6-frame Walk, IsMoving round trip, horizontal flip, actual Forest4 to Neighborhood5 transfer and automatic walk");
    }
    private static IEnumerator ObserveSelena(SpriteRenderer renderer, string label, string expectedGuid, int minimumFrames, double seconds)
    {
        var seen = new HashSet<Sprite>();
        double until = EditorApplication.timeSinceStartup + seconds;
        float minFoot = float.PositiveInfinity, maxFoot = float.NegativeInfinity;
        while (EditorApplication.timeSinceStartup < until)
        {
            var sprite = renderer.sprite;
            Require(sprite != null && AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(sprite.texture)) == expectedGuid, "Only new 64px sheet is displayed: " + label);
            Require(sprite.rect.width == 64 && sprite.rect.height == 64 && Mathf.Abs(sprite.pixelsPerUnit - 22f) < .001f, "64px / PPU22 preserves previous 32px / PPU11 cell size");
            float foot = AlphaFoot(renderer);
            minFoot = Mathf.Min(minFoot, foot); maxFoot = Mathf.Max(maxFoot, foot);
            if (seen.Add(sprite))
            {
                var player = Object.FindFirstObjectByType<PlayerMovement2D>();
                var ground = Physics2D.Raycast(renderer.transform.position + Vector3.up * 8f, Vector2.down, 30f, LayerMask.GetMask("Ground"));
                float playerFoot = AlphaFoot(player.GetComponent<SpriteRenderer>());
                Append("FOOT " + label + " frame=" + sprite.name + " world=" + foot.ToString("F6")
                    + " ground=" + (ground.collider != null ? ground.point.y.ToString("F6") : "missing")
                    + " player=" + playerFoot.ToString("F6") + " deltaPlayer=" + (foot-playerFoot).ToString("F6")
                    + " rootY=" + renderer.transform.position.y.ToString("F6") + " scale=" + renderer.transform.lossyScale.ToString("F6")
                    + " ppu=" + sprite.pixelsPerUnit + " pivot=" + sprite.pivot.ToString("F6") + " flip=" + renderer.flipX);
            }
            yield return null;
        }
        Require(seen.Count >= minimumFrames, "Expected distinct animation frames sampled: " + label + "; seen=" + seen.Count);
        Append("RANGE " + label + " frames=" + seen.Count + " minFoot=" + minFoot.ToString("F6") + " maxFoot=" + maxFoot.ToString("F6"));
    }
    private static float AlphaFoot(SpriteRenderer renderer)
    {
        var sprite = renderer.sprite;
        string path = AssetDatabase.GetAssetPath(sprite.texture);
        if (!alphaTextures.TryGetValue(path, out var texture))
        { texture = new Texture2D(2, 2); Require(texture.LoadImage(File.ReadAllBytes(path)), "Source PNG decoded without changing importer"); alphaTextures[path] = texture; }
        var rect = sprite.rect;
        int bottom = -1;
        for (int y = 0; y < Mathf.RoundToInt(rect.height) && bottom < 0; y++)
            for (int x = 0; x < Mathf.RoundToInt(rect.width); x++)
                if (texture.GetPixel(Mathf.RoundToInt(rect.x)+x, Mathf.RoundToInt(rect.y)+y).a >= .5f) { bottom = y; break; }
        Require(bottom >= 0, "Sprite has opaque source pixels");
        float localY = (bottom - sprite.pivot.y) / sprite.pixelsPerUnit;
        return renderer.transform.TransformPoint(new Vector3(0f, renderer.flipY ? -localY : localY, 0f)).y;
    }
    private static IEnumerator SelenaCapture(string name)
    {
        yield return null;
        string file = Folder + "/" + name + ".png";
        ScreenCapture.CaptureScreenshot(file);
        yield return WaitFor(() => File.Exists(file), 8, "Captured " + name);
        Append("CAPTURE " + file);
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
        foreach (var texture in alphaTextures.Values) if (texture != null) Object.Destroy(texture);
        alphaTextures.Clear();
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

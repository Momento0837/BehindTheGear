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
public static class TreatmentPortraitVideoChecks
{
    private const string Folder = "Logs/Validation/TreatmentPortraitVideo";
    private const string Key = "BTG.TreatmentPortraitVideoChecks";
    private const string PrefabPath = "Assets/Resources/UI/Treatment/SelenaLive2D.prefab";
    private const string Result = Folder + "/result.txt";
    private static bool Active => SessionState.GetBool(Key, false);
    private static readonly Stack<IEnumerator> routines = new();
    private static bool finishing;
    private static int lastFrame = -1;
    private static double deadline;
    private static string runtimeError, waitStatus;
    private static TreatmentRoomScene room;
    private static float originalTimeScale;
    private static bool originalRunInBackground;

    [Serializable] private sealed class Snapshot { public string[] scenes, saves; public Entry[] files; }
    [Serializable] private sealed class Entry { public string path, hash; }

    static TreatmentPortraitVideoChecks()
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
            if (!File.Exists(Folder + "/play.request")) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode) { Waiting("WAITING: user Play mode is active; no input or playback was changed."); return; }
            var scenes = Enumerable.Range(0, SceneManager.sceneCount).Select(SceneManager.GetSceneAt).ToArray();
            if (scenes.Any(scene => scene.isDirty || string.IsNullOrEmpty(scene.path)))
            { Waiting("WAITING: open editor scenes must be saved and clean; no scene was saved or changed."); return; }
            File.Delete(Folder + "/play.request");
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
                deadline = EditorApplication.timeSinceStartup + 90;
                routines.Push(Checks());
            }
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("Treatment portrait verification exceeded 90 seconds.");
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
        { TreatmentRoomScene.ScenePath, PrefabPath, PrefabPath + ".meta", "Assets/Editor/ProjectStartupScene.cs",
            "Assets/!Animation/Selena/Selena_Live2D/TestScene.unity",
            "Assets/!Animation/Selena/Selena_Live2D/Character_Idle.webm.meta",
            "Assets/!Animation/Selena/Selena_Live2D/RT_Character_Idle.renderTexture" };
        string[] saves = SaveFiles();
        foreach (string save in saves) paths.Add(save);
        var snapshot = new Snapshot { scenes = SceneSignature(), saves = saves,
            files = paths.Select(path => new Entry { path = path, hash = Hash(path) }).ToArray() };
        SessionState.SetString(Key + ".snapshot", JsonUtility.ToJson(snapshot));
        SessionState.SetString(Key + ".isolation", Path.GetFullPath("Temp/TreatmentPortraitVideoChecks/" + Guid.NewGuid().ToString("N")));
        SessionState.SetBool(Key + ".restore", false);
        SessionState.SetBool(Key, true);
        room = null; runtimeError = null; finishing = false; lastFrame = -1; routines.Clear();
        File.WriteAllText(Result, "Unity " + Application.unityVersion + "\nRequested treatment portrait verification.\n");
        foreach (string image in new[] { "clinic-live2d.png", "video-alpha.png" })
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
        if (scene.path != TreatmentRoomScene.ScenePath) return;
        try
        {
            room = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<TreatmentRoomScene>(true)).Single();
            if (room.Player != null) return;
            var rig = Object.Instantiate(room.playerPrefab);
            var inventory = rig.GetComponentInChildren<PlayerInventory>();
            Require(inventory != null, "Authored treatment player prefab contains inventory");
            var bridge = inventory.GetComponent<HideOutPlayerBridge>() ?? inventory.gameObject.AddComponent<HideOutPlayerBridge>();
            Require(!bridge.Initialized, "Fresh validation player before treatment Bind");
            bridge.InitializeForValidation(room.settings, Path.Combine(SessionState.GetString(Key + ".isolation", ""), "player.json"));
            bridge.State.selenaRecruited = true;
            bridge.State.baseTutorialComplete = bridge.State.baseFirstTreatmentComplete = bridge.State.baseTreatmentDialogueComplete = true;
            bridge.State.potionsReadyAt = double.MaxValue;
            room.Bind(bridge, null);
            Append("PASS treatment Bind with an in-memory recruited Selena fixture before Start; no save loaded");
        }
        catch (Exception error) { runtimeError = "Fixture preparation: " + error; }
    }

    private static IEnumerator Checks()
    {
        if (SceneManager.GetActiveScene().path != TreatmentRoomScene.ScenePath)
            EditorSceneManager.LoadSceneInPlayMode(TreatmentRoomScene.ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
        yield return WaitFor(() => room != null && room.Player != null && !SceneFadeTransition.IsRunning, 25, "Treatment runtime bound");
        yield return WaitFor(() => room.GetComponentInChildren<TreatmentPortraitVideo>(true) != null, 10, "Live2D prefab instantiated");
        var portrait = room.GetComponentInChildren<TreatmentPortraitVideo>(true);
        var raw = portrait.GetComponent<RawImage>();
        yield return WaitFor(() => raw != null && raw.enabled && portrait.GetComponent<VideoPlayer>()?.isPlaying == true
            && portrait.GetComponent<VideoPlayer>().frame > 0, 25, "Real first decoded video frame is visible");
        var player = portrait.GetComponent<VideoPlayer>();
        Require(player.clip == portrait.clip && player.isLooping && player.playbackSpeed == 1f
            && player.timeUpdateMode == VideoTimeUpdateMode.UnscaledGameTime && player.audioOutputMode == VideoAudioOutputMode.None,
            "Original clip loops unscaled at normal speed without audio");
        var target = player.targetTexture;
        Require(target != null && target != portrait.renderTextureTemplate && target.IsCreated()
            && target.width == 1080 && target.height == 1920 && raw.texture == target,
            "Private alpha render target uses the source 1080x1920 size");
        string templateSettings = EditorJsonUtility.ToJson(portrait.renderTextureTemplate);
        long frame = player.frame;
        yield return WaitFor(() => player.frame != frame, 4, "Video frames advance");
        CheckAlpha(target);
        yield return WaitFor(() => Read<CanvasGroup>(room, "portraitGroup").alpha > .99f
            && Read<CanvasGroup>(room, "dialogueGroup").alpha > .99f
            && Read<TMPro.TMP_Text>(room, "bodyLabel").maxVisibleCharacters == int.MaxValue
            && !string.IsNullOrWhiteSpace(Read<TMPro.TMP_Text>(room, "bodyLabel").text),
            10, "Portrait and complete greeting text revealed");
        CheckLayoutAndInput(room, portrait, raw);
        ScreenCapture.CaptureScreenshot(Folder + "/clinic-live2d.png");
        yield return WaitFor(() => File.Exists(Folder + "/clinic-live2d.png"), 8, "Clinic screenshot captured");
        Append("PASS screenshot: " + Folder + "/clinic-live2d.png (" + Screen.width + "x" + Screen.height + ")");

        float previousScale = Time.timeScale;
        try
        {
            Time.timeScale = 0f;
            frame = player.frame;
            yield return WaitFor(() => player.frame != frame, 4, "Video keeps animating while game time is paused");
        }
        finally { Time.timeScale = previousScale; }
        portrait.gameObject.SetActive(false);
        yield return null;
        Require(!player.isPlaying && (target == null || !target.IsCreated()), "Hiding portrait stops video and releases its render target");
        portrait.gameObject.SetActive(true);
        yield return WaitFor(() => raw.enabled && player.isPlaying && player.frame > 0, 20, "Reopened portrait prepares and plays again");
        Require(player.targetTexture != null && player.targetTexture != target && player.targetTexture != portrait.renderTextureTemplate,
            "Reopen allocates a fresh private render target");
        Require(templateSettings == EditorJsonUtility.ToJson(portrait.renderTextureTemplate), "Original TestScene render texture settings unchanged");
        Append("PASS animated alpha playback, UI order/raycast, 9:16 layout, paused-time playback and reopen lifecycle");
        Append("Scope: actual treatment runtime screen with isolated player; no healing, upgrading, base travel, tutorial progression or manual save was triggered.");
    }

    private static void CheckAlpha(RenderTexture target)
    {
        var previous = RenderTexture.active;
        Texture2D readback = null;
        try
        {
            RenderTexture.active = target;
            readback = new Texture2D(target.width, target.height, TextureFormat.RGBA32, false, true);
            readback.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0);
            readback.Apply(false, false);
            var pixels = readback.GetRawTextureData<Color32>();
            int transparent = 0, opaque = 0;
            for (int i = 0; i < pixels.Length; i += 16)
            { if (pixels[i].a < 5) transparent++; if (pixels[i].a > 200) opaque++; }
            Require(transparent > 100 && opaque > 100, "Decoded frame has both transparent background and opaque character pixels");
            File.WriteAllBytes(Folder + "/video-alpha.png", readback.EncodeToPNG());
            Append("PASS decoded video alpha: transparent=" + transparent + ", opaque=" + opaque);
        }
        finally { RenderTexture.active = previous; if (readback != null) Object.Destroy(readback); }
    }

    private static void CheckLayoutAndInput(TreatmentRoomScene owner, TreatmentPortraitVideo portrait, RawImage raw)
    {
        Canvas.ForceUpdateCanvases();
        var screen = Read<Canvas>(owner, "screen");
        var group = Read<CanvasGroup>(owner, "portraitGroup");
        Require(!raw.raycastTarget && !group.blocksRaycasts, "Portrait pixels and group never block mouse input");
        Require(!owner.GetComponentsInChildren<Transform>(true).Any(t => t.name == "Brass frame" || t.name == "Portrait window - replaceable"),
            "Static square portrait window is replaced");
        var area = (RectTransform)portrait.transform.parent;
        var bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(area, raw.rectTransform);
        Require(Mathf.Abs(raw.rectTransform.rect.width / raw.rectTransform.rect.height - 9f / 16f) < .002f
            && bounds.size.x <= area.rect.width + .5f && bounds.size.y <= area.rect.height + .5f,
            "Unstretched 9:16 video remains within its portrait area");
        Require((area.anchoredPosition - new Vector2(64, -88)).sqrMagnitude < .1f
            && (area.sizeDelta - new Vector2(556, 812)).sqrMagnitude < .1f,
            "Portrait occupies requested left strip from y88 to the 900px canvas bottom");
        foreach (var button in new[] { Read<Button>(owner, "tutorialBackButton"), Read<Button>(owner, "tutorialHealButton"), Read<Button>(owner, "tutorialAdvanceButton") })
        {
            Require(button != null, "Existing treatment UI button remains present");
            Transform branch = button.transform;
            while (branch.parent != screen.transform && branch.parent != null) branch = branch.parent;
            Require(branch.parent == screen.transform && branch.GetSiblingIndex() > group.transform.GetSiblingIndex(),
                "Button/dialogue hierarchy renders above Live2D: " + button.name);
            var rect = (RectTransform)button.transform;
            Vector2 point = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, hits);
            Require(hits.Count > 0 && (hits[0].gameObject == button.gameObject || hits[0].gameObject.transform.IsChildOf(button.transform)),
                "Actual UI raycast reaches foreground button: " + button.name);
        }
        Append("PASS original UI remains above Live2D and receives back/heal/dialogue raycasts");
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

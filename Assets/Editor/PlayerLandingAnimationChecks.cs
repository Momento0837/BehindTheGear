#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>Opt-in, edit-mode checks of the authored landing Animator graphs in an isolated preview scene.</summary>
[InitializeOnLoad]
public static class PlayerLandingAnimationChecks
{
    private const string Folder = "Logs/Validation/PlayerLanding";
    private const string BodyControllerPath = "Assets/!Animation/Player/Player.controller";
    private const string CloakControllerPath = "Assets/!Animation/Player/Cloak/Cloak.controller";
    private const string LibraryPath = "Assets/Resources/PlayerSkills/PlayerCloakLibrary.asset";
    private const string SpriteRoot = "Assets/!Animation/Player/SpriteSheet/";
    private const float Step = .005f;
    private static bool running;

    static PlayerLandingAnimationChecks() => EditorApplication.update += Poll;

    private static void Poll()
    {
        if (running || EditorApplication.isCompiling || EditorApplication.isUpdating
            || EditorApplication.isPlayingOrWillChangePlaymode || !File.Exists(Folder + "/check.request")) return;
        File.Delete(Folder + "/check.request");
        Run();
    }

    [MenuItem("Tools/Checks/Player Landing Animation")]
    public static void Run()
    {
        if (running || EditorApplication.isCompiling || EditorApplication.isUpdating
            || EditorApplication.isPlayingOrWillChangePlaymode) return;
        running = true;
        Directory.CreateDirectory(Folder);
        var report = new StringBuilder("Unity " + Application.unityVersion + "\n");
        var scenes = new List<SceneSnapshot>();
        for (int i = 0; i < SceneManager.sceneCount; i++) scenes.Add(new SceneSnapshot(SceneManager.GetSceneAt(i)));
        int activeSceneHandle = SceneManager.GetActiveScene().handle;
        var assets = new Dictionary<string, AssetSnapshot>();
        Scene preview = default;
        Exception failure = null;
        try
        {
            Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Checks require edit mode");
            var body = Load<AnimatorController>(BodyControllerPath, assets);
            var cloak = Load<AnimatorController>(CloakControllerPath, assets);
            var library = Load<PlayerCloakLibrary>(LibraryPath, assets);
            Require(library.controller == cloak, "Cloak library must reference the checked controller");
            Require(library.bodySprites.Length == library.cloakSprites.Length, "Cloak library arrays have matching lengths");

            foreach (bool moving in new[] { false, true })
            {
                string file = moving ? "64px_Landing_Run" : "64px_Landing";
                for (int frame = 0; frame < 2; frame++)
                {
                    var bodyFrame = SpriteAt("Non_Cloak", file, frame, assets);
                    var cloakFrame = SpriteAt("Cloak", file, frame, assets);
                    Require(library.Frame(bodyFrame) == cloakFrame, "Exact body-to-cloak mapping: " + file + "_" + frame);
                    Require(bodyFrame.rect.size == cloakFrame.rect.size && bodyFrame.pivot == cloakFrame.pivot
                        && Mathf.Approximately(bodyFrame.pixelsPerUnit, cloakFrame.pixelsPerUnit),
                        "Body/cloak geometry matches: " + file + "_" + frame);
                }
            }
            report.AppendLine("PASS all four 64px landing body/cloak frame pairs and geometry");
            preview = EditorSceneManager.NewPreviewScene();
            foreach (var controller in new[] { body, cloak })
            {
                string kind = controller == body ? "Non_Cloak" : "Cloak";
                foreach (bool moving in new[] { false, true }) CheckClip(controller, kind, moving, assets, report);
                foreach (string airborne in new[] { "Jump", "Run_Jump" })
                    foreach (bool moving in new[] { false, true })
                        CheckScenario(preview, controller, kind, airborne, moving, assets, report);
            }
        }
        catch (Exception error)
        {
            failure = error;
            report.AppendLine("FAIL " + error);
        }
        finally
        {
            try
            {
                if (preview.IsValid()) EditorSceneManager.ClosePreviewScene(preview);
                Require(SceneManager.GetActiveScene().handle == activeSceneHandle, "Active scene is unchanged");
                Require(SceneManager.sceneCount == scenes.Count, "Open scene count is unchanged");
                foreach (var snapshot in scenes) snapshot.Verify();
                foreach (var snapshot in assets.Values) snapshot.Verify();
                report.AppendLine("PASS original scene handles, dirty flags and root counts unchanged; checked asset bytes and dirty flags unchanged");
            }
            catch (Exception cleanupError)
            {
                failure = failure ?? cleanupError;
                report.AppendLine("FAIL preservation check: " + cleanupError);
            }
            report.AppendLine("Scope: SpriteRenderer + Animator only in disposable preview scene; no Play mode, gameplay scene loads, scene saves or asset writes.");
            report.AppendLine("RESULT: " + (failure == null ? "PASS" : "FAIL"));
            try { File.WriteAllText(Folder + "/result.txt", report.ToString()); }
            finally { running = false; }
        }
        if (failure == null) Debug.Log("PLAYER_LANDING_ANIMATION_CHECKS_PASS");
        else Debug.LogError("PLAYER_LANDING_ANIMATION_CHECKS_FAIL\n" + failure);
    }

    private static void CheckClip(AnimatorController controller, string kind, bool moving,
        Dictionary<string, AssetSnapshot> assets, StringBuilder report)
    {
        string stateName = moving ? "Run_Landing" : "Landing";
        var clip = ClipFor(controller, stateName);
        Remember(clip, assets);
        Require(!clip.isLooping, controller.name + "/" + stateName + " must play once");
        Require(Mathf.Abs(clip.length - .25f) < .001f, controller.name + "/" + stateName + " lasts 0.25 seconds");
        var binding = AnimationUtility.GetObjectReferenceCurveBindings(clip).Single(b => b.type == typeof(SpriteRenderer)
            && b.path == "" && b.propertyName == "m_Sprite");
        var frames = AnimationUtility.GetObjectReferenceCurve(clip, binding);
        string file = moving ? "64px_Landing_Run" : "64px_Landing";
        var expected0 = SpriteAt(kind, file, 0, assets);
        var expected1 = SpriteAt(kind, file, 1, assets);
        Require(frames.Length >= 2 && frames[0].value == expected0 && frames.Any(f => f.value == expected1)
            && frames.All(f => f.value == expected0 || f.value == expected1),
            controller.name + "/" + stateName + " references the two requested 64px sprites");
        report.AppendLine("PASS clip " + AssetDatabase.GetAssetPath(clip) + ": non-looping, 0.25 seconds, expected 64px frames");
    }

    private static void CheckScenario(Scene preview, AnimatorController controller, string kind, string airborne,
        bool moving, Dictionary<string, AssetSnapshot> assets, StringBuilder report)
    {
        using (var fixture = new Fixture(preview, controller))
        {
            string landing = moving ? "Run_Landing" : "Landing";
            string target = moving ? "Running" : "Idle";
            string file = moving ? "64px_Landing_Run" : "64px_Landing";
            string label = controller.name + ": " + airborne + " -> " + landing + " -> " + target;
            fixture.PrepareAirborne(airborne, moving);
            fixture.Animator.Update(.10f);
            Require(fixture.Is(airborne), label + ": remains airborne while IsGrounded=false");
            fixture.Animator.SetBool("IsGrounded", true);
            float entryTime = fixture.Until(() => fixture.Is(landing) && !fixture.Animator.IsInTransition(0), .12f);
            Require(fixture.State.normalizedTime < .35f, label + ": enters near the first landing frame");
            Require(fixture.Renderer.sprite == SpriteAt(kind, file, 0, assets), label + ": renders the first 64px frame");
            float alreadyPlayed = fixture.State.normalizedTime * .25f;
            float played = fixture.Until(() => fixture.State.normalizedTime >= .65f || !fixture.Is(landing), .20f);
            Require(fixture.Is(landing), label + ": landing remains active through the second frame");
            Require(fixture.Renderer.sprite == SpriteAt(kind, file, 1, assets), label + ": renders the second 64px frame");
            played += fixture.Until(() => fixture.Is(target) && !fixture.Animator.IsInTransition(0), .20f);
            float duration = alreadyPlayed + played;
            Require(duration >= .245f && duration <= .275f, label + ": one landing playback, actual=" + duration.ToString("F3"));
            report.AppendLine("PASS " + label + "; entry=" + entryTime.ToString("F3") + "s; playback=" + duration.ToString("F3") + "s; both actual rendered frames correct");

            foreach (bool jumpMoving in new[] { false, true })
            {
                fixture.PrepareAirborne(airborne, moving);
                fixture.Animator.SetBool("IsGrounded", true);
                fixture.Until(() => fixture.Is(landing) && !fixture.Animator.IsInTransition(0), .12f);
                fixture.Animator.Update(.03f);
                Require(fixture.Is(landing), label + ": re-jump test starts during landing");
                fixture.Animator.SetBool("IsMoving", jumpMoving);
                fixture.Animator.SetBool("IsGrounded", false);
                fixture.Animator.SetTrigger("Jump");
                string jump = jumpMoving ? "Run_Jump" : "Jump";
                float jumpDelay = fixture.Until(() => fixture.Is(jump) && !fixture.Animator.IsInTransition(0), .03f);
                Require(fixture.State.normalizedTime < .20f, label + ": re-jump begins from the start");
                report.AppendLine("PASS " + controller.name + ": " + landing + " interrupted by Jump trigger -> " + jump
                    + " in " + jumpDelay.ToString("F3") + "s");
            }
        }
    }

    private static AnimationClip ClipFor(AnimatorController controller, string name)
    {
        var state = controller.layers[0].stateMachine.states.Single(s => s.state.name == name).state;
        var clip = state.motion as AnimationClip;
        Require(clip != null, controller.name + "/" + name + " has an AnimationClip");
        return clip;
    }

    private static Sprite SpriteAt(string kind, string file, int index, Dictionary<string, AssetSnapshot> assets)
    {
        string path = SpriteRoot + kind + "/64px_Upscale/" + file + ".png";
        var sprite = AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().Single(s => s.name == file + "_" + index);
        Remember(sprite, assets);
        return sprite;
    }

    private static T Load<T>(string path, Dictionary<string, AssetSnapshot> assets) where T : Object
    {
        var asset = AssetDatabase.LoadAssetAtPath<T>(path);
        Require(asset != null, "Missing asset: " + path);
        Remember(asset, assets);
        return asset;
    }

    private static void Remember(Object asset, Dictionary<string, AssetSnapshot> assets)
    {
        string path = AssetDatabase.GetAssetPath(asset);
        if (!assets.ContainsKey(path)) assets.Add(path, new AssetSnapshot(path));
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class Fixture : IDisposable
    {
        private readonly GameObject host;
        public readonly SpriteRenderer Renderer;
        public readonly Animator Animator;
        public AnimatorStateInfo State => Animator.GetCurrentAnimatorStateInfo(0);
        public Fixture(Scene scene, RuntimeAnimatorController controller)
        {
            host = EditorUtility.CreateGameObjectWithHideFlags("Landing verification", HideFlags.HideAndDontSave,
                typeof(SpriteRenderer), typeof(Animator));
            SceneManager.MoveGameObjectToScene(host, scene);
            Renderer = host.GetComponent<SpriteRenderer>();
            Animator = host.GetComponent<Animator>();
            Animator.runtimeAnimatorController = controller;
            Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            Animator.fireEvents = false;
            Animator.applyRootMotion = false;
            Animator.speed = 1f;
        }
        public void PrepareAirborne(string state, bool moving)
        {
            Animator.Rebind();
            Animator.SetBool("IsGrounded", false);
            Animator.SetBool("IsMoving", moving);
            Animator.ResetTrigger("Jump");
            Animator.Play("Base Layer." + state, 0, .35f);
            Animator.Update(0f);
            Require(Is(state), "Real Animator entered " + state);
        }
        public bool Is(string state) => State.IsName("Base Layer." + state);
        public float Until(Func<bool> predicate, float timeout)
        {
            float elapsed = 0f;
            while (!predicate() && elapsed < timeout)
            {
                Animator.Update(Step);
                elapsed += Step;
            }
            Require(predicate(), "Animator timeout after " + elapsed.ToString("F3") + "s; current hash="
                + State.fullPathHash + ", normalized=" + State.normalizedTime.ToString("F3"));
            return elapsed;
        }
        public void Dispose() { if (host != null) Object.DestroyImmediate(host); }
    }

    private sealed class SceneSnapshot
    {
        private readonly Scene scene;
        private readonly bool dirty;
        private readonly int roots;
        public SceneSnapshot(Scene scene) { this.scene = scene; dirty = scene.isDirty; roots = scene.rootCount; }
        public void Verify()
        {
            Require(scene.IsValid() && scene.isLoaded && scene.isDirty == dirty && scene.rootCount == roots,
                "Original scene state changed: " + scene.path);
        }
    }

    private sealed class AssetSnapshot
    {
        private readonly string path, hash, metaHash;
        private readonly Object[] objects;
        private readonly bool[] dirty;
        public AssetSnapshot(string path)
        {
            this.path = path;
            hash = Hash(path);
            metaHash = Hash(path + ".meta");
            objects = AssetDatabase.LoadAllAssetsAtPath(path);
            dirty = objects.Select(EditorUtility.IsDirty).ToArray();
        }
        public void Verify()
        {
            Require(Hash(path) == hash && Hash(path + ".meta") == metaHash, "Authored asset bytes changed: " + path);
            for (int i = 0; i < objects.Length; i++)
                Require(objects[i] != null && EditorUtility.IsDirty(objects[i]) == dirty[i], "Asset dirty flag changed: " + path);
        }
        private static string Hash(string file)
        {
            using (var sha = SHA256.Create()) return Convert.ToBase64String(sha.ComputeHash(File.ReadAllBytes(file)));
        }
    }
}
#endif

#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>
/// Explicit edit-mode regression checks. Uses real collision queries and the authored player Animator,
/// but never enters Play mode, loads a gameplay scene, starts a transition, or reads/writes a save.
/// Run with Unity 6000.3.23f1 -batchmode -executeMethod PortalDepartureGroundingChecks.RunBatch -quit.
/// </summary>
[InitializeOnLoad]
public static class PortalDepartureGroundingChecks
{
    private const string Output = "Logs/PortalDepartureGroundingChecks/result.txt";
    private const string ControllerPath = "Assets/!Animation/Player/Player.controller";
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly StringBuilder Report = new();
    private static int checks;
    private static MethodInfo fallMethod;
    private const string Request = "Logs/PortalDepartureGroundingChecks/request.txt";

    static PortalDepartureGroundingChecks() => EditorApplication.update += PollRequest;

    private static void PollRequest()
    {
        if (!File.Exists(Request) || EditorApplication.isCompiling || EditorApplication.isUpdating
            || EditorApplication.isPlayingOrWillChangePlaymode) return;
        File.Delete(Request);
        try { RunBatch(); }
        catch (Exception error) { Debug.LogException(error); }
    }

    [MenuItem("Tools/Checks/Portal Airborne Departure Grounding")]
    public static void RunBatch()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Output));
        Report.Clear();
        checks = 0;
        Scene previousScene = SceneManager.GetActiveScene();
        Scene fixtureScene = default;
        float previousTimeScale = Time.timeScale;
        Exception failure = null;
        try
        {
            Require(Application.unityVersion == "6000.3.23f1", "Exact team Unity version");
            Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Edit-mode-only execution");
            Require(Physics2D.gravity.y < 0f, "Project gravity points down");
            fallMethod = typeof(PlayerMovement2D).GetMethod("AdvanceCinematicFall", Private);
            Require(fallMethod != null, "Cinematic fall entry point exists");

            // Static Physics2D.BoxCast queries the default physics world. A local-physics preview
            // would exercise a different world, so use a disposable additive scene at a remote X.
            fixtureScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            fixtureScene.name = "Portal Airborne Checks (temporary)";
            Time.timeScale = 1f;

            CheckPreservedJump(fixtureScene, "Jump");
            CheckPreservedJump(fixtureScene, "Run_Jump");
            CheckNewAirborneAnimation(fixtureScene);
            CheckLegacyGroundedWalk(fixtureScene);
            CheckFootContactGate(fixtureScene);
            CheckFadeWorkerLifetime(fixtureScene);

            foreach (float delta in new[] { 1f / 30f, 1f / 60f, 1f / 144f })
            {
                float normal = CheckBallisticLanding(fixtureScene, delta, 1f, 3f);
                float paused = CheckBallisticLanding(fixtureScene, delta, 0f, 3f);
                Require(Mathf.Abs(normal - paused) <= delta * .1f,
                    $"Explicit-delta landing is timeScale-independent ({1f / delta:0} fps)");
            }
            float lightGravity = CheckBallisticLanding(fixtureScene, 1f / 60f, 1f, 1f);
            float strongGravity = CheckBallisticLanding(fixtureScene, 1f / 60f, 1f, 3f);
            Require(lightGravity > strongGravity + .15f, "Body gravityScale changes actual airborne duration");
            Report.AppendLine("Scope: Animator, grounding, disabled-body fall, explicit unscaled delta, foot-contact eligibility, fade-worker stop/disposal.");
            Report.AppendLine("Departure X deadlines / actual scene transition callbacks are not executed by this edit-mode check.");
        }
        catch (Exception error)
        {
            failure = error;
            Report.AppendLine("FAIL " + error);
        }
        finally
        {
            Time.timeScale = previousTimeScale;
            if (previousScene.IsValid() && previousScene.isLoaded) SceneManager.SetActiveScene(previousScene);
            if (fixtureScene.IsValid() && fixtureScene.isLoaded) EditorSceneManager.CloseScene(fixtureScene, true);
            Physics2D.SyncTransforms();
            File.WriteAllText(Output, (failure == null ? "PASS" : "FAIL") + " Unity " + Application.unityVersion
                + "\nChecks: " + checks + "\n" + Report);
        }
        if (failure != null) throw new InvalidOperationException("Portal airborne regression failed. See " + Output, failure);
        Debug.Log("PORTAL_DEPARTURE_GROUNDING_CHECKS_PASS " + checks);
    }

    private static void CheckPreservedJump(Scene scene, string stateName)
    {
        using (var f = new Fixture(scene))
        {
            f.PrepareAirborne(stateName, .37f);
            var before = f.Animator.GetCurrentAnimatorStateInfo(0);
            f.Movement.SetCinematicWalking(true, false);
            f.Animator.Update(0f);
            var after = f.Animator.GetCurrentAnimatorStateInfo(0);
            Require(after.fullPathHash == before.fullPathHash
                && Mathf.Abs(after.normalizedTime - before.normalizedTime) < .002f,
                stateName + " keeps its current frame when portal motion takes over");
            Require(!f.Movement.IsCinematicGrounded && !f.Animator.GetBool("IsGrounded"),
                stateName + " is not marked grounded during portal departure");
            f.Animator.Update(.02f);
            f.Animator.Update(.02f);
            Require(f.Animator.GetCurrentAnimatorStateInfo(0).fullPathHash == before.fullPathHash
                && f.Animator.GetCurrentAnimatorStateInfo(0).normalizedTime > after.normalizedTime,
                stateName + " continues playing instead of restarting");
        }
    }

    private static void CheckNewAirborneAnimation(Scene scene)
    {
        using (var f = new Fixture(scene))
        {
            f.Animator.SetBool("IsGrounded", true);
            f.Animator.SetBool("IsMoving", false);
            f.Animator.Play("Base Layer.Idle", 0, 0f);
            f.Animator.Update(0f);
            f.Movement.SetCinematicWalking(true, false);
            f.Animator.Update(.02f);
            f.Animator.Update(.02f);
            Require(IsJump(f.Animator), "A non-jump state enters the authored airborne animation");
            float elapsed = f.Animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
            for (int i = 0; i < 5; i++)
            {
                Call(f.Movement, "RefreshAnimationWhileControlLocked");
                f.Animator.Update(.02f);
            }
            Require(IsJump(f.Animator) && !f.Animator.GetBool("IsGrounded")
                && f.Animator.GetCurrentAnimatorStateInfo(0).normalizedTime > elapsed,
                "Repeated control-lock refresh neither grounds nor restarts the airborne animation");
        }
    }

    private static void CheckLegacyGroundedWalk(Scene scene)
    {
        using (var f = new Fixture(scene))
        {
            f.Movement.SetCinematicWalking(true);
            Require(f.Movement.IsCinematicWalking && f.Movement.IsCinematicGrounded
                && f.Animator.GetBool("IsMoving") && f.Animator.GetBool("IsGrounded"),
                "Existing one-argument cinematic walk retains grounded semantics");
            f.EvaluateAnimator(.25f);
            Require(f.Animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Running"),
                "Legacy cinematic walk reaches the actual Running state");
            f.Movement.SetCinematicWalking(false);
            Require(!f.Movement.IsCinematicWalking && !f.Movement.IsCinematicGrounded,
                "Ending cinematic motion clears its public grounded status");
        }
    }

    private static void CheckFootContactGate(Scene scene)
    {
        using (var f = new Fixture(scene))
        {
            var sounds = f.Actor.AddComponent<PlayerMovementSounds>();
            Set(sounds, "movement", f.Movement);
            Set(sounds, "input", f.Input);
            Set(sounds, "body", f.Body);
            Set(sounds, "cinematicFirstContactPending", true);
            f.Movement.SetCinematicWalking(true, false);
            var eligibility = typeof(PlayerMovementSounds).GetProperty("CanHearFootContact", Private);
            Require(eligibility != null, "Foot-contact eligibility is available for isolated observation");
            Require(!(bool)eligibility.GetValue(sounds),
                "Disabled body cannot bypass grounding and emit an airborne first foot contact");
            f.Movement.SetCinematicWalking(true);
            Require((bool)eligibility.GetValue(sounds),
                "Grounded cinematic first contact remains eligible (positive control)");
            // Do not call PlayFootstep: this fixture deliberately never creates the persistent audio service.
        }
    }

    private static float CheckBallisticLanding(Scene scene, float delta, float timeScale, float gravityScale)
    {
        Time.timeScale = timeScale;
        using (var f = new Fixture(scene))
        {
            f.Body.gravityScale = gravityScale;
            f.PrepareAirborne("Run_Jump", .3f);
            f.Movement.SetCinematicWalking(true, false);
            float verticalVelocity = 4.5f;
            float firstY = f.Actor.transform.position.y;
            float firstX = f.Actor.transform.position.x;
            Require(!Advance(f.Movement, ref verticalVelocity, delta)
                && f.Actor.transform.position.y > firstY && verticalVelocity > 0f && verticalVelocity < 4.5f,
                $"Upward momentum survives takeover (dt={delta:F6}, scale={timeScale}, gravity={gravityScale})");
            float elapsed = delta;
            bool landed = false;
            while (elapsed < 4f)
            {
                landed = Advance(f.Movement, ref verticalVelocity, delta);
                elapsed += delta;
                f.Animator.Update(delta);
                if (landed) break;
                if (f.Movement.IsCinematicGrounded || f.Animator.GetBool("IsGrounded"))
                    throw new InvalidOperationException("Premature grounding before the floor at " + elapsed + " seconds.");
            }
            Require(landed && !f.Body.simulated && f.Movement.IsCinematicGrounded
                && f.Animator.GetBool("IsGrounded"), "Explicit BoxCast fall lands while Rigidbody2D simulation stays disabled");
            float feetY = f.Actor.transform.TransformPoint(f.Box.offset).y
                - f.Box.size.y * Mathf.Abs(f.Actor.transform.lossyScale.y) * .5f;
            Require(feetY >= -.005f && feetY < .04f && Mathf.Abs(verticalVelocity) < .001f,
                "Landing stops at the floor without penetration and clears downward velocity");
            Require(Mathf.Abs(f.Actor.transform.position.x - firstX) < .001f,
                "Vertical solver preserves the independently driven departure X");
            float landedY = f.Actor.transform.position.y;
            Advance(f.Movement, ref verticalVelocity, delta);
            Require(Mathf.Abs(f.Actor.transform.position.y - landedY) < .001f,
                "A landed cinematic player stays settled");
            f.EvaluateAnimator(.3f);
            Require(f.Animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Running"),
                "Actual authored Animator returns to Running after landing");
            Report.AppendLine($"Landing elapsed={elapsed:F4}s; dt={delta:F6}; timeScale={timeScale}; gravityScale={gravityScale}; feet={feetY:F5}");
            return elapsed;
        }
    }

    private static void CheckFadeWorkerLifetime(Scene scene)
    {
        var workerType = typeof(PortalDeparture).GetNestedType("AirborneFadeMotion", BindingFlags.NonPublic);
        Require(workerType != null, "Airborne fade worker exists");
        var instanceField = typeof(SceneFadeTransition).GetField("instance", BindingFlags.Static | BindingFlags.NonPublic);
        Require(instanceField != null, "Fade state can be temporarily isolated");
        object previousFade = instanceField.GetValue(null);
        var fadeObject = new GameObject("Portal check fade state", typeof(RectTransform));
        fadeObject.SetActive(false);
        SceneManager.MoveGameObjectToScene(fadeObject, scene);
        var image = fadeObject.AddComponent<UnityEngine.UI.Image>();
        var fade = fadeObject.AddComponent<SceneFadeTransition>();
        Set(fade, "fadeImage", image);
        Set(fade, "running", true);
        instanceField.SetValue(null, fade);
        try
        {
            using (var f = new Fixture(scene))
            {
                f.PrepareAirborne("Run_Jump", .2f);
                f.Movement.SetCinematicWalking(true, false);
                f.Animator.updateMode = AnimatorUpdateMode.Normal;
                object worker = Activator.CreateInstance(workerType, new object[] { f.Movement, -1f });
                var disposable = (IDisposable)worker;
                var run = (IEnumerator)workerType.GetMethod("Run").Invoke(worker, null);
                try
                {
                    Require(f.Animator.updateMode == AnimatorUpdateMode.UnscaledTime,
                        "Fade worker animates despite a paused game clock");
                    image.color = new Color(0f, 0f, 0f, .999f);
                    Require(run.MoveNext(), "Fade worker remains active before fully opaque black");
                    image.color = Color.black;
                    Require(!run.MoveNext() && f.Animator.updateMode == AnimatorUpdateMode.Normal,
                        "Fully opaque black ends the worker and restores Animator update mode");
                    disposable.Dispose();
                    disposable.Dispose();
                    Require(f.Animator.updateMode == AnimatorUpdateMode.Normal,
                        "Repeated cleanup after fade completion is harmless");
                }
                finally { (run as IDisposable)?.Dispose(); disposable.Dispose(); }

                image.color = Color.clear;
                f.Animator.updateMode = AnimatorUpdateMode.Normal;
                worker = Activator.CreateInstance(workerType, new object[] { f.Movement, -1f });
                disposable = (IDisposable)worker;
                run = (IEnumerator)workerType.GetMethod("Run").Invoke(worker, null);
                try
                {
                    Require(run.MoveNext(), "Cancellation fixture starts the airborne fade worker");
                    (run as IDisposable)?.Dispose();
                    disposable.Dispose();
                    Require(f.Animator.updateMode == AnimatorUpdateMode.Normal,
                        "Coroutine cancellation restores Animator update mode through finally");
                }
                finally { (run as IDisposable)?.Dispose(); disposable.Dispose(); }
            }
        }
        finally
        {
            instanceField.SetValue(null, previousFade);
            Object.DestroyImmediate(fadeObject);
        }
    }

    private sealed class Fixture : IDisposable
    {
        public readonly GameObject Actor, Floor;
        public readonly Rigidbody2D Body;
        public readonly BoxCollider2D Box;
        public readonly Animator Animator;
        public readonly PlayerInputReader Input;
        public readonly PlayerMovement2D Movement;

        public Fixture(Scene scene)
        {
            int groundLayer = LayerMask.NameToLayer("Ground");
            Require(groundLayer >= 0, "Authored Ground layer exists");
            Floor = new GameObject("Portal check floor");
            SceneManager.MoveGameObjectToScene(Floor, scene);
            Floor.layer = groundLayer;
            Floor.transform.position = new Vector3(2048f, -.5f, 0f);
            var floorCollider = Floor.AddComponent<BoxCollider2D>();
            floorCollider.size = new Vector2(80f, 1f);

            Actor = new GameObject("Portal check player");
            Actor.SetActive(false);
            SceneManager.MoveGameObjectToScene(Actor, scene);
            Actor.layer = 2; // excluded from the ground query
            Actor.transform.position = new Vector3(2048f, 4f, 0f);
            Body = Actor.AddComponent<Rigidbody2D>();
            Body.gravityScale = 3f;
            Body.freezeRotation = true;
            Body.simulated = false;
            Box = Actor.AddComponent<BoxCollider2D>();
            Box.size = new Vector2(1f, 2f);
            Box.offset = new Vector2(.1f, -.15f);
            Actor.AddComponent<SpriteRenderer>();
            Animator = Actor.AddComponent<Animator>();
            Animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
            Require(Animator.runtimeAnimatorController != null, "Real player Animator controller loaded");
            Animator.fireEvents = false;
            Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            Animator.updateMode = AnimatorUpdateMode.UnscaledTime;
            Input = Actor.AddComponent<PlayerInputReader>();
            Input.enabled = false;
            Movement = Actor.AddComponent<PlayerMovement2D>();
            Movement.enabled = false;

            // Deliberately initialize only dependencies of the public cinematic API. Calling Awake
            // would wire gameplay/audio services unrelated to this regression into the editor fixture.
            Set(Movement, "body", Body);
            Set(Movement, "box", Box);
            Set(Movement, "animator", Animator);
            Set(Movement, "playerInput", Input);
            Set(Movement, "groundLayers", (LayerMask)(1 << groundLayer));
            Set(Movement, "standingSize", Box.size);
            Set(Movement, "standingOffset", Box.offset);
            Set(Movement, "hasIsMovingParameter", true);
            Set(Movement, "hasIsGroundedParameter", true);
            Set(Movement, "hasJumpTriggerParameter", true);
            Set(Movement, "hasAttackTriggerParameter", true);
            Actor.SetActive(true);
            Animator.Rebind();
            Animator.Update(0f);
            Physics2D.SyncTransforms();
            var hit = Physics2D.BoxCast(new Vector2(2048f, 4f), Vector2.one, 0f, Vector2.down, 10f, 1 << groundLayer);
            Require(hit.collider == floorCollider, "Fixture floor is visible to the actual static Physics2D query");
        }

        public void PrepareAirborne(string state, float normalizedTime)
        {
            Animator.ResetTrigger("Jump");
            Animator.SetBool("IsGrounded", false);
            Animator.SetBool("IsMoving", state == "Run_Jump");
            Animator.Play("Base Layer." + state, 0, normalizedTime);
            Animator.Update(0f);
            Require(Animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer." + state), "Prepared actual " + state + " state");
        }

        public void EvaluateAnimator(float seconds)
        {
            for (float elapsed = 0f; elapsed < seconds; elapsed += .01f) Animator.Update(.01f);
        }

        public void Dispose()
        {
            if (Actor != null) Object.DestroyImmediate(Actor);
            if (Floor != null) Object.DestroyImmediate(Floor);
            Physics2D.SyncTransforms();
        }
    }

    private static bool IsJump(Animator animator)
    {
        var state = animator.GetCurrentAnimatorStateInfo(0);
        return state.IsName("Base Layer.Jump") || state.IsName("Base Layer.Run_Jump");
    }

    private static bool Advance(PlayerMovement2D movement, ref float velocity, float delta)
    {
        object[] args = { velocity, delta };
        bool landed = (bool)fallMethod.Invoke(movement, args);
        velocity = (float)args[0];
        return landed;
    }

    private static void Set(object target, string name, object value)
    {
        var field = target.GetType().GetField(name, Private);
        if (field == null) throw new MissingFieldException(target.GetType().Name, name);
        field.SetValue(target, value);
    }

    private static void Call(object target, string name)
    {
        var method = target.GetType().GetMethod(name, Private);
        if (method == null) throw new MissingMethodException(target.GetType().Name, name);
        method.Invoke(target, null);
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        checks++;
        Report.AppendLine("PASS " + message);
    }
}
#endif

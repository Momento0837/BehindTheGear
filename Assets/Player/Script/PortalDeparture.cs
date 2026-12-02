using System;
using System.Collections;
using UnityEngine;

public static class PortalDeparture
{
    private sealed class CameraSuspension
    {
        public readonly PlayerMovement2D Player;
        private readonly PlayerCameraFollow2D follow;
        private readonly bool wasEnabled;
        private bool released;

        public CameraSuspension(PlayerMovement2D player, PlayerCameraFollow2D cameraFollow)
        {
            Player = player;
            follow = cameraFollow;
            wasEnabled = follow != null && follow.enabled;
            activeCameraSuspension = this;
            if (follow != null) follow.enabled = false;
        }

        public void Release()
        {
            if (released) return;
            released = true;
            if (follow != null) follow.enabled = wasEnabled;
            if (ReferenceEquals(activeCameraSuspension, this)) activeCameraSuspension = null;
        }
    }

    private static CameraSuspension activeCameraSuspension;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset() => activeCameraSuspension = null;

    // Called under the black cover, before arrival captures and temporarily disables the camera.
    public static void ResumeCameraForArrival(PlayerMovement2D player)
    {
        if (activeCameraSuspension != null && activeCameraSuspension.Player == player)
            activeCameraSuspension.Release();
    }
    public static IEnumerator Travel(PlayerMovement2D player, ScenePortal2D portal, Func<IEnumerator> next)
    {
        var controls = player.GetComponent<PlayerControlLock>();
        var inventory = player.GetComponent<InventoryUI>();
        var bounds = player.GetComponent<PlayerMapBounds2D>();
        var body = player.GetComponent<Rigidbody2D>();
        var camera = Camera.main;
        var follow = camera != null ? camera.GetComponent<PlayerCameraFollow2D>() : null;
        bool inventoryEnabled = inventory != null && inventory.enabled;
        bool boundsEnabled = bounds != null && bounds.enabled;
        bool simulated = body != null && body.simulated;
        // Acquire() clears velocity; retain the jump before taking the input lock.
        float verticalVelocity = body != null ? body.linearVelocity.y : 0f;
        bool grounded = verticalVelocity <= .2f && player.IsGroundedForStory;
        Coroutine fallingDuringFade = null;
        AirborneFadeMotion fallingMotion = null;
        CameraSuspension cameraSuspension = null;
        controls?.Acquire();
        try
        {
            if (inventory != null) inventory.enabled = false;
            if (bounds != null) bounds.enabled = false;
            // W pressed in mid-air: land first (controls are already held), otherwise the walk-out below keeps the
            // jump height and the player leaves floating. Only the fall is kept; a short cap in case no ground is found.
            // "Grounded" turns true a little above the ground (the ground check reaches down), so also wait for the
            // fall itself to stop: a few physics steps without vertical movement.
            if (body != null && body.simulated)
            {
                int resting = 0;
                for (float waited = 0f; resting < 3 && waited < 3f; waited += Time.fixedDeltaTime)
                {
                    body.linearVelocity = new Vector2(0f, Mathf.Min(body.linearVelocity.y, 0f));
                    yield return new WaitForFixedUpdate();
                    resting = player.IsGroundedForStory && Mathf.Abs(body.linearVelocity.y) < .02f ? resting + 1 : 0;
                }
            }
            cameraSuspension = new CameraSuspension(player, follow);
            if (body != null) { body.linearVelocity = Vector2.zero; body.simulated = false; }
            int direction = portal.ExitDirection;
            player.SetCinematicWalking(true, grounded);
            player.GetComponent<PlayerSpriteFacing>()?.FaceAttack(direction);
            var position = player.transform.position;
            float targetX = position.x + direction * 8;
            if (camera != null)
                targetX = camera.ViewportToWorldPoint(new Vector3(direction < 0 ? -.15f : 1.15f, .5f,
                    Mathf.Abs(camera.transform.position.z - position.z))).x;
            while (direction * (targetX - position.x) > .01f)
            {
                position = player.transform.position;
                position.x = Mathf.MoveTowards(position.x, targetX, player.RunningSpeed * Time.unscaledDeltaTime);
                player.transform.position = position;
                if (body != null) body.position = position;
                if (!grounded) grounded = player.AdvanceCinematicFall(ref verticalVelocity, Time.unscaledDeltaTime);
                yield return null;
            }
            // Reaching the exit starts the transition even if the jump has not landed.
            if (!grounded)
            {
                fallingMotion = new AirborneFadeMotion(player, verticalVelocity);
                fallingDuringFade = player.StartCoroutine(fallingMotion.Run());
            }
            yield return next();
        }
        finally
        {
            if (fallingDuringFade != null && player != null) player.StopCoroutine(fallingDuringFade);
            fallingMotion?.Dispose();
            // The new Garbage scene has already placed the player outside its camera.
            // Do not clamp it back inside or erase its launch velocity when this old portal finishes.
            if (!StorySceneFlow.GarbageArrivalOwnsMotion)
            {
                if (player != null) player.SetCinematicWalking(false);
                if (body != null) { body.simulated = simulated; body.linearVelocity = Vector2.zero; }
                if (bounds != null) bounds.enabled = boundsEnabled;
            }
            if (inventory != null) inventory.enabled = inventoryEnabled;
            cameraSuspension?.Release();
            if (controls != null) controls.Release();
        }
    }

    private sealed class AirborneFadeMotion : IDisposable
    {
        private readonly PlayerMovement2D player;
        private readonly Animator animator;
        private readonly AnimatorUpdateMode previousMode;
        private float verticalVelocity;
        private bool disposed;

        public AirborneFadeMotion(PlayerMovement2D actor, float velocity)
        {
            player = actor;
            verticalVelocity = velocity;
            animator = actor.GetComponent<Animator>();
            previousMode = animator != null ? animator.updateMode : AnimatorUpdateMode.Normal;
            if (animator != null) animator.updateMode = AnimatorUpdateMode.UnscaledTime;
        }

        public IEnumerator Run()
        {
            try
            {
                while (!disposed && player != null && !SceneFadeTransition.IsOpaque && !PortalArrival.IsEntering
                    && !StorySceneFlow.GarbageArrivalOwnsMotion && !CutsceneVideoSequence.IsAnyVisible)
                {
                    if (!player.IsCinematicGrounded)
                        player.AdvanceCinematicFall(ref verticalVelocity, Time.unscaledDeltaTime);
                    yield return null;
                }
            }
            finally { Dispose(); }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (animator != null) animator.updateMode = previousMode;
        }
    }
}

using System.Collections;
using UnityEngine;

public sealed partial class StorySceneFlow
{
    private const float GarbagePursuitPanSeconds = 1.1f;
    private const float MarketPursuitPanSeconds = 1.25f;
    private const float MarketPursuitReturnSeconds = .8f;
    private const float PursuitBubbleRevealProgress = .35f;
    private bool pursuitPlayed;

    private AutomaticNpcBubble PreparePursuitBubble(string resourcePath, PlayerCameraFollow2D camera, bool leftSide = false, float opacity = 1f)
    {
        var source = Resources.Load<TextAsset>(resourcePath);
        if (source == null)
        {
            Debug.LogError("[Pursuit] Missing dialogue JSON: " + resourcePath);
            return null;
        }
        var bubble = gameObject.AddComponent<AutomaticNpcBubble>();
        bubble.ScreenRight = !leftSide;
        bubble.ScreenLeft = leftSide;
        bubble.Opacity = opacity;
        Vector3 anchor = player != null ? player.transform.position : transform.position;
        anchor.y = camera != null ? camera.transform.position.y : anchor.y + 2.55f;
        if (leftSide)
        {
            if (camera != null) anchor = camera.GetPursuitPlayerSideAnchor(anchor.z);
            else anchor.x -= 5f;
        }
        else if (camera != null && camera.TryGetRightMapEdge(out Vector3 edge))
        {
            // Keep the source on the actual map edge, including the artwork depth that limits the camera.
            // Its world position and size are captured once; camera motion never repositions this canvas.
            anchor.x = edge.x;
            anchor.z = edge.z;
        }
        else if (player != null && player.TryGetComponent<PlayerMapBounds2D>(out var bounds) && bounds.HasHorizontalBounds)
            anchor.x = bounds.HorizontalBounds.y;
        else anchor.x += 8f;
        float pixelSize = camera != null ? camera.GetPursuitReferencePixelSize(anchor.z) : 1f / 72f;
        bubble.PrepareWorld(dialogue != null ? dialogue.TalkingImage : null,
            ConversationDialogue.GetGreetingLines(source, int.MaxValue), anchor, pixelSize);
        return bubble;
    }

    private static IEnumerator ShowPreparedPursuitBubble(AutomaticNpcBubble bubble)
    {
        if (bubble == null) yield break;
        DialoguePresentation.Set(bubble, true);
        try
        {
            bubble.PlayPrepared();
            while (bubble.IsPlaying) yield return null;
        }
        finally { DialoguePresentation.Set(bubble, false); }
    }

    private IEnumerator PanToRightPursuitShout(string resourcePath, PlayerCameraFollow2D camera, float opacity = 1f, float panDuration = MarketPursuitPanSeconds)
    {
        if (camera != null)
        {
            camera.StoryLookOffset = 0f;
            camera.BeginPursuitFocus();
        }
        var bubble = PreparePursuitBubble(resourcePath, camera, opacity: opacity);
        try
        {
            if (bubble == null) yield break;
            camera?.AimPursuitBounds(bubble.WorldPresentationBounds, true, panDuration);
            // Start only once the actual world rectangle is visible. Pan/zoom can finish during the shout.
            yield return WaitForPursuitBubble(camera, bubble);
            yield return ShowPreparedPursuitBubble(bubble);
            yield return WaitForPursuitView(camera);
        }
        finally
        {
            if (bubble != null) { DialoguePresentation.Set(bubble, false); Destroy(bubble); }
        }
    }
    private IEnumerator PlayPursuitShout(string resourcePath)
    {
        var camera = Camera.main != null ? Camera.main.GetComponent<PlayerCameraFollow2D>() : null;
        float previousOffset = camera != null ? camera.StoryLookOffset : 0f;
        try
        {
            yield return PanToRightPursuitShout(resourcePath, camera, panDuration: GarbagePursuitPanSeconds);
            if (camera != null) camera.AimPursuitView(false, duration: GarbagePursuitPanSeconds, returnToNormalZoom: true);
            yield return WaitForPursuitView(camera);
        }
        finally
        {
            if (camera != null)
            {
                camera.StoryLookOffset = previousOffset;
                camera.EndPursuitFocus();
            }
        }
    }
    private static IEnumerator WaitForPursuitBubble(PlayerCameraFollow2D camera, AutomaticNpcBubble bubble)
    {
        if (camera == null || !camera.isActiveAndEnabled || bubble == null) yield break;
        yield return null;
        float deadline = Time.unscaledTime + 5f;
        while (camera != null && camera.isActiveAndEnabled && bubble != null
            && (camera.PursuitPanProgress < PursuitBubbleRevealProgress || !camera.IsPursuitBoundsVisible(bubble.WorldPresentationBounds))
            && Time.unscaledTime < deadline) yield return null;
        if (camera != null && bubble != null && !camera.IsPursuitBoundsVisible(bubble.WorldPresentationBounds))
            Debug.LogWarning("[Pursuit] The fixed world bubble could not be fully framed within the current map bounds.");
    }
    private static IEnumerator WaitForPursuitView(PlayerCameraFollow2D camera, bool waitForZoom = true)
    {
        if (camera == null || !camera.isActiveAndEnabled) yield break;
        // Give LateUpdate a frame to apply the new target before judging arrival.
        yield return null;
        float deadline = Time.unscaledTime + 5f;
        while (camera != null && camera.isActiveAndEnabled && !(waitForZoom ? camera.PursuitViewSettled : camera.PursuitPositionSettled)
            && Time.unscaledTime < deadline) yield return null;
    }

    private IEnumerator MarketPursuit()
    {
        // EnterMarket holds player/inventory input through both pans, both shouts, and the monologue.
        player.GetComponent<InventoryUI>()?.CloseForStoryDialogue();
        var camera = Camera.main != null ? Camera.main.GetComponent<PlayerCameraFollow2D>() : null;
        float previousOffset = camera != null ? camera.StoryLookOffset : 0f;
        DialoguePresentation.Set(this, true);
        try
        {
            yield return PanToRightPursuitShout("Dialogue/Market/market_pursuit_shout", camera, opacity: .5f);
            var leftBubble = PreparePursuitBubble("Dialogue/Market/market_pursuit_shout_left", camera, leftSide: true);
            try
            {
                if (leftBubble != null)
                {
                    camera?.AimPursuitBounds(leftBubble.WorldPresentationBounds, false, MarketPursuitReturnSeconds, motionBlur: true);
                    yield return WaitForPursuitBubble(camera, leftBubble);
                    yield return ShowPreparedPursuitBubble(leftBubble);
                    yield return WaitForPursuitView(camera);
                }
            }
            finally
            {
                if (leftBubble != null) { DialoguePresentation.Set(leftBubble, false); Destroy(leftBubble); }
            }
            if (camera != null)
            {
                camera.StoryLookOffset = previousOffset;
                camera.EndPursuitFocus();
            }
            yield return Say("Market/market_pursuit_monologue");
        }
        finally
        {
            if (camera != null)
            {
                camera.StoryLookOffset = previousOffset;
                camera.EndPursuitFocus();
            }
            DialoguePresentation.Set(this, false);
        }
    }

    private IEnumerator GarbagePursuit()
    {
        if (marketMap || pursuitPlayed) yield break;
        pursuitPlayed = true;
        busy = true;
        var controls = player.GetComponent<PlayerControlLock>();
        var ui = player.GetComponent<InventoryUI>();
        var previousEvent = dialogue.BeforeLineEvent;
        bool shoutPlayed = false;
        IEnumerator BeforeLine(string cue)
        {
            if (cue != "추격 말풍선")
            {
                if (previousEvent != null) yield return previousEvent(cue);
                yield break;
            }
            if (shoutPlayed) yield break;
            shoutPlayed = true;
            yield return PlayPursuitShout("Dialogue/Garbage/garbage_pursuit_shout");
        }
        controls?.Acquire();
        try
        {
            ui?.CloseForStoryDialogue();
            yield return GarbageEquipmentReaction();
            dialogue.BeforeLineEvent = BeforeLine;
            yield return Say("Garbage/garbage_pursuit_monologue");
        }
        finally
        {
            dialogue.BeforeLineEvent = previousEvent;
            controls?.Release();
            busy = false;
        }
    }
}

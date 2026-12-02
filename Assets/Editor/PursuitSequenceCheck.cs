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
using TMPro;
using UnityEngine.UI;
using System.Collections.Generic;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[InitializeOnLoad]
public static class PursuitSequenceCheck
{
    private const string Folder = "Logs/Validation/PursuitSequence";
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static PursuitSequenceCheck() => EditorApplication.update += Poll;
    private static void Poll()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode
            || !File.Exists(Folder + "/smooth-and-market.request")) return;
        File.Delete(Folder + "/smooth-and-market.request");
        Run();
    }
    [MenuItem("Tools/Checks/Pursuit Sequence")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        Directory.CreateDirectory(Folder);
        var report = new StringBuilder();
        var preview = EditorSceneManager.NewPreviewScene();
        try
        {
            foreach (string path in new[] { "Dialogue/Garbage/garbage_pursuit_shout",
                "Dialogue/Market/market_pursuit_shout", "Dialogue/Market/market_pursuit_shout_left" })
            {
                var data = Resources.Load<TextAsset>(path);
                Require(data != null && ConversationDialogue.GetGreetingLines(data, int.MaxValue).Length == 1,
                    "Exactly one shout in " + path);
            }
            Require(Resources.Load<TextAsset>("Dialogue/Forest/forest_combat_monologue") != null, "Post-combat monologue exists");
            report.AppendLine("PASS three pursuit shouts and separate post-combat dialogue");

            var visual = New(preview, "Bubble alpha check", typeof(RectTransform), typeof(CanvasGroup));
            var bubble = visual.AddComponent<AutomaticNpcBubble>();
            Set(bubble, "bubble", visual.GetComponent<RectTransform>());
            Set(bubble, "group", visual.GetComponent<CanvasGroup>());
            bubble.ScreenRight = true;
            bubble.Opacity = .5f;
            foreach (float t in new[] { 0f, .1f, .22f, .3f, .48f, 1f })
            {
                Call(bubble, "ApplyEntrance", t);
                float alpha = visual.GetComponent<CanvasGroup>().alpha;
                Require(alpha >= 0f && alpha <= .50001f, "Right bubble opacity capped throughout its entrance");
            }
            Require(Mathf.Abs(visual.GetComponent<CanvasGroup>().alpha - .5f) < .00001f, "Right bubble holds 50 percent opacity");
            bubble.ScreenRight = false; bubble.ScreenLeft = true; bubble.Opacity = 1f;
            Call(bubble, "ApplyEntrance", .48f);
            Require(Mathf.Approximately(visual.GetComponent<CanvasGroup>().alpha, 1f), "Left bubble reaches full opacity");
            report.AppendLine("PASS right 50 percent / left 100 percent entrance opacity");

            var cameraObject = New(preview, "Pursuit camera check", typeof(Camera));
            var camera = cameraObject.GetComponent<Camera>();
            camera.orthographic = true; camera.orthographicSize = 5; camera.pixelRect = new Rect(0, 0, 1920, 1080); camera.aspect = 16f / 9f;
            cameraObject.transform.position = new Vector3(55, 0, -10);
            var follow = cameraObject.AddComponent<PlayerCameraFollow2D>();
            var player = New(preview, "Pursuit player check");
            player.transform.position = new Vector3(49, -2.5f, 0);
            Set(follow, "attachedCamera", camera);
            Set(follow, "cameraZ", -10f);
            Set(follow, "target", player.transform);
            Set(follow, "clampToHorizontalBounds", true);
            Set(follow, "horizontalWorldBounds", new Vector2(44.92f, 97.28f));
            follow.BeginPursuitFocus();
            follow.AimPursuitView(true);
            Require(Mathf.Approximately((float)Read(follow, "pursuitWorldX"), 97.28f), "Right view targets map's right side");
            camera.orthographicSize = 4.5f;
            float right = (float)Call(follow, "ClampHorizontalPosition", 97.28f);
            cameraObject.transform.position = new Vector3(right, 0, -10);
            Require(follow.PursuitViewSettled, "Camera arrival respects zoomed right boundary");
            follow.AimPursuitView(false, duration: .5f, motionBlur: true);
            float rawLeft = (float)Read(follow, "pursuitWorldX");
            float left = (float)Call(follow, "ClampHorizontalPosition", rawLeft);
            Require(left < right && left >= 44.92f, "Return view moves left toward the player inside map bounds");
            Require(!follow.PursuitViewSettled, "Timed return cannot finish before its half-second motion");
            float previousX = right, endpoint = right, peakBlur = 0f;
            for (int frame = 0; frame < 30; frame++)
            {
                endpoint = (float)Call(follow, "StepPursuitPan", rawLeft, 1f / 60f);
                Call(follow, "UpdatePursuitBlur", endpoint - previousX, 1f / 60f);
                cameraObject.transform.position = new Vector3(endpoint, 0, -10);
                previousX = endpoint;
                peakBlur = Mathf.Max(peakBlur, PrototypeScreenEffects.StoryPanBlurPixels);
            }
            float remainingBlur = PrototypeScreenEffects.StoryPanBlurPixels;
            Require(Mathf.Abs(endpoint - left) < .001f && !(bool)Read(follow, "pursuitTimedPan"),
                "Camera movement ends in exactly half a second");
            Require(peakBlur > 30f && remainingBlur > 0f && remainingBlur < peakBlur,
                "Blur follows movement speed and decelerates without snapping to zero");
            Call(follow, "UpdatePursuitBlur", 0f, 1f / 60f);
            Require(PrototypeScreenEffects.StoryPanBlurPixels > 0f && PrototypeScreenEffects.StoryPanBlurPixels < remainingBlur,
                "Residual blur fades smoothly after the camera stops");
            for (int frame = 0; frame < 90; frame++) Call(follow, "UpdatePursuitBlur", 0f, 1f / 60f);
            Require(PrototypeScreenEffects.StoryPanBlurPixels == 0f, "Residual blur fully clears");
            Require(follow.PursuitViewSettled, "Player-side arrival is detected after the blur settles");
            follow.EndPursuitFocus();
            Require(Read(follow, "pursuitWorldX") == null && !(bool)Read(follow, "pursuitFocus"), "Pursuit camera target is released");
            report.AppendLine("PASS bounded right-to-player targets, half-second strong blur, arrival, and cleanup");

            Require(follow.TryGetRightMapEdge(out Vector3 flatEdge) && Mathf.Abs(flatEdge.x - 97.28f) < .001f
                && flatEdge.z == 0f, "Orthographic pursuit uses the configured map edge");
            camera.orthographic = false;
            camera.fieldOfView = 20f;
            cameraObject.transform.position = new Vector3(71.1f, 0f, -27.24f);
            camera.ResetWorldToCameraMatrix();
            var artwork = (System.Collections.Generic.List<Bounds>)Read(follow, "mapArtwork");
            artwork.Add(new Bounds(new Vector3(71.1f, 0f, 5.77f), new Vector3(52.36f, 20f, .01f)));
            Require(follow.TryGetRightMapEdge(out Vector3 artEdge) && Mathf.Abs(artEdge.z - 5.77f) < .001f,
                "Perspective pursuit uses the artwork plane that actually limits the camera");
            float edgeCameraX = (float)Call(follow, "ClampHorizontalPosition", 97.28f);
            cameraObject.transform.position = new Vector3(edgeCameraX, 0f, -27.24f);
            camera.ResetWorldToCameraMatrix();
            Require(Mathf.Abs(camera.WorldToViewportPoint(artEdge).x - 1f) < .001f,
                "Pursuit source reaches the visible rightmost map edge");

            VerifyWorldBubblePresentation(preview, camera, follow, report);
            var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Settings/WorldMotionEffects.shader");
            Require(shader != null && !ShaderUtil.ShaderHasError(shader), "World motion shader imported without errors");
            report.AppendLine("PASS transient world-blur shader import");

            var flowObject = New(preview, "Completed combat check");
            flowObject.SetActive(false);
            var flow = flowObject.AddComponent<StorySceneFlow>();
            camera.orthographic = true;
            camera.orthographicSize = 5f;
            cameraObject.transform.position = new Vector3(55f, 0f, -10f);
            camera.ResetWorldToCameraMatrix();
            artwork.Clear();
            Set(follow, "cameraZ", -10f);
            Set(follow, "hasDialogueLens", false);
            follow.StoryLookOffset = .7f;
            float garbageDuration = (float)typeof(StorySceneFlow).GetField("GarbagePursuitPanSeconds",
                BindingFlags.Static | BindingFlags.NonPublic).GetRawConstantValue();
            float marketDuration = (float)typeof(StorySceneFlow).GetField("MarketPursuitPanSeconds",
                BindingFlags.Static | BindingFlags.NonPublic).GetRawConstantValue();
            float marketReturnDuration = (float)typeof(StorySceneFlow).GetField("MarketPursuitReturnSeconds",
                BindingFlags.Static | BindingFlags.NonPublic).GetRawConstantValue();
            Require(garbageDuration >= 1f && marketDuration >= 1f, "Full-map opening pans have time to ease in and out");
            VerifyFlowWaitsForWorldBubble(flow, follow, camera, garbageDuration, report);
            foreach (bool orthographic in new[] { true, false })
            foreach (int fps in new[] { 30, 60, 144 })
            foreach (bool garbage in new[] { true, false })
            {
                camera.orthographic = orthographic;
                camera.orthographicSize = 5f;
                camera.fieldOfView = 20f;
                float z = orthographic ? -10f : -27.24f;
                float normalLens = orthographic ? 5f : 20f;
                float duration = garbage ? garbageDuration : marketDuration;
                string label = (garbage ? "Garbage" : "Market") + (orthographic ? " orthographic" : " perspective") + " at " + fps + " FPS";
                cameraObject.transform.position = new Vector3(60f, 0f, z);
                camera.ResetWorldToCameraMatrix();
                Set(follow, "cameraZ", z);
                Set(follow, "hasDialogueLens", false);
                artwork.Clear();
                if (!orthographic)
                    artwork.Add(new Bounds(new Vector3(71.1f, 0f, 5.77f), new Vector3(52.36f, 20f, .01f)));
                follow.BeginPursuitFocus();
                follow.AimPursuitView(true, duration: duration);
                VerifySynchronizedPan(follow, camera, normalLens * .9f, duration, fps, label + " right/zoom-in");
                float returnDuration = garbage ? garbageDuration : marketReturnDuration;
                follow.AimPursuitView(false, duration: returnDuration, returnToNormalZoom: garbage);
                VerifySynchronizedPan(follow, camera, normalLens * (garbage ? 1f : .9f), returnDuration, fps,
                    label + (garbage ? " return/zoom-out" : " left/held zoom"));
                follow.EndPursuitFocus();
                if (garbage)
                {
                    for (int frame = 0; frame < fps; frame++) Call(follow, "UpdateFocusLens", normalLens, 1f / fps);
                    Require(Mathf.Abs(Lens(camera) - normalLens) < .0001f,
                        label + ": ending pursuit after the return causes no extra zoom-out tail");
                }
            }
            report.AppendLine("PASS softened synchronized 1.1s Garbage / 1.25s Market opening pans, 0.8s left Market return, held left zoom; 30 / 60 / 144 FPS");

            var actor = player.AddComponent<PlayerMovement2D>();
            Set(actor, "body", player.GetComponent<Rigidbody2D>());
            Set(actor, "box", player.GetComponent<BoxCollider2D>());
            var suspensionType = typeof(PortalDeparture).GetNestedType("CameraSuspension", BindingFlags.NonPublic);
            object outgoing = Activator.CreateInstance(suspensionType, new object[] { actor, follow });
            PortalArrival incoming = null;
            try
            {
                Require(!follow.enabled, "Departure suspends camera tracking");
                PortalDeparture.ResumeCameraForArrival(null);
                Require(!follow.enabled, "Only the travelling player can hand over its camera");
                PortalDeparture.ResumeCameraForArrival(actor);
                Require(follow.enabled, "Black-screen handoff restores the original camera state before arrival");
                incoming = (PortalArrival)Activator.CreateInstance(typeof(PortalArrival), Private,
                    null, new object[] { actor, camera }, null);
                Require(!follow.enabled && (bool)Read(incoming, "followEnabled"),
                    "Arrival temporarily suspends an originally enabled camera");
                player.transform.position = (Vector3)Read(incoming, "destination");
                player.GetComponent<Rigidbody2D>().position = player.transform.position;
                Require(!incoming.Enter().MoveNext() && follow.enabled,
                    "Arrival completion restores camera tracking before Market dialogue");
                var marketShout = (IEnumerator)Call(flow, "PanToRightPursuitShout",
                    "Dialogue/Market/market_pursuit_shout", follow, .5f, marketDuration);
                Require(marketShout.MoveNext() && (bool)Read(follow, "pursuitFocus")
                    && Read(follow, "pursuitWorldX") != null && Mathf.Approximately((float)Read(follow, "pursuitPanDuration"), marketDuration),
                    "Market pursuit acquires its camera after the actual portal arrival lifecycle");
                foreach (var prepared in flow.GetComponents<AutomaticNpcBubble>()) UnityEngine.Object.DestroyImmediate(prepared);
                (marketShout as IDisposable)?.Dispose();
                follow.EndPursuitFocus();
                follow.enabled = false;
                suspensionType.GetMethod("Release").Invoke(outgoing, null);
                Require(!follow.enabled, "Completed departure cannot overwrite a subsequent camera owner");
                object originallyDisabled = Activator.CreateInstance(suspensionType, new object[] { actor, follow });
                PortalDeparture.ResumeCameraForArrival(actor);
                Require(!follow.enabled, "Originally disabled cameras remain disabled after handoff");
                suspensionType.GetMethod("Release").Invoke(originallyDisabled, null);
            }
            finally
            {
                incoming?.Dispose();
                suspensionType.GetMethod("Release").Invoke(outgoing, null);
                follow.enabled = true;
            }
            report.AppendLine("PASS portal departure-to-arrival camera handoff and Market pursuit activation");
            Set(flow, "ready", true);
            var completed = (IEnumerator)Call(flow, "FinishForestCombat");
            Require(!completed.MoveNext(), "Completed encounter does not replay its monologue");
            report.AppendLine("PASS completed-combat replay guard");
            report.AppendLine("RESULT: PASS");
        }
        catch (Exception error) { report.AppendLine("RESULT: FAIL\n" + error); Debug.LogException(error); }
        finally
        {
            EditorSceneManager.ClosePreviewScene(preview);
            File.WriteAllText(Folder + "/result.txt", report.ToString());
        }
    }
    private static void VerifyWorldBubblePresentation(Scene preview, Camera camera, PlayerCameraFollow2D follow,
        StringBuilder report)
    {
        var library = Resources.Load<DialogueCanvasPrefabs>("Dialogue/CanvasPrefabs");
        var style = library != null && library.storyCanvas != null
            ? library.storyCanvas.GetComponent<DialogueCanvasView>()?.talking : null;
        Require(style != null && style.sprite != null, "World shouts use the authored sliced speech-bubble image");
        string[] paths = { "Dialogue/Garbage/garbage_pursuit_shout", "Dialogue/Market/market_pursuit_shout",
            "Dialogue/Market/market_pursuit_shout_left" };
        var mapArtwork = ReadSavedMapArtwork();
        var artwork = (List<Bounds>)Read(follow, "mapArtwork");
        for (int index = 0; index < paths.Length; index++)
        {
            bool leftSide = index == 2;
            Vector2 mapBounds = index == 0 ? new Vector2(-8f, 26.18f) : new Vector2(44.92f, 97.28f);
            Set(follow, "horizontalWorldBounds", mapBounds);
            artwork.Clear(); artwork.AddRange(mapArtwork[index == 0 ? 0 : 1]);
            var lines = ConversationDialogue.GetGreetingLines(Resources.Load<TextAsset>(paths[index]), int.MaxValue);
            var host = New(preview, paths[index]);
            host.transform.position = new Vector3(-100, 20, 0);
            var shout = host.AddComponent<AutomaticNpcBubble>();
            shout.ScreenLeft = leftSide; shout.ScreenRight = !leftSide; shout.Opacity = index == 1 ? .5f : 1f;
            camera.orthographic = false; camera.fieldOfView = 20f;
            camera.transform.position = new Vector3((mapBounds.x + mapBounds.y) * .5f, .1f, -27.24f);
            camera.ResetWorldToCameraMatrix();
            Set(follow, "cameraZ", -27.24f); Set(follow, "hasDialogueLens", false);
            follow.BeginPursuitFocus();
            Require(follow.TryGetRightMapEdge(out Vector3 rightAnchor), paths[index] + ": map source edge exists");
            Vector3 anchor = leftSide ? follow.GetPursuitPlayerSideAnchor(0f) : rightAnchor;
            shout.PrepareWorld(style, lines, anchor, follow.GetPursuitReferencePixelSize(anchor.z));
            var canvas = (Canvas)Read(shout, "canvas");
            var rect = (RectTransform)Read(shout, "bubble");
            var group = (CanvasGroup)Read(shout, "group");
            var text = (TMP_Text)Read(shout, "text");
            var image = (Image)Read(shout, "image");
            Bounds bounds = shout.WorldPresentationBounds;
            Require(canvas != null && canvas.renderMode == RenderMode.WorldSpace
                && canvas.gameObject.scene == preview && canvas.transform.parent == null,
                paths[index] + ": physical Canvas is an independent object in the isolated preview scene");
            Require(!canvas.enabled && group.alpha == 0f && !shout.IsPlaying && shout.RevealedLineCount == 0,
                paths[index] + ": preparation measures the line without showing or playing it");
            Require(text.text == lines[0] && text.font != null && text.fontSharedMaterial != null
                && image.sprite == style.sprite && image.type == Image.Type.Sliced,
                paths[index] + ": authored JSON text, font material, and sliced background are connected");
            Require(bounds.size.x > 0f && bounds.size.y > 0f && Mathf.Abs(bounds.center.z - anchor.z) < .0001f,
                paths[index] + ": full presentation bounds retain the actual map plane");
            Require(!group.interactable && !group.blocksRaycasts && !image.raycastTarget && !text.raycastTarget,
                paths[index] + ": world presentation cannot consume UI or gameplay pointer events");
            Vector3 rootPosition = canvas.transform.position, rootScale = canvas.transform.lossyScale;
            Quaternion rootRotation = canvas.transform.rotation;
            canvas.worldCamera = camera;
            canvas.enabled = true; // Edit-mode validation does not start live MonoBehaviour coroutines.
            text.maxVisibleCharacters = int.MaxValue;
            Call(shout, "ApplyEntrance", 1f); Call(shout, "PositionBubble", camera);
            Canvas.ForceUpdateCanvases(); text.ForceMeshUpdate();
            Rect before = Project(camera, rect);
            camera.transform.position += Vector3.right * 2f;
            camera.ResetWorldToCameraMatrix();
            Call(shout, "PositionBubble", camera);
            Rect afterPan = Project(camera, rect);
            Require(afterPan.center.x < before.center.x - 1f && Mathf.Abs(afterPan.width - before.width) < .1f,
                paths[index] + ": a camera pan moves the fixed bubble across the screen without resizing it");
            camera.fieldOfView = 16f;
            Call(shout, "PositionBubble", camera);
            Rect afterZoom = Project(camera, rect);
            Require(afterZoom.width > afterPan.width * 1.1f && afterZoom.height > afterPan.height * 1.1f,
                paths[index] + ": zoom naturally enlarges the physical bubble and its text");
            foreach (float t in new[] { 0f, .1f, .2f, .22f, .38f, .48f, 1f })
            {
                Call(shout, "ApplyEntrance", t); Call(shout, "PositionBubble", camera);
                Require((canvas.transform.position - rootPosition).sqrMagnitude < .00000001f
                    && (canvas.transform.lossyScale - rootScale).sqrMagnitude < .00000001f
                    && Quaternion.Angle(canvas.transform.rotation, rootRotation) < .0001f,
                    paths[index] + ": pan, zoom, and local entrance never move or rescale the world root");
                Require((shout.WorldPresentationBounds.center - bounds.center).sqrMagnitude < .00000001f
                    && (shout.WorldPresentationBounds.size - bounds.size).sqrMagnitude < .00000001f,
                    paths[index] + ": camera framing bounds remain fixed throughout the follow-through");
                Require(group.alpha >= 0 && group.alpha <= shout.Opacity + .0001f,
                    paths[index] + ": authored opacity remains capped during world-space entrance");
            }
            camera.fieldOfView = 20f;
            camera.transform.position = new Vector3((mapBounds.x + mapBounds.y) * .5f, .1f, -27.24f);
            camera.ResetWorldToCameraMatrix();
            follow.EndPursuitFocus(); Set(follow, "hasDialogueLens", false); follow.BeginPursuitFocus();
            follow.AimPursuitBounds(bounds, !leftSide, duration: 1.25f);
            float destination = (float)Read(follow, "pursuitWorldX");
            for (int frame = 0; frame < 76; frame++)
            {
                float x = (float)Call(follow, "StepPursuitPan", destination, 1f / 60f);
                camera.transform.position = new Vector3(x, camera.transform.position.y, camera.transform.position.z);
                camera.ResetWorldToCameraMatrix();
            }
            Require(follow.IsPursuitBoundsVisible(bounds), paths[index] + ": the camera frames the entire fixed bubble at arrival");
            Require(Mathf.Abs((float)Call(follow, "ClampHorizontalPosition", camera.transform.position.x)
                - camera.transform.position.x) < .002f, paths[index] + ": framing respects the actual artwork boundary");
            Require((canvas.transform.position - anchor).sqrMagnitude < .00000001f,
                paths[index] + ": visibility is achieved by moving the camera, never by screen clamping the bubble");
            report.AppendLine($"PASS {paths[index]} saved map [{mapBounds.x}, {mapBounds.y}], artwork={artwork.Count}, anchor={anchor}, bounds={bounds}, camera={camera.transform.position}, FOV={camera.fieldOfView}");
            if (index == 0) RenderWorldBubblePreview(preview, camera, text, report);
            follow.EndPursuitFocus();
            UnityEngine.Object.DestroyImmediate(host);
        }
        report.AppendLine("PASS three authored world shouts: hidden preparation, real Canvas/TMP, fixed anchors and scales, camera-relative motion/zoom, both sides visible inside map bounds");
    }

    private static List<Bounds>[] ReadSavedMapArtwork()
    {
        var result = new[] { new List<Bounds>(), new List<Bounds>() };
        var source = EditorSceneManager.OpenPreviewScene("Assets/Scenes/Main/Market.unity");
        try
        {
            string[] names = { "#2_Garbage", "#3_Market" };
            Vector2[] limits = { new Vector2(-8f, 26.18f), new Vector2(44.92f, 97.28f) };
            for (int index = 0; index < names.Length; index++)
            {
                GameObject map = Array.Find(source.GetRootGameObjects(), root => root.name == names[index]);
                Require(map != null, "Saved map root exists: " + names[index]);
                foreach (var renderer in map.GetComponentsInChildren<SpriteRenderer>(true))
                {
                    if (!renderer.enabled || renderer.sprite == null) continue;
                    Bounds local = renderer.sprite.bounds;
                    Bounds bounds = new Bounds(renderer.transform.TransformPoint(local.center), Vector3.zero);
                    for (int corner = 0; corner < 8; corner++)
                        bounds.Encapsulate(renderer.transform.TransformPoint(new Vector3(
                            (corner & 1) == 0 ? local.min.x : local.max.x,
                            (corner & 2) == 0 ? local.min.y : local.max.y,
                            (corner & 4) == 0 ? local.min.z : local.max.z)));
                    float overlap = Mathf.Min(limits[index].y, bounds.max.x) - Mathf.Max(limits[index].x, bounds.min.x);
                    if (bounds.size.x > 10f && overlap > (limits[index].y - limits[index].x) * .5f)
                        result[index].Add(bounds);
                }
                Require(result[index].Count > 0, "Saved map supplies real parallax artwork bounds: " + names[index]);
            }
        }
        finally { EditorSceneManager.ClosePreviewScene(source); }
        return result;
    }

    private static void RenderWorldBubblePreview(Scene preview, Camera camera, TMP_Text text, StringBuilder report)
    {
        var previous = RenderTexture.active;
        var target = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
        var readback = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        CameraClearFlags clear = camera.clearFlags;
        Color background = camera.backgroundColor;
        try
        {
            camera.scene = preview;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.13f, .17f, .21f, 1f);
            camera.GetUniversalAdditionalCameraData().renderPostProcessing = false;
            target.Create();
            Canvas.ForceUpdateCanvases(); text.ForceMeshUpdate();
            RenderPipeline.SubmitRenderRequest(camera,
                new UniversalRenderPipeline.SingleCameraRequest { destination = target });
            RenderTexture.active = target;
            readback.ReadPixels(new Rect(0, 0, target.width, target.height), 0, 0); readback.Apply();
            string path = Folder + "/world-bubble-preview.png";
            File.WriteAllBytes(path, readback.EncodeToPNG());
            report.AppendLine("RENDER " + path);
        }
        finally
        {
            camera.clearFlags = clear; camera.backgroundColor = background;
            RenderTexture.active = previous;
            target.Release(); UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(readback);
        }
    }

    private static Rect Project(Camera camera, RectTransform rect)
    {
        var corners = new Vector3[4]; rect.GetWorldCorners(corners);
        Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
        foreach (Vector3 point in corners)
        {
            Vector2 screen = camera.WorldToScreenPoint(point);
            min = Vector2.Min(min, screen); max = Vector2.Max(max, screen);
        }
        return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
    }

    private static void VerifyFlowWaitsForWorldBubble(StorySceneFlow flow, PlayerCameraFollow2D follow,
        Camera camera, float duration, StringBuilder report)
    {
        var sequence = (IEnumerator)Call(flow, "PanToRightPursuitShout",
            "Dialogue/Garbage/garbage_pursuit_shout", follow, 1f, duration);
        try
        {
            Require(sequence.MoveNext() && sequence.Current is IEnumerator,
                "Right shout prepares its world object and begins a camera visibility wait");
            var prepared = flow.GetComponent<AutomaticNpcBubble>();
            Require(prepared != null && prepared.WorldPresentationBounds.size.x > 0f && !prepared.IsPlaying
                && !((Canvas)Read(prepared, "canvas")).enabled,
                "The actual story sequence prepares a hidden world bubble before moving the camera");
            Bounds bounds = prepared.WorldPresentationBounds;
            float destination = (float)Read(follow, "pursuitWorldX");
            Require((bool)Read(follow, "pursuitFocus") && follow.StoryLookOffset == 0f
                && destination > camera.transform.position.x,
                "Shared shout flow frames the real bubble toward the map edge, without a short look offset");
            var reveal = (IEnumerator)sequence.Current;
            Require(reveal.MoveNext(), "Camera reveal waits at least one update before testing visibility");
            bool waiting = true;
            for (int frame = 0; frame < 180 && waiting; frame++)
            {
                if (frame > 0)
                {
                    bool ready = follow.PursuitPanProgress >= .35f && follow.IsPursuitBoundsVisible(bounds);
                    waiting = reveal.MoveNext();
                    Require(waiting != ready, "Story playback waits for both camera lead-in and complete world-bubble visibility");
                    if (!waiting) break;
                }
                float x = (float)Call(follow, "StepPursuitPan", destination, 1f / 60f);
                camera.transform.position = new Vector3(x, camera.transform.position.y, camera.transform.position.z);
                camera.ResetWorldToCameraMatrix();
            }
            Require(!waiting && follow.IsPursuitBoundsVisible(bounds), "World shout becomes readable without moving its anchor");
            Require(sequence.MoveNext() && sequence.Current is IEnumerator,
                "Prepared bubble playback follows the visibility wait");
            for (int frame = 0; frame < 180 && !follow.PursuitPositionSettled; frame++)
            {
                float x = (float)Call(follow, "StepPursuitPan", destination, 1f / 60f);
                camera.transform.position = new Vector3(x, camera.transform.position.y, camera.transform.position.z);
                camera.ResetWorldToCameraMatrix();
            }
            Require(follow.PursuitViewSettled, "Camera completes its synchronized position and lens while the shout is presented");
            Require(sequence.MoveNext() && sequence.Current is IEnumerator,
                "The story sequence keeps its final arrival guard after the shout");
        }
        finally
        {
            foreach (var prepared in flow.GetComponents<AutomaticNpcBubble>()) UnityEngine.Object.DestroyImmediate(prepared);
            (sequence as IDisposable)?.Dispose();
            follow.EndPursuitFocus();
        }
        report.AppendLine("PASS actual story sequence: hidden world layout first, eased camera lead-in, complete visibility before playback, guarded arrival");
    }
    private static float Lens(Camera camera) => camera.orthographic ? camera.orthographicSize : camera.fieldOfView;

    private static void VerifySynchronizedPan(PlayerCameraFollow2D follow, Camera camera, float targetLens,
        float duration, int fps, string label)
    {
        float rawDestination = (float)Read(follow, "pursuitWorldX");
        float startX = camera.transform.position.x, startLens = Lens(camera), previousProgress = 0f;
        bool checkedEaseIn = false, checkedEaseOut = false;
        int frames = Mathf.CeilToInt(duration * fps);
        for (int frame = 1; frame <= frames; frame++)
        {
            float beforeLens = Lens(camera);
            Call(follow, "UpdateFocusLens", targetLens, 1f / fps);
            Require(Mathf.Abs(Lens(camera) - beforeLens) < .000001f,
                label + ": ordinary lens smoothing cannot advance the shared pursuit clock");
            float x = (float)Call(follow, "StepPursuitPan", rawDestination, 1f / fps);
            float destination = (float)Call(follow, "ClampHorizontalPosition", rawDestination);
            float panProgress = (x - startX) / (destination - startX);
            float timeProgress = Mathf.Clamp01(frame / (duration * fps));
            Require(panProgress >= previousProgress - .0001f && panProgress <= 1.0001f,
                label + ": pan progresses monotonically without overshooting");
            if (Mathf.Abs(targetLens - startLens) > .0001f)
            {
                float zoomProgress = (Lens(camera) - startLens) / (targetLens - startLens);
                Require(Mathf.Abs(panProgress - zoomProgress) < .0001f,
                    label + ": horizontal and lens progress stay synchronized with the changing map boundary");
            }
            else Require(Mathf.Abs(Lens(camera) - targetLens) < .0001f, label + ": the left Market pan holds its zoom");
            if (timeProgress >= .15f && timeProgress <= .3f)
            {
                checkedEaseIn = true;
                Require(panProgress < timeProgress * .65f, label + ": movement eases into its travel instead of starting at cruising speed");
            }
            if (timeProgress >= .7f && timeProgress <= .85f)
            {
                checkedEaseOut = true;
                Require(panProgress > 1f - (1f - timeProgress) * .65f, label + ": movement eases toward its endpoint");
            }
            Require(Mathf.Abs((float)Call(follow, "ClampHorizontalPosition", x) - x) < .002f,
                label + ": every sampled position stays within the currently visible map bounds");
            camera.transform.position = new Vector3(x, camera.transform.position.y, camera.transform.position.z);
            camera.ResetWorldToCameraMatrix();
            previousProgress = panProgress;
            if (timeProgress < .999f) Require(!follow.PursuitViewSettled, label + ": arrival cannot complete before its duration");
        }
        Require(checkedEaseIn && checkedEaseOut && follow.PursuitViewSettled && !(bool)Read(follow, "pursuitTimedPan")
            && Mathf.Abs(Lens(camera) - targetLens) < .0001f && Mathf.Abs(previousProgress - 1f) < .0001f,
            label + ": pan and requested lens finish together within one simulated frame of their duration");
        for (int frame = 0; frame < fps; frame++) Call(follow, "UpdateFocusLens", targetLens, 1f / fps);
        Require(Mathf.Abs(Lens(camera) - targetLens) < .0001f && Mathf.Abs((float)Read(follow, "lensVelocity")) < .0001f,
            label + ": no independent lens smoothing tail remains after arrival");
    }

    private static GameObject New(Scene scene, string name, params Type[] components)
    {
        var go = new GameObject(name, components);
        SceneManager.MoveGameObjectToScene(go, scene);
        return go;
    }
    private static object Read(object target, string name) => target.GetType().GetField(name, Private).GetValue(target);
    private static void Set(object target, string name, object value) => target.GetType().GetField(name, Private).SetValue(target, value);
    private static object Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, Private).Invoke(target, args);
    private static void Require(bool success, string message) { if (!success) throw new Exception(message); }
}
#endif

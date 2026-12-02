using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(1100)]
public sealed class AutomaticNpcBubble : MonoBehaviour
{
    Canvas canvas;
    RectTransform bubble;
    TMP_Text text;
    Image image;
    CanvasGroup group;
    float entranceElapsed, exitDrop;
    // Pursuit side controls the tail and entrance animation, not a screen attachment.
    public bool ScreenRight { get; set; }
    public bool ScreenLeft { get; set; }
    public float Opacity { get; set; } = 1f;
    bool PursuitShout => ScreenRight || ScreenLeft;
    float MaximumOpacity => Mathf.Clamp01(Opacity);
    public bool PlayerReaction { get; set; }
    bool worldSpace;
    Vector2 worldRestPosition;
    Bounds worldPresentationBounds;
    string[] preparedLines;
    public Bounds WorldPresentationBounds => worldPresentationBounds;
    float sliceScale = 1f;
    Vector3 headAnchor = Vector3.up * 2.55f;
    bool headAnchorCaptured;
    const float WorldEdgePadding = 12f;
    const float HeadGap = 12f;
    const float FadeDuration = .5f;
    float EntranceDuration => PursuitShout || PlayerReaction ? .48f : FadeDuration;
    public bool IsPlaying { get; private set; }
    public int RevealedLineCount { get; private set; }

    public void Begin(Image style, string[] lines)
    {
        if (PursuitShout)
            PrepareWorld(style, lines, transform.position, .01f);
        else
        {
            Prepare(style, lines, false);
            CaptureHeadAnchor();
            RenderPipelineManager.beginCameraRendering += PositionAtRender;
        }
        PlayPrepared();
    }

    // Layout is prepared while hidden so the camera can frame the complete world object first.
    // The anchor and units-per-pixel are captured once and never track camera motion or zoom.
    public void PrepareWorld(Image style, string[] lines, Vector3 anchor, float unitsPerReferencePixel)
    {
        Prepare(style, lines, true);
        var root = (RectTransform)canvas.transform;
        root.sizeDelta = new Vector2(1280, 720);
        root.pivot = new Vector2(.5f, .5f);
        root.position = anchor;
        root.rotation = Quaternion.identity;
        root.localScale = Vector3.one * Mathf.Max(.0001f, unitsPerReferencePixel);
        bool first = true;
        foreach (string line in preparedLines)
        {
            LayoutLine(line);
            Bounds bounds = MeasureWorldPresentationBounds();
            if (first) { worldPresentationBounds = bounds; first = false; }
            else worldPresentationBounds.Encapsulate(bounds);
        }
        if (first) worldPresentationBounds = new Bounds(anchor, Vector3.zero);
        else LayoutLine(preparedLines[0]);
        PositionBubble(null);
    }

    void Prepare(Image style, string[] lines, bool inWorld)
    {
        StopAllCoroutines();
        RenderPipelineManager.beginCameraRendering -= PositionAtRender;
        DestroyCanvas();
        IsPlaying = false;
        RevealedLineCount = 0;
        entranceElapsed = exitDrop = 0;
        preparedLines = lines ?? System.Array.Empty<string>();
        worldSpace = inWorld;
        var root = new GameObject(PlayerReaction ? "Player Reaction Bubble" : PursuitShout ? "Pursuit Bubble" : "Selena Automatic Bubble",
            typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        if (root.scene != gameObject.scene) SceneManager.MoveGameObjectToScene(root, gameObject.scene);
        canvas = root.GetComponent<Canvas>();
        canvas.renderMode = worldSpace ? RenderMode.WorldSpace : RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20;
        if (worldSpace)
        {
            canvas.worldCamera = Camera.main;
            canvas.sortingLayerName = "ForeGround";
            canvas.overrideSorting = true;
        }
        canvas.enabled = false;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280, 720);
        bubble = new GameObject("Talking", typeof(RectTransform)).GetComponent<RectTransform>();
        bubble.SetParent(root.transform, false);
        group = bubble.gameObject.AddComponent<CanvasGroup>();
        group.interactable = group.blocksRaycasts = false;
        group.alpha = 0;
        image = new GameObject("Mirrored Background", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.transform.SetParent(bubble, false);
        image.rectTransform.anchorMin = Vector2.zero; image.rectTransform.anchorMax = Vector2.one;
        image.rectTransform.offsetMin = image.rectTransform.offsetMax = Vector2.zero;
        image.rectTransform.localScale = new Vector3(PlayerReaction || ScreenLeft ? 1 : -1, 1, 1);
        image.sprite = style != null ? style.sprite : null;
        image.type = Image.Type.Sliced; image.raycastTarget = false;
        if (style != null)
        {
            image.pixelsPerUnitMultiplier = style.pixelsPerUnitMultiplier;
            image.color = style.color; image.material = style.material;
        }
        sliceScale = image.sprite != null ? canvas.referencePixelsPerUnit / (image.sprite.pixelsPerUnit * image.pixelsPerUnitMultiplier) : 1f;
        bubble.anchorMin = bubble.anchorMax = new Vector2(.5f, .5f);
        text = new GameObject("Text", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        text.transform.SetParent(bubble, false);
        text.rectTransform.anchorMin = Vector2.zero; text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = new Vector2(26, 26 + 8 * sliceScale); text.rectTransform.offsetMax = new Vector2(-26, -26);
        UIFontTheme.Apply(text, UIFontTheme.Normal); text.fontSize = 22;
        text.color = new Color(.12f, .09f, .07f); text.raycastTarget = false;
        if (PursuitShout || PlayerReaction)
        {
            var font = Resources.Load<TMP_FontAsset>("Dialogue/Fonts/SuhgungDialogue");
            if (font != null) { text.font = font; text.fontSharedMaterial = font.material; }
            text.fontSize = 21.6f;
            text.alignment = TextAlignmentOptions.Center;
        }
        if (PlayerReaction) text.rectTransform.localScale = Vector3.one * 1.7f;
        text.textWrappingMode = PursuitShout || PlayerReaction ? TextWrappingModes.NoWrap : TextWrappingModes.Normal;
    }

    void LayoutLine(string line)
    {
        text.text = PursuitShout ? line : MarketNpcBubble.FormatBubbleText(line);
        text.maxVisibleCharacters = 0;
        float maxWidth = Mathf.Max(50, Mathf.Min(520, ((RectTransform)canvas.transform).rect.width * .7f) - 52);
        Vector2 size = text.GetPreferredValues(text.text, PursuitShout ? Mathf.Infinity : maxWidth, Mathf.Infinity);
        float width = Mathf.Max(50, size.x) + 54;
        float height = Mathf.Max(28, size.y) + 52 + 8 * sliceScale;
        bubble.sizeDelta = new Vector2(width, height);
        float tailInset = 6 * sliceScale / width;
        bubble.pivot = new Vector2(PlayerReaction || ScreenLeft ? tailInset : 1 - tailInset, 3 * sliceScale / height);
        if (worldSpace)
        {
            // Leave space inside the map edge for the follow-through and overshoot.
            float inset = WorldEdgePadding + WorldAnimationMargin().x;
            worldRestPosition = new Vector2(ScreenLeft ? inset + width * bubble.pivot.x : -inset - width * (1 - bubble.pivot.x), 0);
            bubble.anchoredPosition = worldRestPosition;
            bubble.localScale = Vector3.one;
            bubble.localRotation = Quaternion.identity;
        }
    }

    Vector2 WorldAnimationMargin() => new Vector2(bubble.rect.height * .1f + bubble.rect.width * .06f + 2f,
        bubble.rect.width * .1f + bubble.rect.height * .06f + 20f);

    Bounds MeasureWorldPresentationBounds()
    {
        Rect rect = bubble.rect;
        Vector2 margin = WorldAnimationMargin();
        Vector3 min = canvas.transform.TransformPoint(new Vector3(rect.xMin + worldRestPosition.x - margin.x,
            rect.yMin + worldRestPosition.y - margin.y, 0));
        Vector3 max = canvas.transform.TransformPoint(new Vector3(rect.xMax + worldRestPosition.x + margin.x,
            rect.yMax + worldRestPosition.y + margin.y, 0));
        var result = new Bounds();
        result.SetMinMax(Vector3.Min(min, max), Vector3.Max(min, max));
        return result;
    }

    public void PlayPrepared()
    {
        if (canvas == null || preparedLines == null || preparedLines.Length == 0) return;
        IsPlaying = true;
        canvas.enabled = true;
        StartCoroutine(Play(preparedLines));
    }

    IEnumerator Play(string[] lines)
    {
        for (int i = 0; i < lines.Length; i++)
        {
            LayoutLine(lines[i]);
            ApplyEntrance(0);
            bubble.gameObject.SetActive(true); text.ForceMeshUpdate();
            for (float t = 0; t < Mathf.Max(EntranceDuration, lines[i].Length * .045f); t += Time.deltaTime)
            { ApplyEntrance(t); text.maxVisibleCharacters = Mathf.FloorToInt(t / .045f); yield return null; }
            ApplyEntrance(EntranceDuration);
            text.maxVisibleCharacters = int.MaxValue;
            RevealedLineCount = i + 1;
            yield return new WaitForSeconds(.5f);
            for (float fade = 0; fade < FadeDuration; fade += Time.deltaTime)
            { float progress = Mathf.Clamp01(fade / FadeDuration); group.alpha = MaximumOpacity * (1 - progress); exitDrop = (PursuitShout ? 18 : 15) * progress; yield return null; }
            group.alpha = 0; bubble.gameObject.SetActive(false); exitDrop = 0;
            if (i + 1 < lines.Length) yield return new WaitForSeconds(1);
        }
        IsPlaying = false;
    }

    void ApplyEntrance(float elapsed)
    {
        entranceElapsed = elapsed;
        if (!PursuitShout && !PlayerReaction)
        {
            group.alpha = MaximumOpacity * Mathf.SmoothStep(0, 1, Mathf.Clamp01(elapsed / FadeDuration));
            bubble.localScale = Vector3.one;
            bubble.localRotation = Quaternion.identity;
            return;
        }
        float appear = Mathf.SmoothStep(0, 1, Mathf.Clamp01(elapsed / (PlayerReaction ? .42f : .22f)));
        float settle = Mathf.SmoothStep(0, 1, Mathf.Clamp01((elapsed - .22f) / .16f));
        float widthScale = elapsed < .22f ? Mathf.Lerp(.8f, 1.05f, appear) : Mathf.Lerp(1.05f, 1, settle);
        group.alpha = MaximumOpacity * appear;
        bubble.localScale = PlayerReaction ? Vector3.one * (.5f * Mathf.Lerp(.8f, 1, appear))
            : new Vector3(widthScale, Mathf.Lerp(.8f, 1, appear), 1);
        float angle = elapsed < .2f ? Mathf.Lerp(-5, 5, Mathf.SmoothStep(0, 1, elapsed / .2f))
            : Mathf.Lerp(5, 0, Mathf.SmoothStep(0, 1, Mathf.Clamp01((elapsed - .2f) / .28f)));
        bubble.localRotation = Quaternion.Euler(0, 0, ScreenLeft ? -angle : angle);
    }

    void LateUpdate() => PositionBubble(Camera.main);
    void PositionAtRender(ScriptableRenderContext context, Camera camera)
    {
        if (camera == Camera.main) PositionBubble(camera);
    }
    void PositionBubble(Camera camera)
    {
        if (bubble == null) return;
        float riseDuration = PlayerReaction ? .42f : PursuitShout ? .22f : FadeDuration;
        float riseDistance = PursuitShout || PlayerReaction ? 18f : 15f;
        float drop = exitDrop + riseDistance * (1 - Mathf.SmoothStep(0, 1, Mathf.Clamp01(entranceElapsed / riseDuration)));
        if (worldSpace)
        {
            bubble.anchoredPosition = worldRestPosition - Vector2.up * drop;
            return;
        }
        if (camera == null) return;
        CaptureHeadAnchor();
        Vector3 screen = camera.WorldToScreenPoint(transform.TransformPoint(headAnchor));
        image.enabled = screen.z > 0;
        RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)canvas.transform, screen, null, out var local);
        local.y += HeadGap - drop;
        bubble.anchoredPosition = local;
    }
    void CaptureHeadAnchor()
    {
        if (headAnchorCaptured || PursuitShout || worldSpace) return;
        var sprite = GetComponent<SpriteRenderer>();
        if (sprite == null || sprite.sprite == null) return;
        headAnchor = transform.InverseTransformPoint(new Vector3(sprite.bounds.center.x, sprite.bounds.max.y, transform.position.z));
        headAnchorCaptured = true;
    }
    void OnEnable() { if (canvas != null) canvas.gameObject.SetActive(true); }
    void OnDisable() { if (canvas != null) canvas.gameObject.SetActive(false); }
    void DestroyCanvas()
    {
        if (canvas == null) return;
        if (Application.isPlaying) Destroy(canvas.gameObject);
        else DestroyImmediate(canvas.gameObject);
        canvas = null;
    }
    void OnDestroy()
    {
        RenderPipelineManager.beginCameraRendering -= PositionAtRender;
        DestroyCanvas();
    }
}
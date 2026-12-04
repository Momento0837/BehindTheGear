using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// "Ctrl 꾹 눌러 대사 스킵하기": a small hint on the dialogue box; holding Ctrl for HoldSeconds starts fast-forwarding,
/// which finishes the current line and moves to the next one every StepSeconds while Ctrl stays down.
/// It stops by itself at a choice (ConversationDialogue never advances while choosing) and when Ctrl is released.
/// Added and fed by ConversationDialogue; it only answers "advance now?" and draws its own hint.
/// </summary>
public sealed class DialogueHoldSkip : MonoBehaviour
{
    public const float HoldSeconds = .6f;
    public const float StepSeconds = .12f;
    private const string HintText = "Ctrl 꾹 눌러 대사 스킵하기";
    private const string SkippingText = "대사 스킵 중";

    private static Sprite whitePixel;
    private static Sprite WhitePixel => whitePixel != null ? whitePixel
        : whitePixel = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 1f, 1f), new Vector2(.5f, .5f), 1f);

    private ConversationDialogue owner;
    private TMP_Text label;
    private Image track, fill;
    private float held, nextStep;
    private bool skipping;

    public static DialogueHoldSkip Attach(ConversationDialogue dialogue, TMP_Text body)
    {
        var skip = dialogue.GetComponent<DialogueHoldSkip>() ?? dialogue.gameObject.AddComponent<DialogueHoldSkip>();
        skip.owner = dialogue;
        if (body != null && skip.label == null) skip.BuildHint(body);
        return skip;
    }

    private static bool CtrlHeld()
    {
        var keyboard = Keyboard.current;
        return keyboard != null && (keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed);
    }

    /// <summary>Called from ConversationDialogue's advance check. True = advance this frame.</summary>
    public bool ConsumeStep()
    {
        if (!skipping || owner == null || owner.IsChoosing) return false;
        if (Time.unscaledTime < nextStep) return false;
        nextStep = Time.unscaledTime + StepSeconds;
        return true;
    }

    private void Update()
    {
        bool playing = owner != null && owner.IsPlaying && !owner.IsChoosing;
        held = playing && CtrlHeld() ? held + Time.unscaledDeltaTime : 0f;
        bool wasSkipping = skipping;
        skipping = held >= HoldSeconds;
        if (skipping && !wasSkipping) nextStep = Time.unscaledTime;   // first step right away
        if (label == null) return;
        label.gameObject.SetActive(playing);
        track.gameObject.SetActive(playing);
        if (!playing) return;
        label.text = skipping ? SkippingText : HintText;
        fill.fillAmount = Mathf.Clamp01(held / HoldSeconds);
        label.alpha = skipping ? 1f : held > 0f ? .9f : .6f;
    }

    // Small muted label above the dialogue body's top-right corner, with a thin progress line under it.
    // Parented next to the body, so it shares the dialogue box's fade and visibility.
    private void BuildHint(TMP_Text body)
    {
        var parent = body.rectTransform.parent as RectTransform;
        if (parent == null) return;
        var go = new GameObject("Hold Ctrl Skip Hint", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        label = go.AddComponent<TextMeshProUGUI>();
        label.font = body.font;
        label.fontSharedMaterial = body.fontSharedMaterial;
        label.fontSize = Mathf.Max(14f, body.fontSize * .5f);
        label.color = body.color;
        label.alignment = TextAlignmentOptions.BottomRight;
        label.raycastTarget = false;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.text = HintText;
        var rect = label.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 1f);
        Vector3[] corners = new Vector3[4];
        body.rectTransform.GetLocalCorners(corners);
        Vector2 topRight = (Vector2)body.rectTransform.localPosition + (Vector2)corners[2];
        rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
        rect.pivot = new Vector2(1f, 0f);
        rect.anchoredPosition = topRight + new Vector2(0f, 6f);
        rect.sizeDelta = new Vector2(420f, label.fontSize * 1.4f);

        track = MakeLine(parent, "Hold Ctrl Skip Track", new Color(body.color.r, body.color.g, body.color.b, .18f));
        fill = MakeLine(track.rectTransform, "Hold Ctrl Skip Fill", body.color);
        fill.type = Image.Type.Filled; fill.fillMethod = Image.FillMethod.Horizontal; fill.fillAmount = 0f;
        var trackRect = track.rectTransform;
        trackRect.anchorMin = trackRect.anchorMax = new Vector2(.5f, .5f);
        trackRect.pivot = new Vector2(1f, 1f);
        trackRect.anchoredPosition = topRight + new Vector2(0f, 5f);
        trackRect.sizeDelta = new Vector2(label.preferredWidth, 2f);
        var fillRect = fill.rectTransform;
        fillRect.anchorMin = Vector2.zero; fillRect.anchorMax = Vector2.one; fillRect.offsetMin = fillRect.offsetMax = Vector2.zero;
        label.gameObject.SetActive(false);
        track.gameObject.SetActive(false);
    }

    private static Image MakeLine(RectTransform parent, string name, Color colour)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var image = go.GetComponent<Image>();
        image.sprite = WhitePixel;   // a Filled image needs a sprite, or it ignores fillAmount and draws full
        image.color = colour;
        image.raycastTarget = false;
        return image;
    }
}

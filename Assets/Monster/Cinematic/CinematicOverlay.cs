using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Cinematic screen overlay: letterbox bars, a title card (small title, big name, red underline) and a one-frame white
/// flash. Everything runs on real time, so it keeps moving during slow motion. Presentation only.
/// Ported from the removed boss work (68a91d0^ Assets/Monster/Boss/BossTitleCard.cs); the underline can now also be
/// drawn like a bullet trail flying from left to right (the gang lieutenant "볼트" reveal).
/// </summary>
public sealed class CinematicOverlay : MonoBehaviour
{
    private const float ReferenceWidth = 1920f, ReferenceHeight = 1080f;
    private const float BarShare = .09f; // each bar covers this share of the screen height
    private const float LineWidth = 760f, LineHeight = 6f;
    private static readonly Color NameColor = new Color32(0xf5, 0xf0, 0xed, 0xff);
    private static readonly Color TitleColor = new Color32(0xcb, 0xc4, 0xc7, 0xff);
    private static readonly Color LineColor = new Color32(0x9e, 0x00, 0x00, 0xff);
    private static readonly Color TracerColor = new Color32(0xff, 0xf3, 0xd6, 0xff);

    public enum Underline { FromCentre, BulletTrail }

    private RectTransform top, bottom, line, tracer;
    private TextMeshProUGUI title, displayName;
    private CanvasGroup card;
    private Image flash;
    private float bars; // 0 = open, 1 = closed in

    public static CinematicOverlay Create(Transform owner, int sortingOrder = 16)
    {
        var root = new GameObject("Cinematic Overlay", typeof(Canvas), typeof(CanvasScaler));
        root.transform.SetParent(owner, false);
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder; // over the HUD, under dialogue and menus
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(ReferenceWidth, ReferenceHeight);
        scaler.matchWidthOrHeight = .5f;
        var overlay = root.AddComponent<CinematicOverlay>();
        overlay.Build();
        return overlay;
    }

    private void Build()
    {
        flash = Box("Flash", transform, Color.white).GetComponent<Image>();
        Stretch(flash.rectTransform);
        flash.enabled = false;

        top = Box("Letterbox Top", transform, Color.black);
        top.anchorMin = new Vector2(0f, 1f); top.anchorMax = Vector2.one; top.pivot = new Vector2(.5f, 1f);
        bottom = Box("Letterbox Bottom", transform, Color.black);
        bottom.anchorMin = Vector2.zero; bottom.anchorMax = new Vector2(1f, 0f); bottom.pivot = new Vector2(.5f, 0f);

        var group = new GameObject("Title", typeof(RectTransform), typeof(CanvasGroup));
        group.transform.SetParent(transform, false);
        card = group.GetComponent<CanvasGroup>();
        card.alpha = 0f; card.interactable = card.blocksRaycasts = false;
        var rect = (RectTransform)group.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(.5f, .24f); // centre, lower part of the screen
        rect.sizeDelta = new Vector2(1400f, 220f);

        title = Label("Small Title", rect, 30f, TitleColor, 62f);
        displayName = Label("Name", rect, 76f, NameColor, -8f);
        line = Box("Underline", rect, LineColor);
        line.anchorMin = line.anchorMax = new Vector2(.5f, .5f);
        line.anchoredPosition = new Vector2(0f, -66f);
        line.sizeDelta = new Vector2(0f, LineHeight);
        tracer = Box("Underline Tracer", rect, TracerColor);
        tracer.anchorMin = tracer.anchorMax = new Vector2(.5f, .5f);
        tracer.pivot = new Vector2(1f, .5f);
        tracer.sizeDelta = new Vector2(46f, LineHeight - 2f);
        tracer.gameObject.SetActive(false);
        ApplyBars();
    }

    public bool LetterboxClosed => bars > 0f;

    /// <summary>Slides the letterbox bars in (true) or out (false).</summary>
    public IEnumerator Letterbox(bool closed, float seconds)
    {
        float from = bars, to = closed ? 1f : 0f;
        for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
        {
            float u = Mathf.Clamp01(t / seconds);
            bars = Mathf.Lerp(from, to, u * u * (3f - 2f * u));
            ApplyBars();
            yield return null;
        }
        bars = to;
        ApplyBars();
    }

    /// <summary>
    /// Small title, big name and the underline; holds, then fades. FromCentre opens the line from the middle;
    /// BulletTrail draws it left to right behind a bright tracer head, like a shot crossing the screen.
    /// onLine runs when the underline starts (the shot echo plays with it).
    /// </summary>
    public IEnumerator ShowTitle(string smallTitle, string name, float holdSeconds, Underline underline = Underline.FromCentre,
        System.Action onLine = null)
    {
        title.text = smallTitle;
        displayName.text = name;
        const float fadeIn = .3f, fade = .4f;
        line.sizeDelta = new Vector2(0f, LineHeight);
        for (float t = 0f; t < fadeIn; t += Time.unscaledDeltaTime)
        {
            card.alpha = Mathf.Clamp01(t / fadeIn);
            if (underline == Underline.FromCentre) line.sizeDelta = new Vector2(LineWidth * Ease(t / fadeIn), LineHeight);
            yield return null;
        }
        card.alpha = 1f;
        if (underline == Underline.BulletTrail)
        {
            onLine?.Invoke();
            // The line grows from its left end; the tracer head rides on its tip and burns out at the far end.
            line.pivot = new Vector2(0f, .5f);
            line.anchoredPosition = new Vector2(-LineWidth * .5f, -66f);
            tracer.gameObject.SetActive(true);
            const float travel = .16f;
            for (float t = 0f; t < travel; t += Time.unscaledDeltaTime)
            {
                float width = LineWidth * Mathf.Clamp01(t / travel);
                line.sizeDelta = new Vector2(width, LineHeight);
                tracer.anchoredPosition = new Vector2(-LineWidth * .5f + width, -66f);
                yield return null;
            }
            line.sizeDelta = new Vector2(LineWidth, LineHeight);
            tracer.anchoredPosition = new Vector2(LineWidth * .5f, -66f);
            yield return new WaitForSecondsRealtime(.05f);
            tracer.gameObject.SetActive(false);
        }
        else
        {
            onLine?.Invoke();
            line.sizeDelta = new Vector2(LineWidth, LineHeight);
        }
        yield return new WaitForSecondsRealtime(holdSeconds);
        for (float t = 0f; t < fade; t += Time.unscaledDeltaTime)
        {
            card.alpha = 1f - Mathf.Clamp01(t / fade);
            yield return null;
        }
        card.alpha = 0f;
        line.pivot = new Vector2(.5f, .5f);
        line.anchoredPosition = new Vector2(0f, -66f);
    }

    /// <summary>A white screen for `seconds` of real time (one frame at 60 fps: about .017).</summary>
    public IEnumerator Flash(float seconds)
    {
        flash.enabled = true;
        yield return new WaitForSecondsRealtime(seconds);
        flash.enabled = false;
    }

    private static float Ease(float u) { u = Mathf.Clamp01(u); return 1f - (1f - u) * (1f - u); }

    private void ApplyBars()
    {
        float height = ReferenceHeight * BarShare * bars;
        top.sizeDelta = bottom.sizeDelta = new Vector2(0f, height);
        top.gameObject.SetActive(bars > 0f);
        bottom.gameObject.SetActive(bars > 0f);
    }

    private static RectTransform Box(string boxName, Transform parent, Color color)
    {
        var go = new GameObject(boxName, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return (RectTransform)go.transform;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private static TextMeshProUGUI Label(string labelName, Transform parent, float size, Color color, float y)
    {
        var go = new GameObject(labelName, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var text = go.AddComponent<TextMeshProUGUI>();
        UIFontTheme.Apply(text, UIFontTheme.ExtraBold);
        text.fontSize = size;
        text.color = color;
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.raycastTarget = false;
        text.rectTransform.sizeDelta = new Vector2(1400f, size + 20f);
        text.rectTransform.anchoredPosition = new Vector2(0f, y);
        return text;
    }
}

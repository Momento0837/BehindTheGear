using UnityEngine;
using UnityEngine.UI;

// A nonblocking dimmer with a hole around the real button, so its text, hover and clicks remain intact.
// Used by the hideout tutorial (facility icons, facility panel "use" button, treatment room buttons).
// The emphasis follows the target's shape and the hideout's warm brass palette instead of a white rectangle:
//   round icon  (roughly square target) : soft round spotlight, gold ring on the icon's rim, warm halo, ripple rings
//   panel button (wide target)          : deliberately plain - the dimmer fades softly into a lit area around the
//                                         button (no hard rectangle), a thin line with a gentle breathing haze on the
//                                         button edge, and a bare arrow that bobs toward it ("click here").
//                                         Line and arrow each take ivory or dark ink from what is drawn behind them,
//                                         so they read on the cream treatment panel and on the dark base panels alike.
//   dialogue box (most of the screen)   : no dimmer and no frame - only the bobbing triangle that the ordinary
//                                         dialogue already shows in its bottom-right corner (same sprite, size, motion).
// Everything is drawn on its own overlay canvas and never takes raycasts.
[DefaultExecutionOrder(1000)]
public sealed class TutorialButtonHighlight : MonoBehaviour
{
    private static readonly Color Gold = new(1f, .86f, .52f);    // lit brass
    private static readonly Color Warm = new(1f, .72f, .34f);    // lamp glow
    private static readonly Color Ivory = new(.9f, .87f, .79f);  // toned-down neutral for panel buttons (not gold, not pure white)
    private static readonly Color Ink = new(.1f, .13f, .14f);    // the dark slate of the UI, used on light panels
    private const float ArrowBobSeconds = .9f;
    private const float BreathSeconds = 1.6f;
    private const float PanelBreathSeconds = 2.4f;               // slower, softer than the icon
    private const float RoundFadeOutSeconds = .15f;              // icon highlight leaves quickly once the icon is used
    private enum Shape { None, Round, Panel, Dialogue }

    private Button target;
    private Canvas canvas;
    private Image border;                       // round: ring on the icon rim / panel: thin line on the button edge
    private readonly Image[] dim = new Image[4];
    private Image spotlight, softHole, halo, ripple, glowFrame;
    private Image arrow, triangle;
    private Shape shape;
    private bool onLightPanel;      // the surface behind the button is light
    private int arrowOnLight = -1;  // the surface behind the arrow: -1 not measured yet, 0 dark, 1 light
    /// <summary>False for the dialogue box: it gets the ordinary dialogue triangle only, without the dimmer.</summary>
    public bool DimsScreen => shape != Shape.Dialogue;
    private readonly Vector3[] corners = new Vector3[4];
    private Vector2 targetMin, targetMax;
    private float elapsed, fadeElapsed, fadeFrom, opacity;
    private bool dismissing;
    public Button Target => dismissing ? null : target;

    public void SetTarget(Button button)
    {
        if (button == null || !button.isActiveAndEnabled || !button.IsInteractable()) { Dismiss(); return; }
        if (target == button && !dismissing && canvas != null) return;
        if (canvas == null)
        {
            var root = new GameObject("Button Tutorial Highlight", typeof(RectTransform), typeof(Canvas));
            root.transform.SetParent(transform, false);
            canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32010;
            for (int i = 0; i < dim.Length; i++) dim[i] = MakeImage("Tutorial Dim " + i);
            spotlight = MakeImage("Tutorial Spotlight"); spotlight.sprite = Shapes.Spotlight;
            softHole = MakeImage("Tutorial Soft Hole"); softHole.sprite = Shapes.SoftHole;
            softHole.type = Image.Type.Sliced;
            halo = MakeImage("Warm Halo"); halo.sprite = Shapes.Halo;
            glowFrame = MakeImage("Soft Glow Frame"); glowFrame.sprite = Shapes.GlowFrame;
            glowFrame.type = Image.Type.Sliced; glowFrame.fillCenter = false;
            ripple = MakeImage("Ripple Ring"); ripple.sprite = Shapes.Ring;
            border = MakeImage("Highlight Border");
            arrow = MakeImage("Pointing Arrow");
            triangle = MakeImage("Dialogue Triangle");
            var style = Resources.Load<DialogueVisualStyle>("Dialogue/VisualStyle");   // the triangle of the ordinary dialogue
            triangle.sprite = style != null ? style.triangle : null;
            triangle.preserveAspect = true;
        }
        target = button; elapsed = 0; dismissing = false;
        shape = Shape.None;
        arrowOnLight = -1;
        onLightPanel = LightBehind(button, null);
        Align();
        Animate(0f);
    }

    private Image MakeImage(string name)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(canvas.transform, false);
        var image = go.GetComponent<Image>();
        image.raycastTarget = false;
        image.color = Color.clear;
        image.rectTransform.anchorMin = image.rectTransform.anchorMax = new Vector2(.5f, .5f);
        image.rectTransform.pivot = new Vector2(.5f, .5f);
        return image;
    }

    public void Dismiss()
    {
        if (canvas == null || dismissing) return;
        dismissing = true; fadeElapsed = 0; fadeFrom = opacity;
    }

    private void LateUpdate()
    {
        if (canvas == null) return;
        if (target == null || !target.isActiveAndEnabled || !target.IsInteractable()) Dismiss();
        if (dismissing)
        {
            // Keep following the target while fading: clicking a facility icon zooms the camera at once, and a ring
            // left at the old screen spot would no longer sit on the icon. Icons also fade out quickly for the same reason.
            if (target != null && target.gameObject.activeInHierarchy) Align();
            float fadeSeconds = shape == Shape.Round ? RoundFadeOutSeconds : TutorialHighlightPulse.FadeSeconds;
            fadeElapsed += Time.unscaledDeltaTime;
            float left = 1f - Mathf.SmoothStep(0, 1, fadeElapsed / fadeSeconds);
            SetDim(fadeFrom * left);
            Animate(left * Mathf.Clamp01(fadeFrom / TutorialHighlightPulse.DimOpacity));
            if (fadeElapsed >= fadeSeconds) Clear();
            return;
        }
        elapsed += Time.unscaledDeltaTime;
        Align();
        float shown = Mathf.SmoothStep(0, 1, elapsed / TutorialHighlightPulse.FadeSeconds);
        SetDim(TutorialHighlightPulse.DimOpacity * shown);
        Animate(shown);
    }

    // 1080p is the reference: line widths and gaps grow with the screen.
    private static float Scale => Mathf.Max(.5f, Screen.height / 1080f);

    private void Align()
    {
        var rect = (RectTransform)target.transform;
        var sourceCanvas = target.GetComponentInParent<Canvas>();
        Camera camera = sourceCanvas != null && sourceCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? sourceCanvas.worldCamera : null;
        var root = (RectTransform)canvas.transform;
        rect.GetWorldCorners(corners);
        Vector2 min = new Vector2(float.MaxValue, float.MaxValue), max = new Vector2(float.MinValue, float.MinValue);
        foreach (var corner in corners)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, RectTransformUtility.WorldToScreenPoint(camera, corner), null, out var p);
            min = Vector2.Min(min, p); max = Vector2.Max(max, p);
        }
        targetMin = min; targetMax = max;
        Vector2 size = max - min, centre = (min + max) * .5f;
        float aspect = size.y > .01f ? size.x / size.y : 99f;
        Shape now = aspect > .8f && aspect < 1.25f ? Shape.Round
            : size.x > root.rect.width * .6f ? Shape.Dialogue : Shape.Panel;
        if (now != shape)
        {
            shape = now;
            bool round = shape == Shape.Round, panel = shape == Shape.Panel;
            border.sprite = round ? Shapes.Ring : Shapes.LineFrame;
            border.type = round ? Image.Type.Simple : Image.Type.Sliced;
            border.fillCenter = false;
            spotlight.enabled = halo.enabled = round;
            ripple.enabled = false;
            glowFrame.enabled = arrow.enabled = softHole.enabled = panel;
            triangle.enabled = shape == Shape.Dialogue && triangle.sprite != null;
        }
        Place(border, min.x, min.y, size.x, size.y);

        Vector2 holeMin, holeMax;
        float s = Scale;
        if (shape == Shape.Round)
        {
            float d = Mathf.Max(size.x, size.y);
            PlaceCentred(halo, centre, d * 1.9f);
            PlaceCentred(ripple, centre, d);
            float side = d * 2.6f;                       // clear to 0.65 d, fully dimmed from 1.23 d
            PlaceCentred(spotlight, centre, side);
            holeMin = centre - Vector2.one * side * .5f; holeMax = centre + Vector2.one * side * .5f;
        }
        else
        {
            // The lit area fades out over `feather` px, so the dimmer has no hard rectangular edge.
            float pad = 4f * s, feather = 26f * s;
            holeMin = min - Vector2.one * (pad + feather); holeMax = max + Vector2.one * (pad + feather);
            Place(softHole, holeMin.x, holeMin.y, holeMax.x - holeMin.x, holeMax.y - holeMin.y);
            softHole.pixelsPerUnitMultiplier = Shapes.SoftBorder / feather;
            float glow = Shapes.GlowBorder * s;
            Place(glowFrame, min.x - glow, min.y - glow, size.x + glow * 2f, size.y + glow * 2f);
            glowFrame.pixelsPerUnitMultiplier = border.pixelsPerUnitMultiplier = 1f / s;
        }
        Rect bounds = root.rect;
        holeMin = Vector2.Max(bounds.min, Vector2.Min(bounds.max, holeMin));
        holeMax = Vector2.Max(holeMin, Vector2.Min(bounds.max, holeMax));
        Place(dim[0], bounds.xMin, bounds.yMin, bounds.width, holeMin.y - bounds.yMin);
        Place(dim[1], bounds.xMin, holeMax.y, bounds.width, bounds.yMax - holeMax.y);
        Place(dim[2], bounds.xMin, holeMin.y, holeMin.x - bounds.xMin, holeMax.y - holeMin.y);
        Place(dim[3], holeMax.x, holeMin.y, bounds.xMax - holeMax.x, holeMax.y - holeMin.y);
    }

    // amount: 0..1 overall visibility (fade in / out).
    private void Animate(float amount)
    {
        if (border == null) return;
        float breath = .5f - .5f * Mathf.Cos(elapsed / BreathSeconds * Mathf.PI * 2f);   // 0 -> 1 -> 0
        if (shape == Shape.Round)
        {
            border.color = Tint(Gold, amount * Mathf.Lerp(.62f, 1f, breath));
            halo.color = Tint(Warm, amount * Mathf.Lerp(.2f, .5f, breath));
            halo.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, 1.06f, breath);
            // Two ripples, then about a second of rest (the same rhythm the old pulse used).
            float cycle = Mathf.Repeat(elapsed, 4.2f);
            float p = cycle < 3.2f ? Mathf.Repeat(cycle, 1.6f) / 1.25f : 2f;
            ripple.enabled = p < 1f && amount > 0f;
            if (ripple.enabled)
            {
                float eased = 1f - (1f - p) * (1f - p);
                ripple.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, 1.75f, eased);
                ripple.color = Tint(Gold, amount * .8f * Mathf.Pow(1f - p, 1.5f));
            }
            return;
        }
        float s = Scale;
        Vector2 size = targetMax - targetMin, centre = (targetMin + targetMax) * .5f;
        if (shape == Shape.Dialogue)
        {
            // Same marker as the ordinary dialogue (DialogueCanvas: 28 px triangle, bobbing 5 px at speed 3),
            // in the bottom-right corner of the box, where the treatment dialogue shows its own continue mark.
            border.color = Color.clear;
            if (!triangle.enabled) return;
            float bob = Mathf.Sin(Time.unscaledTime * 3f) * 5f * s;
            triangle.rectTransform.anchoredPosition = new Vector2(targetMax.x - size.x * .023f, targetMin.y + size.y * .19f + bob);
            triangle.rectTransform.sizeDelta = Vector2.one * 28f * s;
            triangle.color = new Color(1f, 1f, 1f, amount);
            return;
        }

        // Panel button: a soft frame, and a bare arrow that nudges toward the button.
        float soft = .5f - .5f * Mathf.Cos(elapsed / PanelBreathSeconds * Mathf.PI * 2f);
        Color tone = onLightPanel ? Ink : Ivory;
        border.color = Tint(tone, amount * Mathf.Lerp(.45f, .8f, soft));
        glowFrame.color = Tint(tone, amount * Mathf.Lerp(.1f, onLightPanel ? .3f : .38f, soft));
        var root = (RectTransform)canvas.transform;
        Rect bounds = root.rect;
        float side = 46f * s, gap = 10f * s;
        float nudge = s * 9f * (.5f - .5f * Mathf.Cos(elapsed / ArrowBobSeconds * Mathf.PI * 2f));   // 0 = closest
        float room = side + gap + 9f * s + 10f * s;
        Vector2 position; float turn;
        if (targetMin.x - bounds.xMin >= room)
        {
            position = new Vector2(targetMin.x - gap - side * .5f - nudge, centre.y);   // from the left, pointing right
            turn = 0f;
        }
        else
        {
            position = new Vector2(targetMax.x + gap + side * .5f + nudge, centre.y);   // no room on the left: from the right
            turn = 180f;
        }
        if (arrowOnLight < 0)
        {
            // colour by what is drawn where the arrow sits (it is often outside the button's own panel)
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(null, root.TransformPoint(position));
            arrowOnLight = LightBehind(target, screen) ? 1 : 0;
            arrow.sprite = arrowOnLight == 1 ? Shapes.ArrowDark : Shapes.Arrow;
        }
        arrow.rectTransform.anchoredPosition = position;
        arrow.rectTransform.sizeDelta = Vector2.one * side;
        arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, turn);
        arrow.color = Tint(Ivory, amount);   // Arrow: ivory with a dark rim / ArrowDark: dark with an ivory rim
    }

    // True when the solid surface drawn behind `point` (default: the button's centre) is light, e.g. the cream treatment
    // panel. Takes the last solid Image of the button's canvas that covers the point and is drawn before the button
    // (hierarchy order = draw order).
    private static bool LightBehind(Button button, Vector2? point)
    {
        var owner = button.GetComponentInParent<Canvas>();
        if (owner == null) return false;
        Canvas rootCanvas = owner.rootCanvas;
        Camera camera = rootCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? rootCanvas.worldCamera : null;
        var rect = (RectTransform)button.transform;
        Vector2 at = point ?? RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center));
        Image behind = null;
        foreach (var image in rootCanvas.GetComponentsInChildren<Image>(false))
        {
            if (image.transform == button.transform || image.transform.IsChildOf(button.transform)) break;
            if (!image.enabled || image.color.a < .5f) continue;
            if (RectTransformUtility.RectangleContainsScreenPoint(image.rectTransform, at, camera)) behind = image;
        }
        if (behind == null) return false;
        Color c = behind.color;
        return .299f * c.r + .587f * c.g + .114f * c.b > .55f;
    }

    private static Color Tint(Color colour, float alpha) => new(colour.r, colour.g, colour.b, Mathf.Clamp01(alpha));

    private static void Place(Image image, float x, float y, float width, float height)
    {
        image.rectTransform.anchoredPosition = new Vector2(x + width * .5f, y + height * .5f);
        image.rectTransform.sizeDelta = new Vector2(width, height);
    }
    private static void PlaceCentred(Image image, Vector2 centre, float side)
    {
        image.rectTransform.anchoredPosition = centre;
        image.rectTransform.sizeDelta = new Vector2(side, side);
    }
    private void SetDim(float alpha)
    {
        opacity = alpha;                                    // also drives the fade-out of everything else
        float shown = DimsScreen ? alpha : 0f;              // the dialogue box is not dimmed
        foreach (var image in dim) image.color = new Color(0, 0, 0, shown);
        if (spotlight != null) spotlight.color = new Color(0, 0, 0, shown);
        if (softHole != null) softHole.color = new Color(0, 0, 0, shown);
    }
    public void Clear()
    {
        if (canvas != null) { canvas.gameObject.SetActive(false); Destroy(canvas.gameObject); }
        canvas = null; target = null; border = null; spotlight = softHole = halo = ripple = glowFrame = arrow = triangle = null;
        opacity = 0; dismissing = false; shape = Shape.None;
    }
    private void OnDisable() => Clear();
    private void OnDestroy() => Clear();

    // Small generated sprites (made once, shared): no art asset, no import settings to keep in sync.
    private static class Shapes
    {
        public const int GlowBorder = 16;
        public const int SoftBorder = 24;
        private static Sprite ring, halo, spotlight, lineFrame, glowFrame, arrow, arrowDark, softHole;

        // Black frame that fades from opaque at its outer edge to clear inside (9-sliced): the soft edge of the dimmer.
        public static Sprite SoftHole => softHole != null ? softHole : softHole = Build(SoftBorder * 2 + 2, SoftBorder, (x, y, n) =>
        {
            float dx = Mathf.Max(SoftBorder - x - .5f, x + .5f - (n - SoftBorder), 0f);
            float dy = Mathf.Max(SoftBorder - y - .5f, y + .5f - (n - SoftBorder), 0f);
            float edge = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) / SoftBorder);   // 0 inside, 1 at the outer edge
            return Mathf.SmoothStep(0f, 1f, edge);
        });

        // Solid arrowhead pointing right: light body with a dark rim (for dark panels).
        public static Sprite Arrow => arrow != null ? arrow : arrow = Build(64, 0,
            (x, y, n) => Mathf.Clamp01(ArrowInside(x, y, n) + .5f),
            (x, y, n) => (byte)Mathf.RoundToInt(Mathf.Lerp(40f, 255f, Mathf.Clamp01(ArrowInside(x, y, n) - 4f))));

        // The same arrowhead inverted for light panels: dark body, thin light rim.
        public static Sprite ArrowDark => arrowDark != null ? arrowDark : arrowDark = Build(64, 0,
            (x, y, n) => Mathf.Clamp01(ArrowInside(x, y, n) + .5f),
            (x, y, n) => (byte)Mathf.RoundToInt(Mathf.Lerp(235f, 34f, Mathf.Clamp01(ArrowInside(x, y, n) - 2.5f))));

        // Distance (in texels) from the pixel to the nearest edge of the arrowhead; positive inside.
        private static float ArrowInside(int x, int y, int n)
        {
            float px = x + .5f, py = y + .5f, mid = n * .5f;
            float back = n * .2f, tip = n * .86f, half = n * .36f;
            float slope = half / (tip - back);                              // the two slanted edges meet at the tip
            float norm = Mathf.Sqrt(1f + slope * slope);
            float slanted = ((tip - px) * slope - Mathf.Abs(py - mid)) / norm;
            return Mathf.Min(px - back, slanted);
        }

        public static Sprite Ring => ring != null ? ring : ring = Radial(128, r =>
        {
            // crisp ring: outer edge on the sprite's edge, about 4 % of the diameter thick, 1 px anti-aliased
            const float outer = 1f, inner = .915f, aa = 1.5f / 64f;
            return Mathf.Clamp01((outer - r) / aa) * Mathf.Clamp01((r - inner) / aa);
        });

        public static Sprite Halo => halo != null ? halo : halo = Radial(128, r =>
        {
            // glow that peaks on the icon rim (the icon is 1/1.9 of this sprite) and leaves the icon itself clear
            float d = (r - .526f) / .17f;
            return Mathf.Exp(-d * d) * Mathf.SmoothStep(1f, .85f, r);
        });

        // Black with a soft round hole: the square piece of the dimmer around a round icon.
        public static Sprite Spotlight => spotlight != null ? spotlight : spotlight = Radial(128, r => Mathf.SmoothStep(.5f, .95f, r));

        // 4 px band: dark, light, light, dark. Tinted gold, the light rows turn gold and the dark rows stay bronze.
        public static Sprite LineFrame => lineFrame != null ? lineFrame : lineFrame = Build(16, 4, (x, y, n) =>
        {
            int depth = Mathf.Min(Mathf.Min(x, y), Mathf.Min(n - 1 - x, n - 1 - y));
            return depth >= 4 ? 0f : 1f;
        }, (x, y, n) =>
        {
            int depth = Mathf.Min(Mathf.Min(x, y), Mathf.Min(n - 1 - x, n - 1 - y));
            return depth == 1 || depth == 2 ? (byte)255 : (byte)60;
        });

        public static Sprite GlowFrame => glowFrame != null ? glowFrame : glowFrame = Build(GlowBorder * 3, GlowBorder, (x, y, n) =>
        {
            float dx = Mathf.Max(GlowBorder - x - .5f, x + .5f - (n - GlowBorder), 0f);
            float dy = Mathf.Max(GlowBorder - y - .5f, y + .5f - (n - GlowBorder), 0f);
            float distance = Mathf.Sqrt(dx * dx + dy * dy);
            if (distance <= 0f) return 0f;
            float fall = Mathf.Clamp01(1f - distance / GlowBorder);
            return fall * fall;
        });

        private static Sprite Radial(int size, System.Func<float, float> alphaAtRadius) => Build(size, 0, (x, y, n) =>
        {
            float half = n * .5f;
            float r = Mathf.Sqrt((x + .5f - half) * (x + .5f - half) + (y + .5f - half) * (y + .5f - half)) / half;
            return alphaAtRadius(r);
        });

        private static Sprite Build(int size, int sliceBorder, System.Func<int, int, int, float> alpha,
            System.Func<int, int, int, byte> brightness = null)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Tutorial Highlight Shape", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    byte value = brightness != null ? brightness(x, y, size) : (byte)255;
                    pixels[y * size + x] = new Color32(value, value, value, (byte)Mathf.RoundToInt(Mathf.Clamp01(alpha(x, y, size)) * 255f));
                }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(sliceBorder, sliceBorder, sliceBorder, sliceBorder));
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }
    }
}

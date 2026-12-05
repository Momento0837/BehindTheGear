using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Number on the top-right corner of the HUD inventory icon (InGame_Canvas/Inventory_Icon): how many AP (stat
/// points from levelling up, PlayerStats.AvailablePoints) are waiting to be spent in the inventory's stat window.
/// The cream digit sits on a small pixel-art red disc drawn in the bag icon's own style (same texel size, its dark
/// outline and warm palette), set a hair outside the bag's corner; while AP is left the bag itself gets the gold outline glow of the inventory hint
/// (InventoryOpeningHint / IconOutlineGlow), breathing the same way. With no AP left all of it is hidden. Added at
/// runtime to every HUD instance (the field scene's and a continued game's player rig's), as children of the icon, so
/// it hides, fades, moves and scales with it and the prefab is not edited.
/// </summary>
[DisallowMultipleComponent]
public sealed class InventoryPointBadge : MonoBehaviour
{
    private const string BadgeName = "AP Badge";
    private static readonly Color Cream = new(.96f, .84f, .64f, 1f), CreamBright = new(1f, .93f, .78f, 1f);
    private static Sprite discSprite;
    private static Scanner scanner;

    // The badge's centre from the icon's top-right corner (icon units; the HUD draws the icon at 0.75). The disc's
    // edge then clears the bag's art by about one screen pixel instead of sitting on it.
    private static readonly Vector2 BadgeOffset = new(8f, 6f);
    private const float DiscSize = 40f;
    private const int OverHintOrder = 32020;
    private TMP_Text number;
    private Image glow, disc, bagGlow, bagRim;
    private Canvas layer;
    private PlayerInventory owner;
    private float nextOwnerSearch, gold;
    private int shownPoints = -1;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { scanner = null; discSprite = null; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (scanner != null) return;
        var host = new GameObject("Inventory Point Badge Scanner");
        DontDestroyOnLoad(host);
        scanner = host.AddComponent<Scanner>();
    }

    /// <summary>Finds HUD inventory icons that have no badge yet (new scene, new player rig).</summary>
    private sealed class Scanner : MonoBehaviour
    {
        // Scene-wide canvas search is not free: search often only for a few seconds after a scene loads (when HUDs
        // appear), then rarely as a fallback for a HUD built later (e.g. a continued game's player rig).
        private const float FastInterval = .5f, SlowInterval = 3f, FastWindow = 4f;
        private float nextSearch, fastUntil;

        private void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
        private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;
        private void OnSceneLoaded(Scene scene, LoadSceneMode mode) { fastUntil = Time.unscaledTime + FastWindow; nextSearch = 0f; }

        private void Update()
        {
            if (Time.unscaledTime < nextSearch) return;
            nextSearch = Time.unscaledTime + (Time.unscaledTime < fastUntil ? FastInterval : SlowInterval);
            foreach (var hud in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!hud.isRootCanvas || hud.name.TrimStart('/') != InGameHudLookup.Name) continue;
                // transform.Find also reaches the icon while it is hidden (before the inventory is unlocked).
                if (hud.transform.Find("Inventory_Icon") is RectTransform icon && icon.Find(BadgeName) == null) Create(icon);
            }
        }
    }

    private static void Create(RectTransform icon)
    {
        var caption = icon.Find("Icon_Text") != null ? icon.Find("Icon_Text").GetComponent<TMP_Text>() : null;
        var badge = icon.gameObject.AddComponent<InventoryPointBadge>();

        // Gold outline on the bag's own silhouette: glow first, then the thin line, both under the number badge.
        if (icon.TryGetComponent(out Image bag) && IconOutlineGlow.TryGet(bag.sprite, out var rimSprite, out var outlineGlow))
        {
            var art = bag.sprite.textureRect.size;
            var size = Vector2.Scale(icon.rect.size, new Vector2(rimSprite.rect.width / art.x, rimSprite.rect.height / art.y));
            badge.bagGlow = Layer(icon, "AP Gold Glow", outlineGlow, size);
            badge.bagRim = Layer(icon, "AP Gold Outline", rimSprite, size);
            badge.bagGlow.transform.SetSiblingIndex(0); // under the icon's own children (the "I" caption)
            badge.bagRim.transform.SetSiblingIndex(1);
        }

        var halo = new GameObject(BadgeName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        halo.layer = icon.gameObject.layer;
        var haloRect = (RectTransform)halo.transform;
        haloRect.SetParent(icon, false);
        haloRect.anchorMin = haloRect.anchorMax = Vector2.one; // the icon's top-right corner
        haloRect.pivot = new Vector2(.5f, .5f);
        haloRect.anchoredPosition = BadgeOffset;
        haloRect.sizeDelta = new Vector2(DiscSize, DiscSize);
        var image = halo.GetComponent<Image>(); // holder only (it used to draw a soft red halo, which looked foreign)
        image.raycastTarget = false;
        image.enabled = false;

        // Pixel-art red disc in the bag's style (DiscSprite), the number on it.
        var ring = new GameObject("Ring", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        ring.layer = icon.gameObject.layer;
        var ringRect = (RectTransform)ring.transform;
        ringRect.SetParent(haloRect, false);
        ringRect.sizeDelta = new Vector2(DiscSize, DiscSize);
        var ringImage = ring.GetComponent<Image>();
        ringImage.sprite = DiscSprite();
        ringImage.raycastTarget = false;

        var label = new GameObject("Number", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        label.layer = icon.gameObject.layer;
        var labelRect = (RectTransform)label.transform;
        labelRect.SetParent(haloRect, false);
        labelRect.sizeDelta = new Vector2(64f, 40f);
        labelRect.anchoredPosition = new Vector2(0f, 1f); // the digits sit a touch high in their box; centre them in the disc
        var text = label.GetComponent<TMP_Text>();
        if (caption != null) { text.font = caption.font; text.fontSharedMaterial = caption.fontSharedMaterial; }
        text.fontSize = 30f; // inside the disc (the icon is drawn at 0.75, so about 22 on screen)
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.raycastTarget = false;
        text.text = string.Empty;
        // Cream digit with the disc's dark brown edge, like the bag's light pixels on its dark outline.
        text.outlineWidth = .2f;
        text.outlineColor = new Color32(0x29, 0x12, 0x0a, 255);

        // The component sits on the icon (always active with it), not on the badge it switches off.
        // Own canvas: while the gold bag emphasis (InventoryOpeningHint, order 32010) is shown, the badge is drawn
        // above it; otherwise it stays with the HUD (no override), under dialogue and windows as before.
        var layer = halo.AddComponent<Canvas>();
        layer.overrideSorting = false;
        layer.sortingOrder = OverHintOrder;
        badge.number = text; badge.glow = image; badge.disc = ringImage; badge.layer = layer;
        halo.SetActive(false);
    }

    private static Image Layer(RectTransform icon, string name, Sprite sprite, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.layer = icon.gameObject.layer;
        var rect = (RectTransform)go.transform;
        rect.SetParent(icon, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.sizeDelta = size;
        var image = go.GetComponent<Image>();
        image.sprite = sprite;
        image.raycastTarget = false;
        image.color = Color.clear;
        image.enabled = false;
        return image;
    }

    private void Update()
    {
        if (number == null || glow == null) return;
        if (owner == null && Time.unscaledTime >= nextOwnerSearch)
        {
            nextOwnerSearch = Time.unscaledTime + .5f;
            var current = PlayerTargetRegistry.Current;
            owner = current != null ? current.GetComponentInParent<PlayerInventory>() : null;
        }
        int points = owner != null && owner.Stats != null ? owner.Stats.AvailablePoints : 0;
        if (layer != null && layer.isActiveAndEnabled && layer.overrideSorting != InventoryOpeningHint.IsShowing)
        {
            layer.overrideSorting = InventoryOpeningHint.IsShowing;
            layer.sortingOrder = OverHintOrder; // only used while overriding; set again since toggling can reset it
        }
        UpdateBagOutline(points > 0 && !InventoryOpeningHint.IsShowing); // the hint draws its own gold outline
        var badge = glow.gameObject;
        if (badge.activeSelf != points > 0) badge.SetActive(points > 0);
        if (points <= 0) return;
        if (points != shownPoints) { shownPoints = points; number.text = points > 99 ? "99+" : points.ToString(); }
        // Pixel art: nothing scales (it would break the pixel grid) and there is no soft halo; the cream digit only
        // brightens a little with the bag's gold breathing (about 2.4 s per breath).
        float wave = .5f + .5f * Mathf.Sin(Time.unscaledTime * 2.6f);
        number.color = Color.Lerp(Cream, CreamBright, wave);
    }

    // Gold outline on the bag while AP is waiting: eases in / out, then breathes like the inventory's gold highlight.
    private void UpdateBagOutline(bool on)
    {
        if (bagRim == null || bagGlow == null) return;
        gold = Mathf.MoveTowards(gold, on ? 1f : 0f, Time.unscaledDeltaTime / .3f);
        bool visible = gold > 0f;
        if (bagRim.enabled != visible) { bagRim.enabled = visible; bagGlow.enabled = visible; }
        if (!visible) return;
        float breath = .5f - .5f * Mathf.Cos(Time.unscaledTime / InventoryGoldHighlight.BreathSeconds * Mathf.PI * 2f);
        var rim = InventoryGoldHighlight.Gold; rim.a = gold * Mathf.Lerp(.55f, 1f, breath);
        var warm = InventoryGoldHighlight.Warm; warm.a = gold * Mathf.Lerp(.3f, .9f, breath);
        bagRim.color = rim;
        bagGlow.color = warm;
        bagGlow.rectTransform.localScale = Vector3.one * Mathf.Lerp(1f, 1.05f, breath);
    }

    // Pixel-art disc drawn on the bag icon's own pixel grid (12 texels across 40 units = the bag's texel size, point
    // filtered), in the bag's palette: a near-black brown outline like the bag's, a deep red body lit from the top-left
    // and shaded bottom-right. '#' outline, 'h' highlight, 'r' body, 'd' shade.
    private static readonly string[] DiscShape =
    {
        "....####....",
        "..##hhrr##..",
        ".#hrrrrrrr#.",
        ".#rrrrrrrr#.",
        "#hrrrrrrrrr#",
        "#rrrrrrrrrr#",
        "#rrrrrrrrrr#",
        "#rrrrrrrrrd#",
        ".#rrrrrrrd#.",
        ".#drrrrrdd#.",
        "..##dddd##..",
        "....####....",
    };
    private static readonly Color DiscOutline = new(.16f, .07f, .04f), DiscHighlight = new(.80f, .34f, .22f),
        DiscBody = new(.60f, .17f, .11f), DiscShade = new(.40f, .10f, .07f);

    private static Sprite DiscSprite()
    {
        if (discSprite != null) return discSprite;
        int size = DiscShape.Length;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            { name = "HUD AP Disc", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                Color color = DiscShape[y][x] switch
                {
                    '#' => DiscOutline, 'h' => DiscHighlight, 'r' => DiscBody, 'd' => DiscShade, _ => Color.clear
                };
                texture.SetPixel(x, size - 1 - y, color); // row 0 is the top
            }
        texture.Apply();
        discSprite = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f, size);
        discSprite.hideFlags = HideFlags.HideAndDontSave;
        return discSprite;
    }
}

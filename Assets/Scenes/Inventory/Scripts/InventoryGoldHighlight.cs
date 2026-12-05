using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Gold emphasis for an inventory slot: a thin gold line exactly on the slot's border plus a warm gold halo that
/// spills a little outside it and breathes slowly. Colours and breathing speed are the base's brass highlight
/// (TutorialButtonHighlight: Gold 1/.86/.52, Warm 1/.72/.34, 1.6 s breath) so the inventory matches the treatment
/// booth, but the shape is the slot's own frame (no spotlight, dimmer or ripple rings). Drawn as two child Images that
/// never take raycasts; nothing on the slot itself is changed.
///   Emphasis: SetTarget(1) holds it on while breathing (equipment slot that fits the dragged item).
///   Ping(): flares up and fades out once (an item was registered to the slot).
/// </summary>
[DisallowMultipleComponent]
public sealed class InventoryGoldHighlight : MonoBehaviour
{
    public static readonly Color Gold = new(1f, .86f, .52f);
    public static readonly Color Warm = new(1f, .72f, .34f);
    public const float BreathSeconds = 1.6f;
    private const float RiseSeconds = .12f, PingSeconds = .7f;
    public const float HaloReach = 16f; // UI units the halo reaches outside the slot
    private static Sprite rimSprite, haloSprite;

    private Image rim, halo;
    private float level, target, ping, breath;

    public static InventoryGoldHighlight On(Component slot)
    {
        if (slot == null) return null;
        return slot.TryGetComponent(out InventoryGoldHighlight existing) ? existing : slot.gameObject.AddComponent<InventoryGoldHighlight>();
    }

    /// <summary>0 = off, 1 = fully on (breathing). Eases in and out.</summary>
    public void SetTarget(float value) => target = Mathf.Clamp01(value);

    /// <summary>One flare that fades by itself.</summary>
    public void Ping() { ping = 1f; Build(); }

    private void Build()
    {
        if (rim != null) return;
        halo = MakeLayer("Gold Halo", HaloSprite(), Warm, -HaloReach);
        rim = MakeLayer("Gold Rim", RimSprite(), Gold, 0f);
    }

    private Image MakeLayer(string name, Sprite sprite, Color color, float inset)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.layer = gameObject.layer;
        var rect = (RectTransform)go.transform;
        rect.SetParent(transform, false);
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(inset, inset); rect.offsetMax = new Vector2(-inset, -inset);
        rect.SetAsLastSibling();
        var image = go.GetComponent<Image>();
        image.sprite = sprite; image.type = Image.Type.Sliced; image.fillCenter = false;
        image.raycastTarget = false;
        color.a = 0f; image.color = color;
        return image;
    }

    private void LateUpdate()
    {
        level = Mathf.MoveTowards(level, target, Time.unscaledDeltaTime / RiseSeconds);
        ping = Mathf.MoveTowards(ping, 0f, Time.unscaledDeltaTime / PingSeconds);
        if (level <= 0f && ping <= 0f)
        {
            if (rim != null && rim.enabled) { rim.enabled = false; halo.enabled = false; }
            breath = 0f;
            return;
        }
        Build();
        if (!rim.enabled) { rim.enabled = true; halo.enabled = true; }
        breath += Time.unscaledDeltaTime;
        float wave = .5f - .5f * Mathf.Cos(breath / BreathSeconds * Mathf.PI * 2f); // starts dim, swells
        float held = level * Mathf.Lerp(.55f, 1f, wave);
        float flare = ping * ping;
        float amount = Mathf.Max(held, flare);
        SetAlpha(rim, Mathf.Lerp(0f, 1f, Mathf.Max(level, flare)));
        SetAlpha(halo, amount);
    }

    private static void SetAlpha(Image image, float alpha)
    {
        var color = image.color;
        if (Mathf.Approximately(color.a, alpha)) return;
        color.a = alpha; image.color = color;
    }

    private void OnDisable()
    {
        level = target = ping = 0f;
        if (rim != null) { rim.enabled = false; halo.enabled = false; }
    }

    // A 2-unit line on the very edge of the slot (9-sliced, so it fits any slot size).
    private static Sprite RimSprite()
    {
        if (rimSprite != null) return rimSprite;
        const int size = 16, line = 2;
        var texture = NewTexture("Inventory Gold Rim", size);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                bool edge = x < line || y < line || x >= size - line || y >= size - line;
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, edge ? 1f : 0f));
            }
        texture.Apply();
        rimSprite = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f, 100f, 0, SpriteMeshType.FullRect,
            new Vector4(line + 1, line + 1, line + 1, line + 1));
        rimSprite.hideFlags = HideFlags.HideAndDontSave;
        return rimSprite;
    }

    // Soft glow around a box: strongest at the slot border, fading over HaloReach outside and a little way inside.
    /// <summary>Also used by the HUD bag icon's emphasis (InventoryOpeningHint). 9-sliced; leave fillCenter off.</summary>
    public static Sprite HaloSprite()
    {
        if (haloSprite != null) return haloSprite;
        const int reach = 16, inner = 6, size = (reach + inner) * 2 + 4; // the borders must not overlap
        var texture = NewTexture("Inventory Gold Halo", size);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // Distance to the box [reach, size - reach]: positive outside, negative inside.
                float dx = Mathf.Max(reach - (x + .5f), (x + .5f) - (size - reach));
                float dy = Mathf.Max(reach - (y + .5f), (y + .5f) - (size - reach));
                float outside = Mathf.Sqrt(Mathf.Max(0f, dx) * Mathf.Max(0f, dx) + Mathf.Max(0f, dy) * Mathf.Max(0f, dy));
                float d = dx > 0f || dy > 0f ? outside : Mathf.Max(dx, dy); // inside: negative, nearest edge
                float alpha = d >= 0f ? Mathf.Pow(Mathf.Clamp01(1f - d / reach), 1.6f) : Mathf.Pow(Mathf.Clamp01(1f + d / inner), 2f) * .7f;
                texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        texture.Apply();
        haloSprite = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f, 100f, 0, SpriteMeshType.FullRect,
            new Vector4(reach + inner, reach + inner, reach + inner, reach + inner));
        haloSprite.hideFlags = HideFlags.HideAndDontSave;
        return haloSprite;
    }

    private static Texture2D NewTexture(string name, int size) => new(size, size, TextureFormat.RGBA32, false)
        { name = name, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
}

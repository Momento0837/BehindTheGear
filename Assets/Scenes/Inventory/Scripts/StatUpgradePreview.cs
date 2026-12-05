using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Stat "+" / "-" in the inventory, shown right above Ethan's head in the character panel (the "Standing" picture).
///   "+": the sword / shield cell (InventoryVitalsRow: icon + value) flies up above his head and grows; a pixel arrow and
///        the new value slide in beside the old one ("12 ▸ 13", the new value green) with a rising "쭈룩", a brass
///        "띠링" follows; then only the new value flies back and lands in the cell, which pops green for a moment.
///   "-": no arrow. The old value (red) rolls down out of sight while the new one drops into its place, with a small
///        "-1" beside it and a sinking "쭈룩" and two falling notes; it flies back and the cell pops red.
///   evasion has no cell: "회피율" over "0.5% ▸ 1.0%" (or the rolling red version), in the numbers' font, appears above
///     his head and floats away.
/// Values: attack = melee damage (PlayerMeleeAttack.ResolvedDamage), defense = defense points (the shield cell shows
/// points; 1 point = 0.5 less damage), evasion = chance to ignore a monster attack (%). Stealth / persuasion: nothing.
/// The arrow is a sprite, not a glyph. Text is digits, % . - + and "회피율" (the evasion tooltip already shows all of
/// these in the same dynamic PFStardust font). Called by InventoryUI (Upgrade, and the "-" buttons). A new click during the
/// flourish finishes the previous one at once.
/// </summary>
public sealed class StatUpgradePreview : MonoBehaviour
{
    private static readonly Color Green = new(.16f, .58f, .2f);
    private static readonly Color Red = new(.72f, .12f, .1f);
    private const float Out = .35f, Change = .32f, Hold = .65f, Merge = .18f, Back = .4f, Land = .28f;
    private const float Scale = 1.45f, AboveHead = 46f, Gap = 10f, ArrowSize = 14f;
    private static StatUpgradePreview current;
    private static readonly Dictionary<Sprite, Vector2> headTops = new();
    private static Sprite arrowSprite;

    private RectTransform rect;
    private TMP_Text beforeText, afterText, deltaText, origin;
    private Image arrow;
    private Vector3 from, to;
    private Vector2 beforeAt, afterAt, deltaAt, arrowAt;
    private float age, valueAlpha = 1f, size;
    private bool up, cell, rolled, ended, landed, merged;
    private Color originColor;
    private CanvasGroup group;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { current = null; headTops.Clear(); }

    /// <summary>The value this stat changes, as shown; null for stats that change nothing yet.</summary>
    public static string Describe(PlayerStats stats, PersonalStatType type)
    {
        if (stats == null) return null;
        return type switch
        {
            PersonalStatType.Attack => stats.TryGetComponent(out PlayerMeleeAttack melee) ? melee.ResolvedDamage.ToString() : stats.Attack.ToString(),
            PersonalStatType.Defense => stats.Defense.ToString(),
            PersonalStatType.Evasion => (stats.MonsterAttackIgnoreChance * 100f).ToString("0.0", CultureInfo.InvariantCulture) + "%",
            _ => null
        };
    }

    public static void Show(Button anchor, PersonalStatType type, string before, string after)
    {
        if (anchor == null || string.IsNullOrEmpty(before) || string.IsNullOrEmpty(after) || before == after) return;
        if (current != null) current.Finish();
        var canvas = anchor.GetComponentInParent<Canvas>();
        if (canvas == null) return;
        var root = canvas.rootCanvas.transform as RectTransform;

        var vitals = root.GetComponentInChildren<InventoryVitalsRow>(true);
        Image cellIcon = null; TMP_Text cellValue = null;
        bool cell = vitals != null && vitals.TryGetCell(type, out cellIcon, out cellValue);
        // Every value uses the font of the sword / shield numbers (evasion too, so all of them look alike).
        TMP_Text style = cell ? cellValue : null;
        if (style == null && vitals != null && vitals.TryGetCell(PersonalStatType.Attack, out _, out TMP_Text attackValue)) style = attackValue;
        var row = anchor.transform.parent;
        if (style == null && row != null && row.Find("Stat") is Transform stat) style = stat.GetComponent<TMP_Text>();
        if (style == null) style = anchor.GetComponentInChildren<TMP_Text>(true);
        if (style == null) return;
        bool up = Parse(after) > Parse(before);
        string title = type == PersonalStatType.Evasion ? "회피율" : null; // a line of its own above the values
        float change = Parse(after) - Parse(before);
        string unit = before.EndsWith("%") ? "%" : "";
        string delta = (change > 0 ? "+" : "") + change.ToString(unit.Length > 0 ? "0.0" : "0", CultureInfo.InvariantCulture) + unit;

        var go = new GameObject("Stat Upgrade Flourish", typeof(RectTransform), typeof(CanvasGroup));
        go.layer = anchor.gameObject.layer;
        var rect = (RectTransform)go.transform;
        rect.SetParent(root, false);
        rect.SetAsLastSibling();
        rect.sizeDelta = new Vector2(10f, 44f);
        var group = go.GetComponent<CanvasGroup>();
        group.blocksRaycasts = group.interactable = false;
        // During the AP guide the screen is dimmed except the stat list; the flourish over Ethan's head is drawn above
        // the guide's dimmer (GameStartGuide canvas order 31000) so the player still sees what the click did.
        if (GameStartGuide.IsShowing)
        {
            var above = go.AddComponent<Canvas>();
            above.overrideSorting = true;
            above.sortingOrder = GameStartGuide.CanvasOrder + 1;
        }

        float left = 0f;
        if (cell)
        {
            var icon = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).GetComponent<Image>();
            icon.rectTransform.SetParent(rect, false);
            icon.sprite = cellIcon.sprite; icon.preserveAspect = true; icon.raycastTarget = false;
            Vector2 iconSize = cellIcon.rectTransform.rect.size * Ratio(cellIcon.rectTransform, rect);
            icon.rectTransform.sizeDelta = iconSize;
            icon.rectTransform.anchoredPosition = new Vector2(-iconSize.x * .5f - 4f, 0f);
            left = -iconSize.x - 4f;
        }
        float fontSize = style.fontSize * Ratio(style.rectTransform, rect);
        Color ink = style == cellValue || vitals != null ? style.color : InventoryVitalsRow.TextColor;
        var beforeLabel = Label(rect, "Before", style, fontSize, ink, before);
        var afterLabel = Label(rect, "After", style, fontSize, up ? Green : Red, after);
        var deltaLabel = Label(rect, "Delta", style, fontSize, Red, delta); // same size as the values beside it
        float x = 4f, beforeWidth = beforeLabel.GetPreferredValues().x, afterWidth = afterLabel.GetPreferredValues().x;
        var flourishArrow = new GameObject("Arrow", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).GetComponent<Image>();
        flourishArrow.rectTransform.SetParent(rect, false);
        flourishArrow.sprite = ArrowSprite(); flourishArrow.raycastTarget = false; flourishArrow.color = Green;
        flourishArrow.rectTransform.sizeDelta = Vector2.one * ArrowSize;

        var flourish = go.AddComponent<StatUpgradePreview>();
        flourish.rect = rect; flourish.group = group; flourish.up = up; flourish.cell = cell;
        flourish.beforeText = beforeLabel; flourish.afterText = afterLabel; flourish.deltaText = deltaLabel; flourish.arrow = flourishArrow;
        flourish.beforeAt = new Vector2(x, 0f);
        float right;
        if (up)
        {
            // [icon] 12 ▸ 13
            flourish.arrowAt = new Vector2(x + beforeWidth + Gap + ArrowSize * .5f, 0f);
            flourish.afterAt = new Vector2(x + beforeWidth + Gap * 2f + ArrowSize, 0f);
            right = flourish.afterAt.x + afterWidth;
        }
        else
        {
            // [icon] 12 -1  (the new value takes the old one's place; the change sits small beside it)
            flourish.afterAt = new Vector2(x, 0f);
            flourish.deltaAt = new Vector2(x + Mathf.Max(beforeWidth, afterWidth) + Gap * 1.2f, 0f);
            right = flourish.deltaAt.x + deltaLabel.GetPreferredValues().x;
        }
        beforeLabel.rectTransform.anchoredPosition = flourish.beforeAt;
        afterLabel.rectTransform.anchoredPosition = flourish.afterAt;
        deltaLabel.rectTransform.anchoredPosition = flourish.deltaAt;
        flourishArrow.rectTransform.anchoredPosition = flourish.arrowAt;
        afterLabel.alpha = 0f; deltaLabel.alpha = 0f; SetAlpha(flourishArrow, 0f);
        if (title != null)
        {
            // "회피율" over the value line, about as wide as that line ("0.0% ▸ 0.5%"), same font and colour.
            var titleLabel = Label(rect, "Title", style, fontSize, ink, title);
            float lineWidth = right - x, titleWidth = Mathf.Max(1f, titleLabel.GetPreferredValues().x);
            titleLabel.fontSize = fontSize * Mathf.Clamp(lineWidth * .55f / titleWidth, .7f, 1f); // a caption: never bigger than the values
            titleWidth = titleLabel.GetPreferredValues().x;
            titleLabel.rectTransform.anchoredPosition = new Vector2((x + right) * .5f - titleWidth * .5f, fontSize * .55f + titleLabel.fontSize * .55f + 2f);
        }

        // Above his head, with the whole line (icon .. last value) centred there, sized so it stays inside the gap
        // between the left and right equipment slot columns (never over a slot).
        float middle = (left + right) * .5f;
        Vector3 head = AboveEthan(root, vitals);
        flourish.size = Scale; // the same size for every stat (the slot gap below may shrink it)
        if (TryGetSlotGap(root, head, out float gapLeft, out float gapRight))
        {
            float scale = Mathf.Max(.0001f, root.lossyScale.x);
            float room = (gapRight - gapLeft) / scale - SlotMargin * 2f; // in canvas units
            flourish.size = Mathf.Clamp(room / Mathf.Max(1f, right - left), 1f, flourish.size);
            float half = (right - left) * .5f * flourish.size * scale;
            head.x = Mathf.Clamp(head.x, gapLeft + SlotMargin * scale + half, gapRight - SlotMargin * scale - half);
        }
        // Evasion's two lines reach higher than one: set them a little lower so the pair sits where the single line does.
        float lower = title != null ? fontSize * .45f * flourish.size : 0f;
        flourish.to = head - root.TransformVector(new Vector3(middle * flourish.size, lower));
        if (cell)
        {
            flourish.from = cellValue.rectTransform.TransformPoint(new Vector3(cellValue.rectTransform.rect.xMin, cellValue.rectTransform.rect.center.y))
                - root.TransformVector(new Vector3(4f, 0f));
            flourish.origin = cellValue;
            flourish.originColor = cellValue.color;
            flourish.valueAlpha = cellValue.alpha; cellValue.alpha = 0f;
        }
        else
        {
            flourish.from = flourish.to - root.TransformVector(new Vector3(0f, 24f));
            group.alpha = 0f;
        }
        rect.position = flourish.from;
        rect.localScale = Vector3.one * (cell ? 1f : .6f);
        current = flourish;
    }

    private static TextMeshProUGUI Label(RectTransform parent, string name, TMP_Text style, float fontSize, Color color, string text)
    {
        var label = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
        label.rectTransform.SetParent(parent, false);
        label.rectTransform.pivot = new Vector2(0f, .5f);
        label.rectTransform.sizeDelta = new Vector2(300f, 44f);
        label.font = style.font; label.fontSharedMaterial = style.fontSharedMaterial;
        label.fontSize = fontSize; label.fontStyle = style.fontStyle;
        label.color = color; label.alignment = TextAlignmentOptions.MidlineLeft;
        label.textWrappingMode = TextWrappingModes.NoWrap; label.raycastTarget = false; label.richText = false;
        label.text = text;
        return label;
    }

    // Above the head of Ethan's picture in the character panel; failing that, near the top of that panel.
    private static Vector3 AboveEthan(RectTransform root, InventoryVitalsRow vitals)
    {
        foreach (var image in root.GetComponentsInChildren<Image>(true))
        {
            if (image.name != "Standing" || image.sprite == null) continue;
            var r = image.rectTransform;
            Vector2 head = HeadTop(image.sprite); // fractions of the picture: x centre of the head, top of the hair
            return r.TransformPoint(new Vector3(r.rect.xMin + r.rect.width * head.x, r.rect.yMin + r.rect.height * head.y + AboveHead));
        }
        var panel = vitals != null ? vitals.transform.parent as RectTransform : null;
        return panel != null ? panel.TransformPoint(new Vector3(panel.rect.center.x, panel.rect.yMax - panel.rect.height * .2f))
            : root.TransformPoint(root.rect.center);
    }

    private const float SlotMargin = 30f; // canvas units of breathing room kept from the equipment slots on each side

    // World x of the inner edges of the equipment slot columns either side of `head` (Inventory_Canvas "Equipment_*").
    private static bool TryGetSlotGap(RectTransform root, Vector3 head, out float left, out float right)
    {
        left = float.NegativeInfinity; right = float.PositiveInfinity;
        var corners = new Vector3[4];
        foreach (var slot in root.GetComponentsInChildren<RectTransform>(true))
        {
            if (!slot.name.StartsWith("Equipment_") || !slot.gameObject.activeInHierarchy) continue;
            slot.GetWorldCorners(corners);
            float xMin = corners[0].x, xMax = corners[2].x;
            if (xMax <= head.x) left = Mathf.Max(left, xMax);
            else if (xMin >= head.x) right = Mathf.Min(right, xMin);
        }
        return !float.IsInfinity(left) && !float.IsInfinity(right) && right > left;
    }

    // Top of the opaque pixels of the picture (and the middle of its top rows), as fractions; read once per sprite.
    private static Vector2 HeadTop(Sprite sprite)
    {
        if (headTops.TryGetValue(sprite, out var known)) return known;
        var result = new Vector2(.5f, .9f);
        Rect area = sprite.textureRect;
        int w = Mathf.RoundToInt(area.width), h = Mathf.RoundToInt(area.height);
        if (w >= 2 && h >= 2 && w <= 512 && h <= 512 && sprite.texture != null)
        {
            var texture = sprite.texture;
            var buffer = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            Graphics.Blit(texture, buffer);
            RenderTexture.active = buffer;
            var copy = new Texture2D(w, h, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(area.x, area.y, w, h), 0, 0);
            copy.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(buffer);
            Color32[] pixels = copy.GetPixels32();
            Destroy(copy);
            int top = -1;
            for (int y = h - 1; y >= 0 && top < 0; y--)
                for (int x = 0; x < w; x++) if (pixels[y * w + x].a > 60) { top = y; break; }
            if (top >= 0)
            {
                float sum = 0f; int count = 0;
                for (int y = top; y > top - 4 && y >= 0; y--)
                    for (int x = 0; x < w; x++) if (pixels[y * w + x].a > 60) { sum += x + .5f; count++; }
                result = new Vector2(count > 0 ? sum / count / w : .5f, (top + 1f) / h);
            }
        }
        headTops[sprite] = result;
        return result;
    }

    // A small pixel arrow pointing right (7 x 7, drawn white and tinted).
    private static Sprite ArrowSprite()
    {
        if (arrowSprite != null) return arrowSprite;
        string[] shape = { "...#...", "...##..", "######.", "#######", "######.", "...##..", "...#..." };
        var texture = new Texture2D(7, 7, TextureFormat.RGBA32, false)
            { name = "Stat Change Arrow", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        for (int y = 0; y < 7; y++)
            for (int x = 0; x < 7; x++)
                texture.SetPixel(x, 6 - y, shape[y][x] == '#' ? Color.white : Color.clear);
        texture.Apply();
        arrowSprite = Sprite.Create(texture, new Rect(0, 0, 7, 7), Vector2.one * .5f, 100f);
        arrowSprite.hideFlags = HideFlags.HideAndDontSave;
        return arrowSprite;
    }

    // UI units of `from` per UI unit of `to` (both under the same canvas, possibly scaled differently).
    private static float Ratio(RectTransform from, RectTransform to) => from.lossyScale.x / Mathf.Max(.0001f, to.lossyScale.x);

    private static float Parse(string value) =>
        float.TryParse(value.Replace("회피", "").Trim().TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out float n) ? n : 0f;

    private static void SetAlpha(Graphic graphic, float alpha) { var c = graphic.color; c.a = alpha; graphic.color = c; }

    private void Update()
    {
        age += Time.unscaledDeltaTime;
        // 1. Out: up above his head, growing.
        if (age < Out)
        {
            float t = Mathf.SmoothStep(0f, 1f, age / Out);
            rect.position = Vector3.Lerp(from, to, t);
            rect.localScale = Vector3.one * Mathf.Lerp(cell ? 1f : .6f, size, t);
            if (!cell) group.alpha = t;
            return;
        }
        // 2. Change: "12 ▸ 13" slides in (up), or the value rolls down to the new one (down). One "쭈룩".
        float change = age - Out;
        if (change < Change)
        {
            if (!rolled) { rolled = true; DarkSoundCues.PlayCountRoll(up, 1); }
            rect.position = to; rect.localScale = Vector3.one * size; group.alpha = 1f;
            float u = Mathf.SmoothStep(0f, 1f, change / Change);
            if (up)
            {
                arrow.rectTransform.anchoredPosition = arrowAt + new Vector2(-10f * (1f - u), 0f);
                afterText.rectTransform.anchoredPosition = afterAt + new Vector2(-14f * (1f - u), 0f);
                SetAlpha(arrow, u); afterText.alpha = u;
            }
            else
            {
                beforeText.color = Color.Lerp(beforeText.color, Red, .4f);
                beforeText.rectTransform.anchoredPosition = beforeAt + new Vector2(0f, -16f * u);
                beforeText.alpha = 1f - u;
                afterText.rectTransform.anchoredPosition = afterAt + new Vector2(0f, 16f * (1f - u));
                afterText.alpha = u;
                deltaText.alpha = Mathf.Clamp01((u - .5f) * 2f);
            }
            return;
        }
        if (!ended)
        {
            ended = true;
            arrow.rectTransform.anchoredPosition = arrowAt; afterText.rectTransform.anchoredPosition = afterAt;
            SetAlpha(arrow, up ? 1f : 0f); afterText.alpha = 1f;
            if (!up) { beforeText.alpha = 0f; deltaText.alpha = 1f; }
            if (up) DarkSoundCues.PlayUpgradeChime(); else DarkSoundCues.PlayDowngrade();
        }
        // 3. Hold, with a small bump on the last note.
        float hold = change - Change;
        if (hold < Hold)
        {
            rect.localScale = Vector3.one * size * (1f + .12f * Mathf.Exp(-hold * 9f));
            return;
        }
        float back = hold - Hold;
        if (!cell)
        {
            // Evasion: floats up and fades out where it is.
            float e = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(back / Back));
            rect.position = to + rect.parent.TransformVector(new Vector3(0f, 30f * e));
            group.alpha = 1f - e;
            if (e >= 1f) Finish();
            return;
        }
        // 4. Merge: only the new value stays, in the old one's place (so it lands where the cell's number is).
        if (back < Merge)
        {
            float m = Mathf.SmoothStep(0f, 1f, back / Merge);
            beforeText.alpha = up ? 1f - m : 0f;
            SetAlpha(arrow, up ? 1f - m : 0f);
            // The red "-1" exists only for "-"; on "+" it stays hidden (it sits on the old value's spot, and setting it
            // to 1 - m here flashed a red mark over the "10" for an instant).
            deltaText.alpha = up ? 0f : 1f - m;
            afterText.rectTransform.anchoredPosition = Vector2.Lerp(afterAt, beforeAt, m);
            rect.position = to + rect.parent.TransformVector(new Vector3((afterAt.x - beforeAt.x) * size * .5f * m, 0f));
            return;
        }
        if (!merged)
        {
            merged = true;
            beforeText.alpha = 0f; SetAlpha(arrow, 0f); deltaText.alpha = 0f;
            afterText.rectTransform.anchoredPosition = beforeAt;
            to = rect.position;
        }
        // 5. Back into the cell.
        float fly = back - Merge;
        if (fly < Back)
        {
            float e = Mathf.SmoothStep(0f, 1f, fly / Back);
            rect.position = Vector3.Lerp(to, from, e);
            rect.localScale = Vector3.one * Mathf.Lerp(size, 1f, e);
            return;
        }
        // 6. Land: the cell shows the new value again and pops in green / red for a moment.
        if (!landed)
        {
            landed = true;
            group.alpha = 0f;
            if (origin != null) origin.alpha = valueAlpha;
        }
        float land = Mathf.Clamp01((fly - Back) / Land);
        if (origin != null)
        {
            origin.rectTransform.localScale = Vector3.one * (1f + .35f * (1f - land) * (1f - land));
            origin.color = Color.Lerp(up ? Green : Red, originColor, land * land);
            origin.alpha = valueAlpha;
        }
        if (land >= 1f) Finish();
    }

    private void Restore()
    {
        if (origin == null) return;
        origin.rectTransform.localScale = Vector3.one;
        origin.color = originColor;
        origin.alpha = valueAlpha;
        origin = null;
    }

    private void Finish()
    {
        Restore();
        if (current == this) current = null;
        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        Restore();
        if (current == this) current = null;
    }
}

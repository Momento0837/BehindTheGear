using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One row under the equipment slots of the inventory window: heart + HP, sword + attack, shield + defense, and the
/// unspent AP (stat points from levelling up). Built at runtime inside the authored Inventory_Canvas (BG/Player/
/// Equipments), in the prefab's own font and text colour, so the prefab is not edited. Read-only: the values come from
/// the player's existing components (PlayerHealth, PlayerMeleeAttack.ResolvedDamage, PlayerStats).
/// </summary>
[DisallowMultipleComponent]
public sealed class InventoryVitalsRow : MonoBehaviour
{
    private const string RowName = "Bound Vitals Row";
    private const float IconSize = 26f, Gap = 6f, RowHeight = 34f, FontSize = 27f;
    public static readonly Color TextColor = new Color32(0x54, 0x1d, 0x1d, 255);     // the stat rows' number colour
    private static readonly Color NoPointColor = new Color32(0x5b, 0x28, 0x17, 120);

    // 11x11 pixel icons in the HUD icon palette (dark outline, warm fills).
    private static readonly string[] Heart =
    {
        "..OO...OO..", ".OLRO.ORRO.", "OLRRRORRRRO", "ORRRRRRRRRO", "ORRRRRRRRDO", ".ORRRRRRDO.",
        "..ORRRRDO..", "...ORRDO...", "....ODO....", ".....O.....", "...........",
    };
    private static readonly string[] Sword =
    {
        "........OOO", ".......OSLO", "......OSLO.", ".....OSLO..", "OO..OSLO...", "OHOOSLO....",
        ".OHHOO.....", "..OHHO.....", ".OBOOHO....", "OBO..OO....", "OO.........",
    };
    private static readonly string[] Shield =
    {
        // Glossy heater shield: white rim (grey on the shaded right), shoulders notched in under a flat top, a face
        // split into a darker left and brighter right half, and a light sweep across the middle. Navy outline.
        "qqqqqqqqqqq",
        "qZZZZZZZZZq",
        ".qZNNNKKYq.",
        "qZNNNNKKKYq",
        "qZNNNNKKGYq",
        "qZNNNGGVVYq",
        "qZGGXXVVVYq",
        ".qZXXXVVYq.",
        "..qZXXVYq..",
        "...qZVYq...",
        "....qqq....",
    };

    // AP: the same magenta-violet crystal shard as the AP pickup (RewardPickup), lit from the top-left.
    private static readonly string[] ApShard =
    {
        ".......p...",
        "......pwp..",
        ".....pwPp..",
        "....pwPPmp.",
        "...pwPPPmp.",
        "...pPPPmmp.",
        "..pPPPmmp..",
        ".pPPmmmp...",
        ".pmmmmp....",
        "..pmmp.....",
        "...pp......",
    };

    private TMP_Text health, attack, defense, points;
    private Image attackIcon, defenseIcon, pointsIcon;

    /// <summary>The AP cell (shard icon + number), for the stat point guide (GameStartGuide.PlayStatPoints).</summary>
    public bool TryGetPointsCell(out RectTransform icon, out RectTransform value)
    {
        icon = pointsIcon != null ? pointsIcon.rectTransform : null;
        value = points != null ? points.rectTransform : null;
        return icon != null && value != null;
    }

    /// <summary>The sword / shield cell of this row (for the stat upgrade flourish); false for other stats.</summary>
    public bool TryGetCell(PersonalStatType type, out Image icon, out TMP_Text value)
    {
        icon = type == PersonalStatType.Attack ? attackIcon : type == PersonalStatType.Defense ? defenseIcon : null;
        value = type == PersonalStatType.Attack ? attack : type == PersonalStatType.Defense ? defense : null;
        return icon != null && value != null;
    }
    private PlayerInventory owner;
    private float nextOwnerSearch;

    /// <summary>The grade panel next to the bag ("상태 -", Count, Normal .. Legendary): reads "등급", bold and in the
    /// panel's dark ink instead of faint text. Runs before InventoryUI keeps the text as its number template, so the
    /// counts keep updating in it. The prefab is not edited.</summary>
    public static void StyleGradePanel(TMP_Text panel)
    {
        if (panel == null) return;
        panel.text = panel.text.Replace("상태", "등급");
        panel.fontStyle |= FontStyles.Bold;
        panel.color = TextColor;
        panel.alpha = 1f;
    }

    /// <summary>Adds the row once under the equipment slots; the lowest pair of slots gives its width and height.</summary>
    public static void Ensure(Transform equipments)
    {
        if (equipments == null || equipments.Find(RowName) != null) return;
        var left = equipments.Find("Equipment_Pants") as RectTransform;
        var right = equipments.Find("Equipment_Acc2") as RectTransform;
        var styleSource = equipments.parent != null ? equipments.parent.Find("Stats/Stats01/Stat") : null;
        var style = styleSource != null ? styleSource.GetComponent<TMP_Text>() : null;
        if (left == null || right == null || style == null) return;

        var row = new GameObject(RowName, typeof(RectTransform), typeof(InventoryVitalsRow));
        row.layer = equipments.gameObject.layer;
        var rect = (RectTransform)row.transform;
        rect.SetParent(equipments, false);
        rect.anchorMin = left.anchorMin; rect.anchorMax = left.anchorMax; rect.pivot = new Vector2(.5f, .5f);
        float xMin = left.anchoredPosition.x - left.sizeDelta.x * .5f, xMax = right.anchoredPosition.x + right.sizeDelta.x * .5f;
        float slotBottom = left.anchoredPosition.y - left.sizeDelta.y * .5f;
        rect.sizeDelta = new Vector2(xMax - xMin, RowHeight);
        rect.anchoredPosition = new Vector2((xMin + xMax) * .5f, slotBottom - 10f - RowHeight * .5f);
        row.GetComponent<InventoryVitalsRow>().Build(rect, style);
    }

    private void Build(RectTransform rect, TMP_Text style)
    {
        // Four cells across the slots' width; HP is the widest ("100/100").
        float width = rect.sizeDelta.x;
        float[] share = { .33f, .22f, .22f, .23f };
        float x = -width * .5f;
        health = Cell(rect, style, MakeIcon(Heart), ref x, width * share[0]);
        attack = Cell(rect, style, MakeIcon(Sword), ref x, width * share[1]);
        attackIcon = rect.GetChild(rect.childCount - 2).GetComponent<Image>(); // the cell's icon, created just before its text
        defense = Cell(rect, style, MakeIcon(Shield), ref x, width * share[2]);
        defenseIcon = rect.GetChild(rect.childCount - 2).GetComponent<Image>();
        points = Cell(rect, style, MakeIcon(ApShard), ref x, width * share[3]);
        pointsIcon = rect.GetChild(rect.childCount - 2).GetComponent<Image>();
    }

    private static TMP_Text Cell(RectTransform row, TMP_Text style, Sprite icon, ref float x, float width)
    {
        float textX = x;
        if (icon != null)
        {
            var image = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).GetComponent<Image>();
            image.gameObject.layer = row.gameObject.layer;
            image.rectTransform.SetParent(row, false);
            image.rectTransform.pivot = new Vector2(0f, .5f);
            image.rectTransform.sizeDelta = new Vector2(IconSize, IconSize);
            image.rectTransform.anchoredPosition = new Vector2(x, 0f);
            image.sprite = icon; image.preserveAspect = true; image.raycastTarget = false;
            textX += IconSize + Gap;
        }
        var text = new GameObject("Value", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
        text.gameObject.layer = row.gameObject.layer;
        text.rectTransform.SetParent(row, false);
        text.rectTransform.pivot = new Vector2(0f, .5f);
        text.rectTransform.sizeDelta = new Vector2(x + width - textX, RowHeight);
        text.rectTransform.anchoredPosition = new Vector2(textX, 1f);
        text.font = style.font; text.fontSharedMaterial = style.fontSharedMaterial;
        text.fontSize = FontSize; text.color = TextColor;
        text.alignment = TextAlignmentOptions.MidlineLeft;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.raycastTarget = false; text.richText = false;
        x += width;
        return text;
    }

    private static Sprite MakeIcon(string[] rows)
    {
        int size = rows.Length;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                texture.SetPixel(x, size - 1 - y, rows[y][x] switch
                {
                    'O' => new Color32(0x2b, 0x12, 0x0a, 255),
                    'R' => new Color32(0xc2, 0x3a, 0x2e, 255), // heart
                    'D' => new Color32(0x8a, 0x24, 0x1f, 255), // shade
                    'L' => new Color32(0xff, 0xe2, 0xc8, 255), // highlight
                    'S' => new Color32(0xa9, 0xa3, 0x9b, 255), // blade
                    'H' => new Color32(0xac, 0x54, 0x1a, 255), // guard
                    'B' => new Color32(0x72, 0x44, 0x26, 255), // grip
                    'M' => new Color32(0xd6, 0x96, 0x69, 255), // shield, lit half
                    'C' => new Color32(0xac, 0x54, 0x1a, 255), // shield, dark half (old)
                    'q' => new Color32(0x1b, 0x1c, 0x2f, 255), // shield outline (navy)
                    'Z' => new Color32(0xf6, 0xf6, 0xf2, 255), // shield rim, white
                    'Y' => new Color32(0xa8, 0xae, 0xbe, 255), // shield rim, shaded right
                    'N' => new Color32(0x26, 0x5c, 0xa0, 255), // shield face, upper left
                    'K' => new Color32(0x2e, 0x9c, 0xdc, 255), // shield face, upper right (brightest)
                    'G' => new Color32(0x4a, 0x8c, 0xcc, 255), // shield gloss sweep
                    'X' => new Color32(0x10, 0x2a, 0x5e, 255), // shield face, lower left (darkest)
                    'V' => new Color32(0x1a, 0x56, 0x9a, 255), // shield face, lower right
                    'p' => new Color32(0x40, 0x0c, 0x3a, 255), // AP shard outline
                    'w' => new Color32(0xff, 0xce, 0xf6, 255), // AP shard shine
                    'P' => new Color32(0xd6, 0x4a, 0xc4, 255), // AP shard body
                    'm' => new Color32(0x92, 0x22, 0x88, 255), // AP shard shade
                    _ => new Color32(0, 0, 0, 0)
                });
        texture.Apply();
        var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f, size);
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return sprite;
    }

    private void LateUpdate()
    {
        if (health == null) return;
        if (owner == null)
        {
            if (Time.unscaledTime < nextOwnerSearch) return;
            nextOwnerSearch = Time.unscaledTime + .5f;
            var current = PlayerTargetRegistry.Current;
            owner = current != null ? current.GetComponentInParent<PlayerInventory>() : null;
            if (owner == null) owner = FindFirstObjectByType<PlayerInventory>();
            if (owner == null) return;
            life = owner.GetComponent<PlayerHealth>();
            melee = owner.GetComponent<PlayerMeleeAttack>();
            shown = null; // new owner: rewrite every value once
        }
        var stats = owner.Stats;
        int hp = life != null ? life.CurrentHealth : int.MinValue, maxHp = life != null ? life.MaxHealth : int.MinValue;
        int damage = melee != null ? melee.ResolvedDamage : int.MinValue, defenseValue = stats != null ? stats.Defense : int.MinValue;
        int unspent = stats != null ? stats.AvailablePoints : 0;
        // Text is only rebuilt when a number changes (no string garbage every frame while the window is open).
        var now = (hp, maxHp, damage, defenseValue, unspent);
        if (shown.HasValue && shown.Value.Equals(now)) return;
        shown = now;
        health.text = life != null ? hp + "/" + maxHp : "-";
        attack.text = melee != null ? damage.ToString() : "-";
        defense.text = stats != null ? defenseValue.ToString() : "-";
        points.text = unspent.ToString(); // next to the AP shard icon
        points.color = unspent > 0 ? TextColor : NoPointColor; // same dark ink as the other numbers (the HUD bag badge stays red)
    }

    private PlayerHealth life;
    private PlayerMeleeAttack melee;
    private (int, int, int, int, int)? shown;
}

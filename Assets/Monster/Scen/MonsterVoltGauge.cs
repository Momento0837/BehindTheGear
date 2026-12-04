using UnityEngine;

/// <summary>
/// Above the gang lieutenant "볼트"'s head: a row of small musket-round icons and, under it, the burst gauge that fills
/// from left to right in real time. Built in code like MonsterHealthBar (unlit pixels at PPU 11, constant world size),
/// and never wider than his head HP bar (24 px).
///   phase 1: 3 rounds, blue gauge (15 s). Full -> the 3-shot burst; a round goes dark with every shot.
///   phase change: the blue drains away from the left, then the ember fills from the left; two rounds drop in, a brass "ding" each.
///   phase 2: 5 rounds, ember gauge (4 s) with a bright tip; its frame blinks while it is full.
/// The ember orange (#d0632a, tip #f0c27a: the gang's muzzle-flash colours) is kept clear of the HP bars' red (#9e0000).
/// Everything shown is read from MonsterRifleTactics; nothing here changes the fight.
/// Icons: Resources/Monsters/GangLieutenantFx/GangLieutenant_Round, 3x7 upright rounds (0 loaded, 1 fired, 2 loaded in phase 2).
/// </summary>
[RequireComponent(typeof(MonsterFollowController), typeof(MonsterRifleTactics))]
public sealed class MonsterVoltGauge : MonoBehaviour
{
    private const float Px = 1f / MonsterPixelLine.PixelsPerUnit;
    private const int MaxRounds = 8;

    [Tooltip("Gauge length in sprite pixels (11 px = 1 unit). The head HP bar is 24.")]
    [SerializeField, Min(6)] private int widthPixels = 20;
    [Tooltip("Gap between the top of his sprite and the gauge, in world units. Negative: the frame's top (the upright "
        + "rifle muzzle) sits above his head, so the gauge comes down to just over the headband.")]
    [SerializeField] private float gapAboveSprite = -.35f;
    [Tooltip("The gap used instead while his head HP bar is shown (it sits at 0.15): the gauge goes above it.")]
    [SerializeField] private float gapAboveHealthBar = .6f;
    [Tooltip("Empty pixels between two round icons.")]
    [SerializeField, Min(0)] private int roundGapPixels = 1;
    [Tooltip("Seconds between two soft shines running over the round icons.")]
    [SerializeField, Min(.3f)] private float glintEvery = 2.2f;

    private static readonly Color BorderColor = new(.05f, .04f, .04f, .9f);
    private static readonly Color BackColor = new Color32(0x1c, 0x22, 0x2b, 0xff);
    private static readonly Color BlueColor = new Color32(0x4a, 0x86, 0xc8, 0xff);
    private static readonly Color BlueBlinkColor = new Color32(0x9c, 0xc3, 0xe6, 0xff);  // frame flash when full
    private static readonly Color EmberColor = new Color32(0xd0, 0x63, 0x2a, 0xff);      // palette O
    private static readonly Color EmberTipColor = new Color32(0xf0, 0xc2, 0x7a, 0xff);   // palette Y
    private static readonly Color EmberBorderColor = new Color32(0x4a, 0x1c, 0x08, 0xff);

    private MonsterFollowController monster;
    private MonsterRifleTactics tactics;
    private SpriteRenderer body;
    private Transform root;
    private SpriteRenderer border, back, blue, ember, tip;
    private readonly SpriteRenderer[] rounds = new SpriteRenderer[MaxRounds];
    private Sprite[] roundFrames;
    private MonsterHealthBar headBar;
    private float topOffset;
    private bool measured;
    private float shownValue;                // what the bar shows: rises with the gauge, sinks back smoothly when it empties
    private int lastShown = -1;
    private readonly float[] appearedAt = new float[MaxRounds];
    private static AudioClip thudSound;

    private void Start()
    {
        monster = GetComponent<MonsterFollowController>();
        tactics = GetComponent<MonsterRifleTactics>();
        body = GetComponent<SpriteRenderer>();
        headBar = GetComponent<MonsterHealthBar>();
        roundFrames = MonsterRifleTactics.LoadFrames("GangLieutenant_Round");
        if (thudSound == null) thudSound = Resources.Load<AudioClip>(MonsterRifleTactics.SoundPath + "Lieutenant_RoundThud");
        for (int i = 0; i < MaxRounds; i++) appearedAt[i] = float.NegativeInfinity;

        // A clone made from another lieutenant would carry that one's gauge: drop it and build our own.
        foreach (Transform child in transform)
            if (child.name == "Burst Gauge") { child.gameObject.SetActive(false); Destroy(child.gameObject); }

        root = new GameObject("Burst Gauge").transform;
        root.SetParent(transform, false);
        float width = widthPixels * Px;
        border = Part("Border", BorderColor, -width * .5f - Px, width + 2f * Px, 3f * Px);
        back = Part("Back", BackColor, -width * .5f, width, Px);
        blue = Part("Blue", BlueColor, -width * .5f, width, Px);
        ember = Part("Ember", EmberColor, -width * .5f, width, Px);
        tip = Part("Tip", EmberTipColor, -width * .5f, Px, Px);
        for (int i = 0; i < MaxRounds; i++)
        {
            var go = new GameObject("Round " + i);
            go.transform.SetParent(root, false);
            rounds[i] = go.AddComponent<SpriteRenderer>();
            if (MonsterPixelLine.Unlit != null) rounds[i].sharedMaterial = MonsterPixelLine.Unlit;
            rounds[i].enabled = false;
        }
        root.gameObject.SetActive(false);
    }

    // A bar piece: the shared 1x1 pixel stretched from its left edge.
    private SpriteRenderer Part(string partName, Color color, float left, float w, float h)
    {
        var part = new GameObject(partName);
        part.transform.SetParent(root, false);
        part.transform.localPosition = new Vector3(left + w * .5f, 0f, 0f);
        part.transform.localScale = new Vector3(w, h, 1f);
        var renderer = part.AddComponent<SpriteRenderer>();
        renderer.sprite = MonsterPixelLine.Pixel;
        renderer.color = color;
        if (MonsterPixelLine.Unlit != null) renderer.sharedMaterial = MonsterPixelLine.Unlit;
        return renderer;
    }

    private void LateUpdate()
    {
        if (root == null || monster == null || tactics == null) return;
        // Shown only during the fight: alive, AI running (cutscenes switch it off) and hunting the player.
        bool visible = monster.CurrentHealth > 0 && monster.enabled && tactics.IsEngaged;
        if (root.gameObject.activeSelf != visible) root.gameObject.SetActive(visible);
        if (!visible) return;

        if (!measured)
        {
            topOffset = body != null && body.sprite != null ? body.bounds.max.y - transform.position.y : 1.5f;
            measured = true;
        }
        // In the story fight his head HP bar is off (the screen bar replaces it), so the gauge sits right above his head.
        float gap = headBar != null && headBar.enabled ? gapAboveHealthBar : gapAboveSprite;
        Vector3 scale = transform.lossyScale;
        root.localScale = new Vector3(1f / Mathf.Max(.0001f, Mathf.Abs(scale.x)), 1f / Mathf.Max(.0001f, Mathf.Abs(scale.y)), 1f);
        root.position = MonsterPixelLine.Snap(new Vector2(transform.position.x, transform.position.y + topOffset + gap));

        float width = widthPixels * Px;
        float value = Mathf.Clamp01(tactics.GaugeRatio);
        // Rising follows the gauge; a gauge that empties (after a burst, after the phase change) sinks back smoothly.
        shownValue = value >= shownValue ? value : Mathf.MoveTowards(shownValue, value, 2.5f * Time.deltaTime);
        float emberBlend = Mathf.Clamp01(tactics.EmberBlend);
        bool full = value >= 1f;
        int filled = Mathf.RoundToInt(widthPixels * shownValue);
        if (shownValue > 0f) filled = Mathf.Max(1, filled);

        if (emberBlend <= 0f) { SetSpan(blue, -width * .5f, filled); SetSpan(ember, -width * .5f, 0); }
        else if (emberBlend < 1f)
        {
            // The phase change: first the blue drains away from the left, then the ember fills the bar from the left.
            float k = emberBlend * 2f;
            if (k < 1f)
            {
                int gone = Mathf.RoundToInt(filled * k);
                SetSpan(blue, -width * .5f + gone * Px, filled - gone);
                SetSpan(ember, -width * .5f, 0);
            }
            else
            {
                SetSpan(blue, -width * .5f, 0);
                SetSpan(ember, -width * .5f, Mathf.RoundToInt(widthPixels * Mathf.Min(1f, k - 1f)));
            }
            shownValue = 1f;                          // phase 2 then starts from a full ember bar that sinks to its gauge
        }
        else { SetSpan(blue, -width * .5f, 0); SetSpan(ember, -width * .5f, filled); }
        // Bright tip at the head of the ember fill (phase 2 only).
        bool showTip = emberBlend >= 1f && filled > 0 && filled < widthPixels;
        tip.enabled = showTip;
        if (showTip) tip.transform.localPosition = new Vector3(-width * .5f + (filled - .5f) * Px, 0f, 0f);
        bool blink = full && Mathf.FloorToInt(Time.time / .12f) % 2 == 0;
        border.color = emberBlend >= 1f ? (blink ? EmberTipColor : EmberBorderColor) : (blink ? BlueBlinkColor : BorderColor);

        LayoutRounds(emberBlend);

        if (body != null)
        {
            int order = body.sortingOrder + 8;   // above the hit flash (+1), head HP bar (+2..+5) and the cover (+6)
            Sync(border, order); Sync(back, order + 1); Sync(blue, order + 2); Sync(ember, order + 3); Sync(tip, order + 4);
            foreach (var round in rounds) Sync(round, order + 2);
        }
    }

    private void SetSpan(SpriteRenderer part, float left, int pixels)
    {
        part.enabled = pixels > 0;
        if (pixels <= 0) return;
        float w = pixels * Px;
        part.transform.localPosition = new Vector3(left + w * .5f, 0f, 0f);
        part.transform.localScale = new Vector3(w, Px, 1f);
    }

    // The round icons sit centred above the gauge, one pixel clear of its frame.
    private void LayoutRounds(float emberBlend)
    {
        int shown = Mathf.Clamp(tactics.RoundsShown, 0, MaxRounds);
        int lit = tactics.RoundsLit;
        if (roundFrames == null || roundFrames.Length == 0) shown = 0;
        int iconPixels = shown > 0 ? Mathf.RoundToInt(roundFrames[0].rect.width) : 4;
        int iconHeight = shown > 0 ? Mathf.RoundToInt(roundFrames[0].rect.height) : 8;
        int step = iconPixels + roundGapPixels;
        int total = shown * step - roundGapPixels;
        float y = (1.5f + 1f + iconHeight * .5f) * Px;      // frame top, one empty pixel, half an icon
        // A round added during the phase change drops in from above and lands with a brass "ding" (one per round: "ding, ding").
        if (lastShown >= 0 && shown > lastShown && emberBlend > 0f)
        {
            for (int i = lastShown; i < shown; i++) appearedAt[i] = Time.time;
            MonsterRifleTactics.PlayAt(thudSound, .9f, transform.position);
        }
        lastShown = shown;
        float now = Time.time;
        for (int i = 0; i < MaxRounds; i++)
        {
            var round = rounds[i];
            if (i >= shown) { round.enabled = false; continue; }
            // The ember reaches the icons from the left as it fills the bar.
            bool emberIcon = emberBlend >= 1f || emberBlend * 2f - 1f > (i + .5f) / Mathf.Max(1, shown);
            int frame = i < lit ? (emberIcon ? 2 : 0) : 1;
            // Polished brass: now and then a soft shine runs over the loaded rounds, one after another (and a new round
            // flashes as it lands).
            float since = now - appearedAt[i];
            bool landing = since < .16f;
            bool shine = Mathf.Repeat(now - i * .07f, glintEvery) < .1f;
            if (frame != 1 && (shine || landing) && roundFrames.Length > 4) frame = frame == 2 ? 4 : 3;
            round.sprite = roundFrames[Mathf.Min(frame, roundFrames.Length - 1)];
            float drop = landing ? Mathf.Round(4f * (1f - since / .16f) * (1f - since / .16f)) : 0f;   // 4 px above, falling
            round.transform.localPosition = new Vector3((-total * .5f + i * step + iconPixels * .5f) * Px, y + drop * Px, 0f);
            round.enabled = true;
        }
    }

    private void Sync(SpriteRenderer part, int order)
    {
        part.sortingLayerID = body.sortingLayerID;
        part.sortingOrder = order;
    }
}

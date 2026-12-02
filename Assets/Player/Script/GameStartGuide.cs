using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Step-by-step 시작 안내 shown once when a new game reaches the Forest, after the opening video and quest and before
/// the encounter starts (7 pages): movement, dash/walk, health + MP (arrows), skills, quest, settings, monster.
/// Each step dims the screen except the real HUD element it talks about and waits for a click (or Space/Enter);
/// clicking the back text on the card (or Backspace) goes back, ESC or 건너뛰기 ends it. Game time is paused and the player is held while it is open.
/// The last Forest page lights up the nearest monster on screen (with an arrow). When the guide closes, the card
/// slides away and fades, the clear screen stays paused for a moment, and then the game (and the monsters) start.
/// The inventory and the quick slots are explained by <see cref="PlayInventory"/> in the Garbage scene,
/// where the inventory first unlocks.
/// Built at runtime on its own canvas; the HUD prefab is only read (positions), never changed.
/// Only describes controls that exist in PlayerInputReader / GameSettings.
/// </summary>
public sealed class GameStartGuide : MonoBehaviour
{
    public static bool IsShowing { get; private set; }

    private static readonly Color Dim = new(.02f, .012f, .01f, .78f);
    private static readonly Color Gold = new(1f, .84f, .52f);
    private static readonly Color TitleColor = new(.93f, .73f, .42f);
    private static readonly Color BodyColor = new(.90f, .85f, .76f);
    private static readonly Color HintColor = new(.72f, .66f, .58f);
    private const float CardWidth = 860f;
    private const float BodyTop = 92f; // text starts this far under the card's top edge (below the title)
    private const float Padding = 6f; // HP and MP bars are only 5 apart; a wider margin would frame both
    // Closing: the card slides down and fades with the dimmer (OutroSeconds), then the clear screen stays paused for
    // HoldSeconds before the game (and the monsters) start.
    private const float OutroSeconds = .3f, HoldSeconds = .7f;
    // "건너뛰기 ESC" is plain text that fades in a moment after the guide opens (like the dialogue's Ctrl-skip hint).
    private const float SkipDelay = 1f, SkipFadeSeconds = 1.2f, SkipRestAlpha = .6f;
    private static readonly Vector2 ArrowSize = new(65f, 65f);    // over the monster: 13 x 13 pixel shape, 5x
    private static readonly Vector2 HudArrowSize = new(26f, 26f); // beside a HUD bar: 2x, fits the 35-high bars

    private sealed class Step
    {
        public string Title, Body, Clip;
        public string[] Targets = Array.Empty<string>();
        public bool Monster; // highlight the picked monster (world object) instead of HUD targets
        public bool Arrows;  // also point a small arrow at the right end of each target (HP / MP bars)
    }

    // Monster the last Forest page points at; null when none is on screen (the page then shows text only).
    private MonsterFollowController target;
    private SpriteRenderer targetRenderer;
    private readonly Image[] arrows = new Image[2];
    private readonly Rect[] arrowRects = new Rect[2];
    private int arrowCount;
    private Sprite arrowSprite;
    private Texture2D arrowTexture;
    private CanvasGroup rootGroup;
    private bool showing, pointing;
    private string lastFooter = "클릭하여 시작 ▶";
    private Vector2 laidOutSize; // canvas size the current page was laid out for
    private int builtFrame;
    private float opened;

    private readonly List<Step> steps = new();
    private RectTransform root, card, skip, clipRect;
    private readonly Image[] dims = new Image[4];
    private readonly Image[] frame = new Image[4];
    private Image clipImage;
    private TMP_Text title, body, footer, counter, skipLabel, backLabel;
    private SaveConfirmGraphic cardGraphic;
    private ControlHintAnimation clip;
    private float clipStarted, stepStarted;
    private bool hasHole;
    private Rect hole;
    private int index;
    private IDisposable pauseLease;
    private PlayerControlLock heldLock;
    private PlayerInputReader reader;
    private readonly Vector3[] corners = new Vector3[4];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { IsShowing = false; advanceRequested = false; }

    // Turns one page without input, like ConversationDialogue.RequestAdvance; used by the editor sequence checks.
    private static bool advanceRequested;
    public static void RequestAdvance() { if (IsShowing) advanceRequested = true; }

    /// <summary>Runs the guide on <paramref name="host"/> and returns when the player has clicked through or skipped it.</summary>
    /// <param name="monsters">Encounter monsters; the nearest one on screen is lit up on the last page. The caller
    /// starts the monsters right after this returns.</param>
    public static IEnumerator Play(GameObject host, PlayerMovement2D player, IReadOnlyList<MonsterFollowController> monsters = null)
    {
        var guide = host.AddComponent<GameStartGuide>();
        guide.target = PickMonster(player, monsters);
        guide.targetRenderer = guide.target != null ? guide.target.GetComponentInChildren<SpriteRenderer>() : null;
        guide.BuildSteps();
        yield return guide.Run(player);
        if (guide != null) Destroy(guide);
    }

    /// <summary>Two-page 인벤토리 · 퀵슬롯 안내 for the Garbage scene, shown when the first gear unlocks the inventory.</summary>
    public static IEnumerator PlayInventory(GameObject host, PlayerMovement2D player)
    {
        var guide = host.AddComponent<GameStartGuide>();
        guide.BuildInventorySteps();
        yield return guide.Run(player);
        if (guide != null) Destroy(guide);
    }

    private IEnumerator Run(PlayerMovement2D player)
    {
        IsShowing = showing = true;
        pauseLease = GameplayTimePause.Acquire();
        heldLock = player != null ? player.GetComponent<PlayerControlLock>() : null;
        heldLock?.Acquire();
        reader = player != null ? player.GetComponent<PlayerInputReader>() : null;
        Build();
        if (!TryShow(0)) { End(); yield break; }
        cardGraphic.PlayIntro();
        // Pages turn only on a new press (wasPressedThisFrame), so Space still held from skipping the video cannot
        // turn one; the first page also waits a moment before it accepts input.
        stepStarted = Time.unscaledTime + .3f;
        opened = Time.unscaledTime;
        builtFrame = Time.frameCount;
        rootGroup.alpha = 0f;

        while (index < steps.Count && root != null) // root is gone if the guide component was removed from outside
        {
            Suppress();
            // The CanvasScaler only applies its scale on the frame after the canvas is created (and again when the
            // window is resized). A page laid out before that is measured in the wrong units and ends up cut off
            // or misplaced, so lay it out again whenever the canvas size changes, and stay hidden for that first frame.
            if (root.rect.size != laidOutSize) Relayout();
            rootGroup.alpha = Time.frameCount > builtFrame ? 1f : 0f;
            UpdateVisuals();
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            bool skipShown = steps.Count > 1; // a one-page card just closes on click
            float skipFade = Mathf.SmoothStep(0f, 1f, (Time.unscaledTime - opened - SkipDelay) / SkipFadeSeconds);
            bool overSkip = skipShown && skipFade > .5f && mouse != null
                && RectTransformUtility.RectangleContainsScreenPoint(skip, mouse.position.ReadValue(), null);
            skipLabel.color = overSkip ? Color.white : BodyColor;
            skipLabel.alpha = skipShown ? skipFade * (overSkip ? 1f : SkipRestAlpha) : 0f;
            bool ready = Time.unscaledTime - stepStarted > .2f; // no double-click skipping two pages at once
            if ((keyboard != null && keyboard.escapeKey.wasPressedThisFrame) || (overSkip && mouse.leftButton.wasPressedThisFrame))
            {
                GameSoundService.PlayMenuButton();
                break;
            }
            // The back text at the card's bottom-left is clicked like a button; a click anywhere else turns the page forward.
            bool overBack = index > 0 && mouse != null
                && RectTransformUtility.RectangleContainsScreenPoint(backLabel.rectTransform, mouse.position.ReadValue(), null);
            backLabel.color = overBack ? Color.white : HintColor;
            bool click = mouse != null && mouse.leftButton.wasPressedThisFrame;
            bool next = ready && ((click && !overBack)
                || (keyboard != null && (keyboard.spaceKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame
                    || keyboard.numpadEnterKey.wasPressedThisFrame)));
            if (advanceRequested && ready) { advanceRequested = false; next = true; }
            bool back = ready && index > 0 && ((click && overBack)
                || (keyboard != null && keyboard.backspaceKey.wasPressedThisFrame));
            if (next || back)
            {
                GameSoundService.PlayMenuButton();
                index += next ? 1 : -1;
                if (index < steps.Count && !TryShow(index)) break;
            }
            yield return null;
        }
        // Closing: the card slides down and fades out together with the dimmer, then the clear screen stays paused
        // for a moment before the game starts. Input stays held throughout, so the closing click/ESC cannot attack
        // or open the pause menu.
        if (root != null)
        {
            Vector2 home = card.anchoredPosition;
            var cardGroup = card.GetComponent<CanvasGroup>();
            for (float t = 0f; t < OutroSeconds && root != null; t += Time.unscaledDeltaTime)
            {
                Suppress();
                float eased = Mathf.SmoothStep(0f, 1f, t / OutroSeconds);
                card.anchoredPosition = home + new Vector2(0f, -26f * eased);
                card.localScale = Vector3.one * Mathf.Lerp(1f, .97f, eased);
                if (cardGroup != null) cardGroup.alpha = 1f - eased; // the card goes a little ahead of the dimmer
                rootGroup.alpha = 1f - eased * eased;
                UpdateVisuals();
                yield return null;
            }
            if (root != null) root.gameObject.SetActive(false);
        }
        for (float t = 0f; t < HoldSeconds; t += Time.unscaledDeltaTime)
        {
            Suppress();
            yield return null;
        }
        Suppress();
        End();
    }

    private void Suppress()
    {
        if (reader == null) return;
        reader.SuppressGameplayForCurrentFrame();
        PlayerInputReader.SuppressPointerForCurrentFrame();
    }

    private void End()
    {
        if (showing) { showing = false; IsShowing = false; }
        pauseLease?.Dispose(); pauseLease = null;
        heldLock?.Release(); heldLock = null;
        if (root != null) Destroy(root.gameObject);
        root = null;
        if (arrowSprite != null) Destroy(arrowSprite);
        if (arrowTexture != null) Destroy(arrowTexture);
        arrowSprite = null; arrowTexture = null;
    }

    // The scene can unload while the guide is open (e.g. quitting to the menu); never leave time paused or the player held.
    private void OnDisable() => End();

    // ---------- Content ----------
    private void BuildSteps()
    {
        string q = GameSettings.KeyLabel(GameKeyAction.SkillOne), e = GameSettings.KeyLabel(GameKeyAction.SkillTwo);
        AddWithClip("움직이기", "<b>A</b> · <b>D</b> 로 좌우로 움직입니다.\n<b>W</b> 또는 <b>Space</b> 로 점프합니다.\n<b>S</b> 를 누르고 있으면 몸을 숙입니다.",
            "WASDSpace");
        Add("대시 · 걷기", "기본 이동은 달리기입니다.\n<b>Shift</b>  바라보는 방향으로 짧게 대시\n<b>Ctrl</b>  "
            + (GameSettings.WalkToggle ? "한 번 누르면 걷기, 다시 누르면 달리기" : "누르고 있는 동안 천천히 걷기"));
        // HP and MP are stacked at the top-left: one bright area covers both, and an arrow points at each bar.
        // The quick slots below them are explained in the Garbage scene, together with the inventory (PlayInventory).
        steps.Add(new Step { Title = "체력 · MP", Arrows = true,
            Body = "빨간 막대는 체력입니다. 적에게 맞으면 줄어들고, 모두 잃으면 쓰러집니다.\n파란 막대는 MP입니다. 스킬을 쓰면 줄어듭니다.",
            Targets = new[] { "InGame_Canvas/HP_Frame", "InGame_Canvas/MP_Frame" } });
        Add("스킬", $"<b>{q}</b> · <b>{e}</b> 키로 스킬을 씁니다.\n아이콘 위에 스킬 이름, 아래에 소모량이 표시되고\n쓴 뒤에는 다시 쓸 수 있을 때까지 남은 시간이 나타납니다.",
            "InGame_Canvas/Skill_ZQ", "InGame_Canvas/Skill_EX");
        Add("퀘스트", "지금 해야 할 퀘스트는 오른쪽 위에 표시됩니다.\n막히면 이곳을 확인하세요.", "InGame_Canvas/Quest");
        Add("설정", "톱니 버튼을 누르면 소리 · 화면 · 조작 설정을 바꿀 수 있습니다.\n<b>ESC</b> 를 누르면 일시정지 메뉴가 열립니다.",
            "Settings Button Canvas/Settings Gear");
        // The inventory is locked in the Forest; it and quick slot registration are explained in the Garbage scene
        // (PlayInventory). The monster's health bar only shows once the monsters are running, hence "싸움이 시작되면".
        string healthBar = GameSettings.ShowMonsterHealthBars ? "\n싸움이 시작되면 머리 위에 몬스터의 남은 체력이 표시됩니다." : "";
        if (target != null)
            steps.Add(new Step { Title = "몬스터", Monster = true,
                Body = "저것이 몬스터입니다.\n<b>마우스 왼쪽 버튼</b>으로 공격해 쓰러뜨릴 수 있습니다." + healthBar });
        else
            AddWithClip("몬스터", "주변의 몬스터를 모두 쓰러뜨리세요!\n<b>마우스 왼쪽 버튼</b>으로 공격합니다." + healthBar, "MouseL");
    }

    private void BuildInventorySteps()
    {
        string s1 = GameSettings.KeyLabel(GameKeyAction.QuickSlot1), s2 = GameSettings.KeyLabel(GameKeyAction.QuickSlot2),
            s3 = GameSettings.KeyLabel(GameKeyAction.QuickSlot3);
        lastFooter = "클릭하여 닫기 ▶";
        Add("인벤토리", "가방 아이콘을 누르거나 <b>I</b> 키로 인벤토리를 엽니다.\n"
            + "아이템을 두 번 클릭하면 장비는 착용하고, 소모품은 사용합니다.", "InGame_Canvas/Inventory_Icon");
        Add("퀵슬롯", $"퀵슬롯에 등록한 아이템은 <b>{s1}</b> · <b>{s2}</b> · <b>{s3}</b> 키로 바로 사용합니다.\n"
            + "인벤토리에서 아이템에 마우스를 올리고 같은 숫자 키를 누르면 등록됩니다.", "InGame_Canvas/HotBar_Frame");
    }

    /// <summary>Nearest living monster whose sprite is inside the camera view (so the arrow has something to point at).</summary>
    private static MonsterFollowController PickMonster(PlayerMovement2D player, IReadOnlyList<MonsterFollowController> monsters)
    {
        var camera = Camera.main;
        if (player == null || monsters == null || camera == null) return null;
        MonsterFollowController best = null;
        float bestDistance = float.MaxValue;
        foreach (var monster in monsters)
        {
            if (monster == null || monster.CurrentHealth <= 0 || !monster.gameObject.activeInHierarchy) continue;
            var renderer = monster.GetComponentInChildren<SpriteRenderer>();
            if (renderer == null || !renderer.enabled) continue;
            Vector3 view = camera.WorldToViewportPoint(renderer.bounds.center);
            if (view.z <= 0f || view.x < .04f || view.x > .96f || view.y < .04f || view.y > .96f) continue;
            float distance = Mathf.Abs(monster.transform.position.x - player.transform.position.x);
            if (distance < bestDistance) { best = monster; bestDistance = distance; }
        }
        return best;
    }

    // Separate names on purpose: with one string argument an Add(.., string clip) overload would win over params targets.
    private void Add(string heading, string text, params string[] targets) => steps.Add(new Step { Title = heading, Body = text, Targets = targets });
    private void AddWithClip(string heading, string text, string clip) => steps.Add(new Step { Title = heading, Body = text, Clip = clip });

    // ---------- Construction ----------
    private void Build()
    {
        root = MakeCanvas("Game Start Guide");

        for (int i = 0; i < dims.Length; i++) { dims[i] = MakeImage("Dim " + i, root); dims[i].color = Dim; }
        for (int i = 0; i < frame.Length; i++) { frame[i] = MakeImage("Frame " + i, root); frame[i].color = Gold; }
        for (int i = 0; i < arrows.Length; i++) { arrows[i] = MakeArrow(); arrows[i].enabled = false; }

        var cardObject = new GameObject("Guide Card", typeof(RectTransform), typeof(CanvasGroup), typeof(SaveConfirmGraphic));
        cardObject.transform.SetParent(root, false);
        card = (RectTransform)cardObject.transform;
        card.anchorMin = card.anchorMax = card.pivot = new Vector2(.5f, .5f);
        cardGraphic = cardObject.GetComponent<SaveConfirmGraphic>();
        cardGraphic.Configure(SaveConfirmGraphic.Mode.Panel);

        clipImage = MakeImage("Hint Animation", card);
        clipImage.preserveAspect = true;
        clipRect = clipImage.rectTransform;
        clipRect.anchorMin = clipRect.anchorMax = clipRect.pivot = new Vector2(0, .5f);

        title = Label(card, 32, TextAlignmentOptions.Center, UIFontTheme.Bold); title.color = TitleColor;
        body = Label(card, 26, TextAlignmentOptions.TopLeft, UIFontTheme.Normal); body.color = BodyColor;
        body.lineSpacing = 14f; body.textWrappingMode = TextWrappingModes.Normal;
        counter = Label(card, 20, TextAlignmentOptions.Center, UIFontTheme.Normal); counter.color = HintColor;
        backLabel = Label(card, 22, TextAlignmentOptions.MidlineLeft, UIFontTheme.Normal); backLabel.color = HintColor;
        backLabel.text = "이전으로"; // plain text: no arrow glyph, so the font asset gets no new character
        footer = Label(card, 22, TextAlignmentOptions.MidlineRight, UIFontTheme.Normal); footer.color = HintColor;

        // "건너뛰기 ESC": text only, no box. It sits under the card's right corner (PlaceCard) and fades in a moment
        // after the guide opens.
        var skipObject = new GameObject("Skip", typeof(RectTransform));
        skipObject.transform.SetParent(root, false);
        skip = (RectTransform)skipObject.transform;
        skip.anchorMin = skip.anchorMax = new Vector2(.5f, .5f);
        skip.sizeDelta = new Vector2(200, 36);
        skipLabel = Label(skip, 20, TextAlignmentOptions.MidlineRight, UIFontTheme.Normal);
        skipLabel.text = "건너뛰기  ESC";
        skipLabel.alpha = 0f;
        Stretch(skipLabel.rectTransform, 0, 0, 0, 0);
    }

    private RectTransform MakeCanvas(string name)
    {
        var canvasObject = new GameObject(name, typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
        canvasObject.transform.SetParent(transform, false);
        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 31000; // over the HUD (0~50) and item notices; under the control hints (32000) and fades
        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080); // same as InGame_Canvas
        scaler.matchWidthOrHeight = 0f;
        rootGroup = canvasObject.GetComponent<CanvasGroup>();
        rootGroup.interactable = false; rootGroup.blocksRaycasts = false;
        return (RectTransform)canvasObject.transform;
    }

    // Downward pixel arrow, drawn here so no sprite asset or font glyph is needed. '#' = gold, outline added around it.
    private static readonly string[] ArrowShape =
    {
        "...#####...",
        "...#####...",
        "...#####...",
        "...#####...",
        "...#####...",
        "###########",
        ".#########.",
        "..#######..",
        "...#####...",
        "....###....",
        ".....#.....",
    };

    private Image MakeArrow()
    {
        if (arrowSprite == null)
        {
            int width = ArrowShape[0].Length + 2, height = ArrowShape.Length + 2;
            bool Filled(int x, int y) => y >= 0 && y < ArrowShape.Length && x >= 0 && x < ArrowShape[y].Length && ArrowShape[y][x] == '#';
            var outline = new Color(.10f, .05f, .03f, 1f);
            arrowTexture = new Texture2D(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int sx = x - 1, sy = y - 1; // shape coordinates, row 0 at the top
                    Color color = Color.clear;
                    if (Filled(sx, sy)) color = Gold;
                    else if (Filled(sx - 1, sy) || Filled(sx + 1, sy) || Filled(sx, sy - 1) || Filled(sx, sy + 1)) color = outline;
                    arrowTexture.SetPixel(x, height - 1 - y, color);
                }
            arrowTexture.Apply();
            arrowSprite = Sprite.Create(arrowTexture, new Rect(0, 0, width, height), new Vector2(.5f, .5f), 1f);
        }
        var image = MakeImage("Arrow", root);
        image.sprite = arrowSprite;
        image.rectTransform.sizeDelta = ArrowSize;
        return image;
    }

    private static Image MakeImage(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var image = go.GetComponent<Image>();
        image.raycastTarget = false;
        var rect = image.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        return image;
    }

    private static TMP_Text Label(Transform parent, int size, TextAlignmentOptions alignment, TMP_FontAsset font)
    {
        var go = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var label = go.GetComponent<TMP_Text>();
        UIFontTheme.Apply(label, font);
        label.fontSize = size; label.alignment = alignment; label.raycastTarget = false; label.richText = true;
        return label;
    }

    private static void Stretch(RectTransform rect, float left, float right, float top, float bottom)
    {
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.pivot = new Vector2(.5f, .5f);
        rect.offsetMin = new Vector2(left, bottom); rect.offsetMax = new Vector2(-right, -top);
    }

    // ---------- Pages ----------
    /// <summary>A page that cannot be built ends the guide (and so releases the pause and the player) instead of
    /// leaving the game stopped behind a broken card.</summary>
    private bool TryShow(int stepIndex)
    {
        try { ShowStep(stepIndex); return true; }
        catch (Exception error) { Debug.LogError("[Start Guide] 안내 화면을 만들지 못해 건너뜁니다: " + error, this); return false; }
    }

    private void ShowStep(int stepIndex)
    {
        var step = steps[stepIndex];
        stepStarted = Time.unscaledTime;
        bool last = stepIndex == steps.Count - 1;
        title.text = step.Title;
        body.text = step.Body;
        counter.text = steps.Count > 1 ? $"{stepIndex + 1} / {steps.Count}" : "";
        footer.text = last ? lastFooter : "클릭하여 계속 ▶";
        backLabel.gameObject.SetActive(stepIndex > 0);

        clip = !string.IsNullOrEmpty(step.Clip) ? ControlHintAnimation.Load(step.Clip) : null;
        clipStarted = Time.unscaledTime;
        float clipWidth = 0f;
        clipImage.enabled = clip != null;
        if (clip != null)
        {
            clipWidth = step.Clip == "MouseL" ? 190f : 200f;
            clipRect.sizeDelta = new Vector2(clipWidth, clipWidth * clip.Size.y / clip.Size.x);
            clipRect.anchoredPosition = new Vector2(34, -6);
            clipImage.sprite = clip.Frame(0);
        }
        float textLeft = clip != null ? 34 + clipWidth + 28 : 50;
        // Title sits on the line of the panel's header rules (44 below the top edge), and the rules are shortened
        // to leave room for it, so it reads as a rule on each side of the title.
        Stretch(title.rectTransform, 60, 60, 21, 0);
        title.rectTransform.anchorMin = new Vector2(0, 1); title.rectTransform.offsetMin = new Vector2(60, -67);
        cardGraphic.HeaderGap = title.GetPreferredValues(step.Title).x * .5f + 24f;

        // Height follows the text, so short and long pages both sit snugly in the panel.
        float textWidth = CardWidth - textLeft - 50;
        float bodyHeight = body.GetPreferredValues(step.Body, textWidth, 0).y;
        // The panel draws a divider 96 above its bottom edge (its button row); the hints sit in that strip, the text above it.
        float height = Mathf.Max(clip != null ? clipRect.sizeDelta.y + 210 + BodyTop - 92 : 0, BodyTop + bodyHeight + 124);
        card.sizeDelta = new Vector2(CardWidth, height);
        Stretch(body.rectTransform, textLeft, 50, BodyTop, 116);
        clipRect.anchoredPosition = new Vector2(34, 6 + (116 - BodyTop) * .5f); // centred in the area above the divider
        Stretch(footer.rectTransform, 0, 50, 0, 36);
        footer.rectTransform.anchorMin = new Vector2(.6f, 0); footer.rectTransform.anchorMax = new Vector2(1, 0);
        footer.rectTransform.offsetMax = new Vector2(-50, 76);
        // Bottom strip: back text (left, clickable) · page number (centre) · continue hint (right).
        var backRect = backLabel.rectTransform;
        backRect.anchorMin = backRect.anchorMax = backRect.pivot = new Vector2(0, 0);
        backRect.anchoredPosition = new Vector2(50, 36); backRect.sizeDelta = new Vector2(130, 40);
        var counterRect = counter.rectTransform;
        counterRect.anchorMin = counterRect.anchorMax = counterRect.pivot = new Vector2(.5f, 0);
        counterRect.anchoredPosition = new Vector2(0, 36); counterRect.sizeDelta = new Vector2(160, 40);

        Relayout();
        UpdateVisuals();
    }

    /// <summary>Finds the current page's highlight and places the card for the canvas size as it is now.</summary>
    private void Relayout()
    {
        var step = steps[index];
        hasHole = step.Monster ? TryMonsterRect(out hole) : TryTargetRect(step.Targets, out hole);
        pointing = step.Monster && hasHole;
        arrowCount = 0;
        if (pointing) arrowRects[arrowCount++] = hole;
        else if (step.Arrows)
            foreach (var path in step.Targets)
                if (arrowCount < arrows.Length && TryTargetRect(new[] { path }, out var bar)) arrowRects[arrowCount++] = bar;
        PlaceCard();
        laidOutSize = root.rect.size;
    }

    /// <summary>Union of the targets' rects and their visible text/graphics, in this canvas's units.</summary>
    private bool TryTargetRect(string[] paths, out Rect rect)
    {
        rect = default;
        bool any = false;
        Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
        foreach (var path in paths)
        {
            var target = Find(path);
            if (target == null) continue;
            if (!target.gameObject.activeInHierarchy)
            {
                // Hidden for now (the inventory icon before it is unlocked): frame the place where it will appear.
                if (target is RectTransform hidden && target.parent != null && target.parent.gameObject.activeInHierarchy)
                    Include(hidden, ref min, ref max, ref any);
                continue;
            }
            if (target is RectTransform targetRect) Include(targetRect, ref min, ref max, ref any);
            foreach (var graphic in target.GetComponentsInChildren<Graphic>(false))
            {
                if (!graphic.enabled || graphic.color.a < .05f) continue;
                if (graphic is TMP_Text text)
                {
                    if (string.IsNullOrWhiteSpace(text.text)) continue;
                    var bounds = text.textBounds;
                    IncludeScreen(text.transform.TransformPoint(bounds.min), ref min, ref max);
                    IncludeScreen(text.transform.TransformPoint(bounds.max), ref min, ref max);
                    any = true;
                }
                else Include(graphic.rectTransform, ref min, ref max, ref any);
            }
        }
        if (!any) return false;
        rect = Rect.MinMaxRect(min.x - Padding, min.y - Padding, max.x + Padding, max.y + Padding);
        return true;
    }

    private static Transform Find(string path)
    {
        int slash = path.IndexOf('/');
        var top = GameObject.Find(slash < 0 ? path : path.Substring(0, slash));
        if (top == null) return null;
        return slash < 0 ? top.transform : top.transform.Find(path.Substring(slash + 1));
    }

    private void Include(RectTransform target, ref Vector2 min, ref Vector2 max, ref bool any)
    {
        if (target.rect.width <= 0 || target.rect.height <= 0) return;
        target.GetWorldCorners(corners);
        IncludeScreen(corners[0], ref min, ref max);
        IncludeScreen(corners[2], ref min, ref max);
        any = true;
    }

    // Overlay canvases use screen pixels as world space; convert into this canvas's local units.
    private void IncludeScreen(Vector3 screen, ref Vector2 min, ref Vector2 max)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, null, out var local);
        min = Vector2.Min(min, local); max = Vector2.Max(max, local);
    }

    private void PlaceCard()
    {
        var area = root.rect;
        var size = card.sizeDelta;
        Vector2 position = new(0, 40);
        if (hasHole)
        {
            float x = hole.center.x;
            // Above the highlight: room for the skip text under the card, plus the bobbing arrow over a monster.
            float above = 80 + (pointing ? ArrowSize.y + 20 : 0);
            float y = hole.center.y > 0 ? hole.yMin - 36 - size.y * .5f : hole.yMax + above + size.y * .5f;
            position = new Vector2(x, y);
        }
        position.x = Mathf.Clamp(position.x, area.xMin + size.x * .5f + 30, area.xMax - size.x * .5f - 30);
        position.y = Mathf.Clamp(position.y, area.yMin + size.y * .5f + 110, area.yMax - size.y * .5f - 30);
        card.anchoredPosition = position;

        // Skip text always sits just under the card's right corner, on every page.
        skip.pivot = new Vector2(1, 1);
        skip.anchoredPosition = new Vector2(position.x + size.x * .5f - 16, position.y - size.y * .5f - 4);
    }

    private void UpdateVisuals()
    {
        if (root == null) return;
        var area = root.rect;
        Rect cut = hasHole ? hole : new Rect(0, 0, 0, 0);
        // Four panels around the hole: below, above, left, right.
        SetRect(dims[0], area.xMin, area.yMin, area.xMax, cut.yMin);
        SetRect(dims[1], area.xMin, cut.yMax, area.xMax, area.yMax);
        SetRect(dims[2], area.xMin, cut.yMin, cut.xMin, cut.yMax);
        SetRect(dims[3], cut.xMax, cut.yMin, area.xMax, cut.yMax);

        float breath = (Mathf.Sin((Time.unscaledTime - stepStarted) * 3.2f) + 1f) * .5f;
        var color = new Color(Gold.r, Gold.g, Gold.b, Mathf.Lerp(.45f, 1f, breath));
        const float t = 3f;
        SetRect(frame[0], cut.xMin - t, cut.yMin - t, cut.xMax + t, cut.yMin);
        SetRect(frame[1], cut.xMin - t, cut.yMax, cut.xMax + t, cut.yMax + t);
        SetRect(frame[2], cut.xMin - t, cut.yMin, cut.xMin, cut.yMax);
        SetRect(frame[3], cut.xMax, cut.yMin, cut.xMax + t, cut.yMax);
        foreach (var bar in frame) { bar.enabled = hasHole; bar.color = color; }

        footer.alpha = Mathf.Lerp(.55f, 1f, breath);
        if (clip != null) clipImage.sprite = clip.Frame(Time.unscaledTime - clipStarted);
        if (pointing && arrowCount > 0) arrowRects[0] = hole;
        for (int i = 0; i < arrows.Length; i++)
        {
            if (arrows[i] == null) continue;
            arrows[i].enabled = i < arrowCount;
            if (i < arrowCount) PlaceArrow(arrows[i].rectTransform, arrowRects[i], pointing);
        }
    }

    // ---------- Monster pointer ----------
    /// <summary>The picked monster's sprite bounds in this canvas's units.</summary>
    private bool TryMonsterRect(out Rect rect)
    {
        rect = default;
        var camera = Camera.main;
        if (target == null || targetRenderer == null || camera == null || root == null) return false;
        var bounds = targetRenderer.bounds;
        if (camera.WorldToViewportPoint(bounds.center).z <= 0f) return false;
        Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
        IncludeScreen(camera.WorldToScreenPoint(bounds.min), ref min, ref max);
        IncludeScreen(camera.WorldToScreenPoint(bounds.max), ref min, ref max);
        rect = Rect.MinMaxRect(min.x - 10, min.y - 10, max.x + 10, max.y + 10);
        return true;
    }

    /// <summary>Bobbing arrow: pointing down from above a monster, or pointing left at the right end of a HUD bar.</summary>
    private static void PlaceArrow(RectTransform arrow, Rect at, bool fromAbove)
    {
        float bob = Mathf.Abs(Mathf.Sin(Time.unscaledTime * 4f));
        if (fromAbove)
        {
            arrow.sizeDelta = ArrowSize;
            arrow.localRotation = Quaternion.identity;
            arrow.anchoredPosition = new Vector2(at.center.x, at.yMax + 8f + ArrowSize.y * .5f + bob * 16f);
        }
        else
        {
            arrow.sizeDelta = HudArrowSize;
            arrow.localRotation = Quaternion.Euler(0f, 0f, -90f); // the sprite points down; turn it to point left
            arrow.anchoredPosition = new Vector2(at.xMax + 6f + HudArrowSize.x * .5f + bob * 10f, at.center.y);
        }
    }

    private static void SetRect(Image image, float xMin, float yMin, float xMax, float yMax)
    {
        var rect = image.rectTransform;
        rect.anchoredPosition = new Vector2((xMin + xMax) * .5f, (yMin + yMax) * .5f);
        rect.sizeDelta = new Vector2(Mathf.Max(0, xMax - xMin), Mathf.Max(0, yMax - yMin));
    }
}

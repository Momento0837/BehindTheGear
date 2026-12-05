using BehindTheGear.HideOut;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Gear button in the HUD's bottom-right corner (1920x1080 units), with the HUD inventory icon moved just left of it.
/// The gear lives on its own canvas with the same scaling as InGame_Canvas, so the HUD prefab is not edited and the gear
/// also shows where that prefab is absent. Shown whenever a player is in a gameplay scene; a click opens the settings
/// window only when the pause menu could open too (no dialogue, cutscene, inventory, fade or story lock).
/// Also keeps the quick-slot number labels on the HUD in step with the assigned keys.
/// </summary>
[DefaultExecutionOrder(-550)] // Before player input, so the click that opens settings is never an attack.
public sealed class GameSettingsHudButton : MonoBehaviour
{
    private static readonly Color RestColor = new(.90f, .90f, .90f, 1f);
    private static readonly Color HoverColor = Color.white;
    // 14x14 cog in the palette and outline of the HUD's inventory icon (Inventory_Icon.png), so the two read as a pair.
    private static readonly string[] GearPixels =
    {
        ".....OOOO.....", "..OO.OLMO.OO..", ".OLMOOMCOOMCO.", ".OMCCCCCCCCCO.", "..OCCDDDDCCO..", "OOOCDOOOODCOOO", "OLMCDO..ODCCMO",
        "OMCCDO..ODCSSO", "OOOCDOOOODSOOO", "..OCSDDDDSSO..", ".OCSSSSSSSSSO.", ".OCSOOSSOOSSO.", "..OO.OSSO.OO..", ".....OOOO.....",
    };
    private static Sprite gearSprite;
    private static readonly string[] SlotLabelNames = { "Slot01_Text", "Slot02_Text", "Slot03_Text" };

    private static GameSettingsHudButton instance;

    private GameObject root;
    private Canvas canvas;
    private const int RestOrder = 6;          // above the HUD (0) and EXP gauge (5); below item notices (20) and the inventory (50)
    private const int StagedOrder = 32100;    // over cutscene video (32000) and letterbox bars; under fades
    private const int BehindDialogueOrder = 32040; // while a line is shown: still drawn, but under the dialogue box (32050)
    private RectTransform hitArea;
    private Image gear;
    private readonly TMP_Text[] slotLabels = new TMP_Text[3];
    private float nextLabelSearch;
    private readonly System.Collections.Generic.HashSet<int> shiftedIcons = new();
    private float nextIconSearch;
    // Cutscenes: the gear and the HUD inventory icon fade out together and fade back in together (never pop).
    public const float CutsceneFadeSeconds = .45f;
    private CanvasGroup gearGroup;
    private readonly System.Collections.Generic.List<CanvasGroup> iconGroups = new();
    private float cutsceneFade = 1f; // 1 = shown, 0 = hidden for a cutscene
    private float appliedIconAlpha = -1f;
    /// <summary>The gear / bag icon visibility through cutscenes (0..1, eased).</summary>
    public static float HudCutsceneAlpha => instance != null ? Mathf.SmoothStep(0f, 1f, instance.cutsceneFade) : 1f;
    /// <summary>A cutscene is on screen: the opening video or 볼트's letterboxed entrance.</summary>
    public static bool InCutscene
    {
        get
        {
            if (CutsceneVideoSequence.IsAnyVisible) return true;
            var camera = Camera.main;
            return camera != null && camera.TryGetComponent<PlayerCameraFollow2D>(out var follow) && follow.IsBossIntroductionActive;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
        SceneManager.sceneLoaded -= SceneLoaded; SceneManager.sceneLoaded += SceneLoaded;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot() => Ensure();

    private static void SceneLoaded(Scene scene, LoadSceneMode mode) => Ensure();

    private static void Ensure()
    {
        if (instance != null) return;
        var host = new GameObject("Game Settings HUD Button");
        DontDestroyOnLoad(host);
        instance = host.AddComponent<GameSettingsHudButton>();
    }

    private void Awake() => Build();
    private void OnDestroy() { if (instance == this) instance = null; }

    private void Build()
    {
        root = new GameObject("Settings Button Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.transform.SetParent(transform, false);
        canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = RestOrder;
        gearGroup = root.AddComponent<CanvasGroup>();
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080); // same as InGame_Canvas, so both icons line up
        scaler.matchWidthOrHeight = 0f;

        // Transparent box around the gear: the click area, and a UI hit that stops world clicks.
        var area = new GameObject("Settings Gear", typeof(RectTransform), typeof(Image));
        area.transform.SetParent(root.transform, false);
        hitArea = (RectTransform)area.transform;
        // Bottom-right corner, at the right edge the prefab's inventory icon used (70x75, pivot 1,0 at -40,80); the
        // icon is moved in just left of the gear (MoveInventoryIcon). Both sit a little above the bottom of the
        // screen: their lower edges (40) line up with the skill slots on the left.
        hitArea.anchorMin = hitArea.anchorMax = new Vector2(1, 0);
        hitArea.pivot = new Vector2(1, .5f);
        hitArea.anchoredPosition = new Vector2(-40, 68f);
        hitArea.sizeDelta = new Vector2(56, 56);
        area.GetComponent<Image>().color = Color.clear;

        var icon = new GameObject("Gear", typeof(RectTransform), typeof(Image));
        icon.transform.SetParent(area.transform, false);
        gear = icon.GetComponent<Image>();
        gear.sprite = GearSprite(); // 14x14 pixels at 4x, about the size of a 50x50 quick slot
        gear.raycastTarget = false;
        gear.rectTransform.sizeDelta = new Vector2(56, 56);
        gear.color = RestColor;
        root.SetActive(false);
    }

    private static Sprite GearSprite()
    {
        if (gearSprite != null) return gearSprite;
        int size = GearPixels.Length;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            { name = "HUD Settings Gear", filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                texture.SetPixel(x, size - 1 - y, GearPixels[y][x] switch
                {
                    'O' => new Color32(0x0b, 0x04, 0x00, 255),
                    'L' => new Color32(0xff, 0xd7, 0xb5, 255),
                    'M' => new Color32(0xd6, 0x96, 0x69, 255),
                    'C' => new Color32(0xac, 0x54, 0x1a, 255),
                    'D' => new Color32(0x72, 0x44, 0x26, 255),
                    'S' => new Color32(0x7c, 0x3a, 0x0f, 255),
                    _ => new Color32(0, 0, 0, 0)
                });
        texture.Apply();
        gearSprite = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * .5f, 20f);
        gearSprite.hideFlags = HideFlags.HideAndDontSave;
        return gearSprite;
    }

    private void Update()
    {
        // Shown during dialogue (drawn under the dialogue box, not hidden) but not in cutscenes (the opening video, 볼트's letterboxed entrance);
        // it is only pressable when the pause menu could open. Stays up through portal travel and scene fades, like the
        // HUD's inventory icon: the fade is drawn above it.
        // Cutscenes fade the gear and the bag icon out together and back in together, never popping.
        bool cutscene = InCutscene;
        cutsceneFade = Mathf.MoveTowards(cutsceneFade, cutscene ? 0f : 1f, Time.unscaledDeltaTime / CutsceneFadeSeconds);
        float alpha = HudCutsceneAlpha;
        bool show = GamePauseMenu.InGameplay && alpha > 0f
            && !PotionRoomScene.IsActive && !TreatmentRoomScene.IsActive && !ScareCrowTrainingScene.IsActive;
        if (root.activeSelf != show) root.SetActive(show);
        if (!Mathf.Approximately(gearGroup.alpha, alpha)) gearGroup.alpha = alpha;
        FadeInventoryIcons(alpha);
        bool staged = cutscene || DialoguePresentation.IsActive;
        int order = DialoguePresentation.IsActive ? BehindDialogueOrder : staged ? StagedOrder : RestOrder;
        if (canvas.sortingOrder != order) canvas.sortingOrder = order;
        MoveInventoryIcon();
        SyncSlotLabels();
        if (!show) return;

        var mouse = Mouse.current;
        bool hover = Application.isFocused && mouse != null
            && RectTransformUtility.RectangleContainsScreenPoint(hitArea, mouse.position.ReadValue(), null);
        bool usable = GamePauseMenu.CanOpenNow && !cutscene && alpha >= 1f;
        // Never dimmed while it cannot be pressed (portal walk-out, story locks): the dip in and out read as the icon
        // flickering. Only the hover highlight tells that a click will work.
        gear.color = hover && usable ? HoverColor : RestColor;
        gear.rectTransform.localScale = Vector3.one * (usable && hover ? 1.1f : 1f);
        if (!hover || !usable || !mouse.leftButton.wasPressedThisFrame) return;
        PlayerInputReader.SuppressPointerForCurrentFrame();
        GameSoundService.PlayMenuButton();
        GameSettingsMenu.Open();
    }

    /// <summary>Shifts the HUD inventory icon (InGame_Canvas/Inventory_Icon, prefab: bottom-right corner, pivot 1,0 at
    /// -40,80) left so the gear can take the corner: gear width 56 plus a 32 gap. Height and anchors stay as in the
    /// prefab. Done at runtime so the prefab is not edited; its "I" caption moves with it. Every HUD instance, once:
    /// a continued game's player rig brings its own InGame_Canvas and the field scene has one too (named "InGame_Canvas"
    /// or "//InGame_Canvas"); shifting only one of them split the two exactly overlapping icons apart.</summary>
    private void MoveInventoryIcon()
    {
        if (Time.unscaledTime < nextIconSearch) return;
        nextIconSearch = Time.unscaledTime + .25f;
        foreach (var hud in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!hud.isRootCanvas || hud.name.TrimStart('/') != InGameHudLookup.Name || !shiftedIcons.Add(hud.GetInstanceID())) continue;
            // transform.Find also reaches the icon while it is hidden (before the inventory is unlocked).
            if (hud.transform.Find("Inventory_Icon") is RectTransform rect)
            {
                ShiftIcon(rect);
                var group = rect.GetComponent<CanvasGroup>();
                if (group == null) group = rect.gameObject.AddComponent<CanvasGroup>();
                iconGroups.Add(group);
                appliedIconAlpha = -1f; // a new icon: apply the current alpha to it now
            }
        }
    }

    // The bag icon follows the gear through cutscenes. Its own show/hide (inventory not yet unlocked, the opening
    // video switching the HUD off) is untouched: only the alpha is set, and clicks are refused while it is fading.
    private void FadeInventoryIcons(float alpha)
    {
        if (Mathf.Approximately(appliedIconAlpha, alpha)) return;
        appliedIconAlpha = alpha;
        for (int i = iconGroups.Count - 1; i >= 0; i--)
        {
            var group = iconGroups[i];
            if (group == null) { iconGroups.RemoveAt(i); continue; }
            group.alpha = alpha;
            group.interactable = group.blocksRaycasts = alpha >= 1f;
        }
    }

    private static void ShiftIcon(RectTransform rect)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(1, 0);
        rect.pivot = new Vector2(1, 0);
        rect.anchoredPosition = new Vector2(-128, 48); // gear spans -96..-40 from the right edge; 32 between the two.
        // Lowered with the gear (prefab: 80) and shrunk to the gear's size (70x75 -> about 52x56). It stands 8 above
        // the gear's lower edge (40) and its "I" caption is pulled 4 closer, so the caption clears the EXP gauge at
        // the bottom of the screen; at full size and 40 the caption was cut off.
        rect.localScale = new Vector3(.75f, .75f, 1f);
        if (rect.Find("Icon_Text") is RectTransform caption) caption.anchoredPosition = new Vector2(0, -66); // prefab: -70
    }

    /// <summary>HUD quick-slot captions (prefab text "1" "2" "3") follow the assigned keys. Nothing is written while
    /// the keys are the defaults and the text already matches.</summary>
    private void SyncSlotLabels()
    {
        bool search = Time.unscaledTime >= nextLabelSearch;
        if (search) nextLabelSearch = Time.unscaledTime + 1f;
        for (int i = 0; i < slotLabels.Length; i++)
        {
            if (slotLabels[i] == null)
            {
                if (!search) continue;
                var found = GameObject.Find(SlotLabelNames[i]);
                slotLabels[i] = found != null ? found.GetComponent<TMP_Text>() : null;
                if (slotLabels[i] == null) continue;
            }
            string label = GameSettings.KeyLabel(GameKeyAction.QuickSlot1 + i);
            if (slotLabels[i].text != label) slotLabels[i].text = label;
        }
    }
}

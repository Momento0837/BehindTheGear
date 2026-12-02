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
    private static readonly Color BlockedColor = new(.60f, .58f, .56f, .55f);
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
    private const int StagedOrder = 32100;    // over cutscene video (32000), letterbox bars and dialogue (32050); under fades
    private RectTransform hitArea;
    private Image gear;
    private readonly TMP_Text[] slotLabels = new TMP_Text[3];
    private float nextLabelSearch;
    private RectTransform inventoryIcon;
    private float nextIconSearch;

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
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080); // same as InGame_Canvas, so both icons line up
        scaler.matchWidthOrHeight = 0f;

        // Transparent box around the gear: the click area, and a UI hit that stops world clicks.
        var area = new GameObject("Settings Gear", typeof(RectTransform), typeof(Image));
        area.transform.SetParent(root.transform, false);
        hitArea = (RectTransform)area.transform;
        // Bottom-right corner, at the right edge the prefab's inventory icon used (70x75, pivot 1,0 at -40,80); the
        // icon is moved in just left of the gear (MoveInventoryIcon). The gear sits lower than the icon, a little
        // above the bottom of the screen: its lower edge (40) lines up with the skill slots on the left.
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
        // Also shown during cutscenes and dialogue (drawn above them); it is only pressable when the pause menu could open.
        bool show = GamePauseMenu.InGameplay && !SceneFadeTransition.IsRunning
            && !BedRoomScene.IsActive && !TreatmentRoomScene.IsActive && !ScareCrowTrainingScene.IsActive;
        if (root.activeSelf != show) root.SetActive(show);
        bool staged = CutsceneVideoSequence.IsAnyVisible || DialoguePresentation.IsActive || ForestVoltEncounter.Running;
        int order = staged ? StagedOrder : RestOrder;
        if (canvas.sortingOrder != order) canvas.sortingOrder = order;
        MoveInventoryIcon();
        SyncSlotLabels();
        if (!show) return;

        var mouse = Mouse.current;
        bool hover = Application.isFocused && mouse != null
            && RectTransformUtility.RectangleContainsScreenPoint(hitArea, mouse.position.ReadValue(), null);
        bool usable = GamePauseMenu.CanOpenNow;
        // Shown at full colour while the start guide points at it, though it cannot be pressed then.
        gear.color = !usable && !GameStartGuide.IsShowing ? BlockedColor : hover && usable ? HoverColor : RestColor;
        gear.rectTransform.localScale = Vector3.one * (usable && hover ? 1.1f : 1f);
        if (!hover || !usable || !mouse.leftButton.wasPressedThisFrame) return;
        PlayerInputReader.SuppressPointerForCurrentFrame();
        GameSoundService.PlayMenuButton();
        GameSettingsMenu.Open();
    }

    /// <summary>Shifts the HUD inventory icon (InGame_Canvas/Inventory_Icon, prefab: bottom-right corner, pivot 1,0 at
    /// -40,80) left so the gear can take the corner: gear width 56 plus a 32 gap. Height and anchors stay as in the
    /// prefab. Done at runtime so the prefab is not edited; its "I" caption moves with it. Each HUD instance once.</summary>
    private void MoveInventoryIcon()
    {
        if (inventoryIcon != null || Time.unscaledTime < nextIconSearch) return;
        nextIconSearch = Time.unscaledTime + .1f;
        var hud = GameObject.Find("InGame_Canvas");
        // transform.Find also reaches the icon while it is hidden (before the inventory is unlocked).
        var found = hud != null ? hud.transform.Find("Inventory_Icon") : null;
        if (found == null || !(found is RectTransform rect)) return;
        rect.anchorMin = rect.anchorMax = new Vector2(1, 0);
        rect.pivot = new Vector2(1, 0);
        rect.anchoredPosition = new Vector2(-128, 80); // gear spans -96..-40 from the right edge; 32 between the two
        inventoryIcon = rect;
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

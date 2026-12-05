using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 설정 window: 소리 · 화면 · 조작 · 게임플레이. Opened by the HUD gear (GameSettingsHudButton) and by the pause
/// menu's 설정 button; both show this same window. Built at runtime like the pause and save menus (no scene or
/// prefab changes), with their panel (SaveConfirmGraphic), plate buttons (SaveSlotButtonStyle) and font (UIFontTheme).
/// Values live in GameSettings; this class only draws and edits them.
/// </summary>
[DefaultExecutionOrder(-600)] // Before the pause menu and player input, so a consumed ESC never reaches them.
public sealed class GameSettingsMenu : MonoBehaviour
{
    private const float PanelWidth = 1000f, PanelHeight = 700f;
    private const float RowTop = -178f, RowStep = 58f, RowHeight = 48f;
    private const float LabelX = -215f, LabelWidth = 430f, ControlX = 235f, ControlWidth = 400f;
    private static readonly string[] TabNames = { "소리", "화면", "조작", "게임플레이" };
    private static readonly string[] OnOff = { "끄기", "켜기" };
    private static readonly Color TextColor = new(.86f, .80f, .70f);
    private static readonly Color DimTextColor = new(.62f, .56f, .48f);
    private static readonly Color WarnTextColor = new(1f, .72f, .52f);

    private static GameSettingsMenu instance;
    private static int escapeFrame = -1;

    private bool open;
    private int tab;
    private IDisposable pauseLease;
    private PlayerMovement2D player;
    private PlayerControlLock heldLock;
    private EventSystem ownEventSystem;
    private GameObject lastSelection, selectionBeforeOpen;

    private Canvas canvas;
    private SaveConfirmGraphic panelGraphic;
    private TMP_Text note;
    private string message;
    private float nextRefresh;
    private readonly Button[] tabButtons = new Button[TabNames.Length];
    private readonly GameObject[] pages = new GameObject[TabNames.Length];
    private readonly string[] tabNotes = new string[TabNames.Length];
    private readonly List<Action> refreshers = new();
    private GameObject dropdown;
    private RectTransform dropdownMask, openArrow;
    private SaveSlotButtonStyle openAnchorStyle;
    private float dropdownHeight, dropdownOpenedAt, dropdownClosedAt, closeFromHeight;
    private bool dropdownClosing;
    private static Sprite arrowSprite;
    private GameKeyAction? listening;
    private int listenStartFrame;

    public static bool IsOpen => instance != null && instance.open;
    /// <summary>ESC closed this window (or a list / key prompt inside it) this frame; the pause menu must ignore it.</summary>
    public static bool EscapeHandledThisFrame => escapeFrame == Time.frameCount;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null; escapeFrame = -1;
        SceneManager.sceneLoaded -= SceneLoaded; SceneManager.sceneLoaded += SceneLoaded;
    }

    private static void SceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Single && instance != null && instance.open) instance.Close(); // never carried into a new scene
    }

    public static void Open()
    {
        if (instance == null)
        {
            var host = new GameObject("Game Settings Menu");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<GameSettingsMenu>();
        }
        instance.Show();
    }

    private void OnDisable() => Close();
    private void OnDestroy() { if (instance == this) instance = null; }

    // ---------- Open / close ----------
    private void Show()
    {
        if (open) return;
        BuildUi();
        EnsureEventSystem();
        selectionBeforeOpen = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        open = true;
        // The main menu also opens this window; only gameplay is paused.
        if (GamePauseMenu.InGameplay) pauseLease = GameplayTimePause.Acquire();
        player = FindFirstObjectByType<PlayerMovement2D>();
        heldLock = player != null && player.TryGetComponent(out PlayerControlLock controlLock) ? controlLock : null;
        if (heldLock != null) heldLock.Acquire();
        canvas.gameObject.SetActive(true);
        panelGraphic.PlayIntro();
        message = null;
        ShowTab(tab);
    }

    private void Close()
    {
        if (!open) return;
        open = false;
        listening = null;
        CloseDropdown(false);
        GameSettings.Save();
        pauseLease?.Dispose(); pauseLease = null;
        if (heldLock != null) heldLock.Release();
        heldLock = null;
        if (canvas != null) canvas.gameObject.SetActive(false);
        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(selectionBeforeOpen != null && selectionBeforeOpen.activeInHierarchy ? selectionBeforeOpen : null);
        lastSelection = selectionBeforeOpen = null;
        if (ownEventSystem != null) { Destroy(ownEventSystem.gameObject); ownEventSystem = null; }
    }

    // ---------- Per-frame ----------
    private void Update()
    {
        if (!open) return;
        UnfoldDropdown();
        if (player != null && player.TryGetComponent(out PlayerInputReader reader)) reader.SuppressGameplayForCurrentFrame();
        var keyboard = Keyboard.current;
        if (listening.HasValue) { UpdateListening(keyboard); return; }
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
        {
            escapeFrame = Time.frameCount;
            if (dropdown != null && !dropdownClosing) CloseDropdown(); else Close();
            return;
        }
        if (Time.unscaledTime >= nextRefresh) RefreshAll(); // e.g. the window was dragged to another size
        KeepFocus();
    }

    private void UpdateListening(Keyboard keyboard)
    {
        if (keyboard == null || Time.frameCount == listenStartFrame) return; // the press that opened the prompt
        if (keyboard.escapeKey.wasPressedThisFrame)
        {
            escapeFrame = Time.frameCount;
            StopListening("키 변경을 취소했습니다.");
            return;
        }
        foreach (var control in keyboard.allKeys)
        {
            if (control == null || !control.wasPressedThisFrame) continue;
            Key key = control.keyCode;
            StopListening(GameSettings.TryRebind(listening.Value, key) ? null
                : "그 키는 지정할 수 없습니다. 영문자와 숫자 키만 쓸 수 있고, W A S D F I K 는 고정입니다.");
            return;
        }
        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame) StopListening("키 변경을 취소했습니다.");
    }

    private void StartListening(GameKeyAction action)
    {
        if (listening.HasValue) return;
        listening = action; listenStartFrame = Time.frameCount;
        message = "바꿀 키를 누르세요. (ESC: 취소)";
        RefreshAll();
    }

    private void StopListening(string result)
    {
        listening = null;
        message = result;
        RefreshAll();
    }

    private void KeepFocus()
    {
        if (EventSystem.current == null || canvas == null) return;
        var selected = EventSystem.current.currentSelectedGameObject;
        if (selected != null && selected.activeInHierarchy && selected.transform.IsChildOf(canvas.transform)) { lastSelection = selected; return; }
        var target = lastSelection != null && lastSelection.activeInHierarchy ? lastSelection : tabButtons[tab].gameObject;
        EventSystem.current.SetSelectedGameObject(target);
    }

    private void EnsureEventSystem()
    {
        if (EventSystem.current != null || FindFirstObjectByType<EventSystem>() != null) return;
        // Only while open, and as a child of this host, so scenes that bring their own never see two.
        var events = new GameObject("Settings EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
        events.transform.SetParent(transform, false);
        events.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
        ownEventSystem = events.GetComponent<EventSystem>();
    }

    // ---------- Tabs ----------
    private void ShowTab(int index)
    {
        tab = index;
        listening = null;
        CloseDropdown(false);
        for (int i = 0; i < pages.Length; i++)
        {
            pages[i].SetActive(i == index);
            tabButtons[i].GetComponent<SaveSlotButtonStyle>().SetPrimary(i == index);
        }
        lastSelection = tabButtons[index].gameObject;
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(lastSelection);
        RefreshAll();
    }

    private void SelectTab(int index) { message = null; ShowTab(index); }

    private void ResetCurrentTab()
    {
        listening = null;
        switch (tab)
        {
            case 0: GameSettings.ResetAudio(); break;
            case 1: GameSettings.ResetDisplay(); break;
            case 2: GameSettings.ResetControls(); break;
            default: GameSettings.ResetGameplay(); break;
        }
        message = TabNames[tab] + " 설정을 기본값으로 되돌렸습니다.";
        RefreshAll();
    }

    private void RefreshAll()
    {
        nextRefresh = Time.unscaledTime + .5f;
        foreach (var refresh in refreshers) refresh();
        if (note == null) return;
        bool custom = !string.IsNullOrEmpty(message);
        note.text = custom ? message : tabNotes[tab];
        note.color = custom ? WarnTextColor : DimTextColor;
    }

    // ---------- Construction ----------
    private void BuildUi()
    {
        if (canvas != null) return;
        var root = new GameObject("Settings Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.transform.SetParent(transform, false);
        canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 5100; // above the pause menu (5000); the game cursor stays on top
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600, 900);
        scaler.matchWidthOrHeight = .5f;

        var dim = new GameObject("Dim", typeof(RectTransform), typeof(Image));
        dim.transform.SetParent(root.transform, false);
        Stretch((RectTransform)dim.transform);
        dim.GetComponent<Image>().color = new Color(.022f, .012f, .009f, .78f); // also blocks clicks to the world

        var panel = new GameObject("Settings Panel", typeof(RectTransform), typeof(CanvasGroup), typeof(SaveConfirmGraphic));
        panel.transform.SetParent(root.transform, false);
        var rect = (RectTransform)panel.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.sizeDelta = new Vector2(PanelWidth, PanelHeight);
        panelGraphic = panel.GetComponent<SaveConfirmGraphic>();
        panelGraphic.Configure(SaveConfirmGraphic.Mode.Panel);

        var title = Label(panel.transform, "설정", 30, TextAlignmentOptions.Center);
        Place(title.rectTransform, 0, -42, 540, 46);
        title.color = new Color(.93f, .86f, .74f);

        for (int i = 0; i < TabNames.Length; i++)
        {
            int index = i;
            tabButtons[i] = Plate(panel.transform, TabNames[i], -330 + i * 220, -104, 205, 52, () => SelectTab(index), 23, 14f);
            pages[i] = new GameObject(TabNames[i] + " Page", typeof(RectTransform));
            pages[i].transform.SetParent(panel.transform, false);
            Stretch((RectTransform)pages[i].transform);
        }

        BuildSoundPage(pages[0].transform);
        BuildDisplayPage(pages[1].transform);
        BuildControlsPage(pages[2].transform);
        BuildGameplayPage(pages[3].transform);

        note = Label(panel.transform, "", 17, TextAlignmentOptions.Center);
        Place(note.rectTransform, 0, -534, 880, 50);
        note.textWrappingMode = TextWrappingModes.Normal;

        Plate(panel.transform, "기본값으로", -150, -608, 260, 58, ResetCurrentTab, 23, 26f);
        Plate(panel.transform, "닫기", 150, -608, 260, 58, Close, 23, 26f).GetComponent<SaveSlotButtonStyle>().SetPrimary(true);

        root.SetActive(false);
    }

    private void BuildSoundPage(Transform page)
    {
        SliderRow(page, 0, "전체 음량", () => GameSettings.MasterVolume, GameSettings.SetMasterVolume);
        SliderRow(page, 1, "배경음", () => GameSettings.MusicVolume, GameSettings.SetMusicVolume);
        SliderRow(page, 2, "효과음", () => GameSettings.SfxVolume, GameSettings.SetSfxVolume);
        SliderRow(page, 3, "환경음", () => GameSettings.AmbienceVolume, GameSettings.SetAmbienceVolume);
        tabNotes[0] = "";
    }

    private void BuildDisplayPage(Transform page)
    {
        var sizes = new string[GameSettings.Resolutions.Length];
        for (int i = 0; i < sizes.Length; i++) sizes[i] = GameSettings.Resolutions[i].x + " x " + GameSettings.Resolutions[i].y;
        ChoiceRow(page, 0, "해상도", sizes, () => GameSettings.ResolutionIndex, GameSettings.SetResolutionIndex,
            GameSettings.IsResolutionAvailable, " (모니터 미지원)",
            () => GameSettings.WindowMatchesResolution ? null : $"사용자 지정 ({Screen.width} x {Screen.height})");
        ChoiceRow(page, 1, "화면 모드", new[] { "창 모드", "전체화면" },
            () => GameSettings.Fullscreen ? 1 : 0, value => GameSettings.SetFullscreen(value == 1));
        ChoiceRow(page, 2, "수직동기화", OnOff, () => GameSettings.VSync ? 1 : 0, value => GameSettings.SetVSync(value == 1));
        var limits = new string[GameSettings.FrameLimits.Length];
        for (int i = 0; i < limits.Length; i++) limits[i] = GameSettings.FrameLimits[i] > 0 ? GameSettings.FrameLimits[i] + " FPS" : "제한 없음";
        ChoiceRow(page, 3, "프레임 제한", limits, () => GameSettings.FrameLimitIndex, GameSettings.SetFrameLimitIndex);
        tabNotes[1] = GameSettings.DisplayApplies
            ? "창 크기는 자유롭게 조절할 수 있으며 전체화면은 16:9로 표시됩니다. 수직동기화를 켜면 프레임 제한은 적용되지 않습니다."
            : "";
    }

    private void BuildControlsPage(Transform page)
    {
        KeyRow(page, 0, "스킬 1", GameKeyAction.SkillOne);
        KeyRow(page, 1, "스킬 2", GameKeyAction.SkillTwo);
        KeyRow(page, 2, "퀵슬롯 1", GameKeyAction.QuickSlot1);
        KeyRow(page, 3, "퀵슬롯 2", GameKeyAction.QuickSlot2);
        KeyRow(page, 4, "퀵슬롯 3", GameKeyAction.QuickSlot3);
        ChoiceRow(page, 5, "걷기 (Ctrl)", new[] { "누르고 있기", "한 번 눌러 전환" },
            () => GameSettings.WalkToggle ? 1 : 0, value => GameSettings.SetWalkToggle(value == 1));
        tabNotes[2] = "";
    }

    private void BuildGameplayPage(Transform page)
    {
        ChoiceRow(page, 0, "대사 속도", new[] { "느림", "보통", "빠름" }, () => GameSettings.DialogueSpeed, GameSettings.SetDialogueSpeed);
        ChoiceRow(page, 1, "피해 숫자 표시", OnOff, () => GameSettings.ShowDamageNumbers ? 1 : 0, value => GameSettings.SetShowDamageNumbers(value == 1));
        ChoiceRow(page, 2, "몬스터 체력바 표시", OnOff, () => GameSettings.ShowMonsterHealthBars ? 1 : 0, value => GameSettings.SetShowMonsterHealthBars(value == 1));
        ChoiceRow(page, 3, "피격 · 저체력 화면 효과", OnOff, () => GameSettings.ScreenEffects ? 1 : 0, value => GameSettings.SetScreenEffects(value == 1));
        ChoiceRow(page, 4, "마우스 커서", new[] { "기본 커서", "게임 커서" }, () => GameSettings.UseGameCursor ? 1 : 0, value => GameSettings.SetUseGameCursor(value == 1));
        tabNotes[3] = "";
    }

    // ---------- Rows ----------
    private static void RowLabel(Transform page, int row, string text)
    {
        var label = Label(page, text, 22, TextAlignmentOptions.Left);
        Place(label.rectTransform, LabelX, RowTop - row * RowStep, LabelWidth, RowHeight);
        label.color = TextColor;
    }

    private void SliderRow(Transform page, int row, string text, Func<float> get, Action<float> set)
    {
        const int Steps = 20; // 5% per step
        float top = RowTop - row * RowStep;
        RowLabel(page, row, text);

        var go = new GameObject(text + " Slider", typeof(RectTransform), typeof(Slider));
        go.transform.SetParent(page, false);
        Place((RectTransform)go.transform, ControlX - 45, top, ControlWidth - 90, RowHeight);

        var track = Box("Track", go.transform, new Color(.07f, .055f, .05f));
        track.anchorMin = new Vector2(0, .5f); track.anchorMax = new Vector2(1, .5f);
        track.offsetMin = new Vector2(0, -5); track.offsetMax = new Vector2(0, 5);

        var fillArea = new GameObject("Fill Area", typeof(RectTransform)).GetComponent<RectTransform>();
        fillArea.SetParent(go.transform, false);
        fillArea.anchorMin = new Vector2(0, .5f); fillArea.anchorMax = new Vector2(1, .5f);
        fillArea.offsetMin = new Vector2(0, -5); fillArea.offsetMax = new Vector2(0, 5);
        var fill = Box("Fill", fillArea, new Color(.72f, .50f, .24f));
        fill.anchorMin = Vector2.zero; fill.anchorMax = new Vector2(0, 1);
        fill.offsetMin = fill.offsetMax = Vector2.zero;

        var handleArea = new GameObject("Handle Slide Area", typeof(RectTransform)).GetComponent<RectTransform>();
        handleArea.SetParent(go.transform, false);
        handleArea.anchorMin = Vector2.zero; handleArea.anchorMax = Vector2.one;
        handleArea.offsetMin = new Vector2(9, 0); handleArea.offsetMax = new Vector2(-9, 0);
        var handle = Box("Handle", handleArea, new Color(.93f, .78f, .52f));
        handle.anchorMin = Vector2.zero; handle.anchorMax = new Vector2(0, 1); // the slider drives the X anchors
        handle.sizeDelta = new Vector2(18, -14);
        handle.GetComponent<Image>().raycastTarget = true;

        var slider = go.GetComponent<Slider>();
        slider.fillRect = fill; slider.handleRect = handle;
        slider.targetGraphic = handle.GetComponent<Image>();
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = 0; slider.maxValue = Steps; slider.wholeNumbers = true;
        var colors = slider.colors;
        colors.normalColor = new Color(.82f, .82f, .82f); colors.highlightedColor = Color.white;
        colors.selectedColor = Color.white; colors.pressedColor = new Color(.75f, .75f, .75f);
        slider.colors = colors;

        var value = Label(page, "", 20, TextAlignmentOptions.Right);
        Place(value.rectTransform, ControlX + ControlWidth * .5f - 40, top, 80, RowHeight);
        value.color = TextColor;

        slider.onValueChanged.AddListener(steps => { set(steps / Steps); value.text = Mathf.RoundToInt(steps * 100f / Steps) + "%"; });
        refreshers.Add(() =>
        {
            float steps = Mathf.Round(get() * Steps);
            slider.SetValueWithoutNotify(steps);
            value.text = Mathf.RoundToInt(steps * 100f / Steps) + "%";
        });
    }

    /// <summary>Two options flip on click; more open a list under the button. <paramref name="overrideText"/>
    /// may replace the shown value (a window dragged to a size that is not in the list).</summary>
    private void ChoiceRow(Transform page, int row, string text, string[] options, Func<int> get, Action<int> set,
        Func<int, bool> available = null, string unavailableSuffix = "", Func<string> overrideText = null)
    {
        RowLabel(page, row, text);
        Button button = null;
        RectTransform arrow = null;
        button = Plate(page, "", ControlX, RowTop - row * RowStep, ControlWidth, RowHeight, () =>
        {
            message = null;
            if (options.Length <= 2) { set((get() + 1) % options.Length); RefreshAll(); }
            else OpenDropdown((RectTransform)button.transform, arrow, options, get(), set, available, unavailableSuffix);
        }, 21, 12f);
        var label = button.GetComponentInChildren<TMP_Text>();
        if (options.Length > 2) arrow = DownArrow(button.transform); // a list opens below: show which way
        refreshers.Add(() =>
        {
            string custom = overrideText?.Invoke();
            label.text = !string.IsNullOrEmpty(custom) ? custom : options[Mathf.Clamp(get(), 0, options.Length - 1)];
        });
    }

    private void KeyRow(Transform page, int row, string text, GameKeyAction action)
    {
        RowLabel(page, row, text);
        var button = Plate(page, "", ControlX, RowTop - row * RowStep, ControlWidth, RowHeight, () => StartListening(action), 21, 12f);
        var label = button.GetComponentInChildren<TMP_Text>();
        refreshers.Add(() => label.text = listening == action ? "키 입력 대기 중" : GameSettings.KeyLabel(action));
    }

    // ---------- Option list ----------
    private void OpenDropdown(RectTransform anchor, RectTransform arrow, string[] options, int current, Action<int> set,
        Func<int, bool> available, string unavailableSuffix)
    {
        CloseDropdown(false);
        dropdown = new GameObject("Option List", typeof(RectTransform), typeof(Image), typeof(Button));
        dropdown.transform.SetParent(canvas.transform, false);
        Stretch((RectTransform)dropdown.transform);
        dropdown.GetComponent<Image>().color = Color.clear; // catches outside clicks; no dimming, so the button stays joined to its list
        var blocker = dropdown.GetComponent<Button>();
        blocker.transition = Selectable.Transition.None;
        blocker.navigation = new Navigation { mode = Navigation.Mode.None };
        blocker.onClick.AddListener(() => CloseDropdown()); // a click outside the list closes it

        // The list hangs from the button's bottom edge (2 units over its rim) and unfolds downwards in a mask.
        const float ItemHeight = 46f, Gap = 4f, Padding = 8f, Rim = 2f;
        float width = anchor.rect.width;
        dropdownHeight = options.Length * (ItemHeight + Gap) - Gap + Padding * 2;
        dropdownMask = Box("Unfold", dropdown.transform, Color.clear);
        dropdownMask.gameObject.AddComponent<RectMask2D>();
        dropdownMask.anchorMin = dropdownMask.anchorMax = new Vector2(.5f, .5f);
        dropdownMask.pivot = new Vector2(.5f, 1f);
        dropdownMask.sizeDelta = new Vector2(width, 0f);
        dropdownMask.position = anchor.TransformPoint(new Vector3(anchor.rect.center.x, anchor.rect.yMin + Rim, 0f));
        dropdownOpenedAt = Time.unscaledTime;

        var rim = Box("Rim", dropdownMask, new Color(.65f, .49f, .28f)); // the open button's rim colour, down the sides and bottom
        rim.anchorMin = rim.anchorMax = rim.pivot = new Vector2(.5f, 1f);
        rim.sizeDelta = new Vector2(width, dropdownHeight);
        var list = Box("List", rim, new Color(.05f, .04f, .035f, .98f));
        list.GetComponent<Image>().raycastTarget = true;
        list.anchorMin = list.anchorMax = list.pivot = new Vector2(.5f, 1f);
        list.sizeDelta = new Vector2(width - Rim * 2, dropdownHeight - Rim); // open at the top, where it meets the button

        openArrow = arrow;
        if (openArrow != null) openArrow.localScale = new Vector3(1f, -1f, 1f); // points up while open
        openAnchorStyle = anchor.GetComponent<SaveSlotButtonStyle>();
        if (openAnchorStyle != null) openAnchorStyle.SetPrimary(true);

        GameObject first = null;
        for (int i = 0; i < options.Length; i++)
        {
            int index = i;
            bool usable = available == null || available(i);
            var item = Plate(list, usable ? options[i] : options[i] + unavailableSuffix, 0,
                -(Padding + i * (ItemHeight + Gap)), width - Rim * 2 - Padding * 2, ItemHeight,
                () => { set(index); CloseDropdown(); RefreshAll(); }, 20, 10f);
            item.interactable = usable;
            item.GetComponent<SaveSlotButtonStyle>().SetPrimary(i == current);
            if (i == current || (first == null && usable)) first = item.gameObject;
        }
        if (EventSystem.current != null && first != null) EventSystem.current.SetSelectedGameObject(first);
        lastSelection = first;
    }

    /// <summary>Closes the option list. Animated, it rolls back up into its button (choosing an item, a click
    /// outside, ESC); otherwise it goes at once (window closed, tab changed, another list opened).</summary>
    private void CloseDropdown(bool animate = true)
    {
        if (dropdown == null) return;
        if (!dropdownClosing)
        {
            if (openArrow != null) openArrow.localScale = Vector3.one;
            if (openAnchorStyle != null)
            {
                openAnchorStyle.SetPrimary(false);
                lastSelection = openAnchorStyle.gameObject; // focus goes back to the button that opened the list
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(lastSelection);
            }
            else lastSelection = null;
            openArrow = null;
            openAnchorStyle = null;
        }
        if (animate && dropdownMask != null)
        {
            if (dropdownClosing) return;
            dropdownClosing = true;
            dropdownClosedAt = Time.unscaledTime;
            closeFromHeight = dropdownMask.sizeDelta.y;
            var group = dropdownMask.gameObject.AddComponent<CanvasGroup>();
            group.interactable = false; // the items can no longer be chosen while rolling up
            return;
        }
        Destroy(dropdown);
        dropdown = null;
        dropdownMask = null;
        dropdownClosing = false;
    }

    /// <summary>Grows the list's mask from the button down to full height over a short ease-out, and when closing
    /// shrinks it back up into the button (ease-in), then removes the list.</summary>
    private void UnfoldDropdown()
    {
        if (dropdownMask == null) return;
        if (dropdownClosing)
        {
            float c = Mathf.Clamp01((Time.unscaledTime - dropdownClosedAt) / .12f);
            if (c >= 1f) { CloseDropdown(false); return; }
            dropdownMask.sizeDelta = new Vector2(dropdownMask.sizeDelta.x, closeFromHeight * (1f - c * c));
            return;
        }
        float t = Mathf.Clamp01((Time.unscaledTime - dropdownOpenedAt) / .14f);
        float eased = 1f - (1f - t) * (1f - t) * (1f - t);
        dropdownMask.sizeDelta = new Vector2(dropdownMask.sizeDelta.x, dropdownHeight * eased);
    }

    /// <summary>Small pixel triangle at the right end of a choice button that opens a list.</summary>
    private static RectTransform DownArrow(Transform button)
    {
        var image = new GameObject("Arrow", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.transform.SetParent(button, false);
        image.sprite = ArrowSprite();
        image.raycastTarget = false;
        image.color = new Color(.87f, .80f, .68f); // the plate label colour
        var rect = image.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(1f, .5f);
        rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = new Vector2(-26f, 0f);
        rect.sizeDelta = new Vector2(21f, 12f); // 7x4 pixels at 3x
        return rect;
    }

    private static Sprite ArrowSprite()
    {
        if (arrowSprite != null) return arrowSprite;
        string[] rows = { "XXXXXXX", ".XXXXX.", "..XXX..", "...X..." };
        var texture = new Texture2D(7, 4, TextureFormat.RGBA32, false)
            { name = "Settings Dropdown Arrow", filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
        for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < 7; x++)
                texture.SetPixel(x, rows.Length - 1 - y, rows[y][x] == 'X' ? Color.white : Color.clear);
        texture.Apply();
        arrowSprite = Sprite.Create(texture, new Rect(0, 0, 7, 4), Vector2.one * .5f, 20f);
        arrowSprite.hideFlags = HideFlags.HideAndDontSave;
        return arrowSprite;
    }

    // ---------- Shared pieces ----------
    private static TMP_Text Label(Transform parent, string value, int size, TextAlignmentOptions alignment)
    {
        var go = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var label = go.GetComponent<TMP_Text>();
        UIFontTheme.Apply(label, UIFontTheme.Normal);
        label.text = value; label.fontSize = size; label.alignment = alignment;
        label.raycastTarget = false; label.richText = true;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        Stretch(label.rectTransform);
        return label;
    }

    /// <summary>Copper plate button, the same style as the save and pause menus (SaveSlotButtonStyle).</summary>
    private static Button Plate(Transform parent, string text, float x, float top, float width, float height,
        UnityEngine.Events.UnityAction action, int fontSize, float cornerRadius)
    {
        var go = new GameObject(string.IsNullOrEmpty(text) ? "Value Button" : text, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        Place((RectTransform)go.transform, x, top, width, height);
        var label = Label(go.transform, text, fontSize, TextAlignmentOptions.Center);
        var button = go.GetComponent<Button>();
        button.onClick.AddListener(action);
        var style = go.AddComponent<SaveSlotButtonStyle>();
        style.Configure(label, null, null, false);
        style.SetCornerRadius(cornerRadius);
        MenuButtonSound.Attach(button);
        return button;
    }

    private static RectTransform Box(string name, Transform parent, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image)); // an Image without a sprite is a plain box
        go.transform.SetParent(parent, false);
        var image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image.rectTransform;
    }

    private static void Place(RectTransform rect, float x, float top, float width, float height)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1); rect.pivot = new Vector2(.5f, 1);
        rect.anchoredPosition = new Vector2(x, top); rect.sizeDelta = new Vector2(width, height);
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
    }
}

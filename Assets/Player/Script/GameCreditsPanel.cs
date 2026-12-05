using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// 라이선스 button at the bottom-right of the entry scene (main menu and save menu) and the panel it opens:
/// 제작진 · 사용 에셋 · 라이선스 · 저작권. Built at runtime; the scene and menu prefabs are not edited.
/// The text below is the only place to fill in. Sources and licences are written only once confirmed
/// (see Sections) — nothing here is guessed.
/// </summary>
public sealed class GameCreditsPanel : MonoBehaviour
{
    private const string MenuSceneName = "ControlSchemeSelect";

    // { heading, body }. Only confirmed facts: asset names are the ones in the project folders, and a licence is
    // named only where its text ships with the project. Add sources and licence terms as the team confirms them.
    private static readonly string[,] Sections =
    {
        { "제작", "기획  홍누리\n개발  이정호\n디자인 · 도트 아트  홍누리  (게임 속 모든 도트 그래픽)" },
        { "개발 도구", "Unity 6 · TextMesh Pro · Claude Code (개발 보조)" },
        { "사용 에셋", "글꼴  PF스타더스트 3.0 · Tangba · Suhgung · Pretendard · Terrarum Sans Bitmap · Liberation Sans\n"
            + "효과음  CelerisLab Complete UI SFX · Universal Sound FX\n"
            + "셀레나 대사 모델  Qwen3-1.7B (Alibaba Cloud) 미세조정 · llama.cpp" },
        { "라이선스", "각 에셋의 저작권은 해당 권리자에게 있습니다.\n"
            + "Liberation Sans 글꼴은 SIL Open Font License를 따릅니다.\n"
            + "Qwen3-1.7B는 Apache 2.0, llama.cpp는 MIT 라이선스를 따릅니다 (전문: StreamingAssets/Selena).\n"
            + "그 밖의 에셋별 라이선스 표기는 출처 확인 후 추가합니다." },
    };
    private const string ClosingLine = "Behind The Gear";

    private GameObject buttonObject, overlay;
    private Button openButton, closeButton;
    private SaveConfirmGraphic panelGraphic;
    private MainMenuController mainMenu;
    private ManualSaveMenu saveMenu;
    private CloudAccountPanel cloudPanel;
    private Transform savePanel, saveConfirmation;
    private GameObject selectionBeforeOpen;
    private float nextSearch;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        SceneManager.sceneLoaded -= SceneLoaded; SceneManager.sceneLoaded += SceneLoaded;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot() => Ensure(SceneManager.GetActiveScene());

    private static void SceneLoaded(Scene scene, LoadSceneMode mode) { if (mode == LoadSceneMode.Single) Ensure(scene); }

    private static void Ensure(Scene scene)
    {
        if (scene.name != MenuSceneName || FindFirstObjectByType<GameCreditsPanel>() != null) return;
        new GameObject("Game Credits").AddComponent<GameCreditsPanel>(); // lives and dies with the entry scene
    }

    private bool IsOpen => overlay != null && overlay.activeSelf;

    private void Awake() => Build();

    private void Update()
    {
        if (IsOpen)
        {
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) { Close(); return; }
            // Keep keyboard focus on 닫기 so Enter/Space can never press a menu button under the panel.
            if (EventSystem.current != null && EventSystem.current.currentSelectedGameObject != closeButton.gameObject)
                EventSystem.current.SetSelectedGameObject(closeButton.gameObject);
            return;
        }
        bool show = MenuVisible();
        if (buttonObject.activeSelf != show) buttonObject.SetActive(show);
    }

    /// <summary>The main menu or the save menu is on screen with nothing laid over it.</summary>
    private bool MenuVisible()
    {
        if (SceneFadeTransition.IsRunning || ControlSchemeSelectScene.IsWarningVisible || GameSettingsMenu.IsOpen) return false;
        if (Time.unscaledTime >= nextSearch)
        {
            nextSearch = Time.unscaledTime + .25f;
            if (mainMenu == null)
            {
                mainMenu = FindFirstObjectByType<MainMenuController>();
                if (mainMenu != null) ConnectSettingsButton(mainMenu);
            }
            if (saveMenu == null)
            {
                saveMenu = FindFirstObjectByType<ManualSaveMenu>();
                cloudPanel = saveMenu != null ? saveMenu.GetComponent<CloudAccountPanel>() : null;
            }
            if (saveMenu != null && savePanel == null)
            {
                savePanel = saveMenu.transform.Find("Manual Save Menu/Slot 1");
                saveConfirmation = savePanel != null ? savePanel.Find("Confirmation") : null;
            }
            if (cloudPanel == null && saveMenu != null) cloudPanel = saveMenu.GetComponent<CloudAccountPanel>();
        }
        if (mainMenu != null && mainMenu.gameObject.activeInHierarchy) return true;
        if (savePanel == null || !savePanel.gameObject.activeInHierarchy) return false;
        if (saveConfirmation != null && saveConfirmation.gameObject.activeSelf) return false;
        return cloudPanel == null || !cloudPanel.IsOpen;
    }

    /// <summary>The main menu prefab's "Setting" button had no action; it opens the same settings window as the
    /// in-game gear. Connected here at runtime so the prefab is not edited.</summary>
    private static void ConnectSettingsButton(MainMenuController menu)
    {
        foreach (var button in menu.GetComponentsInChildren<Button>(true))
            if (button.name == "Setting") { button.onClick.RemoveListener(GameSettingsMenu.Open); button.onClick.AddListener(GameSettingsMenu.Open); }
    }

    private void Open()
    {
        selectionBeforeOpen = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        buttonObject.SetActive(false);
        overlay.SetActive(true);
        panelGraphic.PlayIntro();
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(closeButton.gameObject);
    }

    private void Close()
    {
        overlay.SetActive(false);
        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(selectionBeforeOpen != null && selectionBeforeOpen.activeInHierarchy ? selectionBeforeOpen : null);
        selectionBeforeOpen = null;
    }

    private void Build()
    {
        var root = new GameObject("Credits Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        root.transform.SetParent(transform, false);
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 410; // above the main menu (0) and save menu (400); below the startup covers (32760)
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600, 900);
        scaler.matchWidthOrHeight = .5f;

        openButton = Plate(root.transform, "라이선스", Open, 21, GamePauseMenu.GearIcon()); // gear inlay, as on the menu plates
        buttonObject = openButton.gameObject;
        var buttonRect = (RectTransform)buttonObject.transform;
        buttonRect.anchorMin = buttonRect.anchorMax = buttonRect.pivot = new Vector2(1, 0);
        buttonRect.anchoredPosition = new Vector2(-36, 30);
        buttonRect.sizeDelta = new Vector2(200, 54);
        // Reached with the mouse only: it must not change the menus' own keyboard order.
        openButton.navigation = new Navigation { mode = Navigation.Mode.None };
        buttonObject.SetActive(false);

        overlay = new GameObject("Credits Overlay", typeof(RectTransform), typeof(Image));
        overlay.transform.SetParent(root.transform, false);
        Stretch((RectTransform)overlay.transform);
        overlay.GetComponent<Image>().color = new Color(.022f, .012f, .009f, .86f); // also blocks clicks to the menu

        var panel = new GameObject("Credits Panel", typeof(RectTransform), typeof(CanvasGroup), typeof(SaveConfirmGraphic));
        panel.transform.SetParent(overlay.transform, false);
        var rect = (RectTransform)panel.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.sizeDelta = new Vector2(960, 720);
        panelGraphic = panel.GetComponent<SaveConfirmGraphic>();
        panelGraphic.Configure(SaveConfirmGraphic.Mode.Panel);

        var title = Label(panel.transform, "라이선스", 30, TextAlignmentOptions.Center);
        Place(title.rectTransform, 0, -42, 540, 46);
        title.color = new Color(.93f, .86f, .74f);

        var text = new System.Text.StringBuilder();
        for (int i = 0; i < Sections.GetLength(0); i++)
        {
            if (i > 0) text.Append("\n\n");
            text.Append("<color=#E0A85A>").Append(Sections[i, 0]).Append("</color>\n").Append(Sections[i, 1]);
        }
        var body = Label(panel.transform, text.ToString(), 20, TextAlignmentOptions.TopLeft);
        Place(body.rectTransform, 0, -106, 820, 440);
        body.color = new Color(.86f, .80f, .70f);
        body.lineSpacing = 6f;
        body.textWrappingMode = TextWrappingModes.Normal;
        body.overflowMode = TextOverflowModes.Truncate;

        var closing = Label(panel.transform, ClosingLine, 30, TextAlignmentOptions.Center);
        UIFontTheme.Apply(closing, UIFontTheme.ExtraBold);
        Place(closing.rectTransform, 0, -560, 820, 46);
        closing.color = new Color(.93f, .78f, .52f);

        closeButton = Plate(panel.transform, "닫기", Close, 23);
        Place((RectTransform)closeButton.transform, 0, -628, 260, 58);
        closeButton.navigation = new Navigation { mode = Navigation.Mode.None };
        closeButton.GetComponent<SaveSlotButtonStyle>().SetPrimary(true);

        overlay.SetActive(false);
    }

    private static TMP_Text Label(Transform parent, string value, int size, TextAlignmentOptions alignment)
    {
        var go = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var label = go.GetComponent<TMP_Text>();
        UIFontTheme.Apply(label, UIFontTheme.Normal);
        label.text = value; label.fontSize = size; label.alignment = alignment;
        label.raycastTarget = false; label.richText = true;
        Stretch(label.rectTransform);
        return label;
    }

    private static Button Plate(Transform parent, string text, UnityEngine.Events.UnityAction action, int fontSize, Sprite gear = null)
    {
        var go = new GameObject(text, typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        var label = Label(go.transform, text, fontSize, TextAlignmentOptions.Center);
        var button = go.GetComponent<Button>();
        button.onClick.AddListener(action);
        var style = go.AddComponent<SaveSlotButtonStyle>();
        style.Configure(label, null, gear, false);
        style.SetCornerRadius(24f);
        MenuButtonSound.Attach(button);
        return button;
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

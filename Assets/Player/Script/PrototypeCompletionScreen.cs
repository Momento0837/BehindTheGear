using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>The prototype ends on a fully black screen, independent of the game camera and its post effects.</summary>
public sealed class PrototypeCompletionScreen : MonoBehaviour
{
    public const string Message = "프로토타입을 플레이해주셔서 감사합니다.";
    public const float BlackFadeSeconds = .8f;
    public const float TextFadeSeconds = 1.2f;
    private const double QuitHoldSeconds = 3;
    private double escapeHeldSince = -1;
    private PlayerControlLock controls;
    private InventoryUI inventory;
    private bool inventoryWasEnabled;
    private bool ownsResources;
    private IDisposable pause;
    private BackgroundMusicTrack.ScreenFadeLease music;
    private Image black;
    private TMP_Text label;

    public static void Show(PlayerMovement2D player)
    {
        if (FindFirstObjectByType<PrototypeCompletionScreen>() != null) return;
        var root = new GameObject("Prototype Complete", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        SceneManager.MoveGameObjectToScene(root, SceneManager.GetActiveScene());
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.overrideSorting = true;
        canvas.sortingOrder = short.MaxValue;
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = .5f;
        var screen = root.AddComponent<PrototypeCompletionScreen>();
        screen.Begin(player);
    }

    private void Begin(PlayerMovement2D player)
    {
        ownsResources = true;
        controls = player.GetComponent<PlayerControlLock>();
        controls?.Acquire();
        inventory = player.GetComponent<InventoryUI>();
        if (inventory != null)
        {
            inventoryWasEnabled = inventory.enabled;
            inventory.CloseForStoryDialogue();
            inventory.enabled = false;
        }
        pause = GameplayTimePause.Acquire();
        music = BackgroundMusicTrack.BeginScreenFade();
        var backdrop = new GameObject("Black", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        backdrop.transform.SetParent(transform, false);
        black = backdrop.GetComponent<Image>();
        black.color = new Color(0, 0, 0, 0);
        black.raycastTarget = true;
        var full = black.rectTransform;
        full.anchorMin = Vector2.zero; full.anchorMax = Vector2.one;
        full.offsetMin = full.offsetMax = Vector2.zero;
        var text = new GameObject("Thank You", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        text.transform.SetParent(transform, false);
        label = text.GetComponent<TextMeshProUGUI>();
        UIFontTheme.Apply(label, UIFontTheme.Normal);
        label.text = Message;
        label.color = new Color(1, 1, 1, 0);
        label.alignment = TextAlignmentOptions.Center;
        label.enableAutoSizing = true;
        label.fontSizeMin = 20; label.fontSizeMax = 40; label.fontSize = 40;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.raycastTarget = false;
        var rect = label.rectTransform;
        rect.anchorMin = new Vector2(.04f, .5f); rect.anchorMax = new Vector2(.96f, .5f);
        rect.pivot = new Vector2(.5f, .5f); rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(0, 120);
        StartCoroutine(Reveal());
    }

    private IEnumerator Reveal()
    {
        for (float elapsed = 0; elapsed < BlackFadeSeconds; elapsed += Time.unscaledDeltaTime)
        {
            float t = Mathf.SmoothStep(0, 1, elapsed / BlackFadeSeconds);
            black.color = new Color(0, 0, 0, t);
            music?.SetProgress(t);
            yield return null;
        }
        black.color = Color.black;
        music?.SetProgress(1);
        yield return null; // A fully black frame precedes the message.
        for (float elapsed = 0; elapsed < TextFadeSeconds; elapsed += Time.unscaledDeltaTime)
        {
            label.color = new Color(1, 1, 1, Mathf.SmoothStep(0, 1, elapsed / TextFadeSeconds));
            yield return null;
        }
        label.color = Color.white;
        var hint = Instantiate(label, label.transform.parent);
        hint.name = "Exit Hint";
        hint.text = "Esc를 3초간 누르면 게임을 종료합니다.";
        hint.fontSizeMax = hint.fontSize = 22;
        hint.color = new Color(.75f, .75f, .75f);
        hint.rectTransform.anchoredPosition = new Vector2(0, -70);

        while (true)
        {
            var escape = Keyboard.current?.escapeKey;
            if (escape == null || !escape.isPressed) escapeHeldSince = -1;
            else if (escapeHeldSince < 0 || escape.wasReleasedThisFrame)
                escapeHeldSince = Time.realtimeSinceStartupAsDouble;
            else if (Time.realtimeSinceStartupAsDouble - escapeHeldSince >= QuitHoldSeconds)
                break;
            yield return null;
        }
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit(0);
#endif
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused) escapeHeldSince = -1;
    }

    private void OnDisable()
    {
        StopAllCoroutines();
        ReleaseResources();
    }
    private void OnDestroy() => ReleaseResources();

    private void ReleaseResources()
    {
        if (!ownsResources) return;
        ownsResources = false;
        music?.Dispose();
        pause?.Dispose();
        controls?.Release();
        if (inventory != null) inventory.enabled = inventoryWasEnabled;
    }
}

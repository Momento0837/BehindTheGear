using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Maintains the inventory shortcut during cutscenes and the HUD's quick-slot key labels.</summary>
[DefaultExecutionOrder(-550)]
public sealed class GameSettingsHudButton : MonoBehaviour
{
    private static readonly string[] SlotLabelNames = { "Slot01_Text", "Slot02_Text", "Slot03_Text" };

    private static GameSettingsHudButton instance;

    private readonly TMP_Text[] slotLabels = new TMP_Text[3];
    private float nextLabelSearch;
    private readonly System.Collections.Generic.HashSet<int> shiftedIcons = new();
    private float nextIconSearch;
    private const float CutsceneFadeSeconds = .45f;
    private readonly System.Collections.Generic.List<CanvasGroup> iconGroups = new();
    private float cutsceneFade = 1f; // 1 = shown, 0 = hidden for a cutscene
    private float appliedIconAlpha = -1f;
    /// <summary>A cutscene is on screen: the opening video or 볼트's letterboxed entrance.</summary>
    private static bool InCutscene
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
        var host = new GameObject("Gameplay HUD Shortcuts");
        DontDestroyOnLoad(host);
        instance = host.AddComponent<GameSettingsHudButton>();
    }

    private void OnDestroy() { if (instance == this) instance = null; }

    private void Update()
    {
        cutsceneFade = Mathf.MoveTowards(cutsceneFade, InCutscene ? 0f : 1f, Time.unscaledDeltaTime / CutsceneFadeSeconds);
        MoveInventoryIcon();
        FadeInventoryIcons(Mathf.SmoothStep(0f, 1f, cutsceneFade));
        SyncSlotLabels();
    }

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
        rect.anchoredPosition = new Vector2(-128, 48);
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

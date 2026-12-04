#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using BehindTheGear.HideOut;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

/// <summary>Play-only development navigation. Does not modify scene assets or save slots.</summary>
[DefaultExecutionOrder(-10000)]
public sealed class DevelopmentSceneShortcuts : MonoBehaviour
{
    public const string ForestPath = "Assets/Scenes/Main/Forest.unity";
    public const string MarketPath = "Assets/Scenes/Main/Market.unity";
    public const string HideOutPath = "Assets/!UI/Base/Base_Test.unity";
    private static DevelopmentSceneShortcuts instance;
    private bool switching;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetState() => instance = null;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Initialize()
    {
        EnsureInitialized();
    }

    // Restore the keyboard service when scripts reload during an existing Play session.
    public static void EnsureInitialized()
    {
        if (!Application.isPlaying || instance != null) return;
        instance = FindFirstObjectByType<DevelopmentSceneShortcuts>();
        if (instance != null) return;
        var root = new GameObject("Development Scene Shortcuts");
        DontDestroyOnLoad(root);
        instance = root.AddComponent<DevelopmentSceneShortcuts>();
    }

    public static bool IsShortcutChord(Keyboard keyboard) => keyboard != null
        && (keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed)
        && (keyboard.digit1Key.isPressed || keyboard.digit2Key.isPressed || keyboard.digit3Key.isPressed
            || keyboard.numpad1Key.isPressed || keyboard.numpad2Key.isPressed || keyboard.numpad3Key.isPressed
            || keyboard.digit1Key.wasPressedThisFrame || keyboard.digit2Key.wasPressedThisFrame || keyboard.digit3Key.wasPressedThisFrame
            || keyboard.numpad1Key.wasPressedThisFrame || keyboard.numpad2Key.wasPressedThisFrame || keyboard.numpad3Key.wasPressedThisFrame);

    private void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null || !(keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed)) return;
        if (keyboard.digit1Key.wasPressedThisFrame || keyboard.numpad1Key.wasPressedThisFrame) Travel(ForestPath);
        else if (keyboard.digit2Key.wasPressedThisFrame || keyboard.numpad2Key.wasPressedThisFrame) Travel(MarketPath);
        else if (keyboard.digit3Key.wasPressedThisFrame || keyboard.numpad3Key.wasPressedThisFrame) Travel(HideOutPath);
    }

    public static bool Travel(string path)
    {
        if (!Application.isPlaying) return false;
        if (path != ForestPath && path != MarketPath && path != HideOutPath) return false;
        EnsureInitialized();
        if (!instance.BeginTravel(path)) return false;
        // Ctrl+1: the Forest opens right after the opening video, i.e. at the quest reveal and the start guide (also
        // from inside the Forest, to replay the guide). Set here, not in Update, because in the editor the menu
        // shortcut (Assets/Editor/DevelopmentSceneShortcutMenu.cs) reads the same keys first and calls Travel directly.
        // Only a new-game session shows the guide; after 이어하기 the Forest opens as a free-roam expedition as before.
        if (path == ForestPath) { StorySceneFlow.SkipOpeningVideoOnce = true; StorySceneFlow.RestartAtCombat = false; }
        return true;
    }

    // The player arrives as the story would have them there (DevelopmentStoryCheckpoint): Forest = new game, garbage
    // yard and base = after the Forest fight (Lv 2, its AP). Applied once the scene is in: from the title screen the
    // player only exists after the load.
    private IEnumerator ApplyCheckpointWhenReady(string path)
    {
        var point = path == ForestPath ? DevelopmentStoryCheckpoint.Point.NewGame : DevelopmentStoryCheckpoint.Point.AfterForest;
        for (float waited = 0f; waited < 3f; waited += Time.unscaledDeltaTime)
        {
            if (PlayerTargetRegistry.Current != null || FindFirstObjectByType<PlayerInventory>() != null)
            {
                ShowNotice("Travel " + System.IO.Path.GetFileNameWithoutExtension(path) + DevelopmentStoryCheckpoint.Apply(point));
                yield break;
            }
            yield return null;
        }
        ShowNotice("No player after travel; story progress not set");
    }

    private bool BeginTravel(string path)
    {
        if (switching || SceneFadeTransition.IsRunning || HideOutTravel.IsTravelling) return false;
        if (SceneManager.GetActiveScene().path == path && path != ForestPath) // the Forest may be reloaded (Ctrl+1)
        { ShowNotice("Already in this scene"); return false; }
        if (!Application.CanStreamedLevelBeLoaded(path))
        { ShowNotice("Scene is missing from the build scene list"); return false; }
        // Death owns a separate asynchronous restart; do not race that existing sequence.
        var playerHealth = PlayerTargetRegistry.Current != null
            ? PlayerTargetRegistry.Current.GetComponent<PlayerHealth>() : FindFirstObjectByType<PlayerHealth>();
        if (playerHealth != null && playerHealth.IsDead)
        { ShowNotice("Wait for the death restart"); return false; }

        foreach (var menu in FindObjectsByType<PlayerSkillDevelopmentMenu>(FindObjectsSortMode.None)) menu.Close();
        foreach (var inventory in FindObjectsByType<InventoryUI>(FindObjectsSortMode.None)) inventory.CloseForDevelopmentSceneTravel();
        foreach (var input in FindObjectsByType<PlayerInputReader>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            input.SuppressGameplayForCurrentFrame();
        PlayerInputReader.SuppressPointerForCurrentFrame();
        switching = true;
        SceneFadeTransition.LoadScene(path, .2f, success =>
        {
            switching = false;
            if (success) { HideOutTravel.ClearSession(); StartCoroutine(ApplyCheckpointWhenReady(path)); }
            else ShowNotice("Scene travel failed");
        });
        return true;
    }

    private void ShowNotice(string value) => Debug.Log("[Development Scene Shortcuts] " + value, this);
}
#endif

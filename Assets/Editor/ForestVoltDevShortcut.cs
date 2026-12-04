using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

/// <summary>
/// Editor-only test key while in Play Mode (never part of a build), next to GangLieutenantDevShortcut (F3):
///   F4  녹슨 제재소 (RustMill): play the gang lieutenant "볼트" entrance cutscene (once you walk in), then his fight.
///   F5  Go to 녹슨 제재소 from any field scene, the way the neighborhood's east portal does.
/// Also under Tools/Monster and Tools/Scenes. Plan: Docs/RustMill_VoltScene_Plan.md §4.4.
/// </summary>
[InitializeOnLoad]
public static class ForestVoltDevShortcut
{
    private static bool held, heldGo;

    static ForestVoltDevShortcut()
    {
        InputSystem.onAfterUpdate -= ReadKeys;
        InputSystem.onAfterUpdate += ReadKeys;
    }

    private static void ReadKeys()
    {
        if (!EditorApplication.isPlaying || EditorApplication.isPaused) { held = false; return; }
        var update = InputState.currentUpdateType;
        if (update != InputUpdateType.Dynamic && update != InputUpdateType.Fixed && update != InputUpdateType.Manual) return;
        var keyboard = Keyboard.current;
        if (keyboard == null) return;
        bool now = keyboard[Key.F4].isPressed;
        bool pressed = now && !held;
        held = now;
        if (pressed) Play();
        bool go = keyboard[Key.F5].isPressed;
        if (go && !heldGo) GoToRustMill();
        heldGo = go;
    }

    [MenuItem("Tools/Scenes/Go To RustMill (F5)")]
    private static void GoToRustMill()
    {
        if (!Application.isPlaying) { Debug.LogWarning("[RustMill] Enter Play Mode first."); return; }
        Notify(StorySceneFlow.DevGoToRustMill());
    }

    [MenuItem("Tools/Monster/Play RustMill Volt Entrance (F4)")]
    private static void Play()
    {
        if (!Application.isPlaying) { Debug.LogWarning("[Volt] Enter Play Mode first."); return; }
        Notify(StorySceneFlow.DevPlayVoltCutscene());
    }

    private static void Notify(string message)
    {
        Debug.Log("[Volt] " + message);
        foreach (var window in Resources.FindObjectsOfTypeAll<EditorWindow>())
            if (window.GetType().Name == "GameView") window.ShowNotification(new GUIContent(message), 1.2);
    }
}

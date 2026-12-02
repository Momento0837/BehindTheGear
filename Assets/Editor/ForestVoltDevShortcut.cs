using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

/// <summary>
/// Editor-only test key while in Play Mode (never part of a build), next to GangLieutenantDevShortcut (F3):
///   F4  Forest: clear the field and play the gang lieutenant "볼트" entrance cutscene right away, then his fight.
/// Also under Tools/Monster. Use it in the Forest's first chapter (new game). Plan: Docs/ForestVoltEntrance_Music_Sfx_Plan.md §A.3.
/// </summary>
[InitializeOnLoad]
public static class ForestVoltDevShortcut
{
    private static bool held;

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
    }

    [MenuItem("Tools/Monster/Play Forest Volt Entrance (F4)")]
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

using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

/// <summary>
/// Editor-only test key for the gang lieutenant "볼트" while in Play Mode (never part of a build):
///   F3  spawn one lieutenant 8 units in front of the player (test spawn: no quest progress, no drops, not saved)
/// Also under Tools/Monster. It clones a living gang monster of the current scene (Forest / Market), so at least one
/// must still be alive. Keys are read right after the game's own input update, like BossDevShortcut (F4..F12, 0).
/// </summary>
[InitializeOnLoad]
public static class GangLieutenantDevShortcut
{
    private const float SpawnDistance = 8f;
    private static bool held;

    static GangLieutenantDevShortcut()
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
        bool now = keyboard[Key.F3].isPressed;
        bool pressed = now && !held;
        held = now;
        if (pressed) Spawn();
    }

    [MenuItem("Tools/Monster/Spawn Gang Lieutenant (F3)")]
    private static void Spawn()
    {
        if (!Application.isPlaying) { Debug.LogWarning("[Lieutenant] Enter Play Mode first."); return; }
        var health = Object.FindFirstObjectByType<PlayerHealth>();
        if (health == null) { Notify("No player in the scene"); return; }
        Transform player = health.transform;
        var source = GangLieutenantSpawner.FindSource(player.gameObject.scene);
        if (source == null) source = GangLieutenantSpawner.FindSource(SceneManager.GetActiveScene());
        if (source == null) { Notify("No living gang monster to clone (go to Forest / Market)"); return; }

        var facing = player.GetComponent<PlayerSpriteFacing>();
        float direction = facing != null && facing.FacingDirection < 0f ? -1f : 1f;
        var position = new Vector3(player.position.x + direction * SpawnDistance, source.transform.position.y, 0f);
        var lieutenant = GangLieutenantSpawner.Spawn(source, position, player, true);
        Notify(lieutenant != null
            ? $"Lieutenant spawned (HP {lieutenant.CurrentHealth})"
            : "Lieutenant profile missing: run Tools/Monster/Build Gang Lieutenant Assets");
    }

    private static void Notify(string message)
    {
        Debug.Log("[Lieutenant] " + message);
        foreach (var window in Resources.FindObjectsOfTypeAll<EditorWindow>())
            if (window.GetType().Name == "GameView") window.ShowNotification(new GUIContent(message), 1.2);
    }
}

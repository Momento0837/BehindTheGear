#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Keeps the fullscreen render buffer at 16:9 when the monitor or display mode changes.</summary>
public sealed class WindowsWindowAspect : MonoBehaviour
{
#if !UNITY_EDITOR
    private float nextFullscreenCheck;

    private void Update()
    {
        var keyboard = Keyboard.current;
        if (Application.isFocused && keyboard != null && keyboard.altKey.isPressed &&
            (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame))
        {
            GameSettings.SetFullscreen(!GameSettings.Fullscreen);
            GameSettings.Save();
        }

        if (!GameSettings.Fullscreen || Time.unscaledTime < nextFullscreenCheck) return;
        // SetResolution takes effect at the end of a frame.
        nextFullscreenCheck = Time.unscaledTime + .5f;
        GameSettings.EnforceFullscreenResolution();
    }
#endif
}
#endif

using UnityEngine;

public static class WindowsWindowedStartup
{
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void StartWindowed()
    {
        GameSettings.ApplyDisplay(); // 설정 > 화면. Until the player changes it this is still 1280x720 windowed.
        var host = new GameObject("Window Aspect Ratio");
        Object.DontDestroyOnLoad(host);
        host.AddComponent<WindowsWindowAspect>();
    }
#endif
}

using UnityEngine;

public static class WindowsWindowedStartup
{
#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void StartWindowed()
    {
        var host = new GameObject("Window Aspect Ratio");
        Object.DontDestroyOnLoad(host);
        host.AddComponent<WindowsWindowAspect>();
    }
#endif
}

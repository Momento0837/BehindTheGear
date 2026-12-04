using UnityEngine;

/// <summary>
/// Finds the scene's HUD canvas (prefab Assets/!UI/Ingame/InGame_Canvas.prefab). Scenes may rename the instance with
/// leading slashes for hierarchy grouping (Forest: "//InGame_Canvas"), which GameObject.Find("InGame_Canvas") misses
/// and a "/" in Find is read as a path. So: plain name first, then any root canvas whose name without leading '/'
/// matches. Inactive canvases are skipped, like GameObject.Find.
/// </summary>
public static class InGameHudLookup
{
    public const string Name = "InGame_Canvas";

    public static GameObject Find()
    {
        var plain = GameObject.Find(Name);
        if (plain != null) return plain;
        foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            if (canvas.isRootCanvas && canvas.name.TrimStart('/') == Name) return canvas.gameObject;
        return null;
    }

    /// <summary>Every active HUD canvas: a continued game's player rig brings its own InGame_Canvas (DontDestroyOnLoad)
    /// on top of the field scene's, and the two overlap exactly.</summary>
    public static System.Collections.Generic.List<GameObject> FindAll()
    {
        var all = new System.Collections.Generic.List<GameObject>();
        foreach (var canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            if (canvas.isRootCanvas && canvas.name.TrimStart('/') == Name) all.Add(canvas.gameObject);
        return all;
    }
}

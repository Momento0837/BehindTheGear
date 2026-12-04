using BehindTheGear.HideOut;

/// <summary>Field routes that open after the first base treatment tutorial.</summary>
public static class StoryWorldNetwork
{
    // #8: 녹슨 제재소 (RustMill), its own scene off #6 숲's east portal (#5 east -> #6 -> #8). 볼트 waits there.
    public const int RustMillMap = RustMillScene.MapId;

    /// <summary>Field scenes run StorySceneFlow, own their EventSystem and keep room drops.</summary>
    public static bool IsFieldScene(string sceneName) => sceneName == "Forest" || sceneName == "Market" || sceneName == RustMillScene.SceneName;

    public static string ScenePath(int map) =>
        map == RustMillMap ? RustMillScene.ScenePath : "Assets/Scenes/Main/" + SceneName(map) + ".unity";

    public sealed class Link
    {
        public int From, To;
        public string Marker, ArrivalMarker;
        public int Direction;

        public Link(int from, int to, string marker, string arrivalMarker, int direction)
        {
            From = from;
            To = to;
            Marker = marker;
            ArrivalMarker = arrivalMarker;
            Direction = direction;
        }
    }

    // Arrival-only markers do not create a return portal. In particular, Garbage never leads back to map 1.
    public static readonly Link[] Links =
    {
        new Link(1, 2, "Portal", "Network Arrival From Forest", -1),
        new Link(2, 3, "Portal", "Network Portal Garbage", -1),
        new Link(3, 2, "Network Portal Garbage", "Portal", -1),
        new Link(3, 5, "Portal", "Portal (1)", 1),
        new Link(5, 3, "Portal (1)", "Portal", -1),
        new Link(4, 5, "Portal (2)", "Portal (3)", 0),
        new Link(5, 4, "Portal (3)", "Portal (2)", 0),
        new Link(4, 6, "Portal", "Portal (2)", 1),
        new Link(6, 4, "Portal (2)", "Portal", 0),
        new Link(5, 6, "Portal (2)", "Portal (1)", 1),
        new Link(6, 5, "Portal (1)", "Portal (2)", -1),
        // #6's east portal leads to 녹슨 제재소 (#8) instead of #7; it opens once #6's monsters are down
        // (StorySceneFlow.GuardRustMillEntry). The mill's only exit comes back here. #7 is no longer on the route.
        new Link(6, RustMillMap, RustMillScene.EntryMarker, RustMillScene.GateMarker, 1),
        new Link(RustMillMap, 6, RustMillScene.GateMarker, RustMillScene.EntryMarker, -1),
    };

    public static string SceneName(int map)
    {
        switch (map)
        {
            case 1:
            case 4:
            case 6:
            case 7:
                return "Forest";
            case 2:
            case 3:
            case 5:
                return "Market";
            case RustMillMap:
                return RustMillScene.SceneName;
            default:
                return string.Empty;
        }
    }

    public static string MapName(int map)
    {
        switch (map)
        {
            case 1: return "#1_Forest";
            case 2: return "#2_Garbage";
            case 3: return "#3_Market";
            case 4: return "#4_Forest";
            case 5: return "#5_Neighborhood";
            case 6: return "#6_Forest";
            case 7: return "#7_Forest";
            case RustMillMap: return RustMillScene.MapRootName;
            default: return string.Empty;
        }
    }

    public static bool IsUnlocked(HideOutSave state)
        => state != null && state.baseTutorialComplete && state.baseFirstTreatmentComplete
            && state.baseTreatmentDialogueComplete;
}

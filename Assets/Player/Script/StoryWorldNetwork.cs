using BehindTheGear.HideOut;

/// <summary>Field routes that open after the first base treatment tutorial.</summary>
public static class StoryWorldNetwork
{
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
        new Link(3, 4, "Portal", "Portal (1)", 1),
        new Link(4, 3, "Portal (1)", "Portal", -1),
        new Link(3, 5, "Network Portal Neighborhood", "Portal (1)", 0),
        new Link(5, 3, "Portal (1)", "Network Portal Neighborhood", -1),
        new Link(4, 5, "Portal (2)", "Portal (3)", 0),
        new Link(5, 4, "Portal (3)", "Portal (2)", 0),
        new Link(4, 6, "Portal", "Portal (1)", 1),
        new Link(6, 4, "Portal (1)", "Portal", -1),
        new Link(5, 6, "Portal (2)", "Network Portal Neighborhood", 1),
        new Link(6, 5, "Network Portal Neighborhood", "Portal (2)", 0),
        new Link(6, 7, "Portal", "Portal", 1),
        new Link(7, 6, "Portal", "Portal", -1),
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
            default: return string.Empty;
        }
    }

    public static bool IsUnlocked(HideOutSave state)
        => state != null && state.baseTutorialComplete && state.baseFirstTreatmentComplete
            && state.baseTreatmentDialogueComplete;
}

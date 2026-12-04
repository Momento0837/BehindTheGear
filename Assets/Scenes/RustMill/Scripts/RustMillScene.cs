/// <summary>
/// 녹슨 제재소 (RustMill): 볼트(갱단 부두목)가 기다리는 씬. 거주구역(#5) 동쪽 포털 → #6 숲(Forest 맵 재사용)을 지나,
/// #6의 몬스터를 처치하면 열리는 #6 동쪽 포털로만 들어오고, 들어온 서쪽 포털로만 #6에 돌아간다.
/// 씬 이름·경로·맵 번호·위치 같은 값은 여기 한곳에 두고 다른 코드는 이 상수를 쓴다. 설명: Assets/Scenes/RustMill/README.md
/// </summary>
public static class RustMillScene
{
    public const string SceneName = "RustMill";
    public const string ScenePath = "Assets/Scenes/RustMill/RustMill.unity";

    // Network map number (StoryWorldNetwork). #6 and #7 are Forest maps already, so the mill is #8.
    public const int MapId = 8;
    public const string MapRootName = "#8_RustMill";      // scene root, discovered by StoryWorldMap as "#8" + "RustMill"
    public const string LocationName = "녹슨 제재소";       // LocationHUD

    // The way in and out: the mill's west gate <-> #6 숲's east portal ("Portal" on #6, which used to lead to #7).
    public const string GateMarker = "Portal West";
    public const int EntryMap = 6;
    public const string EntryMarker = "Portal";

    // 볼트's duel starts this far east of the west edge (past the gate's portal light, which also lights the
    // characters within ~15 units). A retry after dying to him revives the player at the same spot.
    public const float DuelTriggerFromWest = 14f;

    // Dialogue under Assets/Resources/Dialogue/RustMill/.
    public const string ArrivalLine = "RustMill/rustmill_arrival";
    public const string RevealLines = "Dialogue/RustMill/rustmill_volt_reveal_"; // + "1" / "2" (ForestVoltEncounter)
    public const string AfterVoltLine = "RustMill/rustmill_after_volt";
}

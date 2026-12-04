using System.Collections;
using System.Linq;
using UnityEngine;

/// <summary>
/// The gang lieutenant "볼트" entrance and 1:1 fight (ForestVoltEncounter). He used to wait in Forest #1 after the gang
/// fight; he now waits in his own scene, 녹슨 제재소 (Assets/Scenes/RustMill, RustMillSceneFlow.cs). Forest #1 goes
/// straight from the gang fight to the closing monologue. Plan: Docs/RustMill_VoltScene_Plan.md §4.1.
/// </summary>
public sealed partial class StorySceneFlow
{
    // Built hidden at the start of the Forest (not in `monsters`, not saved, not a wildcat anchor); or restored from a save.
    private MonsterFollowController hiddenVolt;
    // A gang monster he is cloned from when he has to be built later (retry, old saves). It may be hidden by then.
    private MonsterFollowController voltTemplate;

    // Forest #1 no longer stops for him after the gang fight: he waits in RustMill (RustMillFlow).
    private IEnumerator RunVoltEncounter()
    {
        hiddenVolt = null;
        yield break;
    }

    /// <summary>
    /// Forest start: decides what happens to him. After dying to him the gang stays beaten (hidden now, before the
    /// wildcat spawner looks for anchors on the next frame) and true is returned; otherwise he is built hidden.
    /// </summary>
    private bool PrepareForestVolt()
    {
        voltTemplate = monsters.FirstOrDefault();
        if (ForestVoltEncounter.RetryPending)
        {
            foreach (var monster in monsters) monster.gameObject.SetActive(false);
            return true;
        }
        ForestVoltEncounter.ResetProgress(); // a fresh Forest run meets him again (in RustMill)
        hiddenVolt = null;                   // he is no longer built in the Forest
        return false;
    }

    /// <summary>
    /// Restored Forest encounter (visit to the base, bed save): sorts out a saved lieutenant. Engaged -> he stands there
    /// (AI off) for the short entrance; not engaged yet (also older saves, where he fought with the gang) -> hidden again
    /// for the full cutscene; beaten -> nothing. Nobody saved and the gang still up -> he is built hidden again.
    /// </summary>
    private void RestoreForestVolt(StoryFieldState state, MonsterFollowController template, MonsterFollowController lieutenant,
        bool gangRemaining)
    {
        // His progress is kept apart from the Forest now (StoryFieldState.rustMillVolt*, restored with the network);
        // the old Forest fields are ignored and an old Forest save that still holds him just drops him here.
        voltTemplate = template;
        if (lieutenant != null) lieutenant.gameObject.SetActive(false);
    }
}

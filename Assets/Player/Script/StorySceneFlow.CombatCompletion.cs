using System.Collections;
using System.Linq;
using UnityEngine;

public sealed partial class StorySceneFlow
{
    private bool forestCombatCompletionRunning;

    /// <summary>Forest #1 is cleared once the gang (story monsters) and every wildcat placed around them
    /// (WildcatFieldSpawner, ambient spawns) are down; the closing monologue waits for both. The wildcat count scans
    /// the scene, so it is checked only a few times a second.</summary>
    private IEnumerator WaitForestCleared()
    {
        float nextAmbientCheck = 0f;
        bool ambientLeft = true;
        while (true)
        {
            bool visiting = BehindTheGear.HideOut.HideOutTravel.IsVisiting;
            bool gangLeft = monsters.Any(m => m != null && m.CurrentHealth > 0);
            if (!gangLeft && Time.unscaledTime >= nextAmbientCheck)
            {
                nextAmbientCheck = Time.unscaledTime + .25f;
                ambientLeft = ForestVoltEncounter.LivingAmbient(gameObject.scene) > 0;
            }
            if (!visiting && !gangLeft && !ambientLeft) yield break;
            yield return null;
        }
    }

    private IEnumerator FinishForestCombat()
    {
        if (ready || forestCombatCompletionRunning) yield break;
        forestCombatCompletionRunning = true;
        bool previousBusy = busy;
        busy = true;
        portal.SetActive(false);
        yield return RunVoltEncounter(); // Forest: 볼트 entrance cutscene + 1:1 fight, before the closing monologue
        var controls = player.GetComponent<PlayerControlLock>();
        controls?.Acquire();
        try
        {
            player.GetComponent<InventoryUI>()?.CloseForStoryDialogue();
            yield return Say("Forest/forest_combat_monologue");
            ready = true;
            portal.SetActive(true);
            AdvanceGuide("forest_exit");
            if (controlTutorial == null)
            {
                // A restored encounter resumes directly; only the portal hint is needed here.
                controlTutorial = gameObject.AddComponent<ControlTutorialUI>();
                controlTutorial.Begin(player, portalOnly: true);
            }
            controlTutorial.ArmPortal(portal);
        }
        finally
        {
            controls?.Release();
            busy = previousBusy;
            forestCombatCompletionRunning = false;
        }
    }
}

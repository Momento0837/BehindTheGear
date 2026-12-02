using System.Collections;
using System.Linq;
using UnityEngine;

/// <summary>
/// Forest: the gang lieutenant "볼트" entrance and 1:1 fight (ForestVoltEncounter), run between the end of the gang
/// fight and the closing monologue. Plan: Docs/ForestVoltEntrance_Music_Sfx_Plan.md §A.
/// </summary>
public sealed partial class StorySceneFlow
{
    // Built hidden at the start of the Forest (not in `monsters`, not saved, not a wildcat anchor); or restored from a save.
    private MonsterFollowController hiddenVolt;
    // A gang monster he is cloned from when he has to be built later (retry, old saves). It may be hidden by then.
    private MonsterFollowController voltTemplate;

    private IEnumerator RunVoltEncounter()
    {
        if (gameObject.scene.name != "Forest" || currentChapter != StoryArrival.None) yield break;
        if (voltTemplate == null) voltTemplate = monsters?.FirstOrDefault(m => m != null && !GangLieutenantSpawner.IsLieutenant(m));
        yield return ForestVoltEncounter.Run(new ForestVoltEncounter.Context
        {
            Player = player, Dialogue = dialogue, Template = voltTemplate, Volt = hiddenVolt, Loot = sceneLoot, Scene = gameObject.scene
        });
        hiddenVolt = null;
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
        ForestVoltEncounter.ResetProgress(); // a fresh Forest run meets him again
        hiddenVolt = ForestVoltEncounter.PrepareHidden(monsters, player.transform, sceneLoot);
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
        ForestVoltEncounter.RestoreProgress(state.voltEngaged, state.voltDefeated);
        voltTemplate = template;
        if (state.voltDefeated || state.ready)
        {
            if (lieutenant != null) lieutenant.gameObject.SetActive(false);
            return;
        }
        if (lieutenant != null)
        {
            lieutenant.enabled = false;
            if (!ForestVoltEncounter.Engaged) lieutenant.gameObject.SetActive(false);
            hiddenVolt = lieutenant;
            return;
        }
        if (!ForestVoltEncounter.Engaged && gangRemaining && template != null)
            hiddenVolt = ForestVoltEncounter.PrepareHidden(new[] { template }, player.transform, sceneLoot);
    }

#if UNITY_EDITOR
    /// <summary>Editor shortcut (Assets/Editor/ForestVoltDevShortcut.cs): clears the field and plays the full entrance now.</summary>
    public static string DevPlayVoltCutscene()
    {
        var flow = FindObjectsByType<StorySceneFlow>(FindObjectsSortMode.None).FirstOrDefault(f => f.gameObject.scene.name == "Forest");
        if (flow == null || flow.player == null || flow.portal == null) return "Forest 스토리 흐름이 없습니다 (Forest를 새 게임으로 시작한 뒤 사용)";
        if (ForestVoltEncounter.Running) return "볼트 연출·전투가 이미 진행 중입니다";
        if (flow.currentChapter != StoryArrival.None) return "Forest 첫 장에서만 쓸 수 있습니다";
        flow.StopAllCoroutines();
        // A start guide still open would keep time paused (its own OnDisable gives time and controls back).
        foreach (var guide in flow.GetComponents<GameStartGuide>()) Destroy(guide);
        if (flow.voltTemplate == null) flow.voltTemplate = flow.monsters?.FirstOrDefault(m => m != null && !GangLieutenantSpawner.IsLieutenant(m));
        foreach (var monster in FindObjectsByType<MonsterFollowController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (monster.gameObject.scene == flow.gameObject.scene && monster.gameObject.activeInHierarchy && monster != flow.hiddenVolt && !monster.IsDevelopmentSpawn)
                monster.gameObject.SetActive(false);
        ForestVoltEncounter.ResetProgress();
        flow.ready = false; flow.busy = false; flow.forestCombatCompletionRunning = false;
        flow.StartCoroutine(flow.FinishForestCombat());
        return "볼트 등장 컷씬 시작";
    }
#endif
}

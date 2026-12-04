using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using BehindTheGear.HideOut;

public sealed class BaseArrivalTutorial : MonoBehaviour
{
    private static ConversationDialogue active;
    public static bool IsShowing => active != null;
    public const string TreatmentDialoguePath = "Dialogue/Hideout/base_treatment_tutorial";
    public const string PotionDialoguePath = "Dialogue/Hideout/base_potion_tutorial";
    public const string BedDialoguePath = "Dialogue/Hideout/base_bed_tutorial";
    private enum Stage { Arrival, AfterTreatment, AfterPotion }

    // All arrival lines use the fully revealed screen as their clock, not the decorative UI animation.
    public static IEnumerator WaitForArrivalDialogue()
    {
        float readyAt = -1f;
        while (true)
        {
            if (SceneFadeTransition.IsRunning) readyAt = -1f;
            else if (readyAt < 0f) readyAt = Time.realtimeSinceStartup + 1f;
            else if (Time.realtimeSinceStartup >= readyAt) yield break;
            yield return null;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetState() => active = null;

    public static bool ClinicUnlocked
    {
        get
        {
            var player = PlayerTargetRegistry.Current;
            var bridge = player != null ? player.GetComponent<HideOutPlayerBridge>() : null;
            return bridge != null && bridge.Initialized && bridge.State.baseTutorialComplete;
        }
    }
    private IEnumerator Start()
    {
        yield return null;
        var actor = PlayerTargetRegistry.Current;
        var bridge = actor != null ? actor.GetComponent<HideOutPlayerBridge>() : null;
        if (bridge == null || !bridge.Initialized) yield break;
        yield return WaitForArrivalDialogue();
        if (bridge == null || !bridge.Initialized || !isActiveAndEnabled
            || UnityEngine.SceneManagement.SceneManager.GetActiveScene() != gameObject.scene) yield break;
        if (bridge.State.baseTutorialComplete)
        {
            if (!TryShowAfterPotion(this, bridge, transform))
                TryShowAfterTreatment(this, bridge, transform);
            yield break;
        }
        var progress = actor.GetComponent<PrototypeTutorialState>();
        if (progress == null || !progress.SelenaArrived) yield break;
        TryShow(this, bridge, transform, "Dialogue/Hideout/base_upgrade_tutorial", Stage.Arrival);
    }

    public static bool TryShowAfterTreatment(MonoBehaviour host, HideOutPlayerBridge bridge, Transform inputRoot)
    {
        if (bridge == null || !bridge.Initialized || !bridge.State.baseTutorialComplete
            || !bridge.State.baseFirstTreatmentComplete || bridge.State.baseTreatmentDialogueComplete) return false;
        return TryShow(host, bridge, inputRoot, TreatmentDialoguePath, Stage.AfterTreatment);
    }

    public static bool NeedsBedDialogue(HideOutSave state) => state != null
        && state.baseTutorialComplete && state.baseTreatmentDialogueComplete
        && state.baseFirstPotionReceived && !state.baseBedDialogueComplete;

    public static bool TryShowAfterPotion(MonoBehaviour host, HideOutPlayerBridge bridge, Transform inputRoot)
    {
        if (bridge == null || !bridge.Initialized || !NeedsBedDialogue(bridge.State)) return false;
        return TryShow(host, bridge, inputRoot, BedDialoguePath, Stage.AfterPotion);
    }

    private static bool TryShow(MonoBehaviour host, HideOutPlayerBridge bridge, Transform inputRoot, string path, Stage stage)
    {
        if (host == null || !host.isActiveAndEnabled || IsShowing || SelenaBaseDialogue.IsShowing) return false;
        var content = Resources.Load<TextAsset>(path);
        var template = FindObjectsByType<ConversationDialogue>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .FirstOrDefault(d => d.BodyText != null && !d.IsPlaying);
        if (content == null || template == null)
        {
            Debug.LogError($"[Base tutorial] Missing dialogue JSON or presentation: {path}");
            return false;
        }
        bool afterTreatment = stage == Stage.AfterTreatment;
        var potionContent = afterTreatment ? Resources.Load<TextAsset>(PotionDialoguePath) : null;
        if (afterTreatment && potionContent == null)
        {
            Debug.LogError($"[Base tutorial] Missing dialogue JSON: {PotionDialoguePath}");
            return false;
        }
        host.StartCoroutine(Play(host.transform, bridge, inputRoot, template, content, potionContent, stage));
        return true;
    }

    private static IEnumerator Play(Transform parent, HideOutPlayerBridge bridge, Transform inputRoot,
        ConversationDialogue template, TextAsset content, TextAsset potionContent, Stage stage)
    {
        var inputLock = BasePresentationInputLock.Acquire(inputRoot);
        ConversationDialogue presentation = null;
        try
        {
            active = presentation = template.CreateTutorialPresentation(parent);
            presentation.Play(content);
            // A missing/empty JSON must never grant an unlock.
            if (!presentation.IsPlaying) yield break;
            while (presentation != null && presentation.IsPlaying) yield return null;
            if (presentation == null || bridge == null) yield break;
            if (stage == Stage.AfterTreatment)
            {
                // Keep base input locked until the separate potion introduction also finishes.
                presentation.Play(potionContent);
                if (!presentation.IsPlaying) yield break;
                while (presentation != null && presentation.IsPlaying) yield return null;
                if (presentation == null || bridge == null) yield break;
            }
            // Separate completion from any heal/button transaction on this frame.
            yield return null;
            bool completed = bridge.Change(state =>
            {
                if (stage == Stage.AfterPotion)
                {
                    state.baseBedDialogueComplete = true;
                    return "침대에서 진행 상황을 저장해 보세요.";
                }
                if (stage == Stage.AfterTreatment) state.baseTreatmentDialogueComplete = true;
                else { state.baseTutorialComplete = true; state.selenaRecruited = true; }
                return stage == Stage.AfterTreatment ? "물약 보관대가 열렸습니다." : "치료구역이 열렸습니다.";
            });
            if (completed && stage == Stage.Arrival)
            {
                var reward = Resources.Load<InventoryItemDefinition>("Story/TutorialRecoveryPotion");
                if (reward != null && bridge.Inventory.Add(reward, 1) != 1)
                {
                    bridge.State.storage.Add(new ItemStack(reward.ItemId, 1));
                    bridge.SetMessage("가방이 가득 차 회복 물약을 창고에 보관했습니다.");
                }
            }
        }
        finally
        {
            inputLock.Dispose();
            if (presentation != null) Destroy(presentation.gameObject);
            active = null;
        }
    }
}

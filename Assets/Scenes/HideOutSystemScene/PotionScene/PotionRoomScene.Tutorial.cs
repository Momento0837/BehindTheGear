using UnityEngine;
using UnityEngine.UI;

namespace BehindTheGear.HideOut
{
    public sealed partial class PotionRoomScene
    {
        private Coroutine enterRoutine;
        private TutorialButtonHighlight potionTutorialHint;
        private Button tutorialBackButton;

        private void UpdatePotionTutorialHint()
        {
            Button target = null;
            if (CanAct && screen != null && screen.gameObject.activeInHierarchy
                && introTime >= introSeconds && enterRoutine == null
                && Player.State.baseTutorialComplete && Player.State.baseTreatmentDialogueComplete)
            {
                if (!Player.State.baseFirstPotionReceived)
                    target = actionButton;
                else if (Player.State.baseBedDialogueComplete && !Player.State.baseBedTutorialComplete)
                    target = tutorialBackButton;
            }
            if (target != null && potionTutorialHint == null)
                potionTutorialHint = gameObject.AddComponent<TutorialButtonHighlight>();
            if (potionTutorialHint != null) potionTutorialHint.SetTarget(target);
        }

        private bool TryShowBedTutorialDialogue()
        {
            if (Player == null || !BaseArrivalTutorial.NeedsBedDialogue(Player.State)
                || !BaseArrivalTutorial.TryShowAfterPotion(this, Player, transform)) return false;

            // The existing story dialogue owns input and text until Ethan finishes speaking.
            if (enterRoutine != null) StopCoroutine(enterRoutine);
            if (lineRoutine != null) StopCoroutine(lineRoutine);
            enterRoutine = lineRoutine = null;
            typing = holding = skipRequested = false;
            if (continueMark != null) continueMark.gameObject.SetActive(false);
            if (dialogueGroup != null)
            {
                dialogueGroup.alpha = 0f;
                dialogueGroup.blocksRaycasts = false;
            }
            potionTutorialHint?.Clear();
            return true;
        }
    }
}

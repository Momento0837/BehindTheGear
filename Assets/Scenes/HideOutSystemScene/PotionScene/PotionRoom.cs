using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BehindTheGear.HideOut
{
    // Potion storage room (PotionScene): the parts of the shared facility room screen (BedRoomScene, facility =
    // Potions) that only this room has. The cabinet shelf holds the two potions while they are ready; "물약 받기" runs the
    // existing HideOutPlayerBridge.ReceivePotions transaction (cooldown, bag space, item definition are checked there),
    // after which the shelf is drawn without the bottles until the wait is over. The storage upgrade (shorter wait) uses
    // the shared upgrade logic with Facility.Potions. UI: a nameplate and two tags hanging from strings (candidate C).
    public sealed partial class BedRoomScene
    {
        public const string PotionScenePath = "Assets/Scenes/HideOutSystemScene/PotionScene/PotionScene.unity";

        private readonly Image[] potionSlots = new Image[2];
        private TMP_Text potionTimer, potionInfo, receiveLabel, receiveHint;
        private RectTransform potionBar, readyGroup, waitGroup;
        private CanvasGroup receiveGroup;
        private float potionBarWidth;

        private BedTalkEvent PotionEnterEvent => PotionsReady ? BedTalkEvent.PotionEnterReady : BedTalkEvent.PotionEnterWaiting;
        private bool PotionsReady => Player != null && Player.Initialized && Player.Now >= Player.State.potionsReadyAt;

        public void ReceivePotions()
        {
            if (!CanAct) return;
            PlayerInputReader.SuppressPointerForCurrentFrame();
            bool ready = PotionsReady;
            Player.ReceivePotions(); // Existing transaction: validates everything, adds the potions once, starts the wait.
            bool received = ready && !PotionsReady;
            ShowSystemMessage(Player.Message);
            Say(received ? BedTalkEvent.PotionReceived : ready ? BedTalkEvent.PotionBagFull : BedTalkEvent.PotionNotReady);
            RefreshAll();
        }

        //            물약 보관대 · Lv 2
        //     벽장 약초실 — 정해진 시간마다 회복 물약 2병
        //        |                      |
        //   [ (o) 수령        ]   [ (o) 강화          ]   card tag (left), brass-riveted metal tag (right)
        //   [ 2병 준비 / 타이머 ]   [ 14:30 → 14:00     ]
        //   [   물약 받기      ]   [ 코인 / 재료, 강화하기 ]
        private void BuildPotionTags(Transform c)
        {
            var rules = Player.Settings.rules;
            levelLabel = ShadowLabel(c, "", 1040, 76, 520, 42, 30, SceneText, TextAlignmentOptions.Center, true);
            ShadowLabel(c, $"벽장 약초실 — 정해진 시간마다 회복 물약 {rules.potionCount}병", 1000, 118, 600, 26, 16, SceneMuted, TextAlignmentOptions.Center);
            Box(c, "String", 1175, 0, 2, 186, stringColor);
            Box(c, "String", 1430, 0, 2, 158, stringColor);

            // Left tag: receive.
            var receive = Tag(c, "Tag - receive", 1052, 170, 246, 300, false, -2.5f);
            float w = 246f;
            Icon(receive, potionIcon, 76, 44, 26, Color.white);
            Label(receive, "수령", 108, 38, 90, 38, 26, inkColor, TextAlignmentOptions.MidlineLeft, true);
            potionInfo = Label(receive, "", 12, 80, w - 24, 52, 16, inkMutedColor, TextAlignmentOptions.Center);
            potionInfo.lineSpacing = 14;

            readyGroup = new GameObject("Ready", typeof(RectTransform)).GetComponent<RectTransform>();
            readyGroup.SetParent(receive, false); Rect(readyGroup, 0, 134, w, 50);
            var potion = Player.Settings.Find(rules.potionId);
            for (int i = 0; i < potionSlots.Length; i++)
            {
                potionSlots[i] = Icon(readyGroup, potion != null && potion.Icon != null ? potion.Icon : potionIcon, 72 + i * 56, 2, 46, Color.white);
            }
            waitGroup = new GameObject("Waiting", typeof(RectTransform)).GetComponent<RectTransform>();
            waitGroup.SetParent(receive, false); Rect(waitGroup, 0, 130, w, 56);
            potionTimer = Label(waitGroup, "00:00", 12, 0, w - 24, 38, 32, inkColor, TextAlignmentOptions.Center, true);
            potionBarWidth = w - 72f;
            Box(waitGroup, "Wait track", 36, 42, potionBarWidth, 8, new Color(.17f, .15f, .12f, .35f));
            potionBar = Box(waitGroup, "Wait fill", 36, 42, potionBarWidth, 8, stampColor).rectTransform;

            var (receiveButton, group) = ShapeButton(receive, "Receive", 20, 196, w - 40, 50, pull, new Color(.17f, .15f, .12f), ReceivePotions);
            actionButton = receiveButton; receiveGroup = group;
            Icon(receiveButton.transform, potionIcon, 34, 13, 24, Color.white);
            receiveLabel = Label(receiveButton.transform, "물약 받기", 64, 0, w - 110, 50, 22, new Color(.94f, .89f, .74f), TextAlignmentOptions.MidlineLeft, true);
            Icon(receive, clockIcon, 26, 260, 16, Color.white);
            receiveHint = Label(receive, "", 48, 254, w - 64, 28, 13, inkMutedColor, TextAlignmentOptions.MidlineLeft);

            // Right tag: upgrade (shorter wait).
            var up = Tag(c, "Tag - upgrade", 1306, 144, 250, 344, true, 2f);
            float uw = 250f;
            foreach (var (rx, ry) in new[] { (12f, 30f), (uw - 20f, 30f), (12f, 344f - 20f), (uw - 20f, 344f - 20f) })
            {
                var rivet = Box(up, "Rivet", rx, ry, 8, 8, new Color(.79f, .74f, .65f)); rivet.sprite = circle;
            }
            Icon(up, upIcon, 82, 44, 26, Color.white);
            Label(up, "강화", 114, 38, 90, 38, 26, TagMetalInk, TextAlignmentOptions.MidlineLeft, true);
            levelText = Label(up, "", 12, 80, uw - 24, 26, 16, TagMetalInk, TextAlignmentOptions.Center);
            Label(up, "약초 선반을 한 칸 더 짜면\n물약이 더 빨리 모여요", 12, 106, uw - 24, 48, 14, TagMetalMuted, TextAlignmentOptions.Center).lineSpacing = 12;
            effectLabel = Label(up, "", 8, 158, uw - 16, 38, 24, TagMetalInk, TextAlignmentOptions.Center, true);
            effectLabel.textWrappingMode = TextWrappingModes.NoWrap;
            Icon(up, clockIcon, 66, 202, 16, Color.white);
            Label(up, "물약 대기 시간", 88, 196, 130, 28, 14, TagMetalMuted, TextAlignmentOptions.MidlineLeft);
            BuildChips(up, 12, 232, uw - 24, true);
            maxedLabel = Label(up, "최대 단계까지 강화했어요.", 12, 236, uw - 24, 40, 15, TagMetalMuted, TextAlignmentOptions.Center);
            maxedLabel.gameObject.SetActive(false);
            var (upgrade, upgradeGroup) = ShapeButton(up, "Upgrade", 22, 286, uw - 44, 46, pull, tagButtonColor, UpgradeBed);
            plusButton = upgrade; plusGroup = upgradeGroup;
            Icon(upgrade.transform, upIcon, 40, 13, 20, Color.white);
            Label(upgrade.transform, "강화하기", 68, 0, uw - 120, 46, 22, inkColor, TextAlignmentOptions.MidlineLeft, true);
        }

        // A tag on a string: hangs from its hole (pivot at the top centre), tilted a little; returns the tag (content parent).
        private Transform Tag(Transform parent, string name, float x, float y, float w, float h, bool metal, float angle)
        {
            var shadow = Box(parent, name + " shadow", x + 5, y + 10, w, h, new Color(0, 0, 0, .45f));
            var tag = Box(parent, name, x, y, w, h, metal ? tagMetalColor : tagCardColor);
            tag.sprite = MakeSprite(CreateTagTexture((int)w, (int)h, metal), Vector4.zero);
            shadow.sprite = tag.sprite;
            foreach (var rect in new[] { tag.rectTransform, shadow.rectTransform })
            {
                Vector2 position = rect.anchoredPosition;
                rect.pivot = new Vector2(.5f, 1f);
                rect.anchoredPosition = position + new Vector2(w * .5f, 0f);
                rect.localEulerAngles = new Vector3(0, 0, angle);
            }
            var hole = Box(tag.transform, "Hole rim", w * .5f - 12f, 10, 24, 24, metal ? new Color(.85f, .66f, .36f) : new Color(.6f, .52f, .35f));
            hole.sprite = circle;
            var dark = Box(hole.transform, "Hole", 5, 5, 14, 14, new Color(.08f, .08f, .08f)); dark.sprite = circle;
            return tag.transform;
        }

        private void RefreshPotions()
        {
            if (potionTimer == null || Player == null || !Player.Initialized) return;
            var rules = Player.Settings.rules;
            double wait = HideOutModel.PotionCooldown(Player.State, rules), left = System.Math.Max(0, Player.State.potionsReadyAt - Player.Now);
            bool ready = left <= 0;
            readyGroup.gameObject.SetActive(ready);
            waitGroup.gameObject.SetActive(!ready);
            potionInfo.text = ready ? $"회복 물약 {rules.potionCount}병이\n준비돼 있어요" : "다음 물약이 모이는 중이에요";
            potionTimer.text = Clock(left);
            potionBar.sizeDelta = new Vector2(potionBarWidth * Mathf.Clamp01(1f - (float)(left / System.Math.Max(1, wait))), 8f);
            receiveLabel.text = ready ? "물약 받기" : "기다리는 중";
            receiveHint.text = ready ? $"받으면 다음 수령까지 {Clock(wait)}" : $"가방에 빈칸 {rules.potionCount}개가 필요해요";
            actionButton.interactable = ready;
            receiveGroup.alpha = ready ? 1f : .45f;
            SetRoomUsed(!ready); // cabinet shelf without the two bottles while waiting
        }
    }
}

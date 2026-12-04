using System;

namespace BehindTheGear.HideOut
{
    public enum PotionTalkEvent
    {
        PotionEnterReady, PotionEnterWaiting, PotionReceived, PotionNotReady,
        PotionBagFull, PotionUpgradeDone, PotionUpgradeShort, PotionUpgradeMaxed
    }

    // Existing authored potion responses; this screen has no external/AI dialogue source.
    internal static class PotionRoomLines
    {
        private static readonly Random Random = new();
        private static string last;
        public static string Get(PotionTalkEvent talkEvent, bool hurt)
        {
            string[] pool = Pool(talkEvent, hurt);
            if (pool.Length == 0) return null;
            int index = Random.Next(pool.Length);
            if (pool.Length > 1 && pool[index] == last) index = (index + 1) % pool.Length;
            return last = pool[index];
        }
        private static string[] Pool(PotionTalkEvent talkEvent, bool hurt)
        {
            switch (talkEvent)
            {
                case PotionTalkEvent.PotionEnterReady:
                    if (hurt) return new[] { "많이 다치셨네요. 물약 챙겨 두었으니 가져가세요.", "두 병 준비해 뒀어요. 지금 꼭 필요해 보여요." };
                    return new[] { "두 병 꽂아 뒀어요. 무리하지 마세요.", "물약 준비됐어요. 나가기 전에 챙겨 가세요.", "선반에 올려 뒀어요. 두 병이에요." };
                case PotionTalkEvent.PotionEnterWaiting:
                    return new[] { "아직 달이는 중이에요. 조금만 기다려 주세요.", "다음 물약은 시간이 좀 걸려요.", "재료를 우려내는 중이에요. 금방 될 거예요." };
                case PotionTalkEvent.PotionReceived:
                    return new[] { "아껴 쓰세요. 다음 건 시간이 걸려요.", "챙기셨죠? 다치기 전에 쓰는 거예요.", "두 병 다 가져가세요. 또 만들어 둘게요." };
                case PotionTalkEvent.PotionNotReady:
                    return new[] { "아직이에요. 시계 보이시죠?", "조금만 더 기다려 주세요." };
                case PotionTalkEvent.PotionBagFull:
                    return new[] { "가방에 자리가 없어 보여요. 비우고 다시 오세요.", "지금은 드릴 수가 없어요. 가방부터 정리해 볼까요?" };
                case PotionTalkEvent.PotionUpgradeDone:
                    return new[] { "선반을 손봤어요. 이제 더 빨리 준비할 수 있어요!", "도구가 좋아지니 달이는 시간이 줄었어요." };
                case PotionTalkEvent.PotionUpgradeShort:
                    return new[] { "재료가 조금 모자라요. 더 모아 오세요.", "이걸로는 부족해요. 다음에 꼭 해 드릴게요." };
                case PotionTalkEvent.PotionUpgradeMaxed:
                    return new[] { "이보다 빨리는 저도 못 만들어요." };
                default: return Array.Empty<string>();
            }
        }
    }
}

using System;

namespace BehindTheGear.HideOut
{
    // Runtime-generated treatment lines with the reviewed Selena pool as a timeout/offline fallback.
    //   Enter          -> clinic visit priority (returned > badly hurt/critical > tired > new gear > clinic ready/cooldown)
    //   HealDone       -> after_heal
    //   HealOnCooldown -> clinic_cooldown
    //   CooldownReady  -> clinic_ready
    // Events the pool has no situation for (heal not needed/unavailable, upgrade results) keep the existing
    // rule-based TreatmentRuleLines unchanged.
    public sealed class SelenaPoolTreatmentLines : ITreatmentDialogueSource
    {
        private readonly HideOutPlayerBridge bridge;
        private readonly ITreatmentDialogueSource fallback;
        private int serial;

        public SelenaPoolTreatmentLines(HideOutPlayerBridge bridge, ITreatmentDialogueSource fallback)
        {
            this.bridge = bridge; this.fallback = fallback;
        }

        public void RequestLine(TreatmentTalkContext context, Action<string> deliver) => RequestLine(context, deliver, null);

        // The room's ticket/lifecycle guard also prevents bookkeeping for a response it will never display.
        public void RequestLine(TreatmentTalkContext context, Action<string> deliver, Func<bool> canDeliver)
        {
            int ticket = ++serial;
            if (deliver == null || canDeliver != null && !canDeliver()) return;
            SelenaLineState? state = context.talkEvent switch
            {
                TreatmentTalkEvent.Enter => SelenaGameState.ChooseClinicVisit(bridge),
                TreatmentTalkEvent.HealDone => SelenaGameState.Collect(bridge, SelenaEvent.AfterHeal),
                TreatmentTalkEvent.HealOnCooldown => SelenaGameState.Collect(bridge, SelenaEvent.ClinicCooldown),
                TreatmentTalkEvent.CooldownReady => SelenaGameState.Collect(bridge, SelenaEvent.ClinicReady),
                _ => null,
            };
            if (!state.HasValue) { fallback?.RequestLine(context, deliver); return; }
            SelenaLineState situation = state.Value;
            SelenaRealtime.Request(bridge, situation, generated =>
            {
                if (ticket != serial || bridge == null || canDeliver != null && !canDeliver()) return;
                string line = generated, slotId = "realtime";
                if (string.IsNullOrEmpty(line)) line = SelenaLinePool.Shared.Pick(situation, out slotId);
                if (string.IsNullOrEmpty(line)) { fallback?.RequestLine(context, deliver); return; }
                deliver(line);
                SelenaGameState.OnSpoken(bridge, situation.eventId);
                SelenaRealtime.NoteSpoken(line);
                UnityEngine.Debug.Log($"[Selena] {situation.eventId} -> {slotId}: {line}");
            });
        }
    }
}

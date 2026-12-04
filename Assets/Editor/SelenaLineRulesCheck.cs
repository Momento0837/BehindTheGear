#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BehindTheGear.HideOut;
using UnityEditor;
using UnityEngine;

// Compares the C# port of the Selena real-time line rules (SelenaLineRules) with answers computed by the Python
// code it was ported from (Selena checkpoint project, runtime_gguf/export_golden.py -> SelenaLineRulesGolden.json):
//   prompts     game state -> slot id and the exact text the model receives
//   slotStates  every representative state of every slot
//   cases       (slot, state, recent lines, candidate) -> the list of reasons it is dropped for
// Everything must match exactly. No model and no server is needed.
//   Menu:  Tools > HideOut > Checks > Selena line rules (Python parity)
//   Batch: -executeMethod SelenaLineRulesCheck.RunBatch   (result in Logs/SelenaLineRules/result.txt)
public static class SelenaLineRulesCheck
{
    private const string GoldenPath = "Assets/Editor/SelenaLineRulesGolden.json";
    private const string ResultFolder = "Logs/SelenaLineRules";

#pragma warning disable 0649 // Filled by JsonUtility.
    [Serializable] private sealed class Golden
    {
        public string pool;
        public int vetted, dropped, pairs;
        public PromptRow[] prompts;
        public StateRow[] slotStates;
        public CaseRow[] cases;
    }
    [Serializable] private sealed class PromptRow
    {
        public string @event, health, stamina, lastMap, gear, gearName, slot, prompt;
        public bool clinicReady, potionReady;
        public string[] recent;
    }
    [Serializable] private class StateRow { public string slot, @event, health, stamina, lastMap, clinicStatus, potionDelivery, gearKind, gearName; }
    [Serializable] private sealed class CaseRow : StateRow { public string text; public string[] recent, reasons; }
#pragma warning restore 0649

    [MenuItem("Tools/HideOut/Checks/Selena line rules (Python parity)")]
    private static void RunFromMenu() => Debug.Log(Run(out _));

    public static void RunBatch()
    {
        string report;
        bool ok;
        try { report = Run(out ok); }
        catch (Exception e) { report = "FAILED (exception)\n" + e; ok = false; }
        Directory.CreateDirectory(ResultFolder);
        File.WriteAllText(ResultFolder + "/result.txt", report, new UTF8Encoding(false));
        Debug.Log(report);
        EditorApplication.Exit(ok ? 0 : 1);
    }

    private static string Text(string resource)
    {
        var asset = Resources.Load<TextAsset>(resource);
        if (asset == null) throw new FileNotFoundException("Missing Resources/" + resource);
        return asset.text;
    }

    private static string Flat(string slot, SelenaModelState s)
        => string.Join("|", slot, s.eventId, s.health, s.stamina, s.lastMap, s.clinicStatus ?? "", s.potionDelivery ?? "", s.gearKind, s.gearName);

    private static string Flat(StateRow r)
        => string.Join("|", r.slot, r.@event, r.health, r.stamina, r.lastMap, r.clinicStatus ?? "", r.potionDelivery ?? "", r.gearKind ?? "", r.gearName ?? "");

    private static SelenaModelState State(StateRow r) => new SelenaModelState
    {
        eventId = r.@event, health = r.health, stamina = r.stamina, lastMap = r.lastMap ?? "",
        clinicStatus = string.IsNullOrEmpty(r.clinicStatus) ? null : r.clinicStatus,
        potionDelivery = string.IsNullOrEmpty(r.potionDelivery) ? null : r.potionDelivery,
        gearKind = r.gearKind ?? "", gearName = r.gearName ?? "",
    };

    public static string Run(out bool ok)
    {
        var golden = JsonUtility.FromJson<Golden>(File.ReadAllText(GoldenPath, Encoding.UTF8));
        var started = DateTime.Now;
        var rules = new SelenaLineRules(Text(SelenaLineRules.SlotsResource), Text(SelenaLineRules.CheckPoolResource), Text(SelenaLineRules.PromptResource));
        double buildMs = (DateTime.Now - started).TotalMilliseconds;
        var failures = new List<string>();
        void Fail(string kind, string detail) { if (failures.Count < 40) failures.Add(kind + ": " + detail); else if (failures.Count == 40) failures.Add("..."); }

        int dictionaryBad = 0;
        if (rules.VettedCount != golden.vetted || rules.DroppedCount != golden.dropped || rules.PairCount != golden.pairs)
        {
            dictionaryBad = 1;
            Fail("dictionary", $"vetted {rules.VettedCount}/{golden.vetted}, dropped {rules.DroppedCount}/{golden.dropped}, pairs {rules.PairCount}/{golden.pairs}");
        }

        int promptBad = 0;
        foreach (var p in golden.prompts)
        {
            var raw = SelenaLineRules.FromGame(new SelenaLineState
            {
                eventId = p.@event, health = p.health, stamina = p.stamina, clinicReady = p.clinicReady, potionReady = p.potionReady,
                lastMap = p.lastMap, gear = p.gear,
            }, p.gearName);
            var slot = rules.Resolve(raw);
            string slotId = slot?.id ?? "";
            string prompt = slot == null ? "" : rules.Prompt(rules.Model(raw, slot), p.recent);
            if (slotId == p.slot && prompt == p.prompt) continue;
            promptBad++;
            Fail("prompt", $"{p.@event}/{p.health}/{p.stamina}/{p.lastMap}/{p.gear} slot {slotId} (expected {p.slot})" + (slotId == p.slot ? "\n  got:      " + Tail(prompt, p.prompt) + "\n  expected: " + Tail(p.prompt, prompt) : ""));
        }

        int stateBad = 0;
        var got = new List<string>();
        foreach (var slot in rules.Slots) foreach (var st in rules.SlotStates(slot)) got.Add(Flat(slot.id, st));
        if (got.Count != golden.slotStates.Length) { stateBad++; Fail("slotStates", $"count {got.Count} (expected {golden.slotStates.Length})"); }
        for (int i = 0; i < Math.Min(got.Count, golden.slotStates.Length); i++)
            if (got[i] != Flat(golden.slotStates[i])) { stateBad++; Fail("slotStates", got[i] + "  (expected " + Flat(golden.slotStates[i]) + ")"); }

        int caseBad = 0;
        var wrongReasons = new SortedDictionary<string, int>();
        started = DateTime.Now;
        foreach (var c in golden.cases)
        {
            var reasons = rules.Problems(c.text, State(c), c.recent, c.slot);
            string a = string.Join(",", reasons), b = string.Join(",", c.reasons ?? Array.Empty<string>());
            if (a == b) continue;
            caseBad++;
            var expected = new HashSet<string>(c.reasons ?? Array.Empty<string>());
            foreach (string r in reasons) if (!expected.Contains(r)) Count(wrongReasons, "+" + r);
            foreach (string r in expected) if (!reasons.Contains(r)) Count(wrongReasons, "-" + r);
            Fail("case", $"{Flat(c)} recent[{string.Join(" / ", c.recent ?? Array.Empty<string>())}]\n  text:     {c.text}\n  got:      {a}\n  expected: {b}");
        }
        double caseMs = (DateTime.Now - started).TotalMilliseconds;

        ok = dictionaryBad + promptBad + stateBad + caseBad == 0;
        var sb = new StringBuilder();
        sb.AppendLine(ok ? "PASSED" : "FAILED");
        sb.AppendLine($"golden pool: {golden.pool}");
        sb.AppendLine($"dictionary: vetted {rules.VettedCount}, dropped {rules.DroppedCount}, word pairs {rules.PairCount} (mismatch {dictionaryBad}), built in {buildMs:0} ms");
        sb.AppendLine($"prompts: {golden.prompts.Length - promptBad}/{golden.prompts.Length} identical");
        sb.AppendLine($"slot states: {golden.slotStates.Length - stateBad}/{golden.slotStates.Length} identical");
        sb.AppendLine($"cases: {golden.cases.Length - caseBad}/{golden.cases.Length} identical ({caseMs / Math.Max(1, golden.cases.Length):0.000} ms per candidate)");
        foreach (var pair in wrongReasons) sb.AppendLine($"  {pair.Key}: {pair.Value}");
        foreach (string f in failures) sb.AppendLine(f);
        return sb.ToString();
    }

    private static void Count(SortedDictionary<string, int> counts, string key) => counts[key] = counts.TryGetValue(key, out int n) ? n + 1 : 1;

    // The part of a around the first place it differs from b.
    private static string Tail(string a, string b)
    {
        int i = 0;
        while (i < a.Length && i < b.Length && a[i] == b[i]) i++;
        int from = Math.Max(0, i - 30);
        return "…" + a.Substring(from, Math.Min(90, a.Length - from)).Replace("\n", "\\n");
    }
}
#endif

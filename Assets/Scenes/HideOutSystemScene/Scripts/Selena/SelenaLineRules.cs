using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace BehindTheGear.HideOut
{
    // What the game knows when it asks for a line (the body of the Python server's POST /line).
    // clinicStatus / potionDelivery: "ready", "cooldown_wait", "cooldown_soon" or empty (not given).
    public struct SelenaRawState
    {
        public string eventId, health, stamina, clinicStatus, potionDelivery, lastMap, gearKind, gearName;
    }

    // The slot's representative state: exactly what the model is shown and what a candidate is checked against.
    // clinicStatus / potionDelivery are null when the slot does not depend on that facility.
    public sealed class SelenaModelState
    {
        public string eventId, health, stamina, lastMap, clinicStatus, potionDelivery, gearKind = string.Empty, gearName = string.Empty;
    }

    // C# port of the Selena checkpoint project's real-time line rules, so the game needs no Python server:
    //     Training/generative/line_service.py   slot lookup, representative state, validator
    //     situation_v7.py, observation_v6.py, common.py, selena_prompt_v7.txt   model input and guards
    // Nothing here is tuned for the game: it must give the same answers as the Python code for the same input
    // (Assets/Editor/SelenaLineRulesCheck.cs compares both on the model's own candidates and on every pool line).
    // A candidate is never rewritten. It passes or it is dropped.
    // After construction the object is read-only, so Problems / Prompt may be called from a worker thread.
    public sealed class SelenaLineRules
    {
        public const string SlotsResource = "Dialogue/Selena/selena_line_slots";
        // The pool the model was trained on (7e). Only used to build the expression dictionary and the per-slot
        // content rules. The lines the game shows when the model has nothing still come from SelenaLinePool.
        public const string CheckPoolResource = "Dialogue/Selena/selena_line_check_pool";
        public const string PromptResource = "Dialogue/Selena/selena_prompt_v7";
        public const int MaxRecent = 2;

        [Serializable] public sealed class GenState
        {
            public string @event, apparentHealth, apparentStamina, lastMap, clinicStatus, potionDelivery, newEquipment, cloakDescription, weaponName;
        }
        [Serializable] public sealed class Slot
        {
            public string id, @event, health, stamina, clinic, potion, map, gear, description;
            public GenState gen_state;
        }
        [Serializable] private sealed class SlotFile { public Slot[] slots = Array.Empty<Slot>(); }

        private static SelenaLineRules shared;
        private static bool loadTried;
        // null when a resource is missing or unreadable: real-time lines then stay off and the line pool is used.
        public static SelenaLineRules Shared
        {
            get
            {
                if (loadTried) return shared;
                loadTried = true;
                try { shared = Load(); }
                catch (Exception e) { Debug.LogWarning($"[Selena] Real-time line rules could not be read: {e.Message}"); shared = null; }
                return shared;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetShared() { shared = null; loadTried = false; }

        private static SelenaLineRules Load()
        {
            var slots = Resources.Load<TextAsset>(SlotsResource);
            var pool = Resources.Load<TextAsset>(CheckPoolResource);
            var prompt = Resources.Load<TextAsset>(PromptResource);
            if (slots == null || pool == null || prompt == null) return null;
            return new SelenaLineRules(slots.text, pool.text, prompt.text);
        }

        public IReadOnlyList<Slot> Slots => slots;
        public int VettedCount { get; private set; }
        public int DroppedCount { get; private set; }
        public int PairCount => pairs.Count;

        private readonly Slot[] slots;
        private readonly string systemPrompt;
        private readonly HashSet<string> pairs = new();
        private readonly Dictionary<string, HashSet<string>> must = new(), may = new();

        // slotsJson: line_slots.json (a JSON array). poolJson: the 7e line pool. promptText: selena_prompt_v7.txt.
        public SelenaLineRules(string slotsJson, string poolJson, string promptText)
        {
            slots = JsonUtility.FromJson<SlotFile>("{\"slots\":" + slotsJson.Trim().TrimStart('﻿') + "}").slots ?? Array.Empty<Slot>();
            systemPrompt = promptText.Replace("\r\n", "\n").Replace('\r', '\n').Trim().TrimStart('﻿');
            var pool = JsonUtility.FromJson<SelenaLinePoolData>(poolJson);
            var lines = new Dictionary<string, string[]>();
            foreach (var x in pool.slots ?? Array.Empty<SelenaLineSlot>())
                if (x != null && x.id != null) lines[x.id] = x.lines ?? Array.Empty<string>();

            // split_pool + Validator.__init__: only pool lines that pass today's rules feed the dictionary.
            var seen = new Dictionary<string, Dictionary<string, HashSet<string>>>();
            foreach (var slot in slots)
            {
                if (!lines.TryGetValue(slot.id, out var slotLines)) continue;
                foreach (string text in slotLines)
                {
                    if (string.IsNullOrWhiteSpace(text)) continue;
                    bool ok = false;
                    foreach (var st in SlotStates(slot))
                    {
                        if (RuleProblems(text, st).Count > 0) continue;
                        ok = true; VettedCount++;
                        foreach (bool withGear in new[] { true, false })
                            foreach (var words in Sentences(text, withGear ? st.gearName : string.Empty))
                                AddBigrams(words, pairs);
                        if (!seen.TryGetValue(slot.id, out var bySlot)) seen[slot.id] = bySlot = new Dictionary<string, HashSet<string>>();
                        bySlot[Key(text)] = Topics(text, st);
                    }
                    if (!ok) DroppedCount++;
                }
            }
            foreach (var pair in seen)
            {
                HashSet<string> all = null, any = new HashSet<string>();
                foreach (var topics in pair.Value.Values)
                {
                    if (all == null) all = new HashSet<string>(topics); else all.IntersectWith(topics);
                    any.UnionWith(topics);
                }
                must[pair.Key] = all ?? new HashSet<string>();
                may[pair.Key] = any;
            }
        }

        // ---------- Slot lookup and representative state (line_service: norm, matches, resolve, model_state) ----------

        private static readonly string[] Maps = { "포레스트", "가베지", "마켓", "거주구역" };
        private static readonly string[] Events = { "returned", "clinic_ready", "clinic_cooldown", "after_heal", "potion_refilled", "new_equipment", "leaving", "tired" };
        private const string DefaultCloak = "헤진 망토", DefaultWeapon = "연습용 무기";

        // The game's banded state in the shape the Python server's /line received (SelenaRealtime's old request body).
        public static SelenaRawState FromGame(SelenaLineState s, string gearName) => new SelenaRawState
        {
            eventId = s.eventId, health = s.health, stamina = s.stamina,
            clinicStatus = s.clinicReady ? "ready" : "cooldown_wait", potionDelivery = s.potionReady ? "ready" : "cooldown_wait",
            lastMap = s.lastMap, gearKind = s.gear, gearName = gearName,
        };

        private struct Norm { public string eventId, health, stamina, clinic, potion, map, gear; }

        private static SelenaRawState WithEventFacility(SelenaRawState s)
        {
            if (s.eventId == "clinic_ready") s.clinicStatus = "ready";
            if (s.eventId == "potion_refilled") s.potionDelivery = "ready";
            if ((s.eventId == "clinic_cooldown" || s.eventId == "after_heal") && s.clinicStatus != "cooldown_soon" && s.clinicStatus != "cooldown_wait")
                s.clinicStatus = "cooldown_wait";
            return s;
        }

        private static string GearKind(SelenaRawState s)
        {
            if (s.gearKind == "cloak" || s.gearKind == "weapon") return s.gearKind;
            string item = s.gearName ?? string.Empty;
            return item.Contains("망토") ? "cloak" : item.Length > 0 ? "weapon" : string.Empty;
        }

        private static Norm Normalize(SelenaRawState s)
        {
            string h = string.IsNullOrEmpty(s.health) ? "healthy" : s.health;
            string st = string.IsNullOrEmpty(s.stamina) ? "fresh" : s.stamina;
            if (s.eventId == "tired" && (st == "fresh" || st == "unknown")) st = "tired";
            return new Norm
            {
                eventId = s.eventId, health = h == "unknown" ? "healthy" : h, stamina = st == "unknown" ? "fresh" : st,
                clinic = s.clinicStatus == "ready" ? "ready" : "wait", potion = s.potionDelivery == "ready" ? "ready" : "none",
                map = Array.IndexOf(Maps, s.lastMap) >= 0 ? s.lastMap : string.Empty, gear = GearKind(s),
            };
        }

        private static bool Matches(Slot x, Norm n)
        {
            if (x.@event != n.eventId) return false;
            if (x.health == "badly_hurt+" ? n.health != "badly_hurt" && n.health != "critical" : x.health != n.health) return false;
            if (x.stamina != "any" && (x.stamina == "tired+" ? n.stamina != "tired" && n.stamina != "exhausted" : x.stamina != n.stamina)) return false;
            return Any(x.clinic, n.clinic) && Any(x.potion, n.potion) && Any(x.map, n.map) && Any(x.gear, n.gear);
        }

        private static bool Any(string condition, string value) => condition == "any" || (condition ?? string.Empty) == value;

        // null: not one of the eight situations, or no slot for this state.
        public Slot Resolve(SelenaRawState state)
        {
            if (Array.IndexOf(Events, state.eventId) < 0) return null;
            var n = Normalize(WithEventFacility(state));
            foreach (var slot in slots) if (Matches(slot, n)) return slot;
            return null;
        }

        public SelenaModelState Model(SelenaRawState state, Slot slot)
        {
            state = WithEventFacility(state);
            var n = Normalize(state);
            var st = new SelenaModelState
            {
                eventId = slot.@event, health = n.health,
                stamina = slot.stamina != "any" ? n.stamina : "fresh",
                lastMap = slot.map != "any" ? n.map : string.Empty,
            };
            if (slot.clinic != "any")
            {
                bool soon = (slot.@event == "potion_refilled" || slot.@event == "tired") && state.clinicStatus == "cooldown_soon";
                st.clinicStatus = slot.clinic == "ready" ? "ready" : soon ? "cooldown_soon" : "cooldown_wait";
            }
            if (slot.potion != "any") st.potionDelivery = slot.potion == "ready" ? "ready" : "cooldown_wait";
            if (slot.@event == "after_heal" && st.clinicStatus == null) st.clinicStatus = "cooldown_wait";
            if (slot.gear != "any")
            {
                string name = CleanText(state.gearName, 32);
                st.gearKind = slot.gear;
                st.gearName = name.Length > 0 ? name : slot.gear == "cloak" ? DefaultCloak : DefaultWeapon;
            }
            return st;
        }

        // Every representative state one slot covers (line_service.slot_states).
        public List<SelenaModelState> SlotStates(Slot slot)
        {
            var g = slot.gen_state ?? new GenState();
            var baseState = new SelenaRawState
            {
                eventId = g.@event, lastMap = g.lastMap, potionDelivery = g.potionDelivery, gearName = g.newEquipment,
                gearKind = string.IsNullOrEmpty(g.newEquipment) ? string.Empty
                    : g.newEquipment == g.cloakDescription ? "cloak" : g.newEquipment == g.weaponName ? "weapon" : string.Empty,
            };
            string[] healths = slot.health == "badly_hurt+" ? new[] { "badly_hurt", "critical" } : new[] { slot.health };
            string[] staminas = slot.stamina == "tired+" ? new[] { "tired", "exhausted" } : new[] { g.apparentStamina };
            bool bothWaits = slot.clinic == "wait" && (slot.@event == "potion_refilled" || slot.@event == "tired");
            string[] clinics = bothWaits ? new[] { "cooldown_wait", "cooldown_soon" } : new[] { string.IsNullOrEmpty(g.clinicStatus) ? null : g.clinicStatus };
            var list = new List<SelenaModelState>();
            foreach (string h in healths)
                foreach (string s in staminas)
                    foreach (string c in clinics)
                    {
                        var raw = baseState;
                        raw.health = h; raw.stamina = s; raw.clinicStatus = c;
                        list.Add(Model(raw, slot));
                    }
            return list;
        }

        // ---------- Model input (situation_v7.messages_for_v7 through the Qwen3 chat template, thinking off) ----------

        private static string ObsClinic(SelenaModelState st)
        {
            if (st.eventId == "clinic_ready") return "ready";
            if (st.eventId == "clinic_cooldown" && st.clinicStatus != "cooldown_soon" && st.clinicStatus != "cooldown_wait") return "cooldown_wait";
            return st.clinicStatus ?? "unknown";
        }

        private static string ObsPotion(SelenaModelState st) => st.eventId == "potion_refilled" ? "ready" : st.potionDelivery ?? "unknown";
        private static string ObsNewEquipment(SelenaModelState st) => st.eventId == "new_equipment" ? st.gearName : string.Empty;

        private static string HealthText(string health) => health switch
        {
            "healthy" => "건강해 보여요", "slightly_hurt" => "가볍게 다친 것 같아요", "hurt" => "아파 보여요",
            "badly_hurt" => "많이 다쳐 보여요", "critical" => "몹시 위태로워 보여요", _ => "건강 상태는 확실하지 않아요",
        };

        // 7h: Selena says '응급 처치' (first aid), not the facility name, so the observation line uses it too (situation_v7.AID_TEXT).
        private static string AidText(string status) => status switch
        {
            "locked" => "아직 받을 수 없어요", "ready" => "지금 바로 받을 수 있어요", "cooldown_soon" => "곧 다시 받을 수 있어요",
            "cooldown_wait" => "다시 받으려면 조금 기다려야 해요", _ => "상태를 몰라요",
        };

        private static string PotionText(string status) => status switch
        {
            "locked" => "아직 잠겨 있어요", "ready" => "물약이 준비돼 있어요", "cooldown_soon" => "물약 배송 중이에요. 곧 도착해요",
            "cooldown_wait" => "물약 배송 중이에요. 조금 기다려야 해요", _ => "상태를 몰라요",
        };

        private static string Situation(SelenaModelState st)
        {
            switch (st.eventId)
            {
                case "returned": return $"상황: 이든이 {(st.lastMap.Length > 0 ? st.lastMap + "에서" : "필드에서")} 기지로 돌아와 셀레나에게 왔어요.";
                case "new_equipment":
                    string item = ObsNewEquipment(st);
                    return $"상황: 이든이 {(item.Length > 0 ? "'" + item + "'" : "새 장비")}를 새로 장착하고 셀레나에게 왔어요.";
                case "clinic_ready": return "상황: 이든이 응급 처치를 받으러 왔어요.";
                case "clinic_cooldown": return "상황: 이든이 응급 처치를 받으러 왔지만 아직 준비되지 않았어요.";
                case "after_heal": return "상황: 이든이 방금 응급 처치를 받았어요.";
                case "potion_refilled": return "상황: 이든이 보관대를 보고 있는 사이에 물약이 채워졌어요.";
                case "leaving": return "상황: 이든이 기지를 나서 필드로 나가려고 해요.";
                default: return "상황: 이든이 지친 채로 셀레나에게 왔어요.";
            }
        }

        private static string CleanMessage(string text)
        {
            text = text.Trim();
            if (text.Length > 240) text = text.Substring(0, 240);
            return text.Replace("<|", "‹|").Replace("<think>", "‹think›").Replace("</think>", "‹/think›");
        }

        // The last two non-empty recent lines, as the model is shown them.
        public static List<string> CleanRecent(IEnumerable<string> recent)
        {
            var list = new List<string>();
            if (recent != null)
                foreach (string x in recent)
                {
                    if (string.IsNullOrWhiteSpace(x)) continue;
                    string c = CleanMessage(x);
                    list.Add(c.Length > 60 ? c.Substring(0, 60) : c);
                }
            if (list.Count > MaxRecent) list.RemoveRange(0, list.Count - MaxRecent);
            return list;
        }

        // The exact text the model was trained on. The empty think block at the end belongs to it.
        public string Prompt(SelenaModelState st, IEnumerable<string> recent)
        {
            var sb = new StringBuilder(1400);
            sb.Append("<|im_start|>system\n").Append(systemPrompt).Append("\n\n현재 관측:\n");
            sb.Append("이든이 앞에 있어요. ").Append(HealthText(st.health)).Append('.');
            if (st.stamina == "tired") sb.Append(" 기운: 숨이 조금 차 보여요.");
            else if (st.stamina == "exhausted") sb.Append(" 기운: 숨이 많이 차고 힘이 없어 보여요.");
            sb.Append(" 장착한 장비: ");
            if (st.gearKind == "cloak") sb.Append("망토(").Append(st.gearName).Append(')');
            else if (st.gearKind == "weapon") sb.Append("무기(").Append(st.gearName).Append(')');
            else sb.Append("보이는 것 없음");
            sb.Append(". 장소: 기지. 다녀온 곳: ").Append(st.lastMap.Length > 0 ? st.lastMap : "모름").Append('.');
            sb.Append(" 현재 목표: 알려진 목표 없음. 응급 처치: ").Append(AidText(ObsClinic(st))).Append('.');
            sb.Append(" 물약 보관대: ").Append(PotionText(ObsPotion(st))).Append(". 이든이 가진 물약: 몰라요.");
            var said = CleanRecent(recent);
            if (said.Count > 0)
            {
                sb.Append(" 최근에 한 말: ");
                for (int i = 0; i < said.Count; i++) sb.Append(i > 0 ? " / " : string.Empty).Append('\'').Append(said[i]).Append('\'');
                sb.Append('.');
            }
            sb.Append("<|im_end|>\n<|im_start|>user\n").Append(Situation(st)).Append("<|im_end|>\n<|im_start|>assistant\n<think>\n\n</think>\n\n");
            return sb.ToString();
        }

        // ---------- Validator (line_service.Validator and the guards it calls) ----------

        private const RegexOptions Opt = RegexOptions.CultureInvariant;
        private static Regex R(string pattern) => new Regex(pattern, Opt);

        private static readonly Regex ValidChars = R(@"\A[가-힣ㄱ-ㆎ0-9 ·.,!?<]+\z");
        private static readonly Regex GuardBase = R(@"\d|체력 수치|경험치|레벨|골절|출혈|피를 흘리|퀘스트 완료|임무[^.!?]{0,10}(?:성공했|완수했|끝냈)|보상[^.!?]{0,10}(?:받았|지급됐)");
        private static readonly Regex GuardIll = R(@"아파 보|다쳐 보|많이 다친|힘들어 보");
        private static readonly Regex GuardWound = R(@"상처가 (?:보여|보이네요|보이는군)|상처를 봤");
        private static readonly Regex GuardBandage = R(@"붕대가 (?:보여|보이네요|보이는군)|붕대를 하셨|붕대를 감으셨");
        private static readonly Regex GuardWeapon = R(@"무기[가는] (?:보여|보이네요|보이는군)|무기를 챙기셨");
        private static readonly Regex GuardCloak = R(@"망토[가는] (?:보여|보이네요|보이는군)|망토를 두르셨|망토를 챙기셨");
        private static readonly Regex PotionPromise = R(@"물약[^.!?]{0,10}(?:드릴게|드릴께|드릴까|줄게|드려요|드리겠|갖다|가져다|가져올|구해 ?드|구해 ?올|챙겨 ?드)|(?:구해|가져다|갖다|챙겨) ?드릴게");
        private static readonly string[] Colors = { "황갈색", "갈색", "검은", "검정", "빨간", "붉은", "파란", "푸른", "하얀", "흰", "초록", "회색", "노란" };
        private static readonly Regex[] ColorCloak = Array.ConvertAll(Colors, c => R(c + @"\s?망토|망토[^.!?]{0,6}" + c));
        private static readonly Regex ForbiddenV7 = R(@"마나|기력 수치|바로 기지로|곧장 기지로|즉시 귀환|바로 돌아올 수|금방 돌아올 수 있|(?:제가|내가)\s?치료해|치료해 ?(?:드릴|줄)게|고쳐 ?(?:드릴|줄)게|처치해 ?(?:드릴|줄)게");
        private static readonly (string map, string[] words)[] MapWords =
        {
            ("포레스트", new[] { "포레스트", "숲" }), ("가베지", new[] { "가베지", "쓰레기장", "쓰레기 더미" }),
            ("마켓", new[] { "마켓", "시장" }), ("거주구역", new[] { "거주구역" }),
        };
        // Every map word, longest first (line_service.ALL_MAP_WORDS).
        private static readonly string[] AllMapWords = { "쓰레기 더미", "쓰레기장", "거주구역", "포레스트", "가베지", "마켓", "시장", "숲" };

        private static string[] WordsFor(string map)
        {
            foreach (var (name, words) in MapWords) if (name == map) return words;
            return Array.Empty<string>();
        }

        // (name, pattern, only for a healthy return)
        private static readonly (string name, Regex rx, bool healthyReturnOnly)[] StyleRules =
        {
            ("non_korean", R(@"[A-Za-z一-鿿぀-ヿ]"), false),
            ("broken_hangul", R(@"[ᄀ-ᇿㄱ-ㆎ]"), false),
            ("guest_greeting", R(@"어서 오세요"), false),
            ("game_term", R(@"쿨타임|쿨다운|체력 수치"), false),
            ("honorific_name", R(@"이든씨"), false),
            ("odd_honorific", R(@"기다리셔요|하셔요"), false),
            ("booth_word", R(@"부스"), false), // 7h: say '응급 처치', not the facility name
            ("booth_person", R(@"부스[가는]? ?(?:아직 )?쉬(?:는|고|어)"), false),
            ("double_cause", R(@"으니,? [^.!?]*있으니"), false), // 7h: '다치셨으니 응급 처치가 준비돼 있으니'
            ("weapon_eat", R(@"무기를 (?:새로 )?드셨|무기를 드세|장비를 드셨"), false),
            ("cloak_wear", R(@"망토를 (?:꼼꼼히 )?입(?:으|었)"), false),
            ("potion_came", R(@"물약이 (?:새로 |마침 )?왔어요|물약이 들어왔"), false),
            ("hard_command", R(@"(?:^|[\s,.!?·])(?:써요|챙겨요|누워요|받아요|앉아요)(?:[.!?·]|$)"), false),
            ("worry_when_healthy", R(@"괜찮으세요|괜찮으신가요|무리하지 마|무슨 일 있었|무슨 일이 있었|다친 데는 없으세요|다친 데는 없으시죠|다친 데는 없으신가요|다치셨나"), true),
        };

        private const string Little = @"(?:조금|좀|살짝|약간|가볍게)";
        private static readonly Regex LittleHurt = R(Little + @" 다[치친]");
        private static readonly Regex MuchHurt = R(@"많이 (?:다[치친쳤]|아파)");
        private static readonly Regex Critical = R(@"위태|큰일");
        private static readonly Regex HurtTalk = R(@"다치셨|다치신|다치시고|다친 (?:곳|데)[은는]? 치료|치료부터|치료받|처치부터|처치[를는] (?:지금 |바로 |당장 |얼른 )*받으(?:세요|시면)|처치를 받고|처치[가는] (?:지금 )?준비(?:돼|되어) 있으니,? (?:지금 |바로 |얼른 )*받으세요");
        private static readonly Regex MuchTired = R(@"많이 (?:지치|지쳐)|숨[이도] 많이");
        private static readonly Regex LittleTired = R(@"(?:조금|좀|살짝) (?:지치|지쳐)|숨[이도] (?:조금|좀|살짝)");
        private static readonly Regex TreatNow = R(@"치료부터 받|치료받으세요|치료를 받으세요|부스(?:를|부터| 시설을)? ?(?:지금 |바로 |당장 |얼른 )*(?:이용하|쓰세요|쓰실 수|쓸 수 있)|부스[가는] (?:지금 )?(?:준비돼 있|준비됐|준비되어 있)|처치(?:를|부터)? ?(?:지금 |바로 |당장 |얼른 )*(?:받으세요|받으실 수|받을 수 있)|처치[가는] (?:지금 )?(?:준비돼 있|준비됐|준비되어 있)");
        private static readonly Regex TreatLater = R(@"준비되면|준비될 때|열리면|열릴 때|다시 쓸 수 있을 때|다시 받으실 수 있을 때|다시 받으시려면|곧 ");
        private static readonly Regex WaitWords = R(@"기다|아직|곧|준비 중|준비될|준비되|열릴|열리|다시 쓸|물약|보관대|쉬|앉|참|버텨|무리하지");
        private static readonly Regex CareWords = R(@"치료|처치|살펴|물약|보관대|쉬|앉|기다|무리하지|회복|챙기|몸부터|숨");
        private static readonly Regex LeaveWords = R(@"치료|처치|무사히|물약|쉬|안 돼|위험|큰일|챙기|무리하지");
        private static readonly Regex TiredWords = R(@"숨[이도을만부]|지치|지쳐|힘이 (?:하나도 )?없");
        private static readonly Regex SendOff = R(@"조심히|조심해서|잘 다녀|다녀오세요|다녀와요|기다리고 있을게");
        private static readonly Regex Fine = R(@"무사하|무사해|멀쩡|다친 (?:데|곳)[는은도]? ?없|다친 데 없이|다행|안심");
        private static readonly Regex Healed = R(@"다 (?:나으|나았)[^.!?]*([.!?]|$)");
        private static readonly Regex BoothInfo = R(@"(?:부스|처치)[는가를]? ?(?:지금 |바로 )*(?:쓸 수 있어요|받으실 수 있어요|받을 수 있어요|준비돼 있어요|준비됐어요)");
        private static readonly Regex TreatAdvice = R(@"치료부터|치료받|이용하세요|처치(?:를|부터)? ?(?:지금 |바로 |당장 |얼른 |먼저 )*받으세요|있으니,? (?:얼른 |바로 |지금 )?받으세요");
        private static readonly Regex ReturnGreeting = R(@"다녀오셨|돌아오셨");
        private static readonly Regex TreatOrLook = R(@"치료|처치|살펴");
        private static readonly Regex GearWord = R(@"망토|무기|장비");
        private static readonly Regex AdviceWord = R(@"[가-힣]+세요");

        private static readonly Regex Punct = R(@"[\s.,!?·…~]+");
        private static readonly Regex SentenceEnd = R(@"[.!?]+");
        private static readonly Regex InnerPunct = R(@"[,·…~]+");
        private static readonly (Regex rx, string to)[] JosaPairs =
        {
            (R(@"([ⓖⓜ])을(?=[\s.,!?·…~]|$)"), "${1}를"), (R(@"([ⓖⓜ])이(?=[\s.,!?·…~]|$)"), "${1}가"),
            (R(@"([ⓖⓜ])은(?=[\s.,!?·…~]|$)"), "${1}는"), (R(@"([ⓖⓜ])과(?=[\s.,!?·…~]|$)"), "${1}와"),
            (R(@"([ⓖⓜ])으로(?=[\s.,!?·…~]|$)"), "${1}로"),
        };

        private static readonly (string name, Regex rx)[] TopicRules =
        {
            ("treat", R(@"치료|처치")), ("potion", R(@"물약|보관대")), ("rest", R(@"쉬|앉|숨(?:을|만|부터|이나)? ?(?:좀 )?(?:돌리|고르)|푹")),
            ("wait", R(@"기다|준비 중|준비되|준비될|아직")), ("injury", R(@"다치|다친|아파|상처")), ("tired", R(@"지치|지쳐|숨")),
            ("send_off", R(@"다녀오세요|다녀와요|조심히|조심해서")), ("fine", Fine), ("return_safely", R(@"무사히")),
            ("healed", R(@"나으|나았|낫")), ("better", R(@"나아")), ("gear", GearWord), ("stop", R(@"나가시|안 돼|위험|큰일")),
        };

        private static readonly Regex KeyHint = R(@"[A-Za-z]+\s*키(?:를 눌러|로)\s*");

        // observation_v6.clean_text: Hangul and single spaces only.
        public static string CleanText(string value, int limit)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            value = KeyHint.Replace(value, string.Empty);
            var sb = new StringBuilder(value.Length);
            foreach (char ch in value) sb.Append(ch >= '가' && ch <= '힣' ? ch : ' ');
            string joined = string.Join(" ", sb.ToString().Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
            return joined.Length > limit ? joined.Substring(0, limit) : joined;
        }

        // Text without spaces and punctuation: two lines with the same key are the same sentence.
        public static string Key(string text) => Punct.Replace(text ?? string.Empty, string.Empty);

        // common.valid_line: one or two lines, allowed characters only, 60 characters (40 without spaces) at most.
        public static bool ValidLine(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            string[] parts = text.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None);
            if (parts.Length > 2) return false;
            int length = 0, solid = 0;
            foreach (string p in parts)
            {
                if (!ValidChars.IsMatch(p)) return false;
                length += p.Length;
                foreach (char c in p) if (c != ' ') solid++;
            }
            return length <= 60 && solid <= 40;
        }

        // guard_v7 -> guard_v6 -> guard. Eden always stands in front of Selena here, and no wound / bandage / limp
        // cue is ever sent, so those parts of the guards are fixed.
        private static bool Guard(string text, SelenaModelState st)
        {
            if (GuardBase.IsMatch(text)) return false;
            if (st.health == "healthy" && GuardIll.IsMatch(text)) return false;
            if (GuardWound.IsMatch(text) || GuardBandage.IsMatch(text) || text.Contains("절뚝")) return false;
            if (st.gearKind != "weapon" && GuardWeapon.IsMatch(text)) return false;
            if (st.gearKind != "cloak" && GuardCloak.IsMatch(text)) return false;
            if (PotionPromise.IsMatch(text)) return false;
            string cloak = st.gearKind == "cloak" ? st.gearName : string.Empty;
            for (int i = 0; i < Colors.Length; i++)
                if (text.Contains(Colors[i]) && !cloak.Contains(Colors[i]) && ColorCloak[i].IsMatch(text)) return false;
            if (ForbiddenV7.IsMatch(text)) return false;
            foreach (var (map, words) in MapWords)
            {
                if (map == st.lastMap) continue;
                foreach (string w in words) if (text.Contains(w)) return false;
            }
            return true;
        }

        private static bool Batchim(string word)
        {
            char ch = word[word.Length - 1];
            return ch >= '가' && ch <= '힣' && (ch - 0xAC00) % 28 != 0;
        }

        // The particle right after a map / gear name must fit its final consonant ("숲를", "마켓를" fail).
        private static bool JosaOk(string text, IEnumerable<string> names)
        {
            foreach (string name in names)
            {
                if (string.IsNullOrEmpty(name)) continue;
                bool batchim = Batchim(name);
                bool endsL = batchim && (name[name.Length - 1] - 0xAC00) % 28 == 8;
                foreach (Match m in Regex.Matches(text, Regex.Escape(name) + @"(으로|로|을|를|이|가|은|는|과|와)(?=[\s.,!?·]|$)", Opt))
                {
                    string j = m.Groups[1].Value;
                    if (((j == "을" || j == "이" || j == "은" || j == "과") && !batchim) || ((j == "를" || j == "가" || j == "는" || j == "와") && batchim)) return false;
                    if ((j == "으로" && (!batchim || endsL)) || (j == "로" && batchim && !endsL)) return false;
                }
            }
            return true;
        }

        // Line -> word lists per sentence. Map names become ⓜ, the gear name ⓖ, and the particle after them is unified.
        private static List<string[]> Sentences(string text, string gearName)
        {
            string t = text;
            if (!string.IsNullOrEmpty(gearName)) t = t.Replace(gearName, "ⓖ");
            foreach (string m in AllMapWords) t = t.Replace(m, "ⓜ");
            foreach (var (rx, to) in JosaPairs) t = rx.Replace(t, to);
            var list = new List<string[]>();
            foreach (string part in SentenceEnd.Split(t))
            {
                string[] words = InnerPunct.Replace(part, " ").Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                if (words.Length > 0) list.Add(words);
            }
            return list;
        }

        private static string Pair(string a, string b) => a + "\u0001" + b;

        private static void AddBigrams(string[] words, HashSet<string> into)
        {
            for (int i = 0; i <= words.Length; i++) into.Add(Pair(i == 0 ? "^" : words[i - 1], i == words.Length ? "$" : words[i]));
        }

        // Neighbouring word pairs that no vetted pool line has. Of "gear name as a placeholder" and "as written", the
        // reading with fewer unknown pairs counts.
        private int UnknownPairs(string text, SelenaModelState st)
        {
            int best = -1;
            foreach (bool withGear in new[] { true, false })
            {
                int miss = 0;
                foreach (var words in Sentences(text, withGear ? st.gearName : string.Empty))
                    for (int i = 0; i <= words.Length; i++)
                        if (!pairs.Contains(Pair(i == 0 ? "^" : words[i - 1], i == words.Length ? "$" : words[i]))) miss++;
                if (best < 0 || miss < best) best = miss;
            }
            return best;
        }

        private static HashSet<string> Topics(string text, SelenaModelState st)
        {
            if (st.gearName.Length > 0) text = text.Replace(st.gearName, "장비");
            var set = new HashSet<string>();
            foreach (var (name, rx) in TopicRules) if (rx.IsMatch(text)) set.Add(name);
            return set;
        }

        private bool OffTopic(string text, SelenaModelState st, string slotId)
        {
            if (slotId == null || !must.TryGetValue(slotId, out var needed)) return false;
            var said = Topics(text, st);
            foreach (string topic in needed) if (!said.Contains(topic)) return true;
            var allowed = may[slotId];
            foreach (string topic in said) if (!allowed.Contains(topic)) return true;
            return false;
        }

        private static bool Hurt(string health) => health == "slightly_hurt" || health == "hurt" || health == "badly_hurt" || health == "critical";
        private static bool Severe(string health) => health == "badly_hurt" || health == "critical";
        private static bool Waiting(string clinic) => clinic == "cooldown_wait" || clinic == "cooldown_soon" || clinic == "locked";

        // line_service.content_problems: what the line says must fit the state.
        private static void ContentProblems(string text, SelenaModelState st, List<string> reasons)
        {
            string ev = st.eventId, health = st.health, stamina = st.stamina;
            string clinic = ev == "after_heal" ? "cooldown_wait" : ObsClinic(st);
            bool hurt = Hurt(health), severe = Severe(health);
            if (LittleHurt.IsMatch(text) && health != "slightly_hurt" && health != "hurt") reasons.Add("degree_health");
            if (MuchHurt.IsMatch(text) && !severe) reasons.Add("degree_health");
            if (Critical.IsMatch(text) && health != "critical") reasons.Add("degree_health");
            if (!hurt && HurtTalk.IsMatch(text)) reasons.Add("hurt_when_healthy");
            if (hurt && Fine.IsMatch(text)) reasons.Add("fine_when_hurt");
            foreach (Match m in Healed.Matches(text))
                if (severe || (hurt && m.Groups[1].Value != "?")) reasons.Add("healed_when_hurt");
            if (MuchTired.IsMatch(text) && stamina != "exhausted") reasons.Add("degree_stamina");
            if (LittleTired.IsMatch(text) && stamina != "tired") reasons.Add("degree_stamina");
            if (stamina == "fresh" && ev != "tired" && TiredWords.IsMatch(text)) reasons.Add("tired_when_fresh");
            if (Waiting(clinic) && ev != "leaving" && TreatNow.IsMatch(text) && !TreatLater.IsMatch(text)) reasons.Add("treat_now_on_cooldown");
            if (Waiting(clinic) && hurt && (ev == "returned" || ev == "clinic_cooldown" || ev == "tired") && !WaitWords.IsMatch(text)) reasons.Add("no_wait_advice");
            if (hurt && (ev == "returned" || ev == "clinic_ready" || ev == "new_equipment" || ev == "tired") && !CareWords.IsMatch(text)) reasons.Add("no_care_advice");
            if (ev == "returned" && health == "slightly_hurt" && !TreatOrLook.IsMatch(text)) reasons.Add("no_care_advice");
            if (ev == "leaving" && hurt && !LeaveWords.IsMatch(text)) reasons.Add("no_care_advice");
            if (ev == "potion_refilled" && !text.Contains("물약")) reasons.Add("potion_missing");
            if (ev == "new_equipment")
            {
                string item = ObsNewEquipment(st);
                if (item.Length > 0)
                {
                    if ((st.gearKind == "cloak" && text.Contains("무기")) || (st.gearKind != "cloak" && text.Replace(item, string.Empty).Contains("망토")))
                        reasons.Add("gear_kind");
                }
                if (!severe && !GearWord.IsMatch(item.Length > 0 ? text.Replace(item, "장비") : text)) reasons.Add("gear_missing");
            }
            foreach (string word in new[] { "헤진", "연습" })
                if (text.Contains(word) && !st.gearName.Contains(word)) { reasons.Add("gear_name"); break; }
            if (ev == "leaving" && severe && SendOff.IsMatch(text)) reasons.Add("send_off_when_severe");
            if (ev == "leaving" && severe && BoothInfo.IsMatch(text) && !TreatAdvice.IsMatch(text)) reasons.Add("booth_info_only_when_severe");
            if (ev != "returned" && ReturnGreeting.IsMatch(text)) reasons.Add("return_greeting_wrong_event");
            var parts = new HashSet<string>();
            bool repeated = false;
            foreach (string p in SentenceEnd.Split(text))
            {
                string k = Key(p);
                if (k.Length > 0 && !parts.Add(k)) repeated = true;
            }
            var advice = new HashSet<string>();
            foreach (Match m in AdviceWord.Matches(text)) if (!advice.Add(m.Value)) repeated = true;
            if (repeated) reasons.Add("repeated_in_line");
        }

        // Length, guards, style, state and particle rules (everything except the checks that need the dictionary).
        private List<string> RuleProblems(string text, SelenaModelState st)
        {
            var reasons = new List<string>();
            if (!ValidLine(text)) { reasons.Add("length_or_chars"); return reasons; }
            if (!Guard(text, st)) { reasons.Add("guard"); return reasons; }
            bool healthyReturn = st.eventId == "returned" && st.health == "healthy";
            foreach (var (name, rx, healthyReturnOnly) in StyleRules)
                if ((!healthyReturnOnly || healthyReturn) && rx.IsMatch(text)) reasons.Add(name);
            ContentProblems(text, st, reasons);
            var names = new List<string> { st.gearName };
            names.AddRange(WordsFor(st.lastMap));
            if (!JosaOk(text, names)) reasons.Add("josa");
            return reasons;
        }

        // Why a candidate is dropped (empty list = it may be shown). recent: lines Selena just said.
        public List<string> Problems(string text, SelenaModelState st, IEnumerable<string> recent, string slotId)
        {
            text ??= string.Empty;
            var reasons = RuleProblems(text, st);
            if (reasons.Count > 0 && (reasons[0] == "length_or_chars" || reasons[0] == "guard")) return reasons;
            if (UnknownPairs(text, st) > 0) reasons.Add("unknown_expression");
            if (OffTopic(text, st, slotId)) reasons.Add("slot_content");
            if (recent != null)
            {
                string key = Key(text);
                foreach (string r in recent) if (r != null && Key(r) == key) { reasons.Add("repeat"); break; }
            }
            return reasons;
        }

        // A candidate that is already past the length limit: generating more of it cannot help.
        public static bool TooLong(string text)
        {
            if (text.Length > 60) return true;
            int solid = 0;
            foreach (char c in text) if (c != ' ') solid++;
            return solid > 40;
        }
    }
}

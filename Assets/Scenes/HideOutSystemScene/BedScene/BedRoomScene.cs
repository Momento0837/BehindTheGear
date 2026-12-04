using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace BehindTheGear.HideOut
{
    // Facility room screen shared by the bed (BedScene) and the potion storage (PotionScene, facility = Potions; its
    // own parts are in PotionScene/PotionRoom.cs). Lit pixel-art room behind (Garbage-style grey body, colour only where
    // a light falls), and no boxed panel: the bed is explained on pinned paper notes, the potion store on tags hanging from
    // a string. Selena talks from a portrait bust over a soft dark band at the bottom (candidates 12/03: bed A, potions C).
    // Bedroom screen entered from the base when the bed is selected (same fade-through travel as TreatmentScene).
    // The player is frozen and hidden with the base's own SuspendPlayer policy; the bedroom backdrop fills the screen,
    // a bed chart on the right offers the disk save (the only save point) and the bed upgrade, and Selena answers
    // each event with one line (rule-based for now; an SLM can replace it via IBedDialogueSource).
    // Save / upgrade stay owned by HideOutPlayerBridge + HideOutModel; this screen only calls them.
    [DefaultExecutionOrder(-75)]
    public sealed partial class BedRoomScene : MonoBehaviour, IHideOutFacilityRoom
    {
        public const string ScenePath = "Assets/Scenes/HideOutSystemScene/BedScene/BedScene.unity";
        public static bool IsActive { get; private set; }

        [Tooltip("Which facility this room serves: Bed (save + bed upgrade) or Potions (receive potions + storage upgrade).")]
        public Facility facility = Facility.Bed;
        public HideOutSettings settings;
        [Tooltip("Existing gameplay rig used only when this scene is played directly.")]
        public GameObject playerPrefab;
        [Tooltip("Where the (hidden, frozen) player is parked while the screen is open.")]
        public Transform bedSpot;
        public Camera roomCamera;
        public GameObject inputContext;

        [Header("Bedroom art (BedScene/Art, assigned by Tools > HideOut > Create Bed room)")]
        [Tooltip("Pixel-art bedroom drawn behind the screen. Empty = flat wall color.")]
        public Sprite backdrop;

        [Header("Lit room (scene objects made by the setup tool; lights can be tuned in the scene)")]
        [Tooltip("World sprite of the room, lit by the scene's 2D lights (normal map = the sprite's secondary texture). Empty = the flat UI backdrop above.")]
        public SpriteRenderer litBackdrop;
        [Tooltip("Room after the facility was used: bed = journal closed and lamp out (after saving), potions = shelf without the two bottles (while waiting).")]
        public Sprite usedBackdrop;
        [Tooltip("The room's lamp. It flickers a little; in the bedroom it goes out after saving.")]
        public Light2D lampLight;
        public bool lampOutWhenUsed = true;
        [Tooltip("Designer's facility icon shown in the panel header (Assets/!UI/Base/Icons).")]
        public Sprite facilityIcon;

        [Header("Panel (plain flat colours)")]
        public Color panelColor = new Color32(0x2b, 0x1d, 0x18, 0xf4);
        public Color cardColor = new Color32(0x3a, 0x28, 0x20, 0xff);
        public Color slotColor = new Color32(0x22, 0x16, 0x12, 0xff);
        public Color accentColor = new Color32(0x8a, 0x4a, 0x2f, 0xff);
        public Color accentEdgeColor = new Color32(0xd0, 0x8a, 0x4a, 0xff);
        public Color panelTextColor = new Color32(0xec, 0xd6, 0xb8, 0xff);
        public Color panelMutedColor = new Color32(0xb0, 0x8f, 0x72, 0xff);

        [Header("Notes (bed) and tags (potions)")]
        public Color paperColor = new Color32(0xd9, 0xd3, 0xc3, 0xff);
        public Color paperYellowColor = new Color32(0xd8, 0xcf, 0xae, 0xff);
        public Color inkColor = new Color32(0x2f, 0x2a, 0x24, 0xff);
        public Color inkMutedColor = new Color32(0x5a, 0x51, 0x45, 0xff);
        public Color stampColor = new Color32(0x8a, 0x3b, 0x33, 0xff);
        public Color shortColor = new Color32(0xa2, 0x36, 0x2c, 0xff);
        public Color tagCardColor = new Color32(0xc9, 0xb4, 0x8c, 0xff);
        public Color tagMetalColor = new Color32(0x8a, 0x81, 0x72, 0xff);
        public Color tagButtonColor = new Color32(0xd9, 0xb2, 0x60, 0xff);
        public Color stringColor = new Color32(0x1c, 0x1d, 0x1f, 0xff);

        [Header("Selena (replaceable)")]
        [Tooltip("Portrait in the dialogue box. Empty = Resources/Dialogue/Portraits selena sprite.")]
        public Sprite selenaPortrait;
        public string speakerName = "Selena";
        [Tooltip("MonoBehaviour implementing IBedDialogueSource (SLM bridge). Empty = rule-based lines.")]
        public MonoBehaviour dialogueSource;

        [Header("Palette")]
        public Color wallColor = new(.149f, .169f, .161f);
        public Color slateColor = new(.118f, .149f, .141f);
        public Color linenColor = new(.933f, .945f, .914f);
        public Color sageColor = new(.612f, .765f, .659f);
        public Color deepSageColor = new(.184f, .420f, .353f);
        public Color brassColor = new(.831f, .651f, .322f);
        public Color crossColor = new(.788f, .310f, .247f);
        public Color savedColor = new(.310f, .682f, .486f);    // Save button right after a successful save.
        public Color bedStatColor = new(.710f, .408f, .235f);  // Bed upgrade card (max HP).
        [Range(0f, 1f)] public float backdropShade = .12f;

        [Header("Dialogue (unscaled seconds)")]
        [Min(.005f)] public float characterInterval = .04f;
        [Min(0f)] public float lineHoldSeconds = 2.6f;
        [Min(.05f)] public float dialogueFadeSeconds = .35f;

        [Header("Motion (unscaled seconds)")]
        [Min(.05f)] public float introSeconds = .45f;
        [Min(.05f)] public float gearTurnSeconds = .6f;
        [Min(.2f)] public float savedHoldSeconds = 1.6f;
        [Min(.05f)] public float statusRefreshInterval = .25f;
        [Min(.5f)] public float systemMessageSeconds = 4f;

        public HideOutPlayerBridge Player { get; private set; }

        private const float ResourceGaugeWidth = 65f; // Same as HideOutScene.

        private sealed class CostChip
        {
            public RectTransform root;
            public Image icon, mark;
            public TMP_Text text;
        }

        private HideOutScene baseView;
        private IBedDialogueSource lines;
        private BedRuleLines fallbackLines;
        private PlayerControlLock controlLock;
        private Rigidbody2D frozenBody;
        private bool bound, leaving, ownsControlLock, bodyWasSimulated;

        // Runtime UI
        private Canvas screen;
        private readonly List<UnityEngine.Object> generated = new();
        private Sprite circle, vignette, coinIcon, heartIcon, clockIcon, materialFallback, checkIcon, bookIcon, upIcon, potionIcon,
            cloudIcon, bedIcon, dropIcon, paper, stamp, ring, band, hudShade, pull;
        private bool chipsCentered;
        private float chipRowWidth;
        private readonly List<(TMP_Text text, TMP_Text shade)> shadowLabels = new();
        private Sprite freshBackdrop;
        private float lampBase, lampLevel = 1f;
        private bool roomUsed;
        private Button actionButton;
        private RectTransform panel, portraitImage;
        private Vector2 panelBase, portraitBase;
        private CanvasGroup panelGroup, dialogueGroup, systemGroup, plusGroup;
        private Image saveButtonImage, saveFlashImage, continueMark;
        private TMP_Text lastSaveLabel, saveButtonLabel, systemLabel, levelLabel, levelText, effectLabel, maxedLabel, bodyLabel;
        private readonly TMP_Text[] resourceValues = new TMP_Text[4];
        private readonly RectTransform[] resourceBars = new RectTransform[2];
        private CostChip[] chips = Array.Empty<CostChip>();
        private Button plusButton;

        // Runtime state
        private float introTime = -1f, refreshTimer, systemRemaining, savedRemaining, flashRemaining, breathTime;
        private int talkTicket;
        private bool typing, holding, skipRequested;
        private Coroutine lineRoutine;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetState() => IsActive = false;

        private void Awake()
        {
            roomCamera.gameObject.SetActive(false);
            inputContext.SetActive(false);
            // The room's lights stay off until Bind: while the scene is still loading the base's lights are on too,
            // and URP allows one global 2D light per layer ("More than one global light").
            if (litBackdrop != null) litBackdrop.gameObject.SetActive(false);
        }

        private void Start()
        {
            // Additive entry is bound by HideOutTravel after loading. Direct Play uses the same rig.
            if (bound || FindFirstObjectByType<HideOutScene>() != null) return;
            var inventory = FindFirstObjectByType<PlayerInventory>();
            if (inventory == null)
            {
                var rig = Instantiate(playerPrefab);
                inventory = rig.GetComponentInChildren<PlayerInventory>();
            }
            var bridge = inventory.GetComponent<HideOutPlayerBridge>();
            if (bridge == null) bridge = inventory.gameObject.AddComponent<HideOutPlayerBridge>();
            bridge.Initialize(settings, true);
            Bind(bridge, null);
        }

        public void Bind(HideOutPlayerBridge bridge, HideOutScene view)
        {
            if (bound) return;
            Player = bridge; baseView = view; bound = true; IsActive = true;

            if (bedSpot != null) Player.transform.position = bedSpot.position;
            if (Player.TryGetComponent<Rigidbody2D>(out var body)) { body.linearVelocity = Vector2.zero; body.angularVelocity = 0; }
            // Freeze/hide with the base's own policy BEFORE this screen's canvas exists:
            // SuspendPlayer hides every active root canvas outside the base scene (field HUD etc.).
            if (baseView != null) baseView.SuspendPlayer();
            else
            {
                controlLock = Player.GetComponent<PlayerControlLock>();
                if (controlLock != null) { controlLock.Acquire(); ownsControlLock = true; }
                // Direct Play: this scene has no floor, so hold the body still instead of letting it fall.
                if (body != null) { frozenBody = body; bodyWasSimulated = body.simulated; body.simulated = false; }
            }

            roomCamera.gameObject.SetActive(true);
            inputContext.SetActive(true);
            if (litBackdrop != null) litBackdrop.gameObject.SetActive(true);

            fallbackLines = new BedRuleLines();
            lines = dialogueSource as IBedDialogueSource;
            if (dialogueSource != null && lines == null)
                Debug.LogWarning("[Bedroom] dialogueSource does not implement IBedDialogueSource; using rule-based lines.", this);
            lines ??= fallbackLines;

            PrepareLitRoom();
            BuildScreen();
            Player.Changed += OnPlayerChanged;
            if (Player.Inventory != null) Player.Inventory.Changed += OnPlayerChanged;
            RefreshAll();
            StartCoroutine(GreetAfterFade());
        }

        private IEnumerator GreetAfterFade()
        {
            // Bind runs while the screen is black; once the room is visible the chart slides in, then Selena speaks.
            while (SceneFadeTransition.IsRunning) yield return null;
            introTime = 0f;
            yield return new WaitForSecondsRealtime(introSeconds * .6f);
            Say(IsPotionRoom ? PotionEnterEvent : BedTalkEvent.Enter);
        }

        // ---------- Lit room ----------

        private bool IsPotionRoom => facility == Facility.Potions;
        private int Level => Player.State.levels[(int)facility];

        /// <summary>The room sprite fills the camera view (cover, never letterboxed) whatever the screen's aspect.</summary>
        private void PrepareLitRoom()
        {
            if (litBackdrop == null || litBackdrop.sprite == null) return;
            freshBackdrop = litBackdrop.sprite;
            Vector2 art = freshBackdrop.bounds.size;
            float viewHeight = roomCamera.orthographicSize * 2f, viewWidth = viewHeight * roomCamera.aspect;
            float scale = Mathf.Max(viewWidth / art.x, viewHeight / art.y);
            litBackdrop.transform.localScale = new Vector3(scale, scale, 1f);
            if (lampLight != null) lampBase = lampLight.intensity;
        }

        /// <summary>used = the "after" picture (saved / bottles taken); the bedroom lamp fades out with it.</summary>
        private void SetRoomUsed(bool used)
        {
            roomUsed = used;
            if (litBackdrop == null || freshBackdrop == null) return;
            var sprite = used && usedBackdrop != null ? usedBackdrop : freshBackdrop;
            if (litBackdrop.sprite != sprite) litBackdrop.sprite = sprite;
        }

        private void AnimateLamp(float dt)
        {
            if (lampLight == null) return;
            float target = roomUsed && lampOutWhenUsed ? 0f : 1f;
            lampLevel = Mathf.MoveTowards(lampLevel, target, dt / .8f);
            // Two slow sines out of step: a small, irregular breathing of the flame, never a strobe.
            float flicker = 1f + .035f * Mathf.Sin(Time.unscaledTime * 7.3f) + .025f * Mathf.Sin(Time.unscaledTime * 12.1f + 1.7f);
            lampLight.intensity = lampBase * lampLevel * flicker;
        }

        private void Update()
        {
            if (!bound || leaving) return;
            float dt = Time.unscaledDeltaTime;
            AnimateIntro(dt);
            AnimateEffects(dt);
            AnimateLamp(dt);
            refreshTimer -= dt;
            if (refreshTimer <= 0f) { refreshTimer = statusRefreshInterval; RefreshAction(); RefreshUpgrade(); RefreshResources(); }

            var keyboard = Keyboard.current;
            if (keyboard == null) return;
            if (keyboard.escapeKey.wasPressedThisFrame && !InventoryUI.EscapeHandledThisFrame) { ReturnToBase(); return; }
            if (keyboard.spaceKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame) AdvanceDialogue();
        }

        // ---------- Actions ----------

        private bool CanAct => bound && !leaving && Player != null && Player.Initialized && !SceneFadeTransition.IsRunning;

        // The existing bed save (HideOutPlayerBridge.Save): validated snapshot, atomic write, cloud upload when signed in.
        public void SaveGame()
        {
            if (!CanAct || savedRemaining > 0f) return;
            PlayerInputReader.SuppressPointerForCurrentFrame();
            bool saved = Player.Save();
            if (saved) { savedRemaining = savedHoldSeconds; flashRemaining = .5f; SetRoomUsed(true); }
            ShowSystemMessage(Player.Message);
            Say(saved ? BedTalkEvent.Saved : BedTalkEvent.SaveFailed);
            RefreshAll();
        }

        public void UpgradeBed()
        {
            if (!CanAct) return;
            PlayerInputReader.SuppressPointerForCurrentFrame();
            int before = Level;
            bool hasNext = HideOutModel.Next(Player.State, Player.Settings.rules, facility) != null;
            Player.Upgrade(facility); // Existing transaction: validate, pay once, level +1, save model.
            BedTalkEvent result;
            if (Level > before)
            {
                result = IsPotionRoom ? BedTalkEvent.PotionUpgradeDone : BedTalkEvent.UpgradeDone;
            }
            else if (IsPotionRoom) result = hasNext ? BedTalkEvent.PotionUpgradeShort : BedTalkEvent.PotionUpgradeMaxed;
            else result = hasNext ? BedTalkEvent.UpgradeShort : BedTalkEvent.UpgradeMaxed;
            ShowSystemMessage(Player.Message);
            Say(result);
            RefreshAll();
        }

        public void ReturnToBase()
        {
            if (!bound || leaving || SceneFadeTransition.IsRunning) return;
            leaving = true;
            Player.StartCoroutine(HideOutTravel.ExitBedroom(this));
        }

        // Called by HideOutTravel while the screen is black. The base re-applies SuspendPlayer itself.
        public void PrepareToLeave()
        {
            StopAllCoroutines();
            lineRoutine = null;
            typing = holding = false;
            if (Player != null && Player.TryGetComponent<Rigidbody2D>(out var body)) body.linearVelocity = Vector2.zero;
            ReleaseDirectPlayHold();
            if (screen != null) screen.gameObject.SetActive(false);
            if (litBackdrop != null) litBackdrop.gameObject.SetActive(false); // before the base's lights come back
            roomCamera.gameObject.SetActive(false);
            inputContext.SetActive(false);
        }

        // Player bounds are not touched by this screen (the player is frozen and hidden), so nothing to restore.
        public void RestorePlayerBounds() { }

        private void ReleaseDirectPlayHold()
        {
            if (frozenBody != null) { frozenBody.simulated = bodyWasSimulated; frozenBody = null; }
            if (!ownsControlLock) return;
            ownsControlLock = false;
            if (controlLock != null) controlLock.Release();
        }

        // ---------- Dialogue ----------

        private bool SelenaPresent => Player != null && Player.Initialized && Player.State.selenaRecruited;

        private void Say(BedTalkEvent talkEvent)
        {
            if (!SelenaPresent || dialogueGroup == null) return;
            bool hasSave = TryGetLastSave(out DateTime savedAt);
            var context = new BedTalkContext(talkEvent, Player.Health.CurrentHealth, Player.Health.MaxHealth, BedLevel,
                hasSave, hasSave ? (DateTime.Now - savedAt).TotalMinutes : 0);
            if (IsPotionRoom) context = new BedTalkContext(talkEvent, Player.Health.CurrentHealth, Player.Health.MaxHealth, Level, false, 0);
            int ticket = ++talkTicket;
            // deliver must run on the main thread; a newer event drops older (late) replies.
            void Deliver(string line) { if (ticket == talkTicket && bound && !leaving) ShowLine(line); }
            try { lines.RequestLine(context, Deliver); }
            catch (Exception e)
            {
                Debug.LogException(e, this);
                if (!ReferenceEquals(lines, fallbackLines)) fallbackLines.RequestLine(context, Deliver);
            }
        }

        private void ShowLine(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return;
            if (lineRoutine != null) StopCoroutine(lineRoutine);
            lineRoutine = StartCoroutine(PlayLine(line.Trim()));
        }

        private IEnumerator PlayLine(string line)
        {
            typing = true; holding = false; skipRequested = false;
            continueMark.gameObject.SetActive(false);
            bodyLabel.text = line;
            bodyLabel.maxVisibleCharacters = 0;
            bodyLabel.ForceMeshUpdate();
            dialogueGroup.blocksRaycasts = true;
            while (dialogueGroup.alpha < 1f)
            {
                dialogueGroup.alpha = Mathf.MoveTowards(dialogueGroup.alpha, 1f, Time.unscaledDeltaTime / .12f);
                yield return null;
            }
            int count = bodyLabel.textInfo.characterCount;
            for (int i = 1; i <= count && !skipRequested; i++)
            {
                bodyLabel.maxVisibleCharacters = i;
                yield return new WaitForSecondsRealtime(characterInterval);
            }
            bodyLabel.maxVisibleCharacters = int.MaxValue;
            typing = false; holding = true; skipRequested = false;
            continueMark.gameObject.SetActive(true);
            float until = Time.unscaledTime + lineHoldSeconds;
            while (!skipRequested && Time.unscaledTime < until) yield return null;
            holding = false;
            continueMark.gameObject.SetActive(false);
            while (dialogueGroup.alpha > 0f)
            {
                dialogueGroup.alpha = Mathf.MoveTowards(dialogueGroup.alpha, 0f, Time.unscaledDeltaTime / dialogueFadeSeconds);
                yield return null;
            }
            dialogueGroup.blocksRaycasts = false;
            lineRoutine = null;
        }

        // Click on the dialogue box, Space or Enter: finish the line, then close it.
        public void AdvanceDialogue()
        {
            if (typing || holding) skipRequested = true;
        }

        // ---------- Refresh ----------

        private int BedLevel => Player.State.levels[(int)Facility.Bed];
        private void RefreshAction() { if (IsPotionRoom) RefreshPotions(); }

        private void OnPlayerChanged() { if (bound && !leaving) RefreshAll(); }

        private void RefreshAll()
        {
            if (screen == null || Player == null || !Player.Initialized) return;
            RefreshSave();
            RefreshAction();
            RefreshUpgrade();
            RefreshResources();
        }

        // Last write time of the slot this bridge saves to (real slot or sandbox); the file itself stays untouched.
        private bool TryGetLastSave(out DateTime savedAt)
        {
            savedAt = default;
            try
            {
                string path = Player != null ? Player.SavePath : null;
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
                savedAt = File.GetLastWriteTime(path);
                return true;
            }
            catch (Exception) { return false; }
        }

        private void RefreshSave()
        {
            if (lastSaveLabel == null) return;
            if (!TryGetLastSave(out DateTime savedAt)) { lastSaveLabel.text = "아직 저장한 기록이 없어요"; return; }
            lastSaveLabel.text = $"마지막 저장  <b>{savedAt:M월 d일 HH:mm}</b>  · {Ago(DateTime.Now - savedAt)}";
        }

        private static string Ago(TimeSpan span)
        {
            if (span.TotalMinutes < 1) return "방금";
            if (span.TotalHours < 1) return $"{(int)span.TotalMinutes}분 전";
            if (span.TotalDays < 1) return $"{(int)span.TotalHours}시간 전";
            return $"{(int)span.TotalDays}일 전";
        }

        private void RefreshUpgrade()
        {
            if (effectLabel == null || Player == null || !Player.Initialized) return;
            var rules = Player.Settings.rules;
            var state = Player.State;
            int level = Level, shown = HideOutModel.DisplayLevel(level);
            var cost = HideOutModel.Next(state, rules, facility);
            levelLabel.text = IsPotionRoom ? $"물약 보관대 · Lv {shown}" : $"Lv {shown}"; // Shown from Lv 1.
            levelText.text = cost == null ? $"Lv {shown} · 최대" : $"Lv {shown} → {shown + 1}";

            string next = Hex(IsPotionRoom ? tagButtonColor : stampColor);
            if (IsPotionRoom)
            {
                double now = HideOutModel.PotionCooldown(state, rules);
                double after = Math.Max(Math.Max(1, rules.minimumPotionCooldown), rules.potionCooldown - (level + 1) * rules.potionReduction);
                effectLabel.text = cost == null ? Clock(now) : $"{Clock(now)} → <color=#{next}>{Clock(after)}</color>";
            }
            else
            {
                int now = level * rules.bedHPPerLevel;
                effectLabel.text = cost == null ? $"최대 HP  +{now}" : $"최대 HP  +{now}  →  <color=#{next}>+{(level + 1) * rules.bedHPPerLevel}</color>";
            }
            plusButton.interactable = cost != null;
            maxedLabel.gameObject.SetActive(cost == null);

            // Cost: coins, then each material with its item icon (AP is not a facility cost). Short ones say 부족.
            int used = 0;
            bool affordable = cost != null;
            if (cost != null)
            {
                affordable &= SetChip(chips[used++], coinIcon, Color.white, "코인", state.coins, cost.coins);
                foreach (var material in cost.materials ?? Array.Empty<MaterialCost>())
                {
                    if (material == null || string.IsNullOrEmpty(material.itemId) || used >= chips.Length) continue;
                    var item = Player.Settings.Find(material.itemId);
                    bool hasIcon = item != null && item.Icon != null;
                    affordable &= SetChip(chips[used++], hasIcon ? item.Icon : materialFallback, Color.white, Player.Settings.Name(material.itemId),
                        HideOutModel.Count(state.inventory, material.itemId), material.amount);
                }
            }
            for (int i = used; i < chips.Length; i++) chips[i].root.gameObject.SetActive(false);
            LayoutChips(used);
            plusGroup.alpha = affordable ? 1f : .45f; // still clickable when short, so Selena can say what is missing
            if (cost == null) plusGroup.alpha = .35f;
        }

        private static string Clock(double seconds)
        {
            int total = Mathf.Max(0, Mathf.CeilToInt((float)seconds));
            return $"{total / 60:00}:{total % 60:00}";
        }

        // One cost: [icon] name owned/required [check | 부족]. Returns whether it is covered.
        private bool SetChip(CostChip chip, Sprite icon, Color iconTint, string name, int owned, int required)
        {
            bool enough = owned >= required;
            chip.root.gameObject.SetActive(true);
            chip.icon.sprite = icon; chip.icon.color = iconTint;
            string ink = Hex(IsPotionRoom ? TagMetalInk : inkColor), muted = Hex(IsPotionRoom ? TagMetalMuted : inkMutedColor);
            chip.text.text = enough
                ? $"<color=#{muted}>{name}</color> <color=#{ink}>{owned}/{required}</color>"
                : $"<color=#{muted}>{name}</color> <color=#{Hex(IsPotionRoom ? TagMetalShort : shortColor)}>{owned}/{required}  <size=75%>부족</size></color>";
            chip.mark.gameObject.SetActive(enough);
            float textWidth = Mathf.Ceil(chip.text.GetPreferredValues(chip.text.text).x);
            chip.text.rectTransform.sizeDelta = new Vector2(textWidth + 4f, chip.text.rectTransform.sizeDelta.y);
            chip.mark.rectTransform.anchoredPosition = new Vector2(30f + textWidth + 6f, chip.mark.rectTransform.anchoredPosition.y);
            chip.root.sizeDelta = new Vector2(30f + textWidth + (enough ? 26f : 4f), chip.root.sizeDelta.y);
            return enough;
        }

        // Bed note: one row, left to right. Potion tag: one centred line per cost.
        private void LayoutChips(int count)
        {
            float x = 0f;
            for (int i = 0; i < count; i++)
            {
                var root = chips[i].root;
                if (chipsCentered)
                    root.anchoredPosition = new Vector2((chipRowWidth - root.sizeDelta.x) * .5f, -i * 28f);
                else
                {
                    root.anchoredPosition = new Vector2(x, 0f);
                    x += root.sizeDelta.x + 18f;
                }
            }
        }

        // Mirrors HideOutScene.Refresh for the resource cards so the values read the same in and out of the room.
        private void RefreshResources()
        {
            if (resourceValues[0] == null || Player == null || !Player.Initialized) return;
            var state = Player.State;
            int health = Player.Health.CurrentHealth, maxHealth = Math.Max(1, Player.Health.MaxHealth), maxMana = Math.Max(1, Player.MaxMana);
            resourceValues[0].text = $"{health}/{Player.Health.MaxHealth}";
            resourceValues[1].text = $"{state.mana}/{Player.MaxMana}";
            resourceValues[2].text = state.coins.ToString("N0");
            if (resourceBars[0] != null) resourceBars[0].sizeDelta = new Vector2(ResourceGaugeWidth * Mathf.Clamp01((float)health / maxHealth), 3f);
            if (resourceBars[1] != null) resourceBars[1].sizeDelta = new Vector2(ResourceGaugeWidth * Mathf.Clamp01((float)state.mana / maxMana), 3f);
        }

        private static string Hex(Color color) => ColorUtility.ToHtmlStringRGB(color);

        private static int MaxLevel(HideOutRules rules, Facility facility)
        {
            foreach (var definition in rules.facilities)
                if (definition != null && definition.facility == facility) return definition.upgrades?.Length ?? 0;
            return -1;
        }

        private void ShowSystemMessage(string message)
        {
            if (systemLabel == null || string.IsNullOrEmpty(message)) return;
            systemLabel.text = message;
            systemRemaining = systemMessageSeconds;
            systemGroup.alpha = 1f;
        }

        // ---------- Motion ----------

        private void AnimateIntro(float dt)
        {
            if (panel == null) return;
            if (introTime < 0f) { panelGroup.alpha = 0f; return; }
            if (introTime > introSeconds) return;
            introTime += dt;
            float t = Mathf.Clamp01(introTime / introSeconds), eased = 1f - (1f - t) * (1f - t) * (1f - t);
            panelGroup.alpha = eased;
            panel.anchoredPosition = panelBase + new Vector2(32f * (1f - eased), 0f);
        }

        private void AnimateEffects(float dt)
        {
            // Save button: "저장 완료" in green for savedHoldSeconds, then back to the normal action.
            if (saveButtonImage != null)
            {
                bool saved = savedRemaining > 0f;
                if (saved) savedRemaining = Mathf.Max(0f, savedRemaining - dt);
                saveButtonImage.color = saved ? savedColor : stampColor;
                saveButtonLabel.text = saved ? "저장 완료" : "저장하기";
            }
            foreach (var (text, shade) in shadowLabels)
                if (text != null && shade != null && shade.text != text.text) shade.text = text.text;
            if (saveFlashImage != null)
            {
                flashRemaining = Mathf.Max(0f, flashRemaining - dt);
                saveFlashImage.color = WithAlpha(new Color(1f, .93f, .76f), .25f * Mathf.Clamp01(flashRemaining / .5f));
            }
            if (portraitImage != null)
            {
                breathTime += dt;
                float breath = 1f + .01f * Mathf.Sin(breathTime * 2f * Mathf.PI / 3.4f);
                portraitImage.localScale = new Vector3(breath, breath, 1f);
                portraitImage.anchoredPosition = portraitBase + new Vector2(0f, typing ? Mathf.Abs(Mathf.Sin(breathTime * 9f)) * 2f : 0f);
            }
            if (continueMark != null && continueMark.gameObject.activeSelf)
                continueMark.color = WithAlpha(brassColor, .35f + .65f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 3f)));
            if (systemGroup != null && systemRemaining > 0f)
            {
                systemRemaining -= dt;
                systemGroup.alpha = Mathf.Clamp01(systemRemaining / .6f);
            }
        }

        // ---------- Layout (1600x900 reference, top-left coordinates; candidates 12/03: bed A notes, potions C tags) ----------
        //   ← 기지로 돌아가기 ESC                                   (heart) 120/130  (drop) 40/60  (coin) 42
        //   lit room (Garbage-style pixel art, lights in the scene)    bed: three pinned paper notes, slightly tilted
        //                                                              potions: a nameplate and two tags on strings
        //   (Selena bust)  셀레나  line ...                            soft dark band, only while she talks

        private static readonly Color TagMetalInk = new(.94f, .91f, .83f), TagMetalMuted = new(.84f, .80f, .72f),
            TagMetalShort = new(1f, .70f, .64f), SceneText = new(.94f, .92f, .86f), SceneMuted = new(.81f, .78f, .70f);

        private void BuildScreen()
        {
            circle = MakeSprite(CreateCircleTexture(64), Vector4.zero);
            vignette = MakeSprite(CreateRadialTexture(128), Vector4.zero);
            heartIcon = PixelIcon("heart"); coinIcon = PixelIcon("coin"); clockIcon = PixelIcon("clock");
            materialFallback = PixelIcon("scrap"); checkIcon = PixelIcon("check"); bookIcon = PixelIcon("book");
            upIcon = PixelIcon("up"); potionIcon = PixelIcon("potion"); cloudIcon = PixelIcon("cloud");
            bedIcon = PixelIcon("bed"); dropIcon = PixelIcon("drop");
            paper = MakeSprite(CreatePaperTexture(128), Vector4.zero);
            stamp = MakeSprite(CreateStampTexture(256, 64), Vector4.zero);
            ring = MakeSprite(CreateRingTexture(192, 64), Vector4.zero);
            pull = MakeSprite(CreatePullTexture(256, 48), Vector4.zero);
            band = MakeSprite(CreateBandTexture(128, false), Vector4.zero);
            hudShade = MakeSprite(CreateBandTexture(128, true), Vector4.zero);

            var root = new GameObject("Bedroom Screen (runtime)", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(transform, false);
            screen = root.GetComponent<Canvas>();
            screen.renderMode = RenderMode.ScreenSpaceOverlay;
            screen.sortingOrder = 300; // Same layer as the treatment screen: above base UI, below story dialogue and fades.
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1600, 900);
            scaler.matchWidthOrHeight = .5f;
            var t = root.transform;

            bool lit = litBackdrop != null && freshBackdrop != null;
            if (!lit)
            {
                // No lit room in the scene: the flat UI picture, as before.
                var wall = Box(t, "Bedroom backdrop - replaceable", 0, 0, 0, 0, wallColor);
                Stretch(wall.rectTransform);
                if (backdrop != null) { wall.sprite = backdrop; wall.color = Color.white; }
                Stretch(Box(t, "Backdrop shade", 0, 0, 0, 0, WithAlpha(slateColor, backdropShade)).rectTransform);
            }
            // The lit room carries its own light and shade; only a light vignette frames it.
            var edges = Box(t, "Vignette", 0, 0, 0, 0, WithAlpha(Color.black, lit ? .45f : .55f)); edges.sprite = vignette;
            Stretch(edges.rectTransform);

            // Back: plain text on the room, no box (the whole strip is the click target).
            var back = MakeButton(t, "Back to base", 26, 16, 252, 44, ReturnToBase, new Color(0, 0, 0, 0), null);
            ShadowLabel(back.transform, "← 기지로 돌아가기", 10, 0, 180, 44, 19, SceneText, TextAlignmentOptions.MidlineLeft);
            KeyOutline(back.transform, 190, 12, 44, 22, WithAlpha(SceneText, .4f));
            Label(back.transform, "ESC", 190, 12, 44, 22, 13, WithAlpha(SceneText, .8f), TextAlignmentOptions.Center);

            panel = new GameObject(IsPotionRoom ? "Potion tags" : "Bed notes", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
            panel.SetParent(t, false); Rect(panel, 0, 0, 1600, 900);
            panelBase = panel.anchoredPosition;
            panelGroup = panel.GetComponent<CanvasGroup>();
            if (IsPotionRoom) BuildPotionTags(panel);
            else BuildBedNotes(panel);

            // Results of save / upgrade / receive ("저장 완료 · 계정 동기화 완료"): one quiet line, top centre.
            var systemRoot = new GameObject("System message", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
            systemRoot.SetParent(t, false); Rect(systemRoot, 400, 24, 700, 32);
            systemGroup = systemRoot.GetComponent<CanvasGroup>(); systemGroup.alpha = 0f; systemGroup.blocksRaycasts = false;
            systemLabel = ShadowLabel(systemRoot, "", 0, 0, 700, 32, 17, new Color(.96f, .89f, .71f), TextAlignmentOptions.Center);

            BuildResourceHud(t);
            BuildDialogue(t);

            saveFlashImage = Box(t, "Save flash", 0, 0, 0, 0, Color.clear);
            Stretch(saveFlashImage.rectTransform);
        }

        // ---- bed: three pinned notes ----

        private void BuildBedNotes(Transform c)
        {
            // 1. What this place is.
            var about = Note(c, "Note - bed", 1056, 92, 470, 140, paperColor, -1.4f);
            Tape(about, 470 * .5f - 48f, -3f);
            Icon(about, facilityIcon != null ? facilityIcon : bedIcon, 26, 18, 40, Color.white);
            Label(about, "침대", 76, 14, 220, 46, 30, inkColor, TextAlignmentOptions.MidlineLeft, true);
            var chip = Icon(about, ring, 350, 20, 92, WithAlpha(inkColor, .75f)); chip.rectTransform.sizeDelta = new Vector2(92, 32); chip.preserveAspect = false;
            levelLabel = Label(chip.transform, "", 0, 0, 92, 32, 17, inkColor, TextAlignmentOptions.Center);
            Label(about, "보일러 열기가 닿는 자리. 기지에서 진행을 저장할 수 있는\n유일한 곳이에요. 강화할수록 최대 체력이 늘어나요.",
                26, 66, 424, 62, 16, inkMutedColor, TextAlignmentOptions.TopLeft).lineSpacing = 18;

            // 2. Save: the only disk save point, same call as the base's "저장하기".
            var save = Note(c, "Note - save", 1074, 262, 440, 192, paperColor, 1.1f);
            Pin(save, 22, -8);
            Icon(save, bookIcon, 26, 22, 24, inkColor);
            Label(save, "저장", 58, 14, 200, 38, 21, inkColor, TextAlignmentOptions.MidlineLeft, true);
            lastSaveLabel = Label(save, "", 26, 52, 400, 28, 17, inkColor, TextAlignmentOptions.MidlineLeft);
            lastSaveLabel.textWrappingMode = TextWrappingModes.NoWrap;
            var (saveButton, _) = ShapeButton(save, "Save", 26, 90, 388, 62, stamp, stampColor, SaveGame);
            saveButtonImage = saveButton.GetComponent<Image>();
            Icon(saveButton.transform, bookIcon, 128, 18, 26, paperColor);
            saveButtonLabel = Label(saveButton.transform, "저장하기", 162, 0, 200, 62, 26, new Color(.95f, .93f, .85f), TextAlignmentOptions.MidlineLeft, true);
            Icon(save, cloudIcon, 26, 163, 18, inkMutedColor);
            Label(save, "계정에 연결돼 있으면 클라우드에도 함께 올라가요", 52, 156, 370, 30, 14, inkMutedColor, TextAlignmentOptions.MidlineLeft);

            // 3. Upgrade: effect now → next, what it costs, one pencil-circled action.
            var up = Note(c, "Note - upgrade", 1060, 480, 460, 190, paperYellowColor, -.8f);
            Tape(up, 30, 2f);
            Icon(up, upIcon, 26, 22, 24, Color.white);
            Label(up, "매트리스 강화", 58, 14, 260, 38, 21, inkColor, TextAlignmentOptions.MidlineLeft, true);
            var steps = Icon(up, ring, 318, 18, 118, WithAlpha(inkColor, .7f)); steps.rectTransform.sizeDelta = new Vector2(118, 32); steps.preserveAspect = false;
            levelText = Label(steps.transform, "", 0, 0, 118, 32, 15, inkColor, TextAlignmentOptions.Center);
            Icon(up, heartIcon, 26, 62, 26, Color.white);
            effectLabel = Label(up, "", 62, 54, 380, 42, 22, inkColor, TextAlignmentOptions.MidlineLeft);
            effectLabel.textWrappingMode = TextWrappingModes.NoWrap;
            BuildChips(up, 26, 100, 410, false);
            maxedLabel = Label(up, "최대 단계까지 강화했어요.", 26, 98, 410, 30, 17, inkMutedColor, TextAlignmentOptions.MidlineLeft);
            maxedLabel.gameObject.SetActive(false);
            var (upgrade, group) = ShapeButton(up, "Upgrade", 22, 134, 178, 48, ring, inkColor, UpgradeBed);
            plusButton = upgrade; plusGroup = group;
            Icon(upgrade.transform, upIcon, 34, 14, 20, Color.white);
            Label(upgrade.transform, "강화하기", 62, 0, 110, 48, 22, inkColor, TextAlignmentOptions.MidlineLeft, true);
        }

        // Paper with a faint ruling and a soft shadow, tilted a little. Returns the paper (content parent).
        private Transform Note(Transform parent, string name, float x, float y, float w, float h, Color color, float angle)
        {
            var shadow = Box(parent, name + " shadow", x + 4, y + 9, w, h, new Color(0, 0, 0, .42f));
            shadow.rectTransform.localEulerAngles = new Vector3(0, 0, angle);
            var sheet = Box(parent, name, x, y, w, h, color);
            sheet.sprite = paper;
            sheet.rectTransform.localEulerAngles = new Vector3(0, 0, angle);
            for (float line = 48f; line < h - 6f; line += 34f)
                Box(sheet.transform, "Ruling", 0, line, w, 2, new Color(.56f, .63f, .66f, .2f));
            return sheet.transform;
        }

        private void Tape(Transform note, float x, float angle)
        {
            var tape = Box(note, "Tape", x, -12, 96, 26, new Color(.91f, .89f, .81f, .72f));
            tape.rectTransform.localEulerAngles = new Vector3(0, 0, angle);
        }

        private void Pin(Transform note, float x, float y)
        {
            var shade = Box(note, "Pin shadow", x + 1, y + 3, 16, 16, new Color(0, 0, 0, .4f)); shade.sprite = circle;
            var head = Box(note, "Pin", x, y, 16, 16, new Color(.71f, .27f, .24f)); head.sprite = circle;
            var shine = Box(head.transform, "Shine", 4, 3, 5, 5, new Color(1f, .75f, .7f, .8f)); shine.sprite = circle;
        }

        // ---- shared pieces (bed notes and potion tags) ----

        // Cost lines: [icon] name owned/required [check | 부족]; laid out by LayoutChips after every refresh.
        private void BuildChips(Transform parent, float x, float y, float width, bool centered)
        {
            chipsCentered = centered; chipRowWidth = width;
            var row = new GameObject("Costs", typeof(RectTransform)).GetComponent<RectTransform>();
            row.SetParent(parent, false); Rect(row, x, y, width, 60);
            chips = new CostChip[3];
            for (int i = 0; i < chips.Length; i++)
            {
                var chipRoot = new GameObject("Cost", typeof(RectTransform)).GetComponent<RectTransform>();
                chipRoot.SetParent(row, false); Rect(chipRoot, 0, 0, 150, 28);
                var chipIcon = Icon(chipRoot, coinIcon, 0, 3, 22, Color.white);
                var chipText = Label(chipRoot, "", 30, 0, 140, 28, 17, inkColor, TextAlignmentOptions.MidlineLeft);
                chipText.textWrappingMode = TextWrappingModes.NoWrap;
                var mark = Icon(chipRoot, checkIcon, 140, 5, 18, Color.white);
                chips[i] = new CostChip { root = chipRoot, icon = chipIcon, text = chipText, mark = mark };
            }
        }

        // A shaped button (stamp, pencil ring, tag pull) inside a wrapper whose CanvasGroup dims it as one piece.
        private (Button button, CanvasGroup group) ShapeButton(Transform parent, string name, float x, float y, float w, float h, Sprite shape, Color color, Action onClick)
        {
            var wrapper = new GameObject(name + " group", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
            wrapper.SetParent(parent, false); Rect(wrapper, x, y, w, h);
            var button = MakeButton(wrapper, name, 0, 0, w, h, onClick, color, null);
            button.GetComponent<Image>().sprite = shape;
            return (button, wrapper.GetComponent<CanvasGroup>());
        }

        private Image Icon(Transform parent, Sprite sprite, float x, float y, float size, Color tint)
        {
            var image = Box(parent, "Icon", x, y, size, size, tint);
            image.sprite = sprite; image.preserveAspect = true;
            return image;
        }

        // Thin rectangle outline (the ESC key cap).
        private static void KeyOutline(Transform parent, float x, float y, float w, float h, Color color)
        {
            Box(parent, "Edge", x, y, w, 2, color); Box(parent, "Edge", x, y + h - 2, w, 2, color);
            Box(parent, "Edge", x, y, 2, h, color); Box(parent, "Edge", x + w - 2, y, 2, h, color);
        }

        // Text drawn straight on the room: a dark copy two pixels lower keeps it readable on light walls.
        private TMP_Text ShadowLabel(Transform parent, string value, float x, float y, float w, float h, int size, Color color, TextAlignmentOptions alignment, bool bold = false)
        {
            var shade = Label(parent, value, x, y + 2, w, h, size, new Color(0, 0, 0, .75f), alignment, bold);
            var text = Label(parent, value, x, y, w, h, size, color, alignment, bold);
            shadowLabels.Add((text, shade)); // the copy follows the text in AnimateEffects
            return text;
        }

        // Same three values as the base HUD (no AP: it only buys personal stats), as one quiet row on a fading shade.
        private void BuildResourceHud(Transform t)
        {
            var shade = Box(t, "Resource shade", 1120, 20, 456, 42, Color.white); shade.sprite = hudShade;
            Sprite[] icons = { heartIcon, dropIcon, coinIcon };
            float[] xs = { 1160, 1306, 1440 };
            float[] widths = { 112, 96, 110 };
            for (int i = 0; i < 3; i++)
            {
                Icon(t, icons[i], xs[i], 31, 20, Color.white);
                resourceValues[i] = ShadowLabel(t, "-", xs[i] + 28, 20, widths[i], 42, 17, SceneText, TextAlignmentOptions.MidlineLeft);
                resourceValues[i].textWrappingMode = TextWrappingModes.NoWrap;
            }
        }

        // Selena's bust (round, no frame box) over a dark band that fades up into the room; click / Space / Enter advances.
        private void BuildDialogue(Transform t)
        {
            var dialogueRoot = new GameObject("Selena dialogue", typeof(RectTransform), typeof(CanvasGroup)).GetComponent<RectTransform>();
            dialogueRoot.SetParent(t, false); Stretch(dialogueRoot);
            dialogueGroup = dialogueRoot.GetComponent<CanvasGroup>(); dialogueGroup.alpha = 0f; dialogueGroup.blocksRaycasts = false;

            var shade = Box(dialogueRoot, "Band", 0, 0, 0, 0, Color.white);
            shade.sprite = band; shade.raycastTarget = true;
            var bandRect = shade.rectTransform;
            bandRect.anchorMin = new Vector2(0, 0); bandRect.anchorMax = new Vector2(1, 0); bandRect.pivot = new Vector2(.5f, 0);
            bandRect.anchoredPosition = Vector2.zero; bandRect.sizeDelta = new Vector2(0, 236);
            var advance = shade.gameObject.AddComponent<Button>(); advance.transition = Selectable.Transition.None;
            advance.onClick.AddListener(AdvanceDialogue);

            var rim = Box(dialogueRoot, "Bust rim", 31, 707, 174, 174, WithAlpha(brassColor, .45f)); rim.sprite = circle;
            var mask = Box(dialogueRoot, "Bust - replaceable", 34, 710, 168, 168, deepSageColor); mask.sprite = circle;
            mask.gameObject.AddComponent<Mask>().showMaskGraphic = true;
            var sprite = selenaPortrait;
            if (sprite == null)
            {
                var library = Resources.Load<DialoguePortraitLibrary>("Dialogue/Portraits");
                if (library != null) sprite = library.selena;
            }
            if (sprite != null)
            {
                var image = Box(mask.transform, "Selena", 0, 0, 168, 168, Color.white);
                image.sprite = sprite;
                portraitImage = image.rectTransform;
                portraitImage.pivot = new Vector2(.5f, 0f);
                float aspect = sprite.rect.width / Mathf.Max(1f, sprite.rect.height);
                portraitImage.sizeDelta = aspect >= 1f ? new Vector2(168f * aspect, 168f) : new Vector2(168f, 168f / aspect);
                portraitBase = portraitImage.anchoredPosition = new Vector2(84f, -168f);
            }

            string shownName = speakerName == "Selena" ? "셀레나" : speakerName;
            var who = Label(dialogueRoot, shownName, 226, 716, 160, 36, 24, sageColor, TextAlignmentOptions.MidlineLeft, true);
            float nameWidth = Mathf.Ceil(who.GetPreferredValues(shownName).x);
            Label(dialogueRoot, IsPotionRoom ? "약초 고르는 중" : "침대 정리 중", 226 + nameWidth + 12, 722, 240, 30, 15, WithAlpha(sageColor, .6f), TextAlignmentOptions.MidlineLeft);
            bodyLabel = Label(dialogueRoot, "", 226, 758, 1180, 110, 27, new Color(.94f, .92f, .86f), TextAlignmentOptions.TopLeft);
            bodyLabel.lineSpacing = 22;
            continueMark = Box(dialogueRoot, "Continue mark", 1530, 846, 10, 10, brassColor);
            continueMark.gameObject.SetActive(false);
        }

        // ---------- Widgets ----------

        private TMP_FontAsset Font => Player != null && Player.Settings != null && Player.Settings.font != null ? Player.Settings.font : settings.font;

        private static Color WithAlpha(Color color, float alpha) { color.a = alpha; return color; }

        private static void Rect(RectTransform rect, float x, float y, float w, float h)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(w, h);
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.pivot = new Vector2(.5f, .5f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private static Image Box(Transform parent, string name, float x, float y, float w, float h, Color color)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image)).GetComponent<Image>();
            image.transform.SetParent(parent, false);
            Rect(image.rectTransform, x, y, w, h);
            image.color = color; image.raycastTarget = false;
            return image;
        }

        private TMP_Text Label(Transform parent, string value, float x, float y, float w, float h, int size, Color color, TextAlignmentOptions alignment, bool bold = false)
        {
            var text = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TextMeshProUGUI>();
            text.transform.SetParent(parent, false);
            Rect(text.rectTransform, x, y, w, h);
            var font = Font;
            if (font != null) { text.font = font; text.fontSharedMaterial = font.material; }
            UIFontTheme.Apply(text, bold ? UIFontTheme.ExtraBold : UIFontTheme.Normal);
            text.text = value; text.fontSize = size; text.color = color; text.alignment = alignment;
            text.raycastTarget = false; text.richText = true;
            text.textWrappingMode = TextWrappingModes.Normal;
            return text;
        }

        private Button MakeButton(Transform parent, string name, float x, float y, float w, float h, Action onClick, Color color, Sprite shape)
        {
            var image = Box(parent, name, x, y, w, h, color);
            if (shape != null) { image.sprite = shape; image.type = Image.Type.Sliced; }
            image.raycastTarget = true;
            var button = image.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.highlightedColor = new Color(.9f, .9f, .9f); colors.pressedColor = new Color(.78f, .78f, .78f);
            colors.selectedColor = Color.white; colors.disabledColor = Color.white; // Disabled look comes from a CanvasGroup.
            button.colors = colors;
            if (onClick != null) button.onClick.AddListener(() => onClick());
            return button;
        }

        // ---------- Generated shapes (destroyed with the screen) ----------

        private Sprite MakeSprite(Texture2D texture, Vector4 border)
        {
            generated.Add(texture);
            var sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect, border);
            generated.Add(sprite);
            return sprite;
        }

        private static Texture2D NewTexture(int size) =>
            new(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };

        private static void Finish(Texture2D texture, Color32[] pixels)
        {
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
        }

        // White square with 45-degree cut corners (all four, or the top two only), for 9-slice panels.
        private static Texture2D CreateChamferTexture(int size, int cut, bool bottomToo)
        {
            var texture = NewTexture(size);
            texture.filterMode = FilterMode.Point; // Crisp steps, like the pixel font.
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int dx = Math.Min(x, size - 1 - x), dyTop = size - 1 - y, dyBottom = y;
                bool cutTop = dx + dyTop < cut, cutBottom = bottomToo && dx + dyBottom < cut;
                pixels[y * size + x] = cutTop || cutBottom ? new Color32(255, 255, 255, 0) : new Color32(255, 255, 255, 255);
            }
            Finish(texture, pixels);
            return texture;
        }

        private static Texture2D CreateCircleTexture(int size)
        {
            var texture = NewTexture(size);
            var pixels = new Color32[size * size];
            float radius = size * .5f - 1f, center = (size - 1) * .5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float distance = Mathf.Sqrt((x - center) * (x - center) + (y - center) * (y - center));
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Clamp01(radius - distance + .5f)));
            }
            Finish(texture, pixels);
            return texture;
        }

        // Heart / drop / coin / bolt: the same shapes as HideOutScene.CreateResourceSprite.
        private static Texture2D CreateResourceTexture(int kind)
        {
            const int size = 40;
            var texture = NewTexture(size);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x + .5f) / size * 2f - 1f, v = (y + .5f) / size * 2f - 1f;
                bool filled;
                if (kind == 0)
                {
                    float a = u * u + v * v - .56f;
                    filled = a * a * a - u * u * v * v * v < 0f;
                }
                else if (kind == 1) filled = (u * u + (v + .25f) * (v + .25f) < .32f && v < .05f) || (v >= -.1f && v <= .85f && Mathf.Abs(u) < (.85f - v) * .6f);
                else if (kind == 2)
                {
                    float r = u * u + v * v;
                    filled = r < .77f && (r > .48f || Mathf.Abs(u) < .13f && Mathf.Abs(v) < .45f);
                }
                else filled = v >= 0f ? u >= -.17f && u <= .35f + v * .5f && v < .85f : u >= -.35f + v * .5f && u <= .17f && v > -.85f;
                pixels[y * size + x] = filled ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
            }
            Finish(texture, pixels);
            return texture;
        }

        // Clock face: ring, hour and minute hand (white, tinted by the Image).
        private static Texture2D CreateClockTexture(int size)
        {
            var texture = NewTexture(size);
            var pixels = new Color32[size * size];
            float center = (size - 1) * .5f, outer = size * .5f - 1.5f, inner = outer - size * .12f, hand = size * .055f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x - center, dy = y - center, r = Mathf.Sqrt(dx * dx + dy * dy);
                float ring = Mathf.Clamp01(Mathf.Min(outer - r, r - inner) + .5f);
                bool minute = Mathf.Abs(dx) <= hand && dy >= -hand && dy <= inner * .72f;   // 12 o'clock
                bool hour = Mathf.Abs(dy) <= hand && dx >= -hand && dx <= inner * .52f;      // 3 o'clock
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.Max(ring, minute || hour ? 1f : 0f)));
            }
            Finish(texture, pixels);
            return texture;
        }

        // Gear with trapezoid teeth, an open hub and a thin inner ring (all white, tinted by the Image).
        private static Texture2D CreateGearTexture(int size, int teeth)
        {
            var texture = NewTexture(size);
            var pixels = new Color32[size * size];
            float center = (size - 1) * .5f, outer = size * .5f - 2f, root = outer - size * .12f;
            float hub = size * .26f, ringIn = root - size * .06f, ringOut = ringIn + size * .025f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x - center, dy = y - center, r = Mathf.Sqrt(dx * dx + dy * dy);
                float phase = Mathf.Repeat((Mathf.Atan2(dy, dx) / (2f * Mathf.PI) + 1f) * teeth, 1f);
                float profile = Mathf.Clamp01(Mathf.Min(phase - .12f, .88f - phase) * 6f);
                float edge = Mathf.Lerp(root, outer, profile);
                float body = Mathf.Clamp01(edge - r + .5f);
                float hole = Mathf.Clamp01(r - hub + .5f);
                float groove = Mathf.Clamp01(Mathf.Min(r - ringIn, ringOut - r) + .5f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255 * body * hole * (1f - groove)));
            }
            Finish(texture, pixels);
            return texture;
        }

        // Dark edges, clear centre (vignette over the bedroom backdrop).
        private static Texture2D CreateRadialTexture(int size)
        {
            var texture = NewTexture(size);
            var pixels = new Color32[size * size];
            float center = (size - 1) * .5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Sqrt((x - center) * (x - center) + (y - center) * (y - center)) / center;
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.6f, 1.3f, d));
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255 * a));
            }
            Finish(texture, pixels);
            return texture;
        }

        // ---------- Pixel icons and paper / tag shapes for the notes UI (generated, destroyed with the screen) ----------

        // 10-pixel icons in the room's palette; '.' is empty. Same set as the 12/03 candidate mock-ups.
        private static readonly Dictionary<string, string[]> IconRows = new()
        {
            ["coin"] = new[] { "...dddd...", "..dyyyyd..", ".dyywwyyd.", "dyywyyyyyd", "dyyyyyyyyd", "dyyyyyyyyd", "dyyyyyyoyd", ".dyyyyood.", "..doooodd.", "...dddd..." },
            ["scrap"] = new[] { "...g..g...", "..gggggg..", ".gglllllg.", "ggl....lgg", ".gl....lg.", ".gl....lg.", "ggl....lgg", ".glllllgg.", "..gggggg..", "...g..g..." },
            ["heart"] = new[] { ".rr...rr..", "rRRr.rRRr.", "rRWRrRRRr.", "rRRRRRRRr.", "rRRRRRRRr.", ".rRRRRRr..", "..rRRRr...", "...rRr....", "....r.....", ".........." },
            ["drop"] = new[] { "....b.....", "....b.....", "...bBb....", "..bBBBb...", "..bBWBb...", ".bBBBBBb..", ".bBBBBBb..", ".bBBBBBb..", "..bBBBb...", "...bbb...." },
            ["clock"] = new[] { "..kkkkkk..", ".kwwwwwwk.", "kwwwkwwwwk", "kwwwkwwwwk", "kwwwkwwwwk", "kwwwkkkwwk", "kwwwwwwwwk", "kwwwwwwwwk", ".kwwwwwwk.", "..kkkkkk.." },
            ["book"] = new[] { "kkkkkkkkk.", "kwwwwwwrk.", "kwkkkkwrk.", "kwwwwwwrk.", "kwkkkwwrk.", "kwwwwwwrk.", "kwkkkkwwk.", "kwwwwwwwk.", "kkkkkkkkk.", ".........." },
            ["up"] = new[] { "....k.....", "...kGk....", "..kGGGk...", ".kGGGGGk..", "kkkGGGkkk.", "..kGGGk...", "..kGGGk...", "..kGGGk...", "..kkkkk...", ".........." },
            ["potion"] = new[] { "...kkk....", "...kwk....", "...kok....", "..kwwwk...", ".kwRRRwk..", "kwRRWRRwk.", "kwRRRRRwk.", "kwRRRRRwk.", ".kwRRRwk..", "..kkkkk..." },
            ["bed"] = new[] { "..........", "k.........", "kww.......", "kwwrrrrrr.", "kkkkkkkkk.", "k.......k.", "..........", "..........", "..........", ".........." },
            ["cloud"] = new[] { "..........", "...kkk....", "..kwwwkk..", ".kwwwwwwk.", "kwwwwwwwwk", "kwwwwwwwwk", ".kkkkkkkk.", "..........", "..........", ".........." },
            ["check"] = new[] { "..........", "........G.", ".......GG.", "G.....GG..", "GG...GG...", ".GG.GG....", "..GGG.....", "...G......", "..........", ".........." },
        };

        private static readonly Dictionary<char, Color32> IconPalette = new()
        {
            ['d'] = new Color32(0x6b, 0x4f, 0x1f, 255), ['y'] = new Color32(0xd8, 0xb2, 0x5a, 255), ['w'] = new Color32(0xf3, 0xe7, 0xc4, 255),
            ['o'] = new Color32(0xa8, 0x81, 0x2f, 255), ['g'] = new Color32(0x4a, 0x4d, 0x50, 255), ['l'] = new Color32(0x9e, 0xa3, 0xa6, 255),
            ['r'] = new Color32(0x5a, 0x1f, 0x1c, 255), ['R'] = new Color32(0xc4, 0x49, 0x3f, 255), ['W'] = new Color32(0xf6, 0xd8, 0xd2, 255),
            ['b'] = new Color32(0x1f, 0x3f, 0x5a, 255), ['B'] = new Color32(0x5a, 0x9e, 0xc4, 255), ['k'] = new Color32(0x1c, 0x1d, 0x1f, 255),
            ['G'] = new Color32(0x4f, 0x9f, 0x6a, 255),
        };

        private Sprite PixelIcon(string name)
        {
            var rows = IconRows[name];
            const int size = 10;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                char ch = x < rows[y].Length ? rows[y][x] : '.';
                pixels[(size - 1 - y) * size + x] = ch != '.' && IconPalette.TryGetValue(ch, out var color) ? color : new Color32(0, 0, 0, 0);
            }
            Finish(texture, pixels);
            return MakeSprite(texture, Vector4.zero);
        }

        private static Texture2D NewTexture(int width, int height, FilterMode filter) =>
            new(width, height, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = filter };

        // Small integer hash -> 0..1, so every generated shape is the same each run.
        private static float Hash(int x, int y)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffff) / 65535f;
            }
        }

        // Off-white paper grain (tinted by the note colour).
        private static Texture2D CreatePaperTexture(int size)
        {
            var texture = NewTexture(size, size, FilterMode.Point);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float edge = Mathf.Min(Mathf.Min(x, size - 1 - x), Mathf.Min(y, size - 1 - y)) / (size * .5f);
                float v = .93f + Hash(x, y) * .07f - (1f - Mathf.Clamp01(edge * 5f)) * .07f; // a little darker at the rim
                byte b = (byte)(255 * Mathf.Clamp01(v));
                pixels[y * size + x] = new Color32(b, b, b, 255);
            }
            Finish(texture, pixels);
            return texture;
        }

        // Ink stamp: a filled bar whose four edges wobble like a rubber stamp.
        private static Texture2D CreateStampTexture(int width, int height)
        {
            var texture = NewTexture(width, height, FilterMode.Point);
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                float top = 3 + Hash(x / 9, 1) * 4, bottom = 3 + Hash(x / 11, 2) * 5;
                float left = 2 + Hash(3, y / 6) * 5, right = 2 + Hash(4, y / 7) * 5;
                bool inside = y >= bottom && y < height - top && x >= left && x < width - right;
                float wear = inside && Hash(x, y + 99) > .96f ? .82f : 1f; // a few worn specks
                byte shade = (byte)(255 * (y < 6 ? .86f : 1f) * wear);
                pixels[y * width + x] = inside ? new Color32(shade, shade, shade, 255) : new Color32(0, 0, 0, 0);
            }
            Finish(texture, pixels);
            return texture;
        }

        // Pencil ellipse drawn around a word: a ring whose radius and thickness drift a little.
        private static Texture2D CreateRingTexture(int width, int height)
        {
            var texture = NewTexture(width, height, FilterMode.Bilinear);
            var pixels = new Color32[width * height];
            float cx = (width - 1) * .5f, cy = (height - 1) * .5f, rx = width * .5f - 4f, ry = height * .5f - 4f;
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                float dx = (x - cx) / rx, dy = (y - cy) / ry, a = Mathf.Atan2(dy, dx);
                float wobble = 1f + .035f * Mathf.Sin(a * 3f + .7f) + .02f * Mathf.Sin(a * 7f);
                float d = (Mathf.Sqrt(dx * dx + dy * dy) - wobble) * Mathf.Min(rx, ry);
                float thick = 1.6f + .5f * Mathf.Sin(a * 2f + 1.3f);
                float alpha = Mathf.Clamp01(thick - Mathf.Abs(d) + .5f);
                pixels[y * width + x] = new Color32(255, 255, 255, (byte)(255 * alpha));
            }
            Finish(texture, pixels);
            return texture;
        }

        // Tag pull / button: a bar with pointed left and right ends.
        private static Texture2D CreatePullTexture(int width, int height)
        {
            var texture = NewTexture(width, height, FilterMode.Point);
            var pixels = new Color32[width * height];
            float half = height * .5f, point = width * .045f;
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                float fromMiddle = Mathf.Abs(y + .5f - half) / half;          // 0 middle .. 1 edge
                float inset = point * fromMiddle;
                bool inside = x >= inset && x < width - inset;
                byte shade = (byte)(255 * (y < 4 ? .8f : 1f));
                pixels[y * width + x] = inside ? new Color32(shade, shade, shade, 255) : new Color32(0, 0, 0, 0);
            }
            Finish(texture, pixels);
            return texture;
        }

        // Dark fade: vertical (dialogue band, clear at the top) or horizontal (resource row, clear at the left).
        private static Texture2D CreateBandTexture(int length, bool horizontal)
        {
            var texture = horizontal ? NewTexture(length, 2, FilterMode.Bilinear) : NewTexture(2, length, FilterMode.Bilinear);
            var pixels = new Color32[length * 2];
            for (int i = 0; i < length; i++)
            {
                float t = i / (length - 1f);
                float a = horizontal ? Mathf.Clamp01(t / .2f) * .58f
                    : Mathf.Lerp(.93f, 0f, Mathf.SmoothStep(0f, 1f, t)) * (t > .6f ? Mathf.Clamp01((1f - t) / .4f) : 1f);
                var c = new Color32(10, 11, 13, (byte)(255 * a));
                if (horizontal) { pixels[i] = c; pixels[length + i] = c; }
                else { pixels[i * 2] = c; pixels[i * 2 + 1] = c; }
            }
            Finish(texture, pixels);
            return texture;
        }

        // Luggage tag: top corners cut, card grain (dots) or brushed metal (vertical shading), tinted by the Image.
        private static Texture2D CreateTagTexture(int width, int height, bool metal)
        {
            var texture = NewTexture(width, height, FilterMode.Point);
            var pixels = new Color32[width * height];
            float cutX = width * .14f, cutY = height * .09f;
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int fromTop = height - 1 - y;
                float edge = Mathf.Min(x, width - 1 - x);
                bool cut = fromTop < cutY && edge < cutX * (1f - fromTop / cutY);
                if (cut) { pixels[y * width + x] = new Color32(0, 0, 0, 0); continue; }
                float v;
                if (metal) v = Mathf.Lerp(1f, .74f, fromTop / (float)height) * (.95f + Hash(x, 7) * .05f) * (.97f + Hash(x, y) * .03f);
                else v = (x % 5 == 0 && y % 5 == 0 ? .9f : 1f) * (.96f + Hash(x, y) * .04f);
                bool rim = edge < 2 || y < 2;
                byte b = (byte)(255 * Mathf.Clamp01(v * (rim ? .86f : 1f)));
                pixels[y * width + x] = new Color32(b, b, b, 255);
            }
            Finish(texture, pixels);
            return texture;
        }

        private void OnDestroy()
        {
            if (bound)
            {
                ReleaseDirectPlayHold();
                if (Player != null)
                {
                    Player.Changed -= OnPlayerChanged;
                    if (Player.Inventory != null) Player.Inventory.Changed -= OnPlayerChanged;
                }
                IsActive = false;
            }
            foreach (var item in generated) if (item != null) Destroy(item);
            generated.Clear();
        }
    }
}

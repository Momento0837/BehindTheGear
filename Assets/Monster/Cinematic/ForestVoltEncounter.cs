using System;
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>
/// 지금은 녹슨 제재소(Assets/Scenes/RustMill, RustMillSceneFlow)에서 쓴다. Forest #1 에서는 더 이상 실행하지 않는다.
/// 이름은 참조가 많아 그대로 두었다 (이름 정리는 나중 작업). The map he fights on comes in through SetRange / Context.
/// Originally (Forest): the gang lieutenant "볼트" no longer fights with the gang. He is built hidden when the Forest starts, and once
/// the gang (story monsters) and every wildcat are down, a cutscene reveals him with the rifle in focus and a 1:1 fight
/// follows. StorySceneFlow.FinishForestCombat runs Run() before the closing monologue and the portal.
/// Plan: Docs/ForestVoltEntrance_Music_Sfx_Plan.md §A (storyboard Docs/ForestVoltEntrance/storyboard.png).
/// Flow structure (progress, retry after death, short entrance, control lock released whatever happens) follows the
/// removed boss encounter (68a91d0^ Assets/Monster/Boss/ForestBossEncounter.cs).
/// </summary>
public static class ForestVoltEncounter
{
    public const string SmallTitle = "붉은 완장 갱단의 부두목";
    public const string TitleName = "볼 트";
    public const string BarName = "볼트";
    private const float StandOff = 7f;                       // where he stops, from the player
    private static readonly Vector2 ForestRange = new(-25.5f, 25.5f);
    private static Vector2 range = ForestRange;   // where he may stand: the map the duel happens in (SetRange)

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() // domain reload is off in this project
    {
        Engaged = Defeated = false;
        retryUntil = 0f;
        range = ForestRange;
    }

    /// <summary>The horizontal span of the map he fights in (the gang outpost passes its own bounds).</summary>
    public static void SetRange(Vector2 span) => range = span.y > span.x ? span : ForestRange;

    /// <summary>He has shown himself in this Forest run (the full cutscene is not replayed).</summary>
    public static bool Engaged { get; private set; }
    /// <summary>He has been beaten in this Forest run (he does not come back).</summary>
    public static bool Defeated { get; private set; }
    /// <summary>The cutscene or the fight is running now (its director object exists; it goes away with the scene).</summary>
    public static bool Running => ForestVoltDirector.Active != null;
    /// <summary>His letterboxed cutscene part (entrance, closing beat) is on screen: the HUD is faded out for it.</summary>
    public static bool Cinematic => ForestVoltDirector.Active != null && ForestVoltDirector.Active.HudHidden;
    private static float retryUntil;

    /// <summary>A new Forest run: he is waiting again.</summary>
    public static void ResetProgress() => Engaged = Defeated = false;
    /// <summary>Progress from a save (a visit to the base / bed save).</summary>
    public static void RestoreProgress(bool engaged, bool defeated) { Engaged = engaged || defeated; Defeated = defeated; }
    /// <summary>The player died in the fight: the Forest reload that follows resumes at him (short entrance).</summary>
    public static void MarkRetry() => retryUntil = Time.realtimeSinceStartup + 45f; // only that reload, not a later new game
    /// <summary>The coming Forest load is a retry of the fight (asks without using it up).</summary>
    public static bool RetryPending => Engaged && !Defeated && Time.realtimeSinceStartup < retryUntil;
    /// <summary>True once, on the Forest reload after dying to him.</summary>
    public static bool ConsumeRetry()
    {
        bool retry = RetryPending;
        retryUntil = 0f;
        return retry;
    }

    /// <summary>What the encounter needs from the story flow.</summary>
    public sealed class Context
    {
        public PlayerMovement2D Player;
        public ConversationDialogue Dialogue;              // scene dialogue; a separate presentation copy is used
        public MonsterFollowController Template;           // a gang monster to clone him from (may be hidden)
        public MonsterFollowController Volt;               // built in advance (hidden), or restored from a save
        public InventoryItemDefinition[] Loot;
        public Scene Scene;
        // His two lines (+ "1" / "2"): the place he is met decides what he says. Default: the Forest lines.
        public string RevealLines = "Dialogue/Forest/forest_volt_reveal_";
    }

    /// <summary>
    /// Builds him at the start of the Forest, hidden (inactive): not in the story monster list, not saved
    /// (CaptureFieldState only keeps active monsters), not an anchor for the wildcats. Null when he cannot be built.
    /// </summary>
    public static MonsterFollowController PrepareHidden(MonsterFollowController[] gang, Transform player, InventoryItemDefinition[] loot)
    {
        var volt = GangLieutenantSpawner.SpawnBehindGang(gang, player);
        if (volt == null) return null;
        volt.enabled = false;
        volt.ConfigureLoot(loot);
        volt.gameObject.SetActive(false);
        return volt;
    }

    /// <summary>Living wildcats / other field mobs (ambient spawns) in the scene, development spawns excluded.</summary>
    // Includes monsters whose AI component is switched off (FindObjectsByType without Include skips disabled components).
    public static int LivingAmbient(Scene scene) => Present(scene)
        .Count(m => m.IsAmbientSpawn && !m.IsDevelopmentSpawn && m.CurrentHealth > 0);

    private static System.Collections.Generic.IEnumerable<MonsterFollowController> Present(Scene scene) =>
        Object.FindObjectsByType<MonsterFollowController>(FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(m => m.gameObject.scene == scene && m.gameObject.activeInHierarchy);

    /// <summary>The whole encounter, for the story flow. Returns once he is down (or at once when beaten before).</summary>
    public static IEnumerator Run(Context context)
    {
        if (Defeated || context?.Player == null) yield break;
        if (!Engaged)
        {
            // Every other enemy first: the wildcats are not story monsters, so the story flow does not wait for them.
            while (BehindTheGear.HideOut.HideOutTravel.IsVisiting || LivingAmbient(context.Scene) > 0) yield return new WaitForSeconds(.25f);
            yield return new WaitForSeconds(1f); // let the last drops land
        }
        var host = new GameObject("Forest Volt Encounter");
        SceneManager.MoveGameObjectToScene(host, context.Scene); // goes away with the Forest; OnDestroy hands everything back
        var director = host.AddComponent<ForestVoltDirector>();
        yield return director.Play(context, Engaged ? ForestVoltDirector.Entrance.Short : ForestVoltDirector.Entrance.Full);
        if (director != null)
        {
            if (director.Beaten) Defeated = true;
            Object.Destroy(host);
        }
    }

    internal static void MarkEngaged() => Engaged = true;

    /// <summary>Where he stops (StandOff from the player, on the side with more room) and that side (+1 right).</summary>
    internal static float StopX(float playerX, out float side)
    {
        side = playerX + StandOff <= range.y - 1f ? 1f : -1f;
        return Mathf.Clamp(playerX + side * StandOff, range.x, range.y);
    }

    internal static float ClampX(float x) => Mathf.Clamp(x, range.x, range.y);

    /// <summary>Retry / restore: everything else in the field goes, so the duel is not interrupted.</summary>
    internal static void ClearField(Scene scene, MonsterFollowController keep)
    {
        foreach (var monster in Present(scene).ToArray())
            if (monster != keep && monster.CurrentHealth > 0 && !monster.IsDevelopmentSpawn)
                monster.gameObject.SetActive(false);
    }
}

/// <summary>
/// Runs one Volt entrance + fight on its own object in the Forest scene. Destroying it (scene change, quitting to the
/// menu) always gives back time scale, camera, control lock, the dialogue copy and the effects.
/// </summary>
public sealed class ForestVoltDirector : MonoBehaviour
{
    public enum Entrance { Full, Short }

    private static readonly Color Red = new(158f / 255f, 0f, 0f);
    private static readonly Color White = new(245f / 255f, 240f / 255f, 237f / 255f);
    private const float SlowMotion = .35f;

    private ForestVoltEncounter.Context context;
    private CinematicOverlay overlay;
    private CinematicCamera cam;
    private PlayerControlLock controls;
    private PlayerHealth playerHealth;
    private bool lockHeld, slowed, diedHooked;
    private ConversationDialogue presentation;
    private MonsterPixelLine line;
    private SpriteRenderer reticle, glint;
    private Sprite[] reticleFrames, glintFrames, impactFrames;
    private MonsterRifleProfile rifle;
    private AudioClip boltSound, aimSound, lockSound, shotSound, impactSound;
    private MonsterFollowController volt;
    private SpriteRenderer voltBody;
    private EncounterHealthBarUI bar;

    /// <summary>He went down in this fight.</summary>
    public bool Beaten { get; private set; }
    /// <summary>The director running now, if any.</summary>
    public static ForestVoltDirector Active { get; private set; }

    private void Awake() => Active = this;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetActive() => Active = null; // domain reload is off in this project

    public IEnumerator Play(ForestVoltEncounter.Context c, Entrance entrance)
    {
        context = c;
        controls = c.Player.GetComponent<PlayerControlLock>();
        playerHealth = c.Player.GetComponent<PlayerHealth>();
        LoadArt();
        overlay = CinematicOverlay.Create(transform);
        cam = CinematicCamera.Create(gameObject);

        // The player only watches during the entrance; the lock is always given back (here or in OnDestroy).
        controls?.Acquire(); lockHeld = true;
        c.Player.GetComponent<InventoryUI>()?.CloseForStoryDialogue();
        ForestVoltEncounter.MarkEngaged();
        // The Forest song fades out for the entrance; his fight song comes in when the fight starts (OnDestroy gives it back).
        GameSoundService.PushEncounterMusic(null); musicHeld = true;
        bool built = entrance == Entrance.Full ? BuildForFull() : BuildForShort();
        if (!built)
        {
            Debug.LogError("[Volt] 볼트를 만들 수 없어 등장 연출을 건너뜁니다 (Resources/" + GangLieutenantSpawner.ProfilePath + " 또는 갱단 원본 없음).", this);
            ReleaseLock();
            ReleaseMusic();
            Beaten = true; // nothing to fight: the story must not stall
            yield break;
        }
        if (entrance == Entrance.Full) yield return FullEntrance();
        else yield return ShortEntrance();

        // Fight. His head bar stays hidden: the screen bar replaces it in this fight.
        bar = EncounterHealthBarUI.Show(volt, ForestVoltEncounter.SmallTitle, ForestVoltEncounter.BarName, transform);
        var headBar = volt.GetComponent<MonsterHealthBar>();
        if (headBar != null) headBar.enabled = false;
        cam.Release();
        ReleaseLock();
        GameSoundService.PushEncounterMusic(GameSoundService.VoltBattleMusic);
        if (playerHealth != null) { playerHealth.Died += OnPlayerDied; diedHooked = true; }
        yield return new WaitForSeconds(.6f); // a moment before he starts shooting
        if (volt != null && volt.CurrentHealth > 0) volt.enabled = true;
        while (volt != null && volt.CurrentHealth > 0) yield return null;
        if (volt == null) yield break;
        Beaten = true;
        Unhook();
        // The fight song stops at once so his fall and the rifle hitting the ground (0.6 s into Volt_Death) are heard
        // clearly; the Forest song comes back after it.
        GameSoundService.PushEncounterMusic(null, .3f);
        yield return new WaitForSeconds(1.2f); // the bar drains and fades, the drops land
        ReleaseMusic(); // back to the Forest song
    }

    // ------------------------------------------------------------------ building him

    private bool BuildForFull()
    {
        volt = context.Volt != null ? context.Volt : null;
        if (volt == null && context.Template != null)
            volt = ForestVoltEncounter.PrepareHidden(new[] { context.Template }, context.Player.transform, context.Loot);
        if (volt == null)
        {
            // The template may itself be hidden (its gang is dead): clone it directly.
            if (context.Template == null) return false;
            volt = GangLieutenantSpawner.Spawn(context.Template, context.Template.transform.position, context.Player.transform, false);
            if (volt == null) return false;
            volt.ConfigureLoot(context.Loot);
        }
        volt.enabled = false;
        volt.gameObject.SetActive(false);
        voltBody = volt.GetComponent<SpriteRenderer>();
        return true;
    }

    private bool BuildForShort()
    {
        ForestVoltEncounter.ClearField(context.Scene, context.Volt);
        float stop = ForestVoltEncounter.StopX(context.Player.transform.position.x, out float side);
        volt = context.Volt;
        if (volt == null)
        {
            if (context.Template == null) return false;
            float y = context.Template.transform.position.y;
            volt = GangLieutenantSpawner.Spawn(context.Template, new Vector3(stop, y, 0f), context.Player.transform, false);
            if (volt == null) return false;
            volt.ConfigureLoot(context.Loot);
            spawnedForShort = true;
        }
        volt.gameObject.SetActive(true);
        volt.enabled = false;
        // On a retry the gang is hidden the moment the Forest loads, before gravity has settled it, so the template's
        // height is still the one authored in the scene (above the ground) and he would visibly drop in.
        if (spawnedForShort) SnapToGround();
        voltBody = volt.GetComponent<SpriteRenderer>();
        volt.TacticFace(context.Player.transform.position.x - volt.transform.position.x);
        volt.TacticPlay("Idle", true);
        return true;
    }

    // ------------------------------------------------------------------ the full cutscene (storyboard ① ~ ⑥)

    // Where the opening warning shot comes from: this far beyond the screen edge on his side, this much above 이든's chest.
    private const float HiddenShotDistance = 12f, HiddenShotHeight = 3f;

    private IEnumerator FullEntrance()
    {
        var player = context.Player.transform;
        float playerX = player.position.x;
        float stop = ForestVoltEncounter.StopX(playerX, out float side);
        float y = context.Template != null ? context.Template.transform.position.y : volt.transform.position.y;
        float restY = cam.Centre.y; // camera height while it simply follows 이든 (the dialogue lowers and zooms it)

        // ① No build-up: the cutscene opens on the shot. Bars slide in and the skill slots fade out while a red aim
        //    line comes in from far off-screen on his side (a hidden marksman, out of shot) and the reticle snaps onto
        //    the ground at 이든's feet and locks.
        StartCoroutine(overlay.Letterbox(true, .35f));
        StartCoroutine(FadeHud(false));
        LeafFall.Spawn(transform, cam, 5);
        Vector2 chest = Chest(context.Player);
        Vector2 feet = Feet(context.Player) + new Vector2(side * .5f, 0f);
        // The shooter is well outside the frame and higher up: neither the muzzle nor the start of the line is seen,
        // only the long line itself running in from the screen edge down to 이든's feet.
        Vector2 dark = new(cam.Centre.x + side * (cam.HalfWidth + HiddenShotDistance), chest.y + HiddenShotHeight);
        PlayAt(boltSound, .9f, 1f);
        EnsureFx();
        PlayAt(aimSound, .8f, 1f);
        const float aimSeconds = .45f, lockAt = .3f;
        float clickStart = Time.unscaledTime;
        while (Time.unscaledTime - clickStart < aimSeconds)
        {
            float t = Time.unscaledTime - clickStart;
            bool locked = t >= lockAt;
            Vector2 wobble = locked ? Vector2.zero : new Vector2(Mathf.Sin(t * 23f), Mathf.Cos(t * 17f)) * (.18f * (1f - t / lockAt));
            ShowFrame(reticle, reticleFrames, locked ? 2 + Mathf.Min(2, Mathf.FloorToInt((t - lockAt) / .06f)) : Mathf.FloorToInt(t / .1f) % 2, feet + wobble);
            DrawAimLine(dark, feet);
            yield return null;
        }
        PlayAt(lockSound, .9f, 1f);

        // ② Warning shot into the ground at his feet: a long white tracer from off-screen, impact + dust, shake, white frame.
        HideAim();
        PlayAt(shotSound, 1f, 1f);
        line.Draw(dark, feet, _ => White);
        StartCoroutine(overlay.Flash(.017f));
        cam.Shake(.12f, .25f);
        yield return Wait(.08f);
        line.Hide();
        glint.enabled = false;
        MonsterFxPlayer.Play(impactFrames, MonsterPixelLine.Snap(feet), .05f, SortingLayer, SortingOrder);
        DustPuff.Spawn(transform, feet, SortingLayer, SortingOrder);
        PlayAt(impactSound, .9f, 1f);
        DarkSoundCues.PlayCue("Bullet_Ricochet", .9f);
        StartCoroutine(Flinch(player, -side));
        yield return Wait(.25f);

        // ③ 이든 turns to the shot with a big red "!" by his head, then the unseen voice speaks: ??? x2, 이든 x1
        //    (Ctrl hold skips lines as everywhere else).
        context.Player.GetComponent<PlayerSpriteFacing>()?.FaceAttack(side);
        yield return Startle();
        yield return Wait(.2f);
        yield return Say(context.RevealLines + "1");

        // ④ The camera moves first: from the dialogue's close framing it eases out and across to the space between the
        //    two. Only when it has arrived does a dark shape walk out of the trees and stop; colours return.
        yield return PanFromDialogue((playerX + stop) * .5f, restY, 1f);
        yield return Wait(.25f);
        float start = ForestVoltEncounter.ClampX(stop + side * 4f);
        PlaceVolt(new Vector3(start, y, 0f));
        volt.gameObject.SetActive(true);
        volt.enabled = false;
        // The template's height is the one authored in the scene (above the ground): set him down before he walks.
        SnapToGround();
        volt.TacticFace(-side);
        volt.TacticPlay("Walk", true);
        SetTint(.18f);
        // He does not pop into view: the shape fades in out of the dark over the first second of the walk, and his
        // colours come back gradually over the last second.
        const float fadeIn = 1f, colourReturn = 1f;
        var voltRenderers = volt.GetComponentsInChildren<SpriteRenderer>();
        var voltAlphas = new float[voltRenderers.Length];
        for (int i = 0; i < voltRenderers.Length; i++) voltAlphas[i] = voltRenderers[i].color.a;
        SetVoltAlpha(voltRenderers, voltAlphas, 0f);
        float walk = Mathf.Abs(start - stop) / 1.6f;
        // Steps follow the Walk animation's own foot contacts (its OnFootstepContact events), not a timer.
        var voltAnimator = volt.GetComponent<Animator>();
        float[] contacts = null;
        int lastContact = -1;
        float walked = 0f;
        while (walked < walk)
        {
            walked += Time.deltaTime;
            int contact = WalkContactIndex(voltAnimator, ref contacts);
            if (contact > lastContact) { lastContact = contact; Footstep(Mathf.SmoothStep(.3f, 1f, walked / fadeIn)); }
            float u = Mathf.Clamp01(walked / Mathf.Max(.01f, walk));
            MoveVolt(Mathf.Lerp(start, stop, u));
            if (walk - walked <= colourReturn) SetTint(Mathf.Lerp(.18f, 1f, Mathf.SmoothStep(0f, 1f, 1f - (walk - walked) / colourReturn)));
            SetVoltAlpha(voltRenderers, voltAlphas, Mathf.SmoothStep(0f, 1f, walked / fadeIn));
            yield return null;
        }
        MoveVolt(stop);
        SetTint(1f);
        SetVoltAlpha(voltRenderers, voltAlphas, 1f);
        volt.TacticPlay("Idle", true);
        yield return Wait(.5f);
        CaptureFace(); // he is standing in his idle frame now

        // ⑤ Rifle close-up: zoom onto the rifle, slow motion, reload with two loud bolt clacks, a brass casing flies.
        Vector2 muzzle = Muzzle();
        Vector2 rifleMid = Vector2.Lerp(muzzle, (Vector2)voltBody.bounds.center, .45f);
        float viewY = cam.Centre.y;
        StartCoroutine(cam.Hold(rifleMid.x, .35f, rifleMid.y));
        cam.ZoomTo(.6f, .35f);
        yield return Wait(.35f);
        SetSlowMotion(true);
        volt.TacticPlay("Reload", true);
        PlayAt(boltSound, 1f, .8f);
        ShellCasing.Spawn(transform, (Vector2)voltBody.bounds.center + new Vector2(-side * .1f, .25f), side, y, SortingLayer, SortingOrder);
        // His name lands with the first bolt clack, while the camera is close on him, and a gust blows leaves and
        // streaks of wind across the view (toward the side his bandana trails).
        DarkSoundCues.PlayVoltRevealSting();
        var titleCard = StartCoroutine(overlay.ShowTitle(ForestVoltEncounter.SmallTitle, ForestVoltEncounter.TitleName, 1.1f,
            CinematicOverlay.Underline.BulletTrail, () => PlayAt(shotSound, .45f, 1f)));
        WindGust.Spawn(transform, side, voltBody.sortingLayerID, voltBody.sortingOrder);
        yield return Wait(.55f);
        PlayAt(boltSound, 1f, .8f);
        yield return Wait(.95f);
        SetSlowMotion(false);
        cam.ZoomTo(1f, .35f);
        yield return cam.Hold((playerX + stop) * .5f, .35f, viewY);
        yield return titleCard; // the card fades out as the camera pulls back

        // ⑥ He aims at 이든 (muzzle glint) and speaks, now with his face in the dialogue box.
        volt.TacticPlay("Aim", true);
        StartCoroutine(GlintAtMuzzle(1.2f));
        yield return Wait(.5f);
        yield return Say(context.RevealLines + "2");
        yield return Holster(); // twirls the rifle and slings it on his back instead of snapping to the idle pose
        volt.TacticPlay("Idle", true);
        StartCoroutine(FadeHud(true));
        yield return overlay.Letterbox(false, .5f);
    }

    // Retry / continue: he is already standing there. Bars in, the bolt is pulled, he aims, bars out (about 2.5 s).
    // After a death the reload is still black: the shot is set up behind it (bars closed, HUD gone, camera already
    // between the two) and the black then lifts slowly onto that frame, instead of snapping clear mid-move.
    // A slow lift (not a jump straight back into it): a short hold on black, the fade, then a breath before he reloads.
    private const float RetryHoldBlack = .35f, RetryRevealSeconds = 1.6f, RetryBreath = .5f;
    private IEnumerator ShortEntrance()
    {
        float playerX = context.Player.transform.position.x;
        float middle = (playerX + volt.transform.position.x) * .5f;
        if (DeathFadeTransition.Covering)
        {
            yield return overlay.Letterbox(true, 0f);
            HudHidden = true;
            yield return FadeHud(false, 0f);
            yield return cam.Hold(middle, 0f);
            yield return null; // one frame for the camera to land before the black lifts
            yield return Wait(RetryHoldBlack);
            yield return DeathFadeTransition.RevealCheckpointSlowly(RetryRevealSeconds);
            yield return Wait(RetryBreath);
        }
        else
        {
            StartCoroutine(overlay.Letterbox(true, .4f));
            StartCoroutine(FadeHud(false));
            yield return cam.Hold(middle, .6f);
        }
        volt.TacticPlay("Reload", true);
        PlayAt(boltSound, 1f, .9f);
        yield return Wait(.6f);
        volt.TacticPlay("Aim", true);
        StartCoroutine(GlintAtMuzzle(.5f));
        yield return Wait(.5f);
        volt.TacticPlay("Idle", true);
        StartCoroutine(FadeHud(true));
        yield return overlay.Letterbox(false, .4f);
    }

    // ------------------------------------------------------------------ helpers

    private static IEnumerator Wait(float realSeconds) { yield return new WaitForSecondsRealtime(realSeconds); }

    /// <summary>
    /// Takes the camera straight from a dialogue's framing (zoomed in, lowered) and eases it to a point at the normal
    /// zoom, in one continuous move. Switching the follow script off puts its normal lens back at once, which showed
    /// as a one-frame jump; here the lens is handed to the cinematic camera at the zoom it had and eased out instead.
    /// </summary>
    private IEnumerator PanFromDialogue(float worldX, float worldY, float seconds)
    {
        var view = Camera.main;
        if (view == null) { yield return cam.Hold(worldX, seconds, worldY); yield break; }
        float before = view.orthographic ? view.orthographicSize : view.fieldOfView;
        var pan = StartCoroutine(cam.Hold(worldX, seconds, worldY)); // follow script off: its normal lens is back now
        float normal = view.orthographic ? view.orthographicSize : view.fieldOfView;
        float factor = view.orthographic ? before / Mathf.Max(.001f, normal)
            : Mathf.Tan(before * .5f * Mathf.Deg2Rad) / Mathf.Max(.0001f, Mathf.Tan(normal * .5f * Mathf.Deg2Rad));
        if (Mathf.Abs(factor - 1f) > .004f)
        {
            cam.ZoomTo(factor, .01f); // the cinematic camera owns the lens from here, starting at the dialogue's zoom
            if (view.orthographic) view.orthographicSize = before; else view.fieldOfView = before; // this frame as well
            yield return null;
            cam.ZoomTo(1f, Mathf.Max(.1f, seconds - .05f));
        }
        yield return pan;
    }

    private IEnumerator Say(string resource)
    {
        var content = Resources.Load<TextAsset>(resource);
        if (content == null) { Debug.LogError("[Volt] 대사 파일이 없습니다: " + resource, this); yield break; }
        if (context.Dialogue == null) yield break;
        // A copy of the story dialogue: the scene's own one would borrow the market NPC's face for "???".
        if (presentation == null)
        {
            presentation = context.Dialogue.CreateTutorialPresentation(transform);
            // "???" draws its portrait from a SpriteRenderer on the dialogue object; give it an empty one (never drawn in
            // the world) so the portrait stays blank instead of a white box. He is unseen at that point.
            var blank = presentation.gameObject.AddComponent<SpriteRenderer>();
            blank.sprite = BlankSprite();
            blank.enabled = false;
        }
        // Once he has shown himself, his lines carry his face (null before that: no portrait).
        presentation.SetSpeakerPortrait(ForestVoltEncounter.BarName, face);
        presentation.Play(content);
        while (presentation != null && presentation.IsPlaying) yield return null;
    }

    // ------------------------------------------------------------------ face, startle, HUD

    private Sprite face;
    // Head and shoulders inside his 72x56 idle frame, in pixels from the frame's top-left (red bandana, face, collar).
    private static readonly RectInt FacePixels = new(26, 5, 24, 24);

    /// <summary>
    /// His dialogue portrait: the head-and-shoulders part of his own idle frame (no separate portrait art exists yet).
    /// Cut from the sprite he is showing, so it always matches his in-game look; skipped if that is not an idle frame.
    /// </summary>
    private void CaptureFace()
    {
        if (face != null || voltBody == null || voltBody.sprite == null) return;
        Sprite frame = voltBody.sprite;
        if (!frame.name.Contains("Idle") || frame.rect.width < FacePixels.xMax || frame.rect.height < FacePixels.yMax) return;
        var rect = new Rect(frame.rect.x + FacePixels.x, frame.rect.yMax - FacePixels.yMax, FacePixels.width, FacePixels.height);
        face = Sprite.Create(frame.texture, rect, new Vector2(.5f, .5f), frame.pixelsPerUnit);
        face.name = "Volt Dialogue Face";
        face.hideFlags = HideFlags.HideAndDontSave;
    }

    private SpriteRenderer startle;
    private static Sprite startleSprite;
    // A pixel "!" (no speech bubble), 3 x 8 pixels: '#' red, '+' lighter red edge; a dark outline is added around it.
    private static readonly string[] StartleShape =
    {
        "+##",
        "+##",
        "+##",
        "+##",
        ".#.",
        ".#.",
        "...",
        ".#.",
    };

    private static Sprite StartleSprite()
    {
        if (startleSprite != null) return startleSprite;
        int width = StartleShape[0].Length + 2, height = StartleShape.Length + 2;
        char At(int x, int y) => y >= 0 && y < StartleShape.Length && x >= 0 && x < StartleShape[y].Length ? StartleShape[y][x] : '.';
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int sx = x - 1, sy = y - 1; // shape coordinates, row 0 at the top
                char c = At(sx, sy);
                Color32 colour = new(0, 0, 0, 0);
                if (c == '#') colour = new Color32(0xe2, 0x1d, 0x1d, 0xff);
                else if (c == '+') colour = new Color32(0xff, 0x5a, 0x48, 0xff);
                else if (At(sx - 1, sy) != '.' || At(sx + 1, sy) != '.' || At(sx, sy - 1) != '.' || At(sx, sy + 1) != '.') colour = new Color32(0x2a, 0x08, 0x08, 0xff);
                texture.SetPixel(x, height - 1 - y, colour);
            }
        texture.Apply();
        startleSprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(.5f, 0f), 11f);
        startleSprite.hideFlags = HideFlags.HideAndDontSave;
        return startleSprite;
    }

    /// <summary>
    /// A big red "!" pops up at the upper right of 이든's head (no speech bubble): it snaps in a little oversized,
    /// settles, holds, and fades. Real time.
    /// </summary>
    private IEnumerator Startle()
    {
        const float pop = .12f, settle = .1f, hold = .75f, fade = .18f;
        var body = context.Player.GetComponent<SpriteRenderer>();
        Bounds head = default;
        bool found = false;
        foreach (var c in context.Player.GetComponentsInChildren<Collider2D>())
            if (!c.isTrigger && c.enabled) { head = c.bounds; found = true; break; }
        if (!found) head = new Bounds(context.Player.transform.position + Vector3.up, new Vector3(.8f, 2f, 0f));
        // Upper right of his head, whichever way he faces.
        Vector2 at = new(head.max.x + .3f, head.max.y + .15f);

        startle = new GameObject("Volt Startle Mark").AddComponent<SpriteRenderer>();
        startle.transform.SetParent(transform, true);
        startle.sprite = StartleSprite();
        if (MonsterPixelLine.Unlit != null) startle.sharedMaterial = MonsterPixelLine.Unlit;
        startle.sortingLayerID = body != null ? body.sortingLayerID : SortingLayer;
        startle.sortingOrder = (body != null ? body.sortingOrder : 0) + 60;
        startle.transform.position = MonsterPixelLine.Snap(at);
        for (float t = 0f; t < pop + settle + hold + fade && startle != null; t += Time.unscaledDeltaTime)
        {
            float scale = t < pop ? Mathf.Lerp(.4f, 1.3f, t / pop) : t < pop + settle ? Mathf.Lerp(1.3f, 1f, (t - pop) / settle) : 1f;
            startle.transform.localScale = new Vector3(scale, scale, 1f);
            float out_ = Mathf.Clamp01((t - pop - settle - hold) / fade);
            startle.color = new Color(1f, 1f, 1f, 1f - out_);
            startle.transform.position = MonsterPixelLine.Snap(at + Vector2.up * (.12f * out_));
            yield return null;
        }
        if (startle != null) Destroy(startle.gameObject);
        startle = null;
    }

    private const float HudFadeSeconds = .4f;
    private static readonly string[] HudPaths = { "Skill_ZQ", "Skill_EX", "HP_Frame", "MP_Frame", "HotBar_Frame" };
    private readonly System.Collections.Generic.List<CanvasGroup> hudGroups = new();
    private int hudFadeId;

    /// <summary>The skill slots, HP / MP bars and quick slots fade out for the cutscene and back in after it (they stick
    /// out past the letterbox bars).</summary>
    public bool HudHidden { get; private set; }

    private IEnumerator FadeHud(bool visible) => FadeHud(visible, HudFadeSeconds);

    private IEnumerator FadeHud(bool visible, float seconds)
    {
        HudHidden = !visible;
        if (hudGroups.Count == 0)
        {
            foreach (var hud in InGameHudLookup.FindAll()) // the field HUD and a continued game's rig HUD
                foreach (string path in HudPaths)
                {
                    var slot = hud.transform.Find(path);
                    if (slot == null) continue;
                    var group = slot.GetComponent<CanvasGroup>();
                    if (group == null) group = slot.gameObject.AddComponent<CanvasGroup>();
                    hudGroups.Add(group);
                }
        }
        int id = ++hudFadeId; // a newer fade takes over
        float to = visible ? 1f : 0f;
        float from = hudGroups.Count > 0 && hudGroups[0] != null ? hudGroups[0].alpha : to;
        for (float t = 0f; t < seconds && id == hudFadeId; t += Time.unscaledDeltaTime)
        {
            SetHudAlpha(Mathf.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / seconds)));
            yield return null;
        }
        if (id == hudFadeId) SetHudAlpha(to);
    }

    private void SetHudAlpha(float alpha)
    {
        foreach (var group in hudGroups) if (group != null) group.alpha = alpha;
    }

    private static Sprite blankSprite;
    private static Sprite BlankSprite()
    {
        if (blankSprite != null) return blankSprite;
        var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
        texture.SetPixel(0, 0, Color.clear);
        texture.Apply();
        blankSprite = Sprite.Create(texture, new Rect(0, 0, 1, 1), new Vector2(.5f, .5f), 11f);
        blankSprite.hideFlags = HideFlags.HideAndDontSave;
        return blankSprite;
    }

    private void LoadArt()
    {
        rifle = Resources.Load<MonsterRifleProfile>(MonsterRifleTactics.ProfilePath);
        reticleFrames = Frames("GangLieutenant_Reticle");
        glintFrames = Frames("GangLieutenant_Glint");
        impactFrames = Frames("GangLieutenant_Impact");
        boltSound = Sound("Lieutenant_Bolt"); aimSound = Sound("Lieutenant_Aim"); lockSound = Sound("Lieutenant_Lock");
        shotSound = Sound("Lieutenant_Shot"); impactSound = Sound("Lieutenant_Impact");
    }

    private static Sprite[] Frames(string sheet) => Resources.LoadAll<Sprite>(MonsterRifleTactics.FxPath + sheet)
        .OrderBy(s => int.TryParse(s.name.Substring(s.name.LastIndexOf('_') + 1), out int n) ? n : 0).ToArray();

    private static AudioClip Sound(string name) => Resources.Load<AudioClip>(MonsterRifleTactics.SoundPath + name);

    // Cutscene sounds are heard in full (the listener is 이든; the shooter is meant to feel close).
    private static void PlayAt(AudioClip clip, float volume, float pitch)
    {
        if (clip == null) return;
        var go = new GameObject("Volt Cutscene Sound " + clip.name);
        var source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.pitch = pitch;
        source.clip = clip;
        source.volume = Mathf.Clamp01(volume) * GameSettings.SfxVolume;
        source.ignoreListenerPause = false;
        source.Play();
        Destroy(go, clip.length / Mathf.Max(.1f, pitch) + .2f);
    }

    private int SortingLayer
    {
        get
        {
            var renderer = voltBody != null ? voltBody : context.Player.GetComponent<SpriteRenderer>();
            return renderer != null ? renderer.sortingLayerID : 0;
        }
    }

    private int SortingOrder
    {
        get
        {
            var renderer = voltBody != null ? voltBody : context.Player.GetComponent<SpriteRenderer>();
            return (renderer != null ? renderer.sortingOrder : 0) + (rifle != null ? rifle.effectSortingOffset : 40);
        }
    }

    private void EnsureFx()
    {
        if (line == null) line = new MonsterPixelLine("Volt Cutscene Aim Line", SortingLayer, SortingOrder);
        if (reticle == null) reticle = FxRenderer("Volt Cutscene Reticle", SortingOrder + 2);
        if (glint == null) glint = FxRenderer("Volt Cutscene Glint", SortingOrder + 1);
    }

    private SpriteRenderer FxRenderer(string name, int order)
    {
        var renderer = new GameObject(name).AddComponent<SpriteRenderer>();
        renderer.transform.SetParent(transform, true);
        if (MonsterPixelLine.Unlit != null) renderer.sharedMaterial = MonsterPixelLine.Unlit;
        renderer.sortingLayerID = SortingLayer;
        renderer.sortingOrder = order;
        renderer.enabled = false;
        return renderer;
    }

    private static void ShowFrame(SpriteRenderer renderer, Sprite[] frames, int index, Vector2 world)
    {
        if (renderer == null) return;
        if (frames == null || frames.Length == 0) { renderer.enabled = false; return; }
        renderer.sprite = frames[Mathf.Clamp(index, 0, frames.Length - 1)];
        renderer.transform.position = MonsterPixelLine.Snap(world);
        renderer.enabled = true;
    }

    // Dotted red line, 1 on / 2 off, stopping short of the reticle.
    private void DrawAimLine(Vector2 from, Vector2 to) => line.Draw(from, to, i => i % 3 == 0 ? Red : (Color?)null, 6f);

    private void HideAim()
    {
        line?.Hide();
        if (reticle != null) reticle.enabled = false;
    }

    private IEnumerator GlintAtMuzzle(float seconds)
    {
        EnsureFx();
        for (float t = 0f; t < seconds && volt != null; t += Time.unscaledDeltaTime)
        {
            ShowFrame(glint, glintFrames, Mathf.FloorToInt(t / .06f) % 2, Muzzle());
            yield return null;
        }
        if (glint != null) glint.enabled = false;
    }

    private static Vector2 Chest(PlayerMovement2D player)
    {
        foreach (var c in player.GetComponentsInChildren<Collider2D>())
            if (!c.isTrigger && c.enabled) return c.bounds.center;
        return player.transform.position;
    }

    private static Vector2 Feet(PlayerMovement2D player)
    {
        foreach (var c in player.GetComponentsInChildren<Collider2D>())
            if (!c.isTrigger && c.enabled) return new Vector2(c.bounds.center.x, c.bounds.min.y);
        return player.transform.position;
    }

    // A pixel of his current frame (from its top-left) in world space, following flip and scale (same as the rifle).
    private Vector2 Muzzle()
    {
        if (voltBody == null || voltBody.sprite == null || rifle == null) return volt != null ? (Vector2)volt.transform.position : Vector2.zero;
        Sprite sprite = voltBody.sprite;
        float ppu = sprite.pixelsPerUnit;
        float x = (rifle.muzzlePixel.x + .5f - sprite.pivot.x) / ppu;
        float y = (sprite.rect.height - rifle.muzzlePixel.y - .5f - sprite.pivot.y) / ppu;
        if (voltBody.flipX) x = -x;
        Vector3 scale = volt.transform.lossyScale;
        return (Vector2)volt.transform.position + new Vector2(x * Mathf.Abs(scale.x), y * Mathf.Abs(scale.y));
    }

    private bool spawnedForShort;
    private static readonly RaycastHit2D[] groundHits = new RaycastHit2D[8];

    /// <summary>Puts him on the ground under where he stands: his body collider is cast straight down.</summary>
    private void SnapToGround()
    {
        // Only the solid body collider: his recognition / attack triggers reach below his feet and would stop the cast early.
        Collider2D solid = null;
        foreach (var c in volt.GetComponents<Collider2D>()) if (!c.isTrigger && c.enabled) { solid = c; break; }
        if (solid == null) return;
        Physics2D.SyncTransforms();
        int count = solid.Cast(Vector2.down, groundHits, 40f);
        float drop = float.MaxValue;
        for (int i = 0; i < count; i++)
        {
            var hit = groundHits[i];
            if (hit.collider == null || hit.collider.isTrigger || hit.collider.attachedRigidbody == context.Player.GetComponent<Rigidbody2D>()) continue;
            if (hit.collider.GetComponentInParent<MonsterFollowController>() != null) continue; // never another monster
            drop = Mathf.Min(drop, hit.distance);
        }
        if (drop == float.MaxValue || drop < .02f) return; // already standing, or nothing below (leave him to physics)
        PlaceVolt(volt.transform.position + Vector3.down * (drop - .01f));
        Physics2D.SyncTransforms();
    }

    private void PlaceVolt(Vector3 position)
    {
        volt.transform.position = position;
        var body = volt.GetComponent<Rigidbody2D>();
        if (body != null) { body.position = position; body.linearVelocity = Vector2.zero; }
    }

    private void MoveVolt(float x)
    {
        var body = volt.GetComponent<Rigidbody2D>();
        if (body != null) body.position = new Vector2(x, body.position.y);
        else volt.transform.position = new Vector3(x, volt.transform.position.y, 0f);
    }

    // Fades every sprite of his (body, flash overlay, markers) by the same share of its own alpha.
    private static void SetVoltAlpha(SpriteRenderer[] renderers, float[] alphas, float share)
    {
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null) continue;
            Color c = renderers[i].color;
            renderers[i].color = new Color(c.r, c.g, c.b, alphas[i] * share);
        }
    }

    private void SetTint(float brightness)
    {
        if (voltBody == null) return;
        voltBody.color = new Color(brightness, brightness, brightness, voltBody.color.a);
    }

    // 이든 flinches: one pixel back and forth, no damage.
    private static IEnumerator Flinch(Transform player, float away)
    {
        const float pixel = 1f / 11f;
        Vector3 origin = player.position;
        player.position = origin + new Vector3(away * pixel, 0f, 0f);
        yield return new WaitForSecondsRealtime(.06f);
        if (player != null && Mathf.Abs(player.position.x - (origin.x + away * pixel)) < .001f) player.position = origin;
    }

    private void SetSlowMotion(bool on)
    {
        if (on && !slowed) { Time.timeScale = SlowMotion; slowed = true; }
        else if (!on && slowed) { if (Mathf.Approximately(Time.timeScale, SlowMotion)) Time.timeScale = 1f; slowed = false; }
    }

    private void OnPlayerDied()
    {
        // Died in the fight: the reload resumes right at him with the short entrance.
        if (volt != null && volt.CurrentHealth > 0) ForestVoltEncounter.MarkRetry();
    }

    private bool musicHeld;
    private Animator holsterAnimator;   // switched off while the holster frames are shown by hand; OnDestroy turns it back on

    // Aim -> idle: the rifle spun in his front hand and swung onto his back (GangLieutenant_Holster, 4 frames,
    // Tools/GangLieutenantArt/lieutenant_holster.py), drawn frame by frame with his Animator paused.
    private static readonly float[] HolsterHold = { .09f, .08f, .07f, .16f };
    private IEnumerator Holster()
    {
        var frames = Resources.LoadAll<Sprite>(MonsterRifleTactics.FxPath + "GangLieutenant_Holster")
            .OrderBy(s => int.TryParse(s.name.Substring(s.name.LastIndexOf('_') + 1), out int n) ? n : 0).ToArray();
        var animator = volt != null ? volt.GetComponent<Animator>() : null;
        if (frames.Length == 0 || animator == null || voltBody == null) yield break;
        holsterAnimator = animator;
        animator.enabled = false;
        DarkSoundCues.PlayCue("Volt_Holster", .9f);
        for (int i = 0; i < frames.Length; i++)
        {
            voltBody.sprite = frames[i];
            yield return Wait(HolsterHold[Mathf.Min(i, HolsterHold.Length - 1)]);
        }
        animator.enabled = true;
        holsterAnimator = null;
    }

    private void ReleaseMusic()
    {
        if (!musicHeld) return;
        musicHeld = false;
        GameSoundService.PopEncounterMusic();
    }

    // His heavy boots out of the trees (Volt_Step: lower and louder than the ordinary dirt steps).
    private static void Footstep(float gain) => DarkSoundCues.PlayCue("Volt_Step", .55f * gain);

    // How many foot contacts the Walk animation has passed since it started (-1 until the Walk state is playing).
    // Contacts are read once from the clip's OnFootstepContact events, as fractions of the clip; two per loop if missing.
    private static int WalkContactIndex(Animator animator, ref float[] contacts)
    {
        if (animator == null) return -1;
        var state = animator.GetCurrentAnimatorStateInfo(0);
        if (!state.IsName("Walk")) return -1;
        if (contacts == null)
        {
            var clips = animator.GetCurrentAnimatorClipInfo(0);
            var clip = clips.Length > 0 ? clips[0].clip : null;
            contacts = clip == null || clip.length <= 0f ? Array.Empty<float>()
                : clip.events.Where(e => e.functionName == "OnFootstepContact").Select(e => e.time / clip.length).OrderBy(t => t).ToArray();
            if (contacts.Length == 0) contacts = new[] { 0f, .5f };
        }
        float time = Mathf.Max(0f, state.normalizedTime);
        int loops = Mathf.FloorToInt(time);
        float within = time - loops;
        int passed = 0;
        foreach (float at in contacts) if (within >= at) passed++;
        return loops * contacts.Length + passed - 1;
    }

    private void ReleaseLock()
    {
        if (!lockHeld) return;
        lockHeld = false;
        controls?.Release();
    }

    private void Unhook()
    {
        if (diedHooked && playerHealth != null) playerHealth.Died -= OnPlayerDied;
        diedHooked = false;
    }

    private void OnDestroy()
    {
        if (Active == this) Active = null;
        if (holsterAnimator != null) holsterAnimator.enabled = true;
        SetSlowMotion(false);
        ReleaseLock();
        ReleaseMusic();
        Unhook();
        line?.Dispose();
        hudFadeId++;
        SetHudAlpha(1f); // the HUD is never left hidden
        if (startle != null) Destroy(startle.gameObject);
        if (face != null) Destroy(face);
        if (volt != null && volt.CurrentHealth > 0 && voltBody != null) voltBody.color = Color.white; // also undoes a half-done fade-in
        // CinematicCamera / CinematicOverlay / the dialogue copy / the bar are on this object or its children.
    }

    // ------------------------------------------------------------------ small pixel effects

    /// <summary>A few dry leaves drifting down across the view (2x2 pixels, never rotated).</summary>
    private sealed class LeafFall : MonoBehaviour
    {
        private static readonly Color[] Colours = { new Color32(0x6b, 0x3e, 0x1c, 0xff), new Color32(0x8a, 0x55, 0x24, 0xff), new Color32(0x4a, 0x2c, 0x16, 0xff) };
        private float sway, phase, fall, age;
        private Vector3 origin;

        public static void Spawn(Transform owner, CinematicCamera view, int count)
        {
            float top = Camera.main != null ? Camera.main.transform.position.y + CinematicCamera.VisibleHalfHeight(Camera.main) : 4f;
            for (int i = 0; i < count; i++)
            {
                var go = new GameObject("Falling Leaf");
                go.transform.SetParent(owner, false);
                var renderer = go.AddComponent<SpriteRenderer>();
                renderer.sprite = MonsterPixelLine.Pixel;
                if (MonsterPixelLine.Unlit != null) renderer.sharedMaterial = MonsterPixelLine.Unlit;
                renderer.color = Colours[i % Colours.Length];
                renderer.sortingOrder = 200;
                go.transform.localScale = new Vector3(2f / 11f, 2f / 11f, 1f);
                var leaf = go.AddComponent<LeafFall>();
                leaf.origin = new Vector3(view.Centre.x + UnityEngine.Random.Range(-.8f, .8f) * view.HalfWidth, top + UnityEngine.Random.Range(0f, 1.5f), 0f);
                leaf.sway = UnityEngine.Random.Range(.3f, .7f);
                leaf.phase = UnityEngine.Random.Range(0f, 6f);
                leaf.fall = UnityEngine.Random.Range(.9f, 1.4f);
                go.transform.position = leaf.origin;
            }
        }

        private void Update()
        {
            age += Time.unscaledDeltaTime;
            var p = origin + new Vector3(Mathf.Sin(phase + age * 2.2f) * sway, -fall * age, 0f);
            transform.position = MonsterPixelLine.Snap(p);
            if (age > 6f) Destroy(gameObject);
        }
    }

    /// <summary>
    /// A gust for the close-up: dry leaves and thin pale streaks blown across the view, one after another, for about
    /// two seconds. Runs on real time (it keeps moving in the slow motion). Streaks go behind the characters, leaves in front.
    /// </summary>
    private sealed class WindGust : MonoBehaviour
    {
        private static readonly Color[] LeafColours = { new Color32(0x6b, 0x3e, 0x1c, 0xff), new Color32(0x8a, 0x55, 0x24, 0xff), new Color32(0x4a, 0x2c, 0x16, 0xff) };
        private float direction, delay, speed, height, wobble, phase, age, life;
        private bool started;
        private Vector2 origin;
        private SpriteRenderer spriteRenderer;
        private Color colour;

        public static void Spawn(Transform owner, float direction, int layer, int bodyOrder)
        {
            const int count = 16;
            for (int i = 0; i < count; i++)
            {
                bool leaf = i % 3 == 0;
                var go = new GameObject(leaf ? "Wind Leaf" : "Wind Streak");
                go.transform.SetParent(owner, false);
                var renderer = go.AddComponent<SpriteRenderer>();
                renderer.sprite = MonsterPixelLine.Pixel;
                if (MonsterPixelLine.Unlit != null) renderer.sharedMaterial = MonsterPixelLine.Unlit;
                renderer.sortingLayerID = layer;
                renderer.sortingOrder = leaf ? bodyOrder + 45 : bodyOrder - 1;
                renderer.enabled = false;
                float length = leaf ? 2f : UnityEngine.Random.Range(5f, 12f);
                go.transform.localScale = new Vector3(length / 11f, (leaf ? 2f : 1f) / 11f, 1f);
                var gust = go.AddComponent<WindGust>();
                gust.spriteRenderer = renderer;
                gust.direction = direction >= 0f ? 1f : -1f;
                gust.delay = UnityEngine.Random.Range(0f, 1.1f);
                gust.speed = leaf ? UnityEngine.Random.Range(6f, 9f) : UnityEngine.Random.Range(11f, 17f);
                gust.height = UnityEngine.Random.Range(-.85f, .85f);
                gust.wobble = leaf ? UnityEngine.Random.Range(.15f, .35f) : .03f;
                gust.phase = UnityEngine.Random.Range(0f, 6f);
                gust.colour = leaf ? LeafColours[i % LeafColours.Length] : new Color(.92f, .90f, .84f, UnityEngine.Random.Range(.22f, .42f));
            }
        }

        private void Update()
        {
            age += Time.unscaledDeltaTime;
            if (!started)
            {
                if (age < delay) return;
                var view = Camera.main;
                if (view == null) { Destroy(gameObject); return; }
                // Start just outside the upwind edge of what the camera shows now (it is zoomed in at this point).
                float halfHeight = CinematicCamera.VisibleHalfHeight(view), halfWidth = halfHeight * view.aspect;
                origin = new Vector2(view.transform.position.x - direction * (halfWidth + .6f), view.transform.position.y + height * halfHeight);
                life = (halfWidth * 2f + 1.2f) / speed;
                started = true;
                age = 0f;
                spriteRenderer.enabled = true;
            }
            float fade = Mathf.Clamp01(age / .08f) * Mathf.Clamp01((life - age) / .12f);
            spriteRenderer.color = new Color(colour.r, colour.g, colour.b, colour.a * fade);
            transform.position = MonsterPixelLine.Snap(origin + new Vector2(direction * speed * age, Mathf.Sin(phase + age * 9f) * wobble));
            if (age >= life) Destroy(gameObject);
        }
    }

    /// <summary>A small burst of dirt pixels thrown up by the warning shot.</summary>
    private sealed class DustPuff : MonoBehaviour
    {
        private Vector2 velocity;
        private float age, floor;
        private SpriteRenderer spriteRenderer;

        public static void Spawn(Transform owner, Vector2 at, int layer, int order)
        {
            for (int i = 0; i < 7; i++)
            {
                var go = new GameObject("Dust");
                go.transform.SetParent(owner, false);
                var renderer = go.AddComponent<SpriteRenderer>();
                renderer.sprite = MonsterPixelLine.Pixel;
                if (MonsterPixelLine.Unlit != null) renderer.sharedMaterial = MonsterPixelLine.Unlit;
                renderer.color = i % 2 == 0 ? new Color32(0x5a, 0x45, 0x33, 0xff) : new Color32(0x7a, 0x63, 0x4a, 0xff);
                renderer.sortingLayerID = layer;
                renderer.sortingOrder = order;
                go.transform.localScale = new Vector3(1f / 11f, 1f / 11f, 1f);
                go.transform.position = MonsterPixelLine.Snap(at);
                var dust = go.AddComponent<DustPuff>();
                dust.spriteRenderer = renderer;
                dust.floor = at.y;
                dust.velocity = new Vector2(UnityEngine.Random.Range(-1.6f, 1.6f), UnityEngine.Random.Range(1.5f, 3.2f));
            }
        }

        private void Update()
        {
            age += Time.deltaTime;
            velocity.y -= 9f * Time.deltaTime;
            var p = (Vector2)transform.position + velocity * Time.deltaTime;
            if (p.y < floor) { p.y = floor; velocity = Vector2.zero; }
            transform.position = MonsterPixelLine.Snap(p);
            if (age > .45f) spriteRenderer.color = new Color(spriteRenderer.color.r, spriteRenderer.color.g, spriteRenderer.color.b, Mathf.Clamp01(1f - (age - .45f) / .3f));
            if (age > .75f) Destroy(gameObject);
        }
    }

    /// <summary>The spent brass casing: 3x1 pixels, "turns" by swapping to a 1x3 frame, bounces twice and rests.</summary>
    private sealed class ShellCasing : MonoBehaviour
    {
        private static Sprite flat, upright;
        private Vector2 velocity;
        private float floor, age, frameAge;
        private int bounces;
        private bool resting;
        private SpriteRenderer spriteRenderer;

        public static void Spawn(Transform owner, Vector2 at, float side, float groundY, int layer, int order)
        {
            if (flat == null)
            {
                flat = Make(3, 1);
                upright = Make(1, 3);
            }
            var go = new GameObject("Shell Casing");
            go.transform.SetParent(owner, false);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = flat;
            if (MonsterPixelLine.Unlit != null) renderer.sharedMaterial = MonsterPixelLine.Unlit;
            renderer.sortingLayerID = layer;
            renderer.sortingOrder = order;
            go.transform.position = MonsterPixelLine.Snap(at);
            var shell = go.AddComponent<ShellCasing>();
            shell.spriteRenderer = renderer;
            shell.floor = groundY + .05f;
            // Thrown up and back, away from the muzzle (he faces -side).
            shell.velocity = new Vector2(side * 1.4f, 4.2f);
        }

        private static Sprite Make(int width, int height)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
            for (int x = 0; x < width; x++)
                for (int y = 0; y < height; y++)
                    texture.SetPixel(x, y, (x + y) % 3 == 0 ? new Color32(0xe0, 0xb2, 0x4c, 0xff) : new Color32(0xb0, 0x83, 0x2c, 0xff));
            texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(.5f, .5f), 11f);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        private void Update()
        {
            age += Time.deltaTime; // scaled: it floats in the slow motion
            if (!resting)
            {
                frameAge += Time.deltaTime;
                if (frameAge >= .07f) { frameAge = 0f; spriteRenderer.sprite = spriteRenderer.sprite == flat ? upright : flat; }
                velocity.y -= 14f * Time.deltaTime;
                var p = (Vector2)transform.position + velocity * Time.deltaTime;
                if (p.y <= floor && velocity.y < 0f)
                {
                    p.y = floor;
                    bounces++;
                    if (bounces == 1) DarkSoundCues.PlayCue("Shell_Casing", .8f);
                    velocity = new Vector2(velocity.x * .5f, -velocity.y * .35f);
                    if (bounces >= 3 || velocity.y < .6f) { resting = true; spriteRenderer.sprite = flat; }
                }
                transform.position = MonsterPixelLine.Snap(p);
            }
            if (age > 4f) Destroy(gameObject);
        }
    }
}

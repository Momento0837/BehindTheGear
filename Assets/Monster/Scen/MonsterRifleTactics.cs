using System.Linq;
using UnityEngine;

/// <summary>
/// Fight of the gang lieutenant "볼트", on top of an ordinary MonsterFollowController.
/// MonsterFollowController calls Tick() every FixedUpdate before its own chase logic; true = this frame is handled here.
///
/// PHASE 1 (health above phaseTwoHealthRatio, 50 %)
///   close (&lt; knifeRange)              -> returns false: the normal melee attack (knife) runs
///   knifeRange .. keepAwayDistance    -> backs away (faces the player); if blocked by a wall / ledge, shoots from there
///   aimMinDistance and farther        -> scope shot, only while he is on screen (off screen he walks closer first):
///                                        a reticle follows the player 1.5 s, freezes 0.3 s (white flash, scope glint) and
///                                        the shot flies through the frozen point and on, straight, until it hits the
///                                        player or the ground or leaves the camera -> Reload 1.7 s (no defence: the
///                                        opening) -> aims again at once (no cooldown).
///   guard                             -> while free he may block a melee swing from the front with the shield (no
///                                        damage), then counters with the knife. Never while aiming, firing or reloading.
///   burst gauge (MonsterVoltGauge)    -> fills in gaugeSeconds (15 s) from the start of the fight, also while he reloads
///                                        or stabs. Full -> 3 scope shots burstInterval (1.2 s) apart, each +1 power;
///                                        a round icon goes dark with every shot. Then the icons return and it refills.
///
/// PHASE CHANGE (once, the first time his health is at or below 50 %; nothing interrupts it)
///   whatever he was doing is dropped -> braces behind the shield (warning) -> shield charge at the player (jumping over
///   it dodges; a hit hurts and knocks the player away) -> the cover (MonsterVoltCover), a log from the pile that lies
///   behind where he started: pile within reach -> he walks to it and pulls the top log off; pile far (the player turned
///   the fight round) -> he hauls a log in from beyond the screen edge. He shoulders it, carries it a few steps toward the
///   player, swings it up (tilted) and drives it into the ground (dust, jolt). Meanwhile the gauge turns from blue to
///   ember from the left and two rounds are added (5).
///
/// PHASE 2
///   no single scope shot; he walks 1.15x faster. The gauge fills in 4 s after each volley. Full -> 5 shots 0.7 s apart:
///   for each the reticle follows the player and freezes 0.2 s before the shot (white flash, glint). A standing player is
///   aimed at directly; a moving one, shot by shot, either directly or ahead on his path (predictChance). Shots fly on.
///   cover -> melee swings from its far side hit the cover, not him (4 swings break it; he reels). A flask breaks on it
///   harmlessly. Jump over it and he can be hit. After it breaks: a close player gets the knife only, a far one the volleys.
///
/// While aiming, bursting or changing phase a hit does not make him flinch (super armour). Hits during a reload make it
/// longer. Hidden player (Q stealth) or his death: he stops and the hunt ends; before he notices the player he does not shoot.
/// Plan: Docs/문서정리/클로드용작업파일/MonsterImplementationPlan.md §7, GangLieutenantPlan.md §3.2, §8.1.
/// </summary>
[RequireComponent(typeof(MonsterFollowController))]
public sealed class MonsterRifleTactics : MonoBehaviour
{
    public const string ProfilePath = "Monsters/GangLieutenantRifle";
    public const string FxPath = "Monsters/GangLieutenantFx/";
    public const string SoundPath = "Audio/Lieutenant/";   // temporary synthesized sounds (Tools/GangLieutenantArt/lieutenant_audio*.py)

    private enum Phase { None, Track, Lock, Fire, Reload, Guard, Volley, ChargeUp, Charge, Fetch, Pickup, Carry, Raise, Deploy, Stagger }

    private static readonly Color Red = new(158f / 255f, 0f, 0f);         // #9e0000 armband red
    private static readonly Color RedShade = new(118f / 255f, 0f, 0f);    // #760000
    // The 3- and 5-shot bursts aim in brass gold with an ember shade (the gauge's colours), so a skill shot reads at once.
    private static readonly Color SkillGold = new(232f / 255f, 184f / 255f, 98f / 255f);
    private static readonly Color SkillShade = new(196f / 255f, 110f / 255f, 46f / 255f);
    private static readonly Color White = new(245f / 255f, 240f / 255f, 237f / 255f);

    private MonsterRifleProfile profile;
    private MonsterFollowController owner;
    private SpriteRenderer body;
    private Material bodyMaterial;   // his lit sprite material: the shield and the cover take the scene's light like he does
    private Phase phase;
    private float phaseStart, phaseEnd;
    private float nextShotTime, nextGuardTime;
    private bool engaged;
    // Cornered (cannot back away from a close player): he walks past the player to the open side, then fights on.
    private float breakoutUntil, nextBreakoutTime, breakoutDirection;
    private PlayerMapBounds2D mapBounds;
    private Vector2 reticle, lockPoint;
    private float recoilUntil;       // burst: the Fire frame is held this long before he aims again

    // Burst gauge and the two phases.
    private float gauge;             // seconds collected toward the next burst / volley
    private bool bursting;           // a burst (phase 1) or volley (phase 2) is running
    private int roundsLeft;          // shots still to fire in it
    private bool changeStarted;      // the phase change has begun (it happens once)
    private bool secondPhase;        // ...and is over: phase 2 rules apply
    private float emberBlend;        // 0 blue .. 1 ember (gauge colour, read by MonsterVoltGauge)
    private float chargeDirection;
    private bool chargeHitDone;
    private float nextVolleyShotAt;
    private bool flickerPlayed;
    // Phase 2: a player mashing the attack button runs into the shield.
    private float lastSwingAt = float.NegativeInfinity;
    private int swingCombo;
    private float volleyOffset;      // this volley shot's extra distance along the player's way (path reading)
    private bool volleyPredicts;     // this shot reads the player's path (aims ahead) instead of aiming at him
    private bool volleyLocked;
    private MonsterVoltCover cover;

    // The log pile (scenery he takes the cover from) and the log he carries.
    private SpriteRenderer logPile, carriedLog;
    private SpriteRenderer backgroundPile;   // the scene's own pile (background art), when there is one
    private bool pileTried, hauling;
    private Vector2 logFrom;         // where the carried log starts: the top of the pile, or beyond the screen edge
    private Vector2 plantFoot;       // where the cover will stand
    private float pickupFacing;      // he keeps facing the pile / the screen edge while he takes the log
    private float emberStart = -1f, emberSeconds = 1f;

    private Sprite[] reticleFrames, skillReticleFrames, glintFrames, impactFrames, shieldFrames, coverFrames, pileFrames, logFrames;
    private MonsterPixelLine line;
    private static AudioClip aimSound, lockSound, shotSound, boltSound, impactSound, guardSound;
    private static AudioClip burstReadySound, burstShotSound, flickerSound, chargeUpSound, chargeHitSound,
        coverPlantSound, coverHitSound, coverBreakSound, emberSound, logLiftSound, knifeSound;
    private Animator animator;
    private float lastAttackTime = -1f;
    private bool knifeCued;
    private SpriteRenderer reticleRenderer, glintRenderer, shieldRenderer;

    public bool IsShooting => phase != Phase.None;
    /// <summary>He has noticed the player and is hunting him (until stealth or death).</summary>
    public bool IsEngaged => engaged;

    // ---- read by MonsterVoltGauge
    public float GaugeRatio => bursting ? 1f : Mathf.Clamp01(gauge / GaugeSeconds);
    public float EmberBlend => emberBlend;
    /// <summary>Round icons to draw: 3, growing to 5 while the cover goes up.</summary>
    public int RoundsShown => secondPhase ? profile.phaseTwoBurstShots
        : profile.burstShots + Mathf.FloorToInt((profile.phaseTwoBurstShots - profile.burstShots) * Mathf.Clamp01((emberBlend - .55f) / .35f));
    /// <summary>How many of them are lit (the rest were fired in the running burst).</summary>
    public int RoundsLit => bursting ? roundsLeft : RoundsShown;
    public bool SecondPhase => secondPhase;

    private float GaugeSeconds => secondPhase ? profile.phaseTwoGaugeSeconds : profile.gaugeSeconds;
    private bool Changing => phase == Phase.ChargeUp || phase == Phase.Charge || phase == Phase.Fetch || phase == Phase.Pickup
        || phase == Phase.Carry || phase == Phase.Raise || phase == Phase.Deploy;
    private bool CoverUp => cover != null && cover.Alive;

    private void Awake()
    {
        owner = GetComponent<MonsterFollowController>();
        body = GetComponent<SpriteRenderer>();
        bodyMaterial = body != null ? body.sharedMaterial : null;
        profile = Resources.Load<MonsterRifleProfile>(ProfilePath);
        if (profile == null)
        {
            Debug.LogWarning("[Lieutenant] Resources/" + ProfilePath + " 가 없어 기본값으로 사격합니다.", this);
            profile = ScriptableObject.CreateInstance<MonsterRifleProfile>();
        }
        reticleFrames = LoadFrames("GangLieutenant_Reticle");
        skillReticleFrames = LoadFrames("GangLieutenant_ReticleSkill");
        if (skillReticleFrames.Length == 0) skillReticleFrames = reticleFrames;
        glintFrames = LoadFrames("GangLieutenant_Glint");
        impactFrames = LoadFrames("GangLieutenant_Impact");
        shieldFrames = LoadFrames("GangLieutenant_Shield");
        coverFrames = LoadFrames("GangLieutenant_Cover");
        pileFrames = LoadFrames("GangLieutenant_LogPile");
        logFrames = LoadFrames("GangLieutenant_Log");
        animator = GetComponent<Animator>();
        if (shotSound == null || burstShotSound == null || logLiftSound == null || knifeSound == null)
        {
            aimSound = Sound("Aim"); lockSound = Sound("Lock"); shotSound = Sound("Shot"); boltSound = Sound("Bolt");
            impactSound = Sound("Impact"); guardSound = Sound("Guard");
            burstReadySound = Sound("BurstReady"); burstShotSound = Sound("BurstShot"); flickerSound = Sound("Flicker");
            chargeUpSound = Sound("ChargeUp"); chargeHitSound = Sound("ChargeHit"); coverPlantSound = Sound("CoverPlant");
            coverHitSound = Sound("CoverHit"); coverBreakSound = Sound("CoverBreak"); emberSound = Sound("Ember");
            logLiftSound = Sound("LogLift"); knifeSound = Sound("Knife");
        }
        if (GetComponent<MonsterVoltGauge>() == null) gameObject.AddComponent<MonsterVoltGauge>();
        owner.UseRifleTactics(this);
    }

    private static AudioClip Sound(string name) => Resources.Load<AudioClip>(SoundPath + "Lieutenant_" + name);

    public static Sprite[] LoadFrames(string sheet) => Resources.LoadAll<Sprite>(FxPath + sheet)
        .OrderBy(s => int.TryParse(s.name.Substring(s.name.LastIndexOf('_') + 1), out int n) ? n : 0).ToArray();

    private void OnDisable() => Cancel();

    private void OnDestroy()
    {
        line?.Dispose();
        if (reticleRenderer != null) Destroy(reticleRenderer.gameObject);
        if (glintRenderer != null) Destroy(glintRenderer.gameObject);
        if (shieldRenderer != null) Destroy(shieldRenderer.gameObject);
        if (carriedLog != null) Destroy(carriedLog.gameObject);
        if (logPile != null) Destroy(logPile.gameObject);
        if (cover != null) Destroy(cover.gameObject);
    }

    private void Update()
    {
        // The gauge fills in real time through reloads, knife attacks and flinches; not during a burst or the phase change,
        // and not while the hunt is off (hidden player) or his AI is switched off (cutscenes).
        if (engaged && owner != null && owner.enabled && owner.CurrentHealth > 0 && !bursting && !Changing)
            gauge = Mathf.Min(GaugeSeconds, gauge + Time.deltaTime);
        if (shieldRenderer != null && shieldRenderer.enabled) PlaceShield();
        CueKnifeSwing();
        if (emberStart >= 0f && !secondPhase) emberBlend = Mathf.Clamp01((Time.time - emberStart) / emberSeconds);
        PlaceCarriedLog();
    }

    // His knife stab (MonsterFollowController's normal attack, Attack clip): the blade whooshes as the arm comes through,
    // just before the hit frame (34/60 s). Played here so the shared controller stays as it is.
    private void CueKnifeSwing()
    {
        if (animator == null || owner == null || owner.CurrentHealth <= 0) return;
        var state = animator.GetCurrentAnimatorStateInfo(0);
        if (!state.IsName("Base Layer.Attack")) { knifeCued = false; lastAttackTime = -1f; return; }
        float t = state.normalizedTime * state.length;
        if (t < lastAttackTime) knifeCued = false;    // the stab started over
        lastAttackTime = t;
        if (knifeCued || t < profile.knifeSwingSoundAt) return;
        knifeCued = true;
        PlaySound(knifeSound, .9f);
    }

    // ------------------------------------------------------------------ called by MonsterFollowController

    public bool Tick()
    {
        Transform target = owner.Target;
        PlayerHealth health = owner.TargetHealth;
        if (target == null || health == null || health.IsDead || PlayerSkills.IsHiddenFromMonsters(health))
        {
            Cancel();
            engaged = false;          // stealth (or death) breaks the pursuit
            return false;
        }
        float now = Time.time;
        Vector2 me = owner.BodyPosition;
        float dx = target.position.x - me.x;
        float distance = Mathf.Abs(dx);

        // Damage that does not go through AbsorbHit (poison ticks, a hit that lands mid-stab) also starts the change.
        if (!changeStarted && BelowHalf(owner.CurrentHealth, owner.MaxHealth)) BeginPhaseChange(now, dx);

        switch (phase)
        {
            case Phase.Track:
                if (!owner.CanSeeTarget()) { Cancel(); nextShotTime = now + 1f; break; }
                owner.TacticStop();
                owner.TacticFace(dx);
                if (now >= recoilUntil) owner.TacticPlay("Aim");
                FollowReticle(TargetPoint(target));
                DrawSnipe(now, false);
                if (now >= phaseEnd)
                {
                    phase = Phase.Lock; phaseStart = now; phaseEnd = now + profile.snipeLockSeconds;
                    lockPoint = reticle; PlayAt(lockSound, .8f, lockPoint);
                }
                return true;
            case Phase.Lock:
                owner.TacticStop();
                DrawSnipe(now, true);
                if (now >= phaseEnd) FireScope(target, dx, now);
                return true;
            case Phase.Fire:
                owner.TacticStop();
                if (now >= phaseEnd) StartReload(now, profile.reloadSeconds);
                return true;
            case Phase.Reload:
                owner.TacticStop();
                if (now >= phaseEnd) { phase = Phase.None; nextShotTime = now; owner.TacticPlay("Idle"); }
                return true;
            case Phase.Guard:
                owner.TacticStop();
                owner.TacticFace(dx);
                if (now < phaseEnd) return true;
                phase = Phase.None;
                ShowShield(false);
                if (distance <= profile.counterRange) { owner.TacticFace(dx); owner.TacticAttackNow(); }   // counter
                else owner.TacticPlay("Idle");
                return true;
            case Phase.Volley:
                TickVolley(target, dx, now);
                return true;
            case Phase.ChargeUp:
                owner.TacticStop();
                owner.TacticFace(chargeDirection);
                if (now >= phaseEnd) { phase = Phase.Charge; phaseStart = now; phaseEnd = now + profile.chargeMaxSeconds; }
                return true;
            case Phase.Charge:
                TickCharge(target, health, me, dx, now);
                return true;
            case Phase.Fetch:
            {
                float toPile = HasPile ? PileFoot().x - me.x : 0f;
                if (!HasPile || now >= phaseEnd) { StartPickup(target, me, now, true); return true; }
                if (Mathf.Abs(toPile) <= 1.1f) { StartPickup(target, me, now, false); return true; }
                float step = toPile < 0f ? -1f : 1f;
                if (!CanStepTo(step)) { StartPickup(target, me, now, true); return true; }
                owner.TacticFace(step);
                owner.TacticMove(step * profile.fetchSpeed);
                owner.TacticPlay("Walk");
                return true;
            }
            case Phase.Pickup:
                owner.TacticStop();
                owner.TacticFace(pickupFacing);
                if (now >= phaseEnd)
                {
                    phase = Phase.Carry; phaseStart = now; phaseEnd = now + profile.carrySeconds;
                    owner.TacticPlay("Walk", true);
                }
                return true;
            case Phase.Carry:
            {
                float toward = dx < 0f ? -1f : 1f;
                owner.TacticFace(toward);
                bool roomy = CanStepTo(toward) && distance > profile.coverDistance + 1.2f;
                if (now >= phaseEnd || !roomy) { StartRaise(target, now); return true; }
                owner.TacticMove(toward * profile.carrySpeed);
                owner.TacticPlay("Walk");
                return true;
            }
            case Phase.Raise:
                owner.TacticStop();
                owner.TacticFace(dx);
                if (now >= phaseEnd) StartDeploy(now);
                return true;
            case Phase.Deploy:
                owner.TacticStop();
                owner.TacticFace(dx);
                if (now >= phaseEnd) FinishPhaseChange();
                return true;
            case Phase.Stagger:
                owner.TacticStop();
                if (now >= phaseEnd) { phase = Phase.None; owner.TacticPlay("Idle"); }
                return true;
        }

        return secondPhase ? TickSecondPhase(target, dx, distance, now) : TickFirstPhase(target, me, dx, distance, now);
    }

    // Free in phase 1: knife up close, back away at mid range, scope shot from farther, burst when the gauge is full.
    private bool TickFirstPhase(Transform target, Vector2 me, float dx, float distance, float now)
    {
        // Slipping out of a corner: keep walking past the player until he is clear on the other side.
        if (now < breakoutUntil)
        {
            bool clear = dx * breakoutDirection < 0f && distance >= profile.keepAwayDistance + profile.breakoutClearance;
            if (!clear && CanStepTo(breakoutDirection))
            {
                owner.TacticFace(breakoutDirection);
                owner.TacticMove(breakoutDirection * profile.chaseSpeed * profile.breakoutSpeedMultiplier);
                owner.TacticPlay("Walk");
                return true;
            }
            breakoutUntil = 0f;
        }
        // Cornered: the player is close and there is no room behind him (wall, ledge or the map edge). Instead of
        // standing pinned there, he slips past to the side with room. Open to hits on the way: bodies do not collide.
        // Does not wait to be "engaged": a player who is already inside knife range never triggers the noticing
        // below, and he would stand there stabbing instead of getting out.
        if (distance < profile.keepAwayDistance && now >= nextBreakoutTime && !owner.TacticBusy
            && !CanStepTo(dx < 0f ? 1f : -1f) && CanStepTo(dx < 0f ? -1f : 1f))
        {
            if (!engaged) Engage();
            breakoutDirection = dx < 0f ? -1f : 1f;
            breakoutUntil = now + profile.breakoutMaxSeconds;
            nextBreakoutTime = breakoutUntil + profile.breakoutCooldown;
            return true;
        }
        float sinceStab = now - owner.LastAttackEndTime;
        if (sinceStab >= 0f && sinceStab < profile.retreatAfterStabSeconds && distance < profile.keepAwayDistance)
        {
            if (Retreat(dx, profile.retreatAfterStabSpeed)) return true;
        }
        // A player who walks straight up to him is noticed at once (the knife takes over, but the hunt, the gauge and the
        // shots start too); before, he only ever stabbed and never began the fight proper.
        if (distance < profile.knifeRange)
        {
            if (!engaged && owner.CanSeeTarget()) Engage();
            return false;
        }
        bool inRange = distance <= profile.aimMaxDistance && Mathf.Abs(target.position.y - me.y) <= profile.maxHeightDifference;
        bool seen = inRange && owner.CanSeeTarget();
        // Noticing: only while he is on screen and the player is close enough (or he was hit, see AbsorbHit).
        // Until then he does not shoot at all.
        if (!engaged && distance <= profile.noticeDistance && OnScreen() && owner.CanSeeTarget()) Engage();
        if (!engaged) return false;                   // not noticed yet: ordinary patrol / chase
        // He shoots only from on screen, so the player always sees who is aiming: off screen he keeps coming.
        if (!seen || !OnScreen()) return Chase(dx, profile.chaseSpeed);

        // The gauge is full: the 3-shot burst, from wherever he stands (even pressed close).
        if (gauge >= GaugeSeconds) { StartBurst(target, dx, now); return true; }

        bool ready = now >= nextShotTime;
        if (ready && distance >= profile.aimMinDistance) { StartScope(target, dx, now, profile.snipeTrackSeconds, false); return true; }
        if (distance < profile.keepAwayDistance)
        {
            if (Retreat(dx, profile.retreatSpeed)) return true;
            if (ready) { StartScope(target, dx, now, profile.snipeTrackSeconds, false); return true; }   // cornered: shoot from here
        }
        owner.TacticStop();
        owner.TacticFace(dx);
        owner.TacticPlay("Idle");
        return true;
    }

    // Free in phase 2: no scope shot. Knife for a close player he can reach, the volley whenever the gauge is full.
    private bool TickSecondPhase(Transform target, float dx, float distance, float now)
    {
        if (!engaged) Engage();
        float speed = profile.chaseSpeed * profile.phaseTwoSpeedMultiplier;
        bool behindCover = CoverBetween(target);      // the player is on the far side of the standing cover
        if (!behindCover && distance <= profile.phaseTwoMeleeDistance)
        {
            if (distance < profile.knifeRange) return false;      // the normal knife attack
            return Chase(dx, speed);
        }
        // Behind the log: he keeps to the spot where his barrel lies on its top (braced), and fires from there.
        if (behindCover && cover.Landed)
        {
            float toCover = cover.X < owner.BodyPosition.x ? -1f : 1f;
            float braceX = cover.X - toCover * profile.coverDistance;
            float off = braceX - owner.BodyPosition.x;
            if (Mathf.Abs(off) > .12f && CanStepTo(Mathf.Sign(off)))
            {
                owner.TacticFace(off);
                owner.TacticMove(Mathf.Sign(off) * Mathf.Min(speed, Mathf.Abs(off) / Time.fixedDeltaTime));
                owner.TacticPlay("Walk");
                return true;
            }
            owner.TacticFace(toCover);
        }
        if (gauge >= GaugeSeconds && (behindCover || owner.CanSeeTarget())) { StartVolley(dx, now); return true; }
        // No cover left and the player far out of rifle range (or off screen): close in a little. Behind the cover he holds.
        if (!CoverUp && (distance > profile.aimMaxDistance || !OnScreen())) return Chase(dx, speed);
        if (behindCover) { owner.TacticStop(); owner.TacticPlay("Aim"); return true; }   // braced on the log, rifle laid on it
        owner.TacticStop();
        owner.TacticFace(dx);
        owner.TacticPlay("Idle");
        return true;
    }

    /// <summary>
    /// Called when he takes damage. true = no flinch (keep going). The first hit that takes him to half health or below
    /// starts the phase change instead of a flinch.
    /// </summary>
    public bool AbsorbHit(int health, int maxHealth)
    {
        if (!engaged) Engage();                       // being hit always starts the pursuit
        if (!changeStarted && BelowHalf(health, maxHealth))
        {
            Transform target = owner.Target;
            BeginPhaseChange(Time.time, target != null ? target.position.x - owner.BodyPosition.x : (body != null && body.flipX ? 1f : -1f));
            return true;
        }
        if (Changing || bursting) return true;
        switch (phase)
        {
            case Phase.Track: case Phase.Lock: case Phase.Fire: return true;
            case Phase.Reload: phaseEnd += profile.reloadHitExtra; return true;
            default: return false;
        }
    }

    private bool BelowHalf(int health, int maxHealth) => health > 0 && health <= maxHealth * profile.phaseTwoHealthRatio;

    // The fight starts here: the gauge begins to fill (it is not reset when he finds a hidden player again).
    private void Engage() => engaged = true;

    // Walks toward the player. Blocked by a wall / ledge: stands and faces him.
    private bool Chase(float dx, float speed)
    {
        float toward = dx < 0f ? -1f : 1f;
        if (!CanStepTo(toward)) { owner.TacticStop(); owner.TacticFace(dx); owner.TacticPlay("Idle"); return true; }
        owner.TacticFace(dx);
        owner.TacticMove(toward * speed);
        owner.TacticPlay("Walk");
        return true;
    }

    /// <summary>
    /// A player melee swing is about to land on him. true = the standing cover between them takes it instead (it counts
    /// its own hits through MonsterVoltCover.ReceiveMeleeDamage, so nothing is counted here).
    /// </summary>
    public bool CoverShields() => cover != null && cover.Shields && OnFarSideOfCover(owner.Target);

    private bool CoverBetween(Transform target) => CoverUp && OnFarSideOfCover(target);

    private bool OnFarSideOfCover(Transform target)
    {
        if (cover == null || target == null) return false;
        float me = owner.BodyPosition.x;
        return (cover.X - me) * (target.position.x - cover.X) > 0f;
    }

    /// <summary>
    /// A player melee swing is about to land. true = blocked with the shield (no damage). Phase 1 only, while engaged
    /// and free, from the front, by chance with a cooldown; a guard already up blocks every swing until it ends.
    /// </summary>
    public bool TryGuard(float hitDirection)
    {
        float now = Time.time;
        swingCombo = now - lastSwingAt <= profile.phaseTwoComboGap ? swingCombo + 1 : 1;
        lastSwingAt = now;
        if (phase == Phase.Guard && now < phaseEnd)
        {
            if (secondPhase) phaseEnd = now + profile.guardSeconds;   // mashing on: the shield stays up
            Blocked();
            return true;
        }
        if (secondPhase) return TryMashGuard(now);
        if (!engaged || changeStarted || phase != Phase.None) return false;
        Transform target = owner.Target;
        if (target == null) return false;
        float toPlayer = target.position.x - owner.BodyPosition.x;
        // hitDirection pushes the monster away from the player; a hit from behind pushes the way he faces.
        bool facingRight = body != null && body.flipX;
        if (Mathf.Abs(toPlayer) > profile.counterRange + 1f || (toPlayer > 0f) != facingRight && Mathf.Abs(toPlayer) > .3f) return false;
        if (owner.TacticBusy || now < nextGuardTime) return false;
        if (Random.value > profile.guardChance) return false;
        phase = Phase.Guard;
        phaseStart = now;
        phaseEnd = now + profile.guardSeconds;
        nextGuardTime = phaseEnd + profile.guardCooldown;
        HideFx();
        owner.TacticStop();
        Blocked();
        return true;
    }

    // Phase 2: the first swing of a string lands; from the next one (within phaseTwoComboGap) every swing hits the shield,
    // even mid-flinch, until the player stops; then the knife counter if he is still close (Phase.Guard ends that way).
    private bool TryMashGuard(float now)
    {
        if (!engaged || swingCombo <= profile.phaseTwoGuardAfterSwings) return false;
        if (phase != Phase.None && phase != Phase.Stagger) return false;       // aiming, volley, reload: the opening stays
        Transform target = owner.Target;
        if (target == null) return false;
        float toPlayer = target.position.x - owner.BodyPosition.x;
        if (Mathf.Abs(toPlayer) > profile.counterRange + 1f) return false;
        owner.TacticInterruptAction();                // drop the flinch / knife wind-up and raise the shield
        owner.TacticFace(toPlayer);
        HideFx();
        owner.TacticStop();
        phase = Phase.Guard;
        phaseStart = now;
        phaseEnd = now + profile.guardSeconds;
        Blocked();
        return true;
    }

    private void Blocked()
    {
        owner.TacticPlay("Guard", true);
        ShowShield(true);
        PlaySound(guardSound, .8f);
        // spark on the shield, toward the player
        MonsterFxPlayer.Play(impactFrames, MonsterPixelLine.Snap(SpritePixelToWorld(profile.shieldPixel)), .05f, SortingLayer, SortingOrder);
    }

    /// <summary>
    /// Drops what he is doing (the player hid, a shockwave, his death, the component going away). A phase change that
    /// was under way is completed on the spot, so phase 2 can never be skipped.
    /// </summary>
    public void Cancel()
    {
        bool alive = owner != null && owner.CurrentHealth > 0;
        if (Changing)
        {
            if (alive && isActiveAndEnabled)
            {
                if (cover == null) { PickPlantSpot(owner.Target); PlantCover(0f); }
                cover?.FinishPlanting();
            }
            FinishPhaseChange();
        }
        if (carriedLog != null) carriedLog.enabled = false;
        if (bursting) EndBurst();
        if (phase != Phase.None && alive && isActiveAndEnabled) owner.TacticPlay("Idle");
        phase = Phase.None;
        HideFx();
        ShowShield(false);
        if (!alive && cover != null) cover.Collapse();     // he is dead: the cover falls with him
    }

    // ------------------------------------------------------------------ scope shot and the phase-1 burst

    private void StartScope(Transform target, float dx, float now, float trackSeconds, bool afterShot)
    {
        owner.TacticStop();
        owner.TacticFace(dx);
        if (afterShot) recoilUntil = now + .22f;      // hold the Fire frame a moment, then the rifle comes back up
        else { recoilUntil = now; owner.TacticPlay("Aim", true); reticle = TargetPoint(target); }
        phase = Phase.Track;
        phaseStart = now;
        phaseEnd = now + Mathf.Max(.05f, trackSeconds);
        PlaySound(aimSound, .7f);
    }

    private void StartBurst(Transform target, float dx, float now)
    {
        bursting = true;
        roundsLeft = profile.burstShots;
        PlaySound(burstReadySound, .9f);
        StartScope(target, dx, now, profile.burstInterval - profile.snipeLockSeconds, false);
    }

    private void EndBurst()
    {
        bursting = false;
        roundsLeft = 0;
        gauge = 0f;                                   // refills from empty, counted from the end of the burst
    }

    private void FireScope(Transform target, float dx, float now)
    {
        HideFx();
        Vector2 muzzle = SpritePixelToWorld(profile.muzzlePixel);
        int power = bursting ? profile.burstShotPower : profile.snipePower;
        FireStraight(muzzle, lockPoint, power);
        PlaySound(bursting ? burstShotSound : shotSound, 1f);
        owner.TacticPlay("Fire", true);
        if (bursting && --roundsLeft > 0)
        {
            // Next shot of the burst: the reticle picks the player up again from where it is.
            StartScope(target, dx, now, profile.burstInterval - profile.snipeLockSeconds, true);
            return;
        }
        if (bursting) EndBurst();
        phase = Phase.Fire;
        phaseStart = now;
        phaseEnd = now + Mathf.Max(.05f, owner.TacticClipLength("Fire"));
    }

    // Through the aimed point and on in the same line until it hits the player or the ground, or is off the camera.
    // It passes through his own cover.
    private void FireStraight(Vector2 muzzle, Vector2 through, int power)
    {
        MonsterBullet.Fire(muzzle, through - muzzle, profile.snipeBulletSpeed, power, profile.shotHitSize, 200f, true,
            SortingLayer, SortingOrder, impactFrames, null, impactSound, cover != null ? cover.transform : null, profile.shotOffscreenMargin);
    }

    private void StartReload(float now, float seconds)
    {
        phase = Phase.Reload;
        phaseStart = now;
        phaseEnd = now + seconds;
        owner.TacticPlay("Reload", true);
        PlaySound(boltSound, .8f);
    }

    // ------------------------------------------------------------------ phase change: shield charge -> back off -> cover

    private void BeginPhaseChange(float now, float dx)
    {
        changeStarted = true;
        if (bursting) EndBurst();
        HideFx();
        owner.TacticInterruptAction();                // a flinch or knife wind-up in progress is dropped
        owner.TacticStop();
        chargeDirection = dx < 0f ? -1f : 1f;
        chargeHitDone = false;
        owner.TacticFace(chargeDirection);
        owner.TacticPlay("Guard", true);
        ShowShield(true);
        PlaySound(chargeUpSound, .95f);
        phase = Phase.ChargeUp;
        phaseStart = now;
        phaseEnd = now + profile.chargeWindupSeconds;
    }

    private void TickCharge(Transform target, PlayerHealth health, Vector2 me, float dx, float now)
    {
        owner.TacticFace(chargeDirection);
        // Past the player by the overshoot, out of time, or a wall / ledge ahead: the charge is over.
        bool passed = dx * chargeDirection < -profile.chargeOvershoot;
        if (now >= phaseEnd || passed || !CanStepTo(chargeDirection))
        {
            ShowShield(false);
            BeginPlant(target, now);                  // straight on: the log comes out of his kit and goes in
            return;
        }
        owner.TacticMove(chargeDirection * profile.chargeSpeed);
        owner.TacticPlay("Guard");                    // he runs in behind the shield, braced as when he blocks
        if (chargeHitDone) return;
        Collider2D playerBody = SolidCollider(target);
        Collider2D mine = SolidCollider(transform);
        if (playerBody == null) return;
        Bounds p = playerBody.bounds;
        float feet = mine != null ? mine.bounds.min.y : me.y - 1f;
        if (p.min.y >= feet + profile.chargeJumpClearance) return;                     // jumped over it
        Vector2 centre = me + new Vector2(chargeDirection * profile.chargeHitSize.x * .5f, 0f);
        bool overlap = Mathf.Abs(p.center.x - centre.x) <= p.extents.x + profile.chargeHitSize.x * .5f
            && Mathf.Abs(p.center.y - centre.y) <= p.extents.y + profile.chargeHitSize.y * .5f;
        if (!overlap) return;
        chargeHitDone = true;
        health.TakeDamage(profile.chargePower);
        PlayerStun.Apply(health, chargeDirection * profile.chargePushSpeed, profile.chargeHop, profile.chargePushSeconds, 0f);
        PlaySound(chargeHitSound, 1f);
        MonsterFxPlayer.Play(impactFrames, MonsterPixelLine.Snap(p.center), .06f, SortingLayer, SortingOrder);
    }

    // He takes a log: off the pile beside him, or (haul) pulled in along the ground from beyond the screen edge behind him.
    private void StartPickup(Transform target, Vector2 me, float now, bool haul)
    {
        hauling = haul || !HasPile;
        float away = target != null && target.position.x > me.x ? -1f : 1f;
        if (hauling)
        {
            pickupFacing = away;                      // he reaches back to where it comes from
            logFrom = new Vector2(CameraEdgeX(away) + away * 1.5f, GroundY(me.x) + .25f);
        }
        else
        {
            pickupFacing = PileFoot().x < me.x ? -1f : 1f;
            logFrom = PileTop();
            if (logPile != null && pileFrames != null && pileFrames.Length > 1) logPile.sprite = pileFrames[1];   // the top log comes off
        }
        owner.TacticStop();
        owner.TacticFace(pickupFacing);
        owner.TacticPlay("Idle", true);               // rifle slung, hands free for the log
        PlaySound(logLiftSound, .9f);
        PlaySound(emberSound, .7f);
        phase = Phase.Pickup;
        phaseStart = now;
        phaseEnd = now + (hauling ? profile.haulSeconds : profile.pickupSeconds);
        // The gauge turns ember from now until the log stands.
        emberStart = now;
        emberSeconds = Mathf.Max(.1f, (phaseEnd - now) + profile.carrySeconds + profile.raiseSeconds + profile.plantDropSeconds + profile.coverDeploySeconds);
        ShowCarriedLog(0);
    }

    // Right after the charge: he draws a log from his kit (it rises out of him, in front of his chest), swings it up
    // over the spot in front of him and drives it in. No fetching. The gauge turns ember from here until it stands.
    private void BeginPlant(Transform target, float now)
    {
        owner.TacticStop();
        if (target != null) owner.TacticFace(target.position.x - owner.BodyPosition.x);
        logFrom = SpritePixelToWorld(profile.shieldPixel);
        emberStart = now;
        PlaySound(emberSound, .7f);
        PlaySound(logLiftSound, .7f);
        ShowCarriedLog(0);
        StartRaise(target, now);
    }

    private void StartRaise(Transform target, float now)
    {
        owner.TacticStop();
        PickPlantSpot(target);
        owner.TacticPlay("Guard", true);              // both hands up: he swings the log upright
        phase = Phase.Raise;
        phaseStart = now;
        phaseEnd = now + profile.raiseSeconds;
        EmberEndsAt(phaseEnd + profile.plantDropSeconds + profile.coverDeploySeconds);
    }

    // The ember spread finishes exactly when the log stands, however long the fetching took.
    private void EmberEndsAt(float end)
    {
        if (emberStart < 0f) return;
        emberSeconds = Mathf.Max(.1f, end - emberStart);
    }

    private void StartDeploy(float now)
    {
        if (carriedLog != null) carriedLog.enabled = false;
        PlantCover(profile.plantDropSeconds);
        owner.TacticPlay("Guard", true);              // the Guard clip opens on its "blow" frame: he drives it down
        phase = Phase.Deploy;
        phaseStart = now;
        phaseEnd = now + profile.plantDropSeconds + profile.coverDeploySeconds;
        EmberEndsAt(phaseEnd);
    }

    // Where the log will stand: coverDistance in front of him toward the player, on the ground there.
    private void PickPlantSpot(Transform target)
    {
        Vector2 me = owner.BodyPosition;
        float side = target != null && target.position.x < me.x ? -1f : 1f;
        float x = me.x + side * (CanStepTo(side) ? profile.coverDistance : profile.coverDistance * .5f);
        plantFoot = new Vector2(x, GroundY(x));
    }

    private float GroundY(float x)
    {
        Vector2 me = owner.BodyPosition;
        Collider2D mine = SolidCollider(transform);
        float feet = mine != null ? mine.bounds.min.y : me.y - 1f;
        var filter = new ContactFilter2D { useTriggers = false };
        filter.SetLayerMask(LayerMask.GetMask("Ground"));
        var hits = new RaycastHit2D[4];
        int count = Physics2D.Raycast(new Vector2(x, me.y + 1f), Vector2.down, filter, hits, 8f);
        for (int i = 0; i < count; i++)
            if (cover == null || hits[i].collider.transform != cover.transform) return hits[i].point.y;
        return feet;
    }

    private void PlantCover(float dropSeconds)
    {
        if (cover != null || coverFrames == null || coverFrames.Length == 0) return;
        cover = MonsterVoltCover.Plant(plantFoot, coverFrames, bodyMaterial, SortingLayer, (body != null ? body.sortingOrder : 0) + 6,
            profile.coverSize, Random.Range(profile.coverHits, Mathf.Max(profile.coverHits, profile.coverHitsMax) + 1), dropSeconds > 0f ? profile.plantDropHeight : 0f, Mathf.Max(.02f, dropSeconds),
            GetComponentsInChildren<Collider2D>(true), coverPlantSound, coverHitSound, coverBreakSound, OnCoverBroken);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(cover.gameObject, gameObject.scene);
    }

    // ------------------------------------------------------------------ the log pile and the carried log

    // Once, when he first has a player to face: the pile lies logPileBehind behind him (away from the player), inside the
    // area the player can reach, on the ground. Scenery only (no collider).
    private void PlacePile()
    {
        pileTried = true;
        // The scene's own pile (RustMill's background log pile, west of the mill): he takes the log from there.
        if (!string.IsNullOrEmpty(profile.backgroundPileTexture))
            foreach (var layer in FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
                if (layer.gameObject.scene == gameObject.scene && layer.sprite != null && layer.sprite.texture != null
                    && layer.sprite.texture.name == profile.backgroundPileTexture) { backgroundPile = layer; return; }
        if (pileFrames == null || pileFrames.Length == 0) return;
        Vector2 me = owner.BodyPosition;
        float away = owner.Target.position.x < me.x ? 1f : -1f;
        float x = me.x + away * profile.logPileBehind;
        if (mapBounds == null) mapBounds = owner.Target.GetComponent<PlayerMapBounds2D>();
        if (mapBounds != null && mapBounds.HasHorizontalBounds)
        {
            Vector2 range = mapBounds.HorizontalBounds;
            x = Mathf.Clamp(x, range.x + 1.5f, range.y - 1.5f);
        }
        var go = new GameObject("Volt Log Pile");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, gameObject.scene);
        go.transform.position = MonsterPixelLine.Snap(new Vector2(x, GroundY(x)));
        logPile = go.AddComponent<SpriteRenderer>();
        logPile.sprite = pileFrames[0];
        if (bodyMaterial != null) logPile.sharedMaterial = bodyMaterial;
        logPile.sortingLayerID = SortingLayer;
        logPile.sortingOrder = (body != null ? body.sortingOrder : 0) - 1;   // he stands in front of it
    }

    private void ShowCarriedLog(int frame)
    {
        if (logFrames == null || logFrames.Length == 0) return;
        if (carriedLog == null)
        {
            carriedLog = new GameObject("Volt Carried Log").AddComponent<SpriteRenderer>();
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(carriedLog.gameObject, gameObject.scene);
            if (bodyMaterial != null) carriedLog.sharedMaterial = bodyMaterial;
        }
        carriedLog.sprite = logFrames[Mathf.Min(frame, logFrames.Length - 1)];
        carriedLog.sortingLayerID = SortingLayer;
        // On his far shoulder (carrying) it is behind him, so his head stays clear; pulled in and swung up it is in front.
        carriedLog.sortingOrder = (body != null ? body.sortingOrder : 0) + (phase == Phase.Carry ? -1 : 4);
        carriedLog.enabled = true;
    }

    // Moves the carried log every frame, pixel by pixel:
    //   Pickup (pile): from the top of the pile up onto his shoulder, rising in an arc.
    //   Pickup (haul): along the ground from beyond the screen edge to his feet, then up onto his shoulder.
    //   Carry: on his shoulder, bobbing a pixel with his steps.
    //   Raise: lifted off the shoulder in front of him, tilting upright halfway (the tilted frame), over the plant spot.
    private void PlaceCarriedLog()
    {
        if (carriedLog == null || !carriedLog.enabled || body == null) return;
        float now = Time.time;
        bool facingRight = body.flipX;
        carriedLog.flipX = !facingRight;               // the cut end leads, the tilt leans forward
        Vector2 shoulder = SpritePixelToWorld(profile.carryPixel);
        Vector2 at = shoulder;
        float k = Mathf.Clamp01((now - phaseStart) / Mathf.Max(.01f, phaseEnd - phaseStart));
        float smooth = k * k * (3f - 2f * k);
        switch (phase)
        {
            case Phase.Pickup:
                if (hauling)
                {
                    Vector2 feet = new(owner.BodyPosition.x + (facingRight ? 1f : -1f) * .5f, logFrom.y);
                    if (k < .65f) at = Vector2.Lerp(logFrom, feet, (k / .65f) * (k / .65f) * (3f - 2f * (k / .65f)));   // dragged in
                    else { float u = (k - .65f) / .35f; at = Vector2.Lerp(feet, shoulder, u * u * (3f - 2f * u)) + Vector2.up * Mathf.Sin(u * Mathf.PI) * .3f; }
                }
                else at = Vector2.Lerp(logFrom, shoulder, smooth) + Vector2.up * Mathf.Sin(k * Mathf.PI) * .6f;   // up off the pile
                ShowCarriedLog(0);
                break;
            case Phase.Carry:
                if (Mathf.FloorToInt(now / .12f) % 2 == 0) at.y -= 1f / MonsterPixelLine.PixelsPerUnit;
                ShowCarriedLog(0);
                break;
            case Phase.Raise:
            {
                Vector2 over = plantFoot + Vector2.up * (profile.coverSize.y * .5f + profile.plantDropHeight);
                at = Vector2.Lerp(logFrom, over, smooth);
                ShowCarriedLog(k < .55f ? 0 : 1);
                break;
            }
            default:
                carriedLog.enabled = false;
                return;
        }
        carriedLog.transform.position = MonsterPixelLine.Snap(at);
    }

    private bool HasPile => backgroundPile != null || logPile != null;

    private bool PileOnScreen()
    {
        float x = PileFoot().x;
        return x > CameraEdgeX(-1f) - .5f && x < CameraEdgeX(1f) + .5f;
    }

    private Vector2 PileFoot() => backgroundPile != null ? OnFightPlane(backgroundPile, profile.backgroundPileFoot)
        : (Vector2)logPile.transform.position;

    private Vector2 PileTop()
    {
        if (backgroundPile != null) return OnFightPlane(backgroundPile, profile.backgroundPileTop);
        Bounds pile = logPile.bounds;
        return new Vector2(pile.center.x, pile.max.y - .2f);
    }

    // Where a pixel of a background sprite (from its texture's top-left) appears on his depth plane through the camera:
    // the background layers sit nearer or farther than the fight, so they slide (parallax) as the camera moves.
    private Vector2 OnFightPlane(SpriteRenderer layer, Vector2Int pixel)
    {
        Sprite sprite = layer.sprite;
        float ppu = sprite.pixelsPerUnit;
        Vector3 local = new((pixel.x + .5f - sprite.pivot.x) / ppu, (sprite.rect.height - pixel.y - .5f - sprite.pivot.y) / ppu, 0f);
        Vector3 world = layer.transform.TransformPoint(local);
        Camera camera = Camera.main;
        if (camera == null) return world;
        Vector3 screen = camera.WorldToScreenPoint(world);
        screen.z = Mathf.Abs(camera.transform.position.z - transform.position.z);
        return camera.ScreenToWorldPoint(screen);
    }

    // The x of the camera's left (-1) or right (+1) edge at his depth.
    private float CameraEdgeX(float side)
    {
        Camera camera = Camera.main;
        if (camera == null) return owner.BodyPosition.x + side * 12f;
        float depth = Mathf.Abs(camera.transform.position.z - transform.position.z);
        Vector3 edge = camera.ViewportToWorldPoint(new Vector3(side < 0f ? 0f : 1f, .5f, depth));
        return edge.x;
    }

    private void FinishPhaseChange()
    {
        secondPhase = true;
        emberBlend = 1f;
        emberStart = -1f;
        if (carriedLog != null) carriedLog.enabled = false;
        gauge = 0f;
        ShowShield(false);
        phase = Phase.None;
        if (owner != null && owner.CurrentHealth > 0 && isActiveAndEnabled) owner.TacticPlay("Idle");
    }

    // The cover broke: he reels for a moment (a volley in progress is lost).
    private void OnCoverBroken()
    {
        if (owner == null || owner.CurrentHealth <= 0 || !isActiveAndEnabled) return;
        if (bursting) EndBurst();
        HideFx();
        owner.TacticInterruptAction();
        owner.TacticStop();
        owner.TacticPlay("Damaged", true);
        phase = Phase.Stagger;
        phaseStart = Time.time;
        phaseEnd = phaseStart + profile.coverBreakStaggerSeconds;
    }

    // ------------------------------------------------------------------ phase-2 volley

    private void StartVolley(float dx, float now)
    {
        bursting = true;
        roundsLeft = profile.phaseTwoBurstShots;
        owner.TacticStop();
        owner.TacticFace(dx);
        owner.TacticPlay("Aim", true);
        PlaySound(burstReadySound, .9f);
        phase = Phase.Volley;
        phaseStart = now;
        nextVolleyShotAt = now + profile.phaseTwoBurstInterval;
        flickerPlayed = false;
        recoilUntil = now;
        Transform target = owner.Target;
        reticle = target != null ? TargetPoint(target) : (Vector2)transform.position;
        NextVolleyOffset(target);
    }

    private void TickVolley(Transform target, float dx, float now)
    {
        owner.TacticStop();
        owner.TacticFace(dx);
        if (now >= recoilUntil) owner.TacticPlay("Aim");
        Vector2 muzzle = SpritePixelToWorld(profile.muzzlePixel);
        // The reticle follows the predicted spot beside the player, then freezes just before the shot.
        float lockAt = nextVolleyShotAt - profile.muzzleFlickerSeconds;
        if (now < lockAt) FollowReticle(VolleyPoint(target));
        else if (!volleyLocked) { volleyLocked = true; lockPoint = reticle; PlayAt(lockSound, .6f, lockPoint); }
        DrawSnipe(now, volleyLocked, lockAt, profile.muzzleFlickerSeconds);
        if (volleyLocked && !flickerPlayed) { flickerPlayed = true; PlaySound(flickerSound, .7f); }
        if (now < nextVolleyShotAt) return;

        HideFx();
        FireStraight(muzzle, lockPoint, profile.phaseTwoShotPower);
        PlaySound(burstShotSound, 1f);
        owner.TacticPlay("Fire", true);
        recoilUntil = now + .2f;
        flickerPlayed = false;
        if (--roundsLeft > 0) { nextVolleyShotAt += profile.phaseTwoBurstInterval; NextVolleyOffset(target); return; }
        EndBurst();
        HideFx();
        StartReload(now, profile.volleyRecoverSeconds);
    }

    // Each volley shot either aims straight at the player (always when he stands still) or reads his path: ahead of
    // him by the distance he covers in predictLeadSeconds plus a little more along his way. Which one is rolled per shot
    // (predictChance), and the point is worked out every frame, so a player who stops or turns is followed.
    private void NextVolleyOffset(Transform target)
    {
        volleyLocked = false;
        volleyPredicts = Random.value < profile.predictChance;
        volleyOffset = volleyPredicts
            ? Random.Range(profile.predictOffsetMin, Mathf.Max(profile.predictOffsetMin, profile.predictOffsetMax))
            : Random.Range(-profile.directJitter, profile.directJitter);
    }

    private Vector2 VolleyPoint(Transform target)
    {
        if (target == null) return reticle;
        Vector2 at = TargetPoint(target);
        float speed = PlayerSpeedX(target);
        if (!volleyPredicts || Mathf.Abs(speed) < profile.standingSpeed)
            return new Vector2(at.x + (volleyPredicts ? 0f : volleyOffset), at.y);          // straight at him
        return new Vector2(at.x + speed * profile.predictLeadSeconds + Mathf.Sign(speed) * volleyOffset, at.y);   // ahead
    }

    private static float PlayerSpeedX(Transform target)
    {
        var rigid = target != null ? target.GetComponent<Rigidbody2D>() : null;
        return rigid != null ? rigid.linearVelocity.x : 0f;
    }

    // ------------------------------------------------------------------ moving

    // Backs away from the player while facing him. false = cannot (wall or no ground behind him).
    private bool Retreat(float dx, float speed)
    {
        float away = dx < 0f ? 1f : -1f;
        if (!CanStepTo(away)) return false;
        owner.TacticFace(dx);
        owner.TacticMove(away * speed);
        owner.TacticPlay("Walk");
        return true;
    }

    // His body is inside the camera view (a little inside the edges), so the player can see who is shooting.
    private bool OnScreen()
    {
        Camera camera = Camera.main;
        if (camera == null || body == null) return true;
        Vector3 viewport = camera.WorldToViewportPoint(body.bounds.center);
        return viewport.z > 0f && viewport.x > .04f && viewport.x < .96f;
    }

    private bool CanStepTo(float direction)
    {
        Vector2 origin = owner.BodyPosition;
        // The edge of the area the player can reach counts as a wall: he must never back out to where he cannot be hit.
        if (mapBounds == null && owner.Target != null) mapBounds = owner.Target.GetComponent<PlayerMapBounds2D>();
        if (mapBounds != null && mapBounds.isActiveAndEnabled && mapBounds.HasHorizontalBounds)
        {
            Vector2 range = mapBounds.HorizontalBounds;
            float next = origin.x + direction * 1.2f;
            if (direction < 0f ? next < range.x + profile.mapEdgeMargin : next > range.y - profile.mapEdgeMargin) return false;
        }
        int ground = LayerMask.GetMask("Ground");
        var filter = new ContactFilter2D { useTriggers = false };
        filter.SetLayerMask(ground);
        var hits = new RaycastHit2D[4];
        // wall right behind him (his own cover does not count: he walks through it)
        int count = Physics2D.Raycast(origin, new Vector2(direction, 0f), filter, hits, 1.2f);
        for (int i = 0; i < count; i++)
            if (cover == null || hits[i].collider == null || hits[i].collider.transform != cover.transform) return false;
        // ledge: no ground under the spot one step behind him
        Vector2 probe = origin + new Vector2(direction * 1.2f, 0f);
        return Physics2D.Raycast(probe, Vector2.down, filter, hits, 4f) > 0;
    }

    private static Collider2D SolidCollider(Transform root)
    {
        foreach (var c in root.GetComponentsInChildren<Collider2D>())
            if (!c.isTrigger && c.enabled) return c;
        return null;
    }

    // ------------------------------------------------------------------ sound

    // 2D one-shot, quieter with distance from the player (same curve as the gang's footsteps: full within 3 units, silent at 18).
    private void PlaySound(AudioClip clip, float volume) => PlayAt(clip, volume, transform.position);

    public static void PlayAt(AudioClip clip, float volume, Vector2 where)
    {
        if (clip == null) return;
        Transform listener = PlayerTargetRegistry.Current;
        float distance = listener != null ? Vector2.Distance(where, listener.position) : 0f;
        float gain = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(3f, 18f, distance));
        if (gain <= 0f) return;
        var go = new GameObject("Lieutenant Sound " + clip.name);
        var source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;
        source.dopplerLevel = 0f;
        source.priority = 100;
        source.PlayOneShot(clip, Mathf.Clamp01(volume * gain) * GameSettings.SfxVolume);
        Destroy(go, clip.length + .1f);
    }

    // ------------------------------------------------------------------ visuals

    private int SortingLayer => body != null ? body.sortingLayerID : 0;
    private int SortingOrder => (body != null ? body.sortingOrder : 0) + profile.effectSortingOffset;

    private void EnsureFx()
    {
        if (line == null) line = new MonsterPixelLine("Lieutenant Aim Line", SortingLayer, SortingOrder);
        line.SetSorting(SortingLayer, SortingOrder);
        reticleRenderer = EnsureRenderer(reticleRenderer, "Lieutenant Reticle", SortingOrder + 2, MonsterPixelLine.Unlit);
        glintRenderer = EnsureRenderer(glintRenderer, "Lieutenant Scope Glint", SortingOrder + 1, MonsterPixelLine.Unlit);
    }

    private SpriteRenderer EnsureRenderer(SpriteRenderer renderer, string name, int order, Material material)
    {
        if (renderer == null)
        {
            renderer = new GameObject(name).AddComponent<SpriteRenderer>();
            if (material != null) renderer.sharedMaterial = material;
            renderer.enabled = false;
        }
        renderer.sortingLayerID = SortingLayer;
        renderer.sortingOrder = order;
        return renderer;
    }

    private void HideFx()
    {
        line?.Hide();
        if (reticleRenderer != null) reticleRenderer.enabled = false;
        if (glintRenderer != null) glintRenderer.enabled = false;
    }

    // The shield he raises while guarding and charging: drawn in front of his body, lit like him, following his facing.
    private void ShowShield(bool show)
    {
        if (!show) { if (shieldRenderer != null) shieldRenderer.enabled = false; return; }
        if (shieldFrames == null || shieldFrames.Length == 0) return;
        shieldRenderer = EnsureRenderer(shieldRenderer, "Lieutenant Shield", (body != null ? body.sortingOrder : 0) + 3, bodyMaterial);
        shieldRenderer.sprite = shieldFrames[0];
        shieldRenderer.enabled = true;
        PlaceShield();
    }

    private void PlaceShield()
    {
        shieldRenderer.flipX = body != null && body.flipX;
        Vector2 at = SpritePixelToWorld(profile.shieldPixel);
        // Running in behind it: the shield rises and drops one pixel with his steps.
        if (phase == Phase.Charge && Mathf.FloorToInt(Time.time / .08f) % 2 == 0) at.y -= 1f / MonsterPixelLine.PixelsPerUnit;
        shieldRenderer.transform.position = MonsterPixelLine.Snap(at);
    }

    // Flowing laser + following reticle (track); frozen reticle tightening to white, scope glint (lock).
    private void DrawSnipe(float now, bool locked) => DrawSnipe(now, locked, phaseStart, profile.snipeLockSeconds);

    private void DrawSnipe(float now, bool locked, float lockStart, float lockSeconds)
    {
        EnsureFx();
        Vector2 muzzle = SpritePixelToWorld(profile.muzzlePixel);
        Vector2 point = locked ? lockPoint : reticle;
        int phaseShift = Mathf.FloorToInt(now * 40f);
        // A skill burst (3- or 5-shot) aims in gold; the single scope shot keeps the armband red.
        Color lit = bursting ? SkillGold : Red, shade = bursting ? SkillShade : RedShade;
        Sprite[] frames = bursting ? skillReticleFrames : reticleFrames;
        if (!locked)
        {
            line.Draw(muzzle, point, i => ((i - phaseShift) % 8 + 8) % 8 < 5 ? lit : shade, 9f);
            ShowAt(reticleRenderer, frames, Mathf.FloorToInt((now - phaseStart) / .15f) % 2, point);
            glintRenderer.enabled = false;
        }
        else
        {
            float k = Mathf.Clamp01((now - lockStart) / Mathf.Max(.01f, lockSeconds));
            bool final = k >= .67f;
            line.Draw(muzzle, point, i => final ? White : (((i - phaseShift) % 6 + 6) % 6 == 0 ? White : lit), 7f);
            ShowAt(reticleRenderer, frames, 2 + Mathf.Min(2, Mathf.FloorToInt(k * 3f)), point);
            ShowAt(glintRenderer, glintFrames, Mathf.FloorToInt(now / .05f) % 2, SpritePixelToWorld(profile.scopePixel));
        }
    }

    private static void ShowAt(SpriteRenderer renderer, Sprite[] frames, int index, Vector2 world)
    {
        if (renderer == null) return;
        if (frames == null || index < 0 || index >= frames.Length) { renderer.enabled = false; return; }
        renderer.sprite = frames[index];
        renderer.transform.position = MonsterPixelLine.Snap(world);
        renderer.enabled = true;
    }

    private void FollowReticle(Vector2 goal)
    {
        float t = 1f - Mathf.Exp(-profile.reticleFollowSharpness * Time.fixedDeltaTime);
        reticle += (goal - reticle) * t;
    }

    // Middle of the player's body (its solid collider), so the reticle sits on the body, not at the feet.
    private static Vector2 TargetPoint(Transform target)
    {
        Collider2D solid = SolidCollider(target);
        return solid != null ? (Vector2)solid.bounds.center : (Vector2)target.position;
    }

    // A pixel of the current 72x56 frame (from its top-left) in world space, following flip and scale.
    private Vector2 SpritePixelToWorld(Vector2Int pixel)
    {
        if (body == null || body.sprite == null) return transform.position;
        Sprite sprite = body.sprite;
        float ppu = sprite.pixelsPerUnit;
        float x = (pixel.x + .5f - sprite.pivot.x) / ppu;
        float y = (sprite.rect.height - pixel.y - .5f - sprite.pivot.y) / ppu;
        if (body.flipX) x = -x;
        Vector3 scale = transform.lossyScale;
        return (Vector2)transform.position + new Vector2(x * Mathf.Abs(scale.x), y * Mathf.Abs(scale.y));
    }
}

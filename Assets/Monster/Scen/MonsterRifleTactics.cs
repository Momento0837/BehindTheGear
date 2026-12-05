using System.Linq;
using UnityEngine;

/// <summary>
/// Ranged behaviour of the gang lieutenant "볼트", on top of an ordinary MonsterFollowController.
/// MonsterFollowController calls Tick() every FixedUpdate before its own chase logic; true = this frame is handled here.
///
///   close (&lt; knifeRange)              -> returns false: the normal melee attack (knife) runs
///   knifeRange .. keepAwayDistance    -> backs away (faces the player); if blocked by a wall / ledge, aims from there
///   aimMinDistance .. aimMaxDistance  -> aimed shot, only while he is on screen (off screen he walks closer first):
///                                        Aim 1 s with no aim line (only the muzzle flashes white at the end),
///                                        fired toward where the player was when the aim started (moving or jumping dodges it)
///                                        -> Fire -> Reload 1.2 s (no defence: the opening) -> 1.5 s cooldown
///   every snipeCooldown once engaged  -> targeting snipe at ANY distance (even from off-screen, across the map): a reticle
///                                        follows the player for 1.5 s, freezes for 0.3 s (white flash, scope glint) and the
///                                        shot goes to the frozen point. Its sounds play at the reticle so the player hears them
///
/// While aiming / sniping a hit does not interrupt him (super armour); the first time his HP drops to half or below
/// he does flinch and the shot is cancelled. Hits during the reload make it longer. Hidden player or blocked sight:
/// no aiming, and an aim in progress is cancelled.
/// Pursuit: once he notices the player (he is on screen and the player is visible within noticeDistance 11, or a hit)
/// he stays engaged and walks after the player at any distance, until the player hides (Q stealth) or dies.
/// Before he notices the player he does not shoot at all.
/// Guard: while engaged and free, he may block a player melee swing from the front with the upright rifle (no damage),
/// then counters with the knife. Never while aiming, firing or reloading (the reload stays the opening).
/// Shield wall: once braceAfterHits swings in a row have landed (button mashing), he braces and blocks every further
/// swing of the combo (even mid-flinch). After a few blocks he shoves the player away with the rifle: the player flies
/// back, dazed (PlayerStun, stars above the head), and he raises the scope at once. The reticle freezes when the stun
/// ends and the shot follows shoveShotDodgeSeconds later, so jumping right away dodges it.
/// Plan: Docs/문서정리/클로드용작업파일/GangLieutenantPlan.md §3.2, §8.1.
/// </summary>
[RequireComponent(typeof(MonsterFollowController))]
public sealed class MonsterRifleTactics : MonoBehaviour
{
    public const string ProfilePath = "Monsters/GangLieutenantRifle";
    public const string FxPath = "Monsters/GangLieutenantFx/";
    public const string SoundPath = "Audio/Lieutenant/";   // temporary synthesized sounds (Tools/GangLieutenantArt/lieutenant_audio.py)

    private enum Phase { None, Aim, Track, Lock, Fire, Reload, Guard, Brace, Shove }

    private static readonly Color Red = new(158f / 255f, 0f, 0f);         // #9e0000 armband red
    private static readonly Color RedShade = new(118f / 255f, 0f, 0f);    // #760000
    private static readonly Color White = new(245f / 255f, 240f / 255f, 237f / 255f);

    private MonsterRifleProfile profile;
    private MonsterFollowController owner;
    private SpriteRenderer body;
    private Phase phase;
    private float phaseStart, phaseEnd;
    private float nextShotTime, nextSnipeTime, nextGuardTime;
    private bool engaged, halfHealthFlinchUsed, currentIsSnipe;
    // Cornered (cannot back away from a close player): he walks past the player to the open side, then fights on.
    private float breakoutUntil, nextBreakoutTime, breakoutDirection;
    private PlayerMapBounds2D mapBounds;
    private float aimDirection;
    private float lockSeconds;    // Lock phase length: the snipe's, or the longer dodge window after a shove
    // Shield wall: consecutive player swings that reached him, blocks while braced, the shove's stun.
    private float lastSwingAt = float.NegativeInfinity;
    private int swingCombo, braceBlocks, blocksBeforeShove;
    private float shoveStunEndsAt;
    private Vector2 aimVector;    // normal shot: fixed when the aim starts
    private Vector2 reticle, lockPoint;
    private Sprite[] reticleFrames, glintFrames, impactFrames;
    private MonsterPixelLine line;
    private static AudioClip aimSound, lockSound, shotSound, boltSound, impactSound, guardSound;
    private SpriteRenderer reticleRenderer, glintRenderer;

    public bool IsShooting => phase != Phase.None;
    /// <summary>He has noticed the player and is hunting him (until stealth or death).</summary>
    public bool IsEngaged => engaged;

    private void Awake()
    {
        owner = GetComponent<MonsterFollowController>();
        body = GetComponent<SpriteRenderer>();
        profile = Resources.Load<MonsterRifleProfile>(ProfilePath);
        if (profile == null)
        {
            Debug.LogWarning("[Lieutenant] Resources/" + ProfilePath + " 가 없어 기본값으로 사격합니다.", this);
            profile = ScriptableObject.CreateInstance<MonsterRifleProfile>();
        }
        reticleFrames = LoadFrames("GangLieutenant_Reticle");
        glintFrames = LoadFrames("GangLieutenant_Glint");
        impactFrames = LoadFrames("GangLieutenant_Impact");
        if (shotSound == null)
        {
            aimSound = Resources.Load<AudioClip>(SoundPath + "Lieutenant_Aim");
            lockSound = Resources.Load<AudioClip>(SoundPath + "Lieutenant_Lock");
            shotSound = Resources.Load<AudioClip>(SoundPath + "Lieutenant_Shot");
            boltSound = Resources.Load<AudioClip>(SoundPath + "Lieutenant_Bolt");
            impactSound = Resources.Load<AudioClip>(SoundPath + "Lieutenant_Impact");
            guardSound = Resources.Load<AudioClip>(SoundPath + "Lieutenant_Guard");
        }
        owner.UseRifleTactics(this);
    }

    private static Sprite[] LoadFrames(string sheet) => Resources.LoadAll<Sprite>(FxPath + sheet)
        .OrderBy(s => int.TryParse(s.name.Substring(s.name.LastIndexOf('_') + 1), out int n) ? n : 0).ToArray();

    private void OnDisable() => Cancel();

    private void OnDestroy()
    {
        line?.Dispose();
        if (reticleRenderer != null) Destroy(reticleRenderer.gameObject);
        if (glintRenderer != null) Destroy(glintRenderer.gameObject);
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

        switch (phase)
        {
            case Phase.Aim:
                if (!owner.CanSeeTarget()) { Cancel(); nextShotTime = now + 1f; break; }
                owner.TacticStop();
                DrawAimLine(now);
                if (now >= phaseEnd) Fire();
                return true;
            case Phase.Track:
                if (!owner.CanSeeTarget()) { Cancel(); nextShotTime = now + 1f; break; }
                owner.TacticStop();
                owner.TacticFace(dx);
                FollowReticle(TargetPoint(target));
                DrawSnipe(now, false);
                if (now >= phaseEnd) { phase = Phase.Lock; phaseStart = now; phaseEnd = now + lockSeconds; lockPoint = reticle; PlayAt(lockSound, .8f, lockPoint); }
                return true;
            case Phase.Lock:
                owner.TacticStop();
                DrawSnipe(now, true);
                if (now >= phaseEnd) Fire();
                return true;
            case Phase.Fire:
                owner.TacticStop();
                if (now >= phaseEnd) { phase = Phase.Reload; phaseEnd = now + profile.reloadSeconds; owner.TacticPlay("Reload", true); PlaySound(boltSound, .8f); }
                return true;
            case Phase.Reload:
                owner.TacticStop();
                if (now >= phaseEnd) { phase = Phase.None; nextShotTime = now + profile.cooldownAfterShot; owner.TacticPlay("Idle"); }
                return true;
            case Phase.Guard:
                owner.TacticStop();
                owner.TacticFace(dx);
                if (now < phaseEnd) return true;
                phase = Phase.None;
                if (distance <= profile.counterRange) { owner.TacticFace(dx); owner.TacticAttackNow(); }   // counter
                else owner.TacticPlay("Idle");
                return true;
            case Phase.Brace:
                owner.TacticStop();
                owner.TacticFace(dx);
                owner.TacticPlay("Guard");
                if (now - lastSwingAt < profile.braceDropSeconds) return true;
                // The player stopped swinging: lower the rifle (knife counter if he is still close).
                phase = Phase.None;
                swingCombo = 0;
                if (distance <= profile.counterRange) owner.TacticAttackNow();
                else owner.TacticPlay("Idle");
                return true;
            case Phase.Shove:
                owner.TacticFace(dx);
                if (now < phaseEnd) { owner.TacticStop(); return true; }
                // Pushed away and dazed: raise the scope at once. The reticle stays on him while he cannot move and
                // freezes when the stun ends.
                StartSnipe(target, dx, Mathf.Max(.05f, shoveStunEndsAt - now), profile.shoveShotDodgeSeconds);
                return true;
        }

        // Free: decide what to do this frame.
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
            if (!engaged) Engage(now);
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
        if (distance < profile.knifeRange) return false;
        bool inRange = distance <= profile.aimMaxDistance && Mathf.Abs(target.position.y - me.y) <= profile.maxHeightDifference;
        bool seen = inRange && owner.CanSeeTarget();
        // Noticing: only while he is on screen and the player is close enough (or he was hit, see AbsorbHit).
        // Until then he does not shoot at all; afterwards the snipe below works at any distance.
        if (!engaged && distance <= profile.noticeDistance && OnScreen() && owner.CanSeeTarget()) Engage(now);
        if (!engaged) return false;                   // not noticed yet: ordinary patrol / chase
        // Snipe has no range limit once engaged: every cooldown, from wherever he is.
        if (now >= nextShotTime && now >= nextSnipeTime && distance >= profile.snipeMinDistance && owner.CanSeeTarget())
        {
            StartSnipe(target, dx, profile.snipeTrackSeconds, profile.snipeLockSeconds);
            return true;
        }
        // Ordinary shots only from on screen: off screen he keeps coming (the snipe above is the only off-screen attack).
        if (!seen || !OnScreen()) return Chase(dx);

        bool ready = now >= nextShotTime;
        if (ready && distance >= profile.aimMinDistance)
        {
            if (now >= nextSnipeTime && distance >= profile.snipeMinDistance) StartSnipe(target, dx, profile.snipeTrackSeconds, profile.snipeLockSeconds);
            else StartAim(target, dx);
            return true;
        }
        if (distance < profile.keepAwayDistance)
        {
            if (Retreat(dx, profile.retreatSpeed)) return true;
            if (ready) { StartAim(target, dx); return true; }      // cornered: shoot from here
        }
        owner.TacticStop();
        owner.TacticFace(dx);
        owner.TacticPlay("Idle");
        return true;
    }

    /// <summary>
    /// Called when he takes damage. true = no flinch (keep shooting). The first drop to half HP or below always flinches.
    /// </summary>
    public bool AbsorbHit(int health, int maxHealth)
    {
        if (!engaged) Engage(Time.time);              // being hit always starts the pursuit
        if (!halfHealthFlinchUsed && health <= maxHealth / 2)
        {
            halfHealthFlinchUsed = true;
            if (phase != Phase.None) { Cancel(); nextShotTime = Time.time + profile.cooldownAfterShot; }
            return false;
        }
        switch (phase)
        {
            case Phase.Aim: case Phase.Track: case Phase.Lock: case Phase.Fire: case Phase.Brace: case Phase.Shove: return true;
            case Phase.Reload: phaseEnd += profile.reloadHitExtra; return true;
            default: return false;
        }
    }

    private void Engage(float now)
    {
        engaged = true;
        nextSnipeTime = now + profile.firstSnipeDelay;
    }

    // Walks toward the player (outside rifle range or out of sight). false = blocked by a wall / ledge.
    private bool Chase(float dx)
    {
        float toward = dx < 0f ? -1f : 1f;
        if (!CanStepTo(toward)) { owner.TacticStop(); owner.TacticFace(dx); owner.TacticPlay("Idle"); return true; }
        owner.TacticFace(dx);
        owner.TacticMove(toward * profile.chaseSpeed);
        owner.TacticPlay("Walk");
        return true;
    }

    /// <summary>
    /// A player melee swing is about to land. true = blocked (no damage). Only while engaged and free, from the front,
    /// by chance with a cooldown; a guard already up blocks every swing until it ends.
    /// </summary>
    public bool TryGuard(float hitDirection)
    {
        float now = Time.time;
        // Every swing that reaches him counts toward the combo, blocked or not.
        swingCombo = now - lastSwingAt <= profile.comboGap ? swingCombo + 1 : 1;
        lastSwingAt = now;
        if (phase == Phase.Shove) return true;                       // mid-shove: swings glance off
        if (phase == Phase.Brace) { BraceBlock(now); return true; }
        if (phase == Phase.Guard && now < phaseEnd) { Blocked(); return true; }
        if (!engaged || phase != Phase.None) return false;
        Transform target = owner.Target;
        if (target == null) return false;
        float toPlayer = target.position.x - owner.BodyPosition.x;
        // hitDirection pushes the monster away from the player; a hit from behind pushes the way he faces.
        bool facingRight = body != null && body.flipX;
        if (Mathf.Abs(toPlayer) > profile.counterRange + 1f || (toPlayer > 0f) != facingRight && Mathf.Abs(toPlayer) > .3f) return false;
        // Button mashing: after braceAfterHits swings in a row have landed he braces, even in the middle of a flinch.
        if (swingCombo > profile.braceAfterHits) { StartBrace(now); return true; }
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

    private void StartBrace(float now)
    {
        owner.TacticInterruptAction();                               // drop the flinch / knife wind-up
        HideFx();
        owner.TacticStop();
        phase = Phase.Brace;
        phaseStart = now;
        braceBlocks = 0;
        blocksBeforeShove = Random.Range(profile.shoveAfterBlocksMin, Mathf.Max(profile.shoveAfterBlocksMin, profile.shoveAfterBlocksMax) + 1);
        BraceBlock(now);
    }

    private void BraceBlock(float now)
    {
        Blocked();
        if (++braceBlocks < blocksBeforeShove) return;
        Transform target = owner.Target;
        PlayerHealth health = owner.TargetHealth;
        if (target == null || health == null || health.IsDead || Mathf.Abs(target.position.x - owner.BodyPosition.x) > profile.shoveRange) return;
        Shove(now, target, health);
    }

    // The rifle held across his body slams the player away; he is dazed and the scope comes up (see Phase.Shove).
    private void Shove(float now, Transform target, PlayerHealth health)
    {
        float away = target.position.x >= owner.BodyPosition.x ? 1f : -1f;
        owner.TacticFace(away);
        owner.TacticPlay("Guard", true);
        MonsterProfileAudio.PlayCue("Volt_Shove");
        var stun = PlayerStun.Apply(health, away * profile.shovePushSpeed, profile.shoveHop, profile.shovePushSeconds, profile.shoveStunSeconds);
        shoveStunEndsAt = stun != null ? stun.StunEndsAt : now + profile.shovePushSeconds + profile.shoveStunSeconds;
        phase = Phase.Shove;
        phaseStart = now;
        phaseEnd = now + profile.shovePushSeconds;
        swingCombo = 0;
        nextGuardTime = now + profile.guardCooldown;
    }

    private void Blocked()
    {
        owner.TacticPlay("Guard", true);
        PlaySound(guardSound, .8f);
        // spark on the rifle, toward the player
        Vector2 spot = SpritePixelToWorld(new Vector2Int(20, 21));
        MonsterFxPlayer.Play(impactFrames, MonsterPixelLine.Snap(spot), .05f, SortingLayer, SortingOrder);
    }

    public void Cancel()
    {
        if (phase != Phase.None && owner != null && owner.CurrentHealth > 0 && isActiveAndEnabled) owner.TacticPlay("Idle");
        phase = Phase.None;
        HideFx();
    }

    // ------------------------------------------------------------------ actions

    private void StartAim(Transform target, float dx)
    {
        currentIsSnipe = false;
        aimDirection = dx < 0f ? -1f : 1f;
        owner.TacticStop();
        owner.TacticFace(aimDirection);
        owner.TacticPlay("Aim", true);
        // The muzzle is at the lieutenant's chest, above the short player's head: a level shot would sail over him.
        // Aim at his body where he stands now, then keep that direction for the whole aim.
        Vector2 toward = TargetPoint(target) - SpritePixelToWorld(profile.muzzlePixel);
        if (toward.x * aimDirection <= .1f) toward = new Vector2(aimDirection, 0f);
        aimVector = toward.normalized;
        phase = Phase.Aim;
        phaseStart = Time.time;
        phaseEnd = phaseStart + profile.aimSeconds;
        PlaySound(aimSound, .7f);
    }

    private void StartSnipe(Transform target, float dx, float trackSeconds, float lockFor)
    {
        currentIsSnipe = true;
        lockSeconds = lockFor;
        aimDirection = dx < 0f ? -1f : 1f;
        owner.TacticStop();
        owner.TacticFace(aimDirection);
        owner.TacticPlay("Aim", true);
        reticle = TargetPoint(target);
        phase = Phase.Track;
        phaseStart = Time.time;
        phaseEnd = phaseStart + trackSeconds;
        PlaySound(aimSound, .7f);
    }

    private void Fire()
    {
        HideFx();
        Vector2 muzzle = SpritePixelToWorld(profile.muzzlePixel);
        Vector2 direction = currentIsSnipe ? lockPoint - muzzle : aimVector;
        float range = currentIsSnipe ? Vector2.Distance(muzzle, lockPoint) + 1f : profile.aimMaxDistance + 6f;
        MonsterBullet.Fire(muzzle, direction,
            currentIsSnipe ? profile.snipeBulletSpeed : profile.bulletSpeed,
            currentIsSnipe ? profile.snipePower : profile.bulletPower,
            currentIsSnipe ? profile.snipeHitSize : profile.bulletHitSize, range, currentIsSnipe, SortingLayer, SortingOrder, impactFrames,
            currentIsSnipe ? lockPoint : (Vector2?)null, impactSound);
        if (currentIsSnipe) PlayAt(shotSound, 1f, lockPoint);   // heard where it lands, even from off-screen
        else PlaySound(shotSound, .85f);
        if (currentIsSnipe) nextSnipeTime = Time.time + profile.snipeCooldown;
        owner.TacticPlay("Fire", true);
        phase = Phase.Fire;
        phaseStart = Time.time;
        phaseEnd = phaseStart + Mathf.Max(.05f, owner.TacticClipLength("Fire"));
    }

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
        // wall right behind him
        if (Physics2D.Raycast(origin, new Vector2(direction, 0f), filter, hits, 1.2f) > 0) return false;
        // ledge: no ground under the spot one step behind him
        Vector2 probe = origin + new Vector2(direction * 1.2f, 0f);
        return Physics2D.Raycast(probe, Vector2.down, filter, hits, 4f) > 0;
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
        reticleRenderer = EnsureRenderer(reticleRenderer, "Lieutenant Reticle", SortingOrder + 2);
        glintRenderer = EnsureRenderer(glintRenderer, "Lieutenant Scope Glint", SortingOrder + 1);
    }

    private SpriteRenderer EnsureRenderer(SpriteRenderer renderer, string name, int order)
    {
        if (renderer == null)
        {
            renderer = new GameObject(name).AddComponent<SpriteRenderer>();
            if (MonsterPixelLine.Unlit != null) renderer.sharedMaterial = MonsterPixelLine.Unlit;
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

    // Normal aim: dotted 1-on / 2-off line from the muzzle, blinking every 0.25 s; fast blink + white muzzle at the end.
    private void DrawAimLine(float now)
    {
        EnsureFx();
        float left = phaseEnd - now;
        bool warning = left <= profile.aimWarningSeconds;
        float interval = warning ? profile.aimFastBlinkInterval : profile.aimBlinkInterval;
        bool on = Mathf.FloorToInt((now - phaseStart) / interval) % 2 == 0;
        Vector2 muzzle = SpritePixelToWorld(profile.muzzlePixel);
        line.Hide();   // the ordinary shot has no aim line; only the muzzle flashes white just before it fires
        ShowAt(glintRenderer, glintFrames, warning ? (on ? 0 : 1) : -1, muzzle);
        reticleRenderer.enabled = false;
    }

    // Snipe: flowing laser + following reticle (track); frozen reticle tightening to white, scope glint (lock).
    private void DrawSnipe(float now, bool locked)
    {
        EnsureFx();
        Vector2 muzzle = SpritePixelToWorld(profile.muzzlePixel);
        Vector2 point = locked ? lockPoint : reticle;
        int phaseShift = Mathf.FloorToInt(now * 40f);
        if (!locked)
        {
            line.Draw(muzzle, point, i => ((i - phaseShift) % 8 + 8) % 8 < 5 ? Red : RedShade, 9f);
            ShowAt(reticleRenderer, reticleFrames, Mathf.FloorToInt((now - phaseStart) / .15f) % 2, point);
            glintRenderer.enabled = false;
        }
        else
        {
            float k = Mathf.Clamp01((now - phaseStart) / Mathf.Max(.01f, lockSeconds));
            bool final = k >= .67f;
            line.Draw(muzzle, point, i => final ? White : (((i - phaseShift) % 6 + 6) % 6 == 0 ? White : Red), 7f);
            ShowAt(reticleRenderer, reticleFrames, 2 + Mathf.Min(2, Mathf.FloorToInt(k * 3f)), point);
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
        foreach (var c in target.GetComponentsInChildren<Collider2D>())
            if (!c.isTrigger && c.enabled) return c.bounds.center;
        return target.position;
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

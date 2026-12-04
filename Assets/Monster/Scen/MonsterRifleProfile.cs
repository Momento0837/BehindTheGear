using UnityEngine;

/// <summary>
/// Tuning for MonsterRifleTactics (the gang lieutenant "볼트": scope shot, burst gauge, shield charge, cover, volley).
/// Lives in Resources/Monsters/GangLieutenantRifle so values tuned in the Inspector survive Play Mode.
/// Distances are horizontal world units. Plan: Docs/GangLieutenantPlan.md §3.2, §8.1; phases: MonsterImplementationPlan.md §7.
/// </summary>
[CreateAssetMenu(menuName = "BehindTheGear/Monster Rifle Profile", fileName = "MonsterRifleProfile")]
public sealed class MonsterRifleProfile : ScriptableObject
{
    [Header("Distances")]
    [Tooltip("Closer than this the rifle stays slung: the knife (normal melee attack) takes over.")]
    [Min(0f)] public float knifeRange = 2.2f;
    [Tooltip("Closer than this he backs away from the player before shooting.")]
    [Min(0f)] public float keepAwayDistance = 4.5f;
    [Tooltip("Scope shots only from at least this far.")]
    [Min(0f)] public float aimMinDistance = 4.5f;
    [Tooltip("He shoots from up to this far; farther away (or off screen) he walks closer first.")]
    [Min(0f)] public float aimMaxDistance = 11f;
    [Tooltip("Ignore the player when the height difference is larger than this (other floor).")]
    [Min(0f)] public float maxHeightDifference = 3f;

    [Header("Moving")]
    [Tooltip("Backing away from the player (the gang walks 4.2 x 0.8).")]
    [Min(0f)] public float retreatSpeed = 3.4f;
    [Tooltip("Quick step back right after a knife stab.")]
    [Min(0f)] public float retreatAfterStabSeconds = .25f;
    [Min(0f)] public float retreatAfterStabSpeed = 4.8f;

    [Header("Scope shot: his basic shot in phase 1 (reticle follows, then freezes)")]
    [Tooltip("Reticle follows the player for this long.")]
    [Min(.1f)] public float snipeTrackSeconds = 1.5f;
    [Tooltip("Reticle stays where it is for this long, then the shot goes there. The player's chance to dodge.")]
    [Min(.05f)] public float snipeLockSeconds = .3f;
    [Tooltip("How quickly the reticle catches up with the player (higher = tighter).")]
    [Min(.1f)] public float reticleFollowSharpness = 9f;
    [Tooltip("Units per second. Slow enough that the shot can be seen crossing the screen (14 px tracer).")]
    [Min(1f)] public float snipeBulletSpeed = 24f;
    [Tooltip("Player damage = (this - defence 11) x 10 of 100 HP: 13 -> 20.")]
    [Min(1)] public int snipePower = 13;
    [Tooltip("Every shot flies straight on through the frozen reticle point (it does not stop there) and hurts the first "
        + "player this box touches on its way; it ends on the ground or once it is off the camera by shotOffscreenMargin.")]
    public Vector2 shotHitSize = new(.45f, .35f);
    [Min(0f)] public float shotOffscreenMargin = 1.5f;

    [Header("After the shot")]
    [Tooltip("Working the bolt: he does not defend himself, the opening to rush in. He aims again as soon as it ends.")]
    [Min(0f)] public float reloadSeconds = 1.7f;
    [Tooltip("Each hit during the reload makes it this much longer.")]
    [Min(0f)] public float reloadHitExtra = .3f;

    [Header("Pursuit (once he has seen or been hit by the player)")]
    [Tooltip("He notices the player (starts the hunt) when he is on screen and the player is visible within this "
        + "distance, or when the player hits him. Before that he does not attack at all.")]
    [Min(0f)] public float noticeDistance = 11f;
    [Tooltip("Keeps chasing at any distance until the player hides (Q) or dies; walks at this speed to get back in range.")]
    [Min(0f)] public float chaseSpeed = 4.2f;

    [Header("Cornered: slips past the player to the open side")]
    [Tooltip("Walk speed while slipping past the player, as a multiple of chaseSpeed.")]
    [Min(1f)] public float breakoutSpeedMultiplier = 1.8f;
    [Tooltip("He stops slipping past once he is this far beyond keepAwayDistance on the other side.")]
    [Min(0f)] public float breakoutClearance = 2f;
    [Tooltip("Longest a single slip-past may take (seconds).")]
    [Min(.2f)] public float breakoutMaxSeconds = 2.5f;
    [Tooltip("Seconds before he may slip past again.")]
    [Min(0f)] public float breakoutCooldown = 4f;
    [Tooltip("He never walks closer than this to the edge of the area the player can reach (PlayerMapBounds2D).")]
    [Min(0f)] public float mapEdgeMargin = 1f;

    [Header("Guard and counter (phase 1, player melee only)")]
    [Tooltip("Chance to block a melee swing from the front with the shield while he is free (not aiming, firing or reloading).")]
    [Range(0f, 1f)] public float guardChance = .35f;
    [Min(0f)] public float guardCooldown = 3.5f;
    [Tooltip("How long he holds the guard; every melee swing in this window is blocked too.")]
    [Min(.05f)] public float guardSeconds = .35f;
    [Tooltip("Counter with the knife after the guard if the player is still this close (horizontal units).")]
    [Min(0f)] public float counterRange = 3f;
    [Tooltip("Phase 2: swings this close together (seconds) count as mashing...")]
    [Min(.1f)] public float phaseTwoComboGap = .8f;
    [Tooltip("...and after this many have landed he blocks every further one with the shield (from the front) until the "
        + "player stops, then counters with the knife if close. Not while he aims, fires or reloads.")]
    [Min(0)] public int phaseTwoGuardAfterSwings = 1;

    [Header("Burst gauge, phase 1 (above his head: round icons + a blue gauge)")]
    [Tooltip("The gauge fills in this many seconds from the moment the fight starts; it keeps filling while he reloads or stabs.")]
    [Min(.5f)] public float gaugeSeconds = 15f;
    [Tooltip("Shots of the burst = lit round icons.")]
    [Min(1)] public int burstShots = 3;
    [Tooltip("Seconds between the shots of the burst: the reticle follows, freezes for snipeLockSeconds, then he fires.")]
    [Min(.2f)] public float burstInterval = 1.2f;
    [Tooltip("Power of each burst shot. Player damage = (this - defence 11) x 10 of 100 HP: 14 -> 30.")]
    [Min(1)] public int burstShotPower = 14;

    [Header("Phase change (once, when his health first drops to this share or below)")]
    [Range(.05f, .95f)] public float phaseTwoHealthRatio = .5f;
    [Tooltip("He braces behind the shield for this long before the charge (the warning).")]
    [Min(.1f)] public float chargeWindupSeconds = .6f;
    [Min(1f)] public float chargeSpeed = 13f;
    [Tooltip("Longest the charge may last (seconds).")]
    [Min(.1f)] public float chargeMaxSeconds = .7f;
    [Tooltip("He keeps charging until he is this far past where the player stands.")]
    [Min(0f)] public float chargeOvershoot = 1.5f;
    [Tooltip("Player damage = (this - defence 11) x 10 of 100 HP: 13 -> 20.")]
    [Min(1)] public int chargePower = 13;
    [Tooltip("The shield hurts a player inside this box in front of him.")]
    public Vector2 chargeHitSize = new(1.6f, 2.6f);
    [Tooltip("A player whose feet are this high above his feet has jumped over the charge.")]
    [Min(0f)] public float chargeJumpClearance = 1f;
    [Tooltip("A hit player is knocked away at this speed for chargePushSeconds, with a small hop.")]
    [Min(0f)] public float chargePushSpeed = 12f;
    [Min(0f)] public float chargePushSeconds = .28f;
    [Min(0f)] public float chargeHop = 3.5f;
    [Header("Phase change: the log he plants as cover (gauge turns blue -> ember meanwhile, rounds 3 -> 5)")]
    [Tooltip("The scene's own log pile: the background sprite whose texture has this name (RustMill: #8_L2) and the "
        + "pixels of its top log and its foot on that texture (from the top-left). He takes the log from there; it is seen "
        + "through the camera (parallax), so its place in the fight is worked out every frame. Empty or not found: a small "
        + "log pile prop lies logPileBehind behind him instead.")]
    public string backgroundPileTexture = "#8_L2";
    public Vector2Int backgroundPileTop = new(46, 70);
    public Vector2Int backgroundPileFoot = new(46, 95);
    [Min(1f)] public float logPileBehind = 2.5f;
    [Tooltip("After the charge: pile within this distance -> he walks over and takes a log (even off screen); farther (the "
        + "fight moved away from it) he hauls one in from beyond the edge of the screen.")]
    [Min(0f)] public float pileReachDistance = 16f;
    [Min(0f)] public float fetchSpeed = 6.5f;
    [Tooltip("Longest the walk to the pile may take; then he hauls one in from where he is.")]
    [Min(.1f)] public float fetchMaxSeconds = 3f;
    [Tooltip("Pulling the top log off the pile and swinging it onto his shoulder.")]
    [Min(.1f)] public float pickupSeconds = .55f;
    [Tooltip("Hauling a log in from beyond the screen edge: it slides along the ground to his feet, then up to his shoulder.")]
    [Min(.1f)] public float haulSeconds = 1f;
    [Tooltip("He carries it toward the player for this long at carrySpeed before planting it.")]
    [Min(0f)] public float carrySeconds = .5f;
    [Min(0f)] public float carrySpeed = 2.8f;
    [Tooltip("Right after the charge he draws the log from his kit and swings it up over the spot (shown through a tilted "
        + "frame), then drives it in. (The pile / fetching fields below are kept but no longer used.)")]
    [Min(.05f)] public float raiseSeconds = .45f;
    [Tooltip("It is driven down from this high above the ground in this long, then dust and a jolt.")]
    [Min(0f)] public float plantDropHeight = 1.2f;
    [Min(.02f)] public float plantDropSeconds = .14f;
    [Tooltip("He stays crouched over it this long after it lands (it becomes solid when the player is clear of it).")]
    [Min(0f)] public float coverDeploySeconds = .5f;

    [Header("Cover (an upright log he shoots from behind)")]
    [Tooltip("Player melee swings from the front hit the log instead of him; it breaks after a random number of them "
        + "between coverHits and coverHitsMax (rolled when it is planted). Never rebuilt.")]
    [Min(1)] public int coverHits = 5;
    [Min(1)] public int coverHitsMax = 6;
    [Tooltip("The log stands this far in front of him, and behind it he keeps to this distance: there his barrel lies on "
        + "its top (braced). Barrel 2.65 above the ground, log 2.6 tall.")]
    [Min(.5f)] public float coverDistance = 1.75f;
    [Tooltip("Solid size of the cover in world units (the player has to jump over it; his jump clears about 3.7).")]
    public Vector2 coverSize = new(.95f, 2.5f);
    [Tooltip("He reels for this long when the cover breaks.")]
    [Min(0f)] public float coverBreakStaggerSeconds = .7f;

    [Header("Phase 2 (no scope shot: a volley every time the gauge fills)")]
    [Tooltip("Walk speed in phase 2, as a multiple of chaseSpeed.")]
    [Min(.1f)] public float phaseTwoSpeedMultiplier = 1.15f;
    [Tooltip("The gauge fills in this many seconds, counted from the end of the last volley.")]
    [Min(.5f)] public float phaseTwoGaugeSeconds = 4f;
    [Min(1)] public int phaseTwoBurstShots = 5;
    [Tooltip("Power of each volley shot. Player damage = (this - defence 11) x 10 of 100 HP: 14 -> 30.")]
    [Min(1)] public int phaseTwoShotPower = 14;
    [Min(.1f)] public float phaseTwoBurstInterval = .7f;
    [Tooltip("Each volley shot: the reticle follows the predicted spot, then freezes (white flash, muzzle glint) this long "
        + "before the shot.")]
    [Min(0f)] public float muzzleFlickerSeconds = .2f;
    [Tooltip("Volley aim. A player moving slower than this counts as standing: the shot goes straight at him.")]
    [Min(0f)] public float standingSpeed = .6f;
    [Tooltip("A moving player: chance per shot that he reads the path (aims ahead); otherwise he aims straight at him. "
        + "Mixed shot by shot, so neither standing still nor running in a line is safe.")]
    [Range(0f, 1f)] public float predictChance = .6f;
    [Tooltip("Reading the path: he aims where the player will be after this many seconds at his current speed...")]
    [Min(0f)] public float predictLeadSeconds = .25f;
    [Tooltip("...plus a little further along the way he is going, a random distance in this range.")]
    [Min(0f)] public float predictOffsetMin = .2f;
    [Min(0f)] public float predictOffsetMax = .8f;
    [Tooltip("Aiming straight at him: the reticle wanders this far at most (so the shots are not all identical).")]
    [Min(0f)] public float directJitter = .15f;
    [Tooltip("Working the bolt after a volley (the opening).")]
    [Min(0f)] public float volleyRecoverSeconds = .8f;
    [Tooltip("A player this close (and not behind the intact cover) gets the knife only; farther away he waits for the gauge.")]
    [Min(0f)] public float phaseTwoMeleeDistance = 5f;

    [Header("Knife")]
    [Tooltip("The knife whoosh plays this many seconds into his Attack clip (the hit lands at 0.57 s).")]
    [Min(0f)] public float knifeSwingSoundAt = .42f;

    [Header("Sprite pixels (72x56 frame, from the top-left)")]
    public Vector2Int muzzlePixel = new(6, 17);
    public Vector2Int scopePixel = new(19, 16);
    [Tooltip("Centre of the shield he holds up while guarding and charging: over his two hands on the upright rifle in "
        + "the Guard frames, so the hands sit behind it and it reads as held.")]
    public Vector2Int shieldPixel = new(27, 26);
    [Tooltip("Centre of the log on his far shoulder while he carries it (drawn behind him, clear of his head).")]
    public Vector2Int carryPixel = new(42, 17);
    [Tooltip("Effects draw this far above the lieutenant's sorting order.")]
    public int effectSortingOffset = 40;
}

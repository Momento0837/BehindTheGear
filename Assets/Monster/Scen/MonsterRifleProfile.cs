using UnityEngine;

/// <summary>
/// Tuning for MonsterRifleTactics (the gang lieutenant "볼트": aimed bolt-action shot + targeting snipe).
/// Lives in Resources/Monsters/GangLieutenantRifle so values tuned in the Inspector survive Play Mode.
/// Distances are horizontal world units. Plan: Docs/GangLieutenantPlan.md §3.2, §8.1.
/// </summary>
[CreateAssetMenu(menuName = "BehindTheGear/Monster Rifle Profile", fileName = "MonsterRifleProfile")]
public sealed class MonsterRifleProfile : ScriptableObject
{
    [Header("Distances")]
    [Tooltip("Closer than this the rifle stays slung: the knife (normal melee attack) takes over.")]
    [Min(0f)] public float knifeRange = 2.2f;
    [Tooltip("Closer than this he backs away from the player before shooting.")]
    [Min(0f)] public float keepAwayDistance = 4.5f;
    [Tooltip("Aimed shots only from at least this far.")]
    [Min(0f)] public float aimMinDistance = 4.5f;
    [Tooltip("Aimed shots and the snipe up to this far.")]
    [Min(0f)] public float aimMaxDistance = 11f;
    [Tooltip("Ignore the player when the height difference is larger than this (other floor).")]
    [Min(0f)] public float maxHeightDifference = 3f;

    [Header("Moving")]
    [Tooltip("Backing away from the player (the gang walks 4.2 x 0.8).")]
    [Min(0f)] public float retreatSpeed = 3.4f;
    [Tooltip("Quick step back right after a knife stab.")]
    [Min(0f)] public float retreatAfterStabSeconds = .25f;
    [Min(0f)] public float retreatAfterStabSpeed = 4.8f;

    [Header("Aimed shot (horizontal, direction fixed when aiming starts)")]
    [Min(.1f)] public float aimSeconds = 1f;
    [Tooltip("Last part of the aim: the line blinks fast and the muzzle flashes white.")]
    [Min(0f)] public float aimWarningSeconds = .2f;
    [Min(.02f)] public float aimBlinkInterval = .25f;
    [Min(.02f)] public float aimFastBlinkInterval = .06f;
    [Min(1f)] public float bulletSpeed = 16f;
    [Tooltip("Player damage = this - player defence (11): 14 -> 3.")]
    [Min(1)] public int bulletPower = 14;
    public Vector2 bulletHitSize = new(.4f, .2f);

    [Header("Targeting snipe (reticle follows, then freezes)")]
    [Min(0f)] public float snipeCooldown = 9f;
    [Tooltip("The first snipe of a fight waits this long after he starts shooting.")]
    [Min(0f)] public float firstSnipeDelay = 4f;
    [Min(0f)] public float snipeMinDistance = 6f;
    [Tooltip("Reticle follows the player for this long.")]
    [Min(.1f)] public float snipeTrackSeconds = 1.5f;
    [Tooltip("Reticle stays where it is for this long, then the shot goes there. The player's chance to dodge.")]
    [Min(.05f)] public float snipeLockSeconds = .3f;
    [Tooltip("How quickly the reticle catches up with the player (higher = tighter).")]
    [Min(.1f)] public float reticleFollowSharpness = 9f;
    [Min(1f)] public float snipeBulletSpeed = 36f;
    [Tooltip("Player damage = this - player defence (11): 15 -> 4.")]
    [Min(1)] public int snipePower = 15;
    [Tooltip("The snipe hurts only a player overlapping this box at the frozen reticle point (about the reticle's size).")]
    public Vector2 snipeHitSize = new(.9f, 1.2f);

    [Header("After the shot")]
    [Tooltip("Working the bolt: he does not defend himself, the opening to rush in.")]
    [Min(0f)] public float reloadSeconds = 1.2f;
    [Tooltip("Each hit during the reload makes it this much longer.")]
    [Min(0f)] public float reloadHitExtra = .3f;
    [Tooltip("Wait after the reload before the next aim (only backing away / knife meanwhile).")]
    [Min(0f)] public float cooldownAfterShot = 1.5f;

    [Header("Pursuit (once he has seen or been hit by the player)")]
    [Tooltip("He notices the player (starts the hunt) when he is on screen and the player is visible within this "
        + "distance, or when the player hits him. Before that he does not attack at all; after it the snipe has no range limit.")]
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

    [Header("Guard and counter (player melee only)")]
    [Tooltip("Chance to block a melee swing from the front while he is free (not aiming, firing or reloading).")]
    [Range(0f, 1f)] public float guardChance = .35f;
    [Min(0f)] public float guardCooldown = 3.5f;
    [Tooltip("How long he holds the guard; every melee swing in this window is blocked too.")]
    [Min(.05f)] public float guardSeconds = .35f;
    [Tooltip("Counter with the knife after the guard if the player is still this close (horizontal units).")]
    [Min(0f)] public float counterRange = 3f;

    [Header("Shield wall against button mashing (player melee only)")]
    [Tooltip("Player swings that reach him no more than this far apart count as one combo (seconds).")]
    [Min(.1f)] public float comboGap = .8f;
    [Tooltip("After this many swings in a row have landed, every further swing of the combo is blocked (he braces).")]
    [Min(1)] public int braceAfterHits = 2;
    [Tooltip("While braced he blocks this many swings (random between min and max), then shoves the player away.")]
    [Min(1)] public int shoveAfterBlocksMin = 2;
    [Min(1)] public int shoveAfterBlocksMax = 4;
    [Tooltip("The brace drops when the player stops swinging for this long (then the knife counter if close).")]
    [Min(.1f)] public float braceDropSeconds = .7f;
    [Tooltip("He only shoves a player this close (horizontal units); farther, the brace just drops.")]
    [Min(0f)] public float shoveRange = 4f;
    [Tooltip("The player is pushed away at this speed for shovePushSeconds (about 15 x 0.32 = 5 units).")]
    [Min(0f)] public float shovePushSpeed = 15f;
    [Min(0f)] public float shovePushSeconds = .32f;
    [Tooltip("Small upward hop at the start of the push.")]
    [Min(0f)] public float shoveHop = 3.5f;
    [Tooltip("Dazed after the push (stars above the head); controls come back when it ends.")]
    [Min(0f)] public float shoveStunSeconds = .55f;
    [Tooltip("The scope shot after the shove: the reticle freezes when the stun ends and fires this much later. "
        + "The player's chance to jump out of it.")]
    [Min(.05f)] public float shoveShotDodgeSeconds = .5f;

    [Header("Sprite pixels (72x56 frame, from the top-left)")]
    public Vector2Int muzzlePixel = new(6, 17);
    public Vector2Int scopePixel = new(19, 16);
    [Tooltip("Effects draw this far above the lieutenant's sorting order.")]
    public int effectSortingOffset = 40;
}

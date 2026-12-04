using UnityEngine;

/// <summary>
/// The lieutenant's rifle bullet: flies in a straight line at constant speed, drawn as a short pixel tracer on the
/// 11-px grid (never rotated). Hurts the player once (PlayerHealth.TakeDamage, so defence and the player's own
/// invincibility window apply), stops on Ground, and disappears after maxDistance.
/// Snipe (point strike): it flies to the frozen reticle point and hurts the player only if he is still standing there
/// when it lands - stepping off the reticle during the 0.3 s lock is the dodge, whichever way he moves.
/// Normal shot: white head + grey tail (#f5f0ed / #cbc4c7). Snipe: longer tracer in the muzzle-flash colours.
/// Straight shot with an off-screen margin (볼트 since 2026-12-04): no strike point; it keeps flying through where it was
/// aimed until it hits the player or the ground, or leaves the camera view by that margin. ignoreRoot (his own cover)
/// is passed through.
/// </summary>
public sealed class MonsterBullet : MonoBehaviour
{
    private static readonly Color Head = new(245f / 255f, 240f / 255f, 237f / 255f);   // #f5f0ed
    private static readonly Color Tail = new(203f / 255f, 196f / 255f, 199f / 255f);   // #cbc4c7
    private static readonly Color Spark = new(240f / 255f, 194f / 255f, 122f / 255f);  // #f0c27a
    private static readonly RaycastHit2D[] Hits = new RaycastHit2D[8];

    private Vector2 position, direction;
    private float speed, travelled, maxDistance;
    private int power;
    private Vector2 hitSize;
    private bool snipe;
    private int tracerPixels;
    private Sprite[] impactFrames;
    private AudioClip impactSound;
    private MonsterPixelLine tracer;
    private ContactFilter2D filter;
    private int groundLayer;
    private int sortingLayerId, sortingOrder;

    public static MonsterBullet Fire(Vector2 from, Vector2 direction, float speed, int power, Vector2 hitSize, float maxDistance,
        bool snipe, int sortingLayerId, int sortingOrder, Sprite[] impactFrames, Vector2? strikePoint = null, AudioClip impactSound = null,
        Transform ignoreRoot = null, float offscreenMargin = -1f)
    {
        var go = new GameObject(snipe ? "Lieutenant Snipe Bullet" : "Lieutenant Bullet");
        var bullet = go.AddComponent<MonsterBullet>();
        bullet.position = from;
        bullet.direction = direction.sqrMagnitude > 0f ? direction.normalized : Vector2.left;
        bullet.speed = speed;
        bullet.power = power;
        bullet.hitSize = hitSize;
        bullet.maxDistance = maxDistance;
        bullet.snipe = snipe;
        if (strikePoint.HasValue)
        {
            bullet.pointStrike = true;
            bullet.strike = strikePoint.Value;
            bullet.direction = (strikePoint.Value - from).sqrMagnitude > .0001f ? (strikePoint.Value - from).normalized : bullet.direction;
            bullet.maxDistance = Vector2.Distance(from, strikePoint.Value);
        }
        // A straight shot that flies on (offscreenMargin) crosses most of the screen: a longer tracer so it reads.
        bullet.tracerPixels = offscreenMargin >= 0f ? 14 : snipe ? 8 : 3;
        bullet.impactFrames = impactFrames;
        bullet.impactSound = impactSound;
        bullet.sortingLayerId = sortingLayerId;
        bullet.ignoreRoot = ignoreRoot;
        bullet.offscreenMargin = offscreenMargin;
        bullet.sortingOrder = sortingOrder;
        bullet.tracer = new MonsterPixelLine(go.name + " Tracer", sortingLayerId, sortingOrder);
        bullet.groundLayer = LayerMask.NameToLayer("Ground");
        bullet.filter = new ContactFilter2D { useTriggers = false };
        bullet.filter.SetLayerMask(LayerMask.GetMask("Player", "Ground"));
        go.transform.position = from;
        bullet.DrawTracer();
        return bullet;
    }

    private bool finished;
    private Transform ignoreRoot;
    private float offscreenMargin = -1f;
    private bool seenOnScreen;       // a shot fired from beyond the screen edge flies in first; it is removed only on its way out
    private bool pointStrike;
    private Vector2 strike;
    private static readonly Collider2D[] Overlaps = new Collider2D[8];

    private void Update()
    {
        if (finished) return;
        float step = speed * Time.deltaTime;
        if (step <= 0f) return;
        // The snipe lands on the frozen reticle no matter what lies between (it can cross the whole map).
        int count = pointStrike ? 0 : Physics2D.BoxCast(position, hitSize, 0f, direction, filter, Hits, step);
        float nearest = float.MaxValue; Collider2D hit = null; PlayerHealth victim = null;
        for (int i = 0; i < count; i++)
        {
            var c = Hits[i].collider;
            if (c == null || c.isTrigger) continue;
            if (ignoreRoot != null && (c.transform == ignoreRoot || c.transform.IsChildOf(ignoreRoot))) continue;
            var health = c.GetComponentInParent<PlayerHealth>();
            bool ground = c.gameObject.layer == groundLayer;
            if (health == null && !ground) continue;
            if (pointStrike && health != null) continue;   // the snipe only hurts at the strike point
            if (health != null && (health.IsDead || PlayerSkills.IsHiddenFromMonsters(health))) continue;
            if (Hits[i].distance < nearest) { nearest = Hits[i].distance; hit = c; victim = health; }
        }
        if (hit != null)
        {
            position += direction * nearest;
#if UNITY_EDITOR
            if (victim == null) Debug.Log($"[Lieutenant] bullet #{GetInstanceID()} ended on {hit.name} at ({position.x:0.0}, {position.y:0.0}) after {travelled:0.0}");
#endif
            if (victim != null) Hurt(victim);
            Impact();
            return;
        }
        if (pointStrike && travelled + step >= maxDistance)
        {
            position = strike;
            transform.position = position;
            var victimAtPoint = PlayerAt(strike);
            if (victimAtPoint != null) Hurt(victimAtPoint);
            else Debug.Log($"[Lieutenant] snipe #{GetInstanceID()} missed: nobody on the reticle");
            Impact();
            return;
        }
        position += direction * step;
        travelled += step;
        transform.position = position;
        if (travelled >= maxDistance || OffCamera())
        {
#if UNITY_EDITOR
            Debug.Log($"[Lieutenant] bullet #{GetInstanceID()} left the view at ({position.x:0.0}, {position.y:0.0}) after {travelled:0.0}");
#endif
            Cleanup(); return;
        }
        DrawTracer();
    }

    // Out of the main camera's view by offscreenMargin world units (measured on the bullet's own depth plane), after it
    // has been on screen. A shot from 볼트 standing beyond the screen edge starts outside and must fly in first; it
    // still ends if it never comes in within 60 units.
    private bool OffCamera()
    {
        if (offscreenMargin < 0f) return false;
        Camera camera = Camera.main;
        if (camera == null) return false;
        Vector3 view = camera.WorldToViewportPoint(position);
        if (view.z <= 0f) return true;
        float height = camera.orthographic ? camera.orthographicSize * 2f : 2f * view.z * Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad);
        float my = offscreenMargin / Mathf.Max(.01f, height), mx = my / Mathf.Max(.01f, camera.aspect);
        bool outside = view.x < -mx || view.x > 1f + mx || view.y < -my || view.y > 1f + my;
        if (!outside) { seenOnScreen = true; return false; }
        return seenOnScreen || travelled > 60f;
    }

    private void Hurt(PlayerHealth victim)
    {
        victim.TakeDamage(power);
        Debug.Log($"[Lieutenant] {(snipe ? "snipe" : "bullet")} #{GetInstanceID()} hit {victim.name} (power {power})");
    }

    private PlayerHealth PlayerAt(Vector2 point)
    {
        var playerOnly = new ContactFilter2D { useTriggers = false };
        playerOnly.SetLayerMask(LayerMask.GetMask("Player"));
        int count = Physics2D.OverlapBox(point, hitSize, 0f, playerOnly, Overlaps);
        for (int i = 0; i < count; i++)
        {
            var health = Overlaps[i] != null ? Overlaps[i].GetComponentInParent<PlayerHealth>() : null;
            if (health != null && !health.IsDead && !PlayerSkills.IsHiddenFromMonsters(health)) return health;
        }
        return null;
    }

    private void DrawTracer()
    {
        Vector2 tail = position - direction * (tracerPixels / MonsterPixelLine.PixelsPerUnit);
        int n = tracerPixels;
        // drawn tail -> head: the last pixels are the head
        tracer.Draw(tail, position, i => snipe
            ? (i >= n - 2 ? Head : i >= n - 6 ? Spark : (Color?)Tail)
            : (i >= n - 1 ? Head : (Color?)Tail));
    }

    private void Impact()
    {
        if (impactFrames != null && impactFrames.Length > 0)
            MonsterFxPlayer.Play(impactFrames, MonsterPixelLine.Snap(position), .06f, sortingLayerId, sortingOrder);
        MonsterRifleTactics.PlayAt(impactSound, .6f, position);
        Cleanup();
    }

    private void Cleanup()
    {
        finished = true;
        tracer?.Dispose();
        tracer = null;
        Destroy(gameObject);
    }

    private void OnDestroy() => tracer?.Dispose();
}

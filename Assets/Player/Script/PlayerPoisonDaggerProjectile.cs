using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// The E skill's thrown poison flask (the vial Selena hands 이든). It flies straight along the facing direction,
/// spinning, and shatters on the first enemy or wall it touches: glass shards and green drops burst out, a glass-break
/// sound plays, and the enemy takes the hit damage plus the existing poison-over-time (PoisonStatus2D).
/// The class keeps its old "PoisonDagger" name so the settings asset, prefab and HUD references stay valid.
/// </summary>
[DisallowMultipleComponent, RequireComponent(typeof(CapsuleCollider2D))]
public sealed class PlayerPoisonDaggerProjectile : MonoBehaviour
{
    // 16x16 poison flask: cork, narrow neck, round glass bulb with green poison, bubbles and a white glint.
    // Shared with the skill slot icon (SkillSlotIconGraphic) so the HUD shows exactly what is thrown.
    public static readonly string[] FlaskArt =
    {
        "................",
        "......oooo......",
        ".....okrrko.....",
        ".....okkkko.....",
        "......oooo......",
        "......owgo......",
        "......owgo......",
        ".....owgggo.....",
        "....owgggggo....",
        "...owgggggggo...",
        "..owPPPPPPPPpo..",
        "..oPPbPPPPppqo..",
        "..oPPPPPPbppqo..",
        "...oPPPpppqqo...",
        "....oqqqqqqo....",
        ".....oooooo.....",
    };

    /// <summary>Colour of one FlaskArt cell; false for empty cells.</summary>
    public static bool FlaskColor(char key, out Color color)
    {
        color = key switch
        {
            'o' => new Color32(0x1c, 0x24, 0x1e, 0xFF), // glass outline
            'k' => new Color32(0x6e, 0x3c, 0x22, 0xFF), // cork
            'r' => new Color32(0xb0, 0x70, 0x40, 0xFF), // cork, lit
            'g' => new Color32(0xa8, 0xc8, 0xbc, 0xFF), // empty glass
            'w' => new Color32(0xf4, 0xff, 0xf6, 0xFF), // glint
            'P' => new Color32(0x7c, 0xe8, 0x3a, 0xFF), // poison, bright
            'p' => new Color32(0x3e, 0xb0, 0x2c, 0xFF), // poison, mid
            'q' => new Color32(0x1e, 0x6a, 0x22, 0xFF), // poison, deep
            'b' => new Color32(0xe6, 0xff, 0x9a, 0xFF), // bubble
            _ => Color.clear,
        };
        return color.a > 0f;
    }

    private const float FlaskWorldSize = .5f;      // the 16 px flask spans half a unit
    // Lobbed like a Molotov: forward and up, then gravity pulls it down. No trajectory preview.
    public static float ThrowForwardSpeed = 9f;   // u/s along the facing direction
    public static float ThrowUpSpeed = 6f;        // u/s upward at release
    public static float ThrowGravity = 22f;       // u/s^2; lands about 5 u ahead on flat ground
    private Vector2 velocity;
    private const float SpinDegreesPerSecond = 720f;
    private const float ShatterSeconds = .45f;     // glass shards and drops
    private const float FumeSeconds = 1.2f;        // poison fumes rising from the break
    private static Sprite flaskSprite, pixelSprite;
    private Transform visual;
    private float spinSign = -1f;
    private bool shattering;
    private float shatterStartedAt;
    private readonly List<(Transform piece, SpriteRenderer renderer, Vector2 velocity, float spin)> pieces = new();
    private readonly List<(Transform puff, SpriteRenderer renderer, Vector3 origin, float delay, float rise, float sway, float phase, float size, Color color)> fumes = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { flaskSprite = null; pixelSprite = null; }

    private static Sprite FlaskSprite()
    {
        if (flaskSprite != null) return flaskSprite;
        int size = FlaskArt.Length;
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                texture.SetPixel(x, size - 1 - y, FlaskColor(FlaskArt[y][x], out var c) ? c : Color.clear);
        texture.Apply();
        flaskSprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), size / FlaskWorldSize);
        flaskSprite.hideFlags = HideFlags.HideAndDontSave;
        return flaskSprite;
    }

    private static Sprite PixelSprite()
    {
        if (pixelSprite != null) return pixelSprite;
        var texture = new Texture2D(1, 1, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
        texture.SetPixel(0, 0, Color.white); texture.Apply();
        pixelSprite = Sprite.Create(texture, new Rect(0, 0, 1, 1), new Vector2(.5f, .5f), 1f);
        pixelSprite.hideFlags = HideFlags.HideAndDontSave;
        return pixelSprite;
    }

    private Vector2 direction;
    private float speed, length, width, expiresAt, poisonDuration, poisonInterval, cameraMargin, launchFloor;
    private int directDamage, poisonDamage, enemyMask, obstacleMask;
    private bool initialized, consumed, ignoreWalkableGround;
    private Transform owner;
    private Camera gameplayCamera;
    private PlayerMapBounds2D mapBounds;
    private Material trailMaterial;
    private readonly List<RaycastHit2D> hits = new();
    private readonly List<Vector2> points = new();
    private readonly Dictionary<Sprite, Vector2[][]> shapes = new();
    public Vector2 Direction => direction;
    public float Speed => speed;
    public bool IsConsumed => consumed;

    public static PlayerPoisonDaggerProjectile Launch(Vector2 position, Vector2 heading, GameObject source,
        PoisonDaggerSettings settings, int hitDamage, int tickDamage)
    {
        var projectile = settings.projectilePrefab != null ? Instantiate(settings.projectilePrefab)
            : new GameObject("Poison Dagger", typeof(CapsuleCollider2D)).AddComponent<PlayerPoisonDaggerProjectile>();
        if (source != null && source.scene.GetPhysicsScene2D() != Physics2D.defaultPhysicsScene)
            SceneManager.MoveGameObjectToScene(projectile.gameObject, source.scene);
        projectile.Initialize(position, heading, source, settings, hitDamage, tickDamage);
        return projectile;
    }
    private void Initialize(Vector2 position, Vector2 heading, GameObject source, PoisonDaggerSettings settings, int hitDamage, int tickDamage)
    {
        direction = heading.sqrMagnitude > .001f ? heading.normalized : Vector2.right;
        // Throw along the side the player faces, arcing up first.
        velocity = new Vector2((direction.x < 0 ? -1f : 1f) * ThrowForwardSpeed, ThrowUpSpeed);
        direction = velocity.normalized;
        speed = velocity.magnitude;
        length = Mathf.Max(.01f, settings.daggerLength); width = Mathf.Clamp(settings.hitboxWidth, .01f, length);
        directDamage = hitDamage; poisonDamage = tickDamage;
        poisonDuration = settings.poisonDuration; poisonInterval = settings.poisonTickInterval;
        expiresAt = Time.time + Mathf.Max(.01f, settings.maxLifetime);
        enemyMask = settings.enemyLayers; obstacleMask = settings.obstacleLayers;
        ignoreWalkableGround = settings.ignoreWalkableGround;
        cameraMargin = Mathf.Max(0, settings.cameraDespawnMargin);
        owner = source != null ? source.transform : null;
        mapBounds = source != null ? source.GetComponent<PlayerMapBounds2D>() : null;
        var sourceBox = source != null ? source.GetComponent<Collider2D>() : null;
        launchFloor = sourceBox != null ? sourceBox.bounds.min.y : position.y - 1f;
        gameplayCamera = Camera.main;
        transform.SetPositionAndRotation(position, Quaternion.Euler(0, 0, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg));
        var collider = GetComponent<CapsuleCollider2D>();
        collider.direction = CapsuleDirection2D.Horizontal; collider.size = new Vector2(length, width);
        // The swept query below owns hits. No pickup/AI sensor callbacks or physics bounces.
        collider.enabled = false;
        if (TryGetComponent<Rigidbody2D>(out var body)) { body.gravityScale = 0; body.simulated = false; }
        visual = transform.Find("Visual");
        if (visual == null) { visual = new GameObject("Visual", typeof(SpriteRenderer)).transform; visual.SetParent(transform, false); }
        var renderer = visual.GetComponent<SpriteRenderer>();
        if (renderer == null) renderer = visual.gameObject.AddComponent<SpriteRenderer>();
        // The flask replaces the old dagger sprite (settings.daggerSprite is no longer drawn). It tumbles end over end
        // the way the player throws it: clockwise when thrown right, counter-clockwise when thrown left.
        renderer.sprite = FlaskSprite();
        visual.localRotation = Quaternion.identity;
        visual.localScale = Vector3.one;
        spinSign = direction.x < 0 ? 1f : -1f;
        shattering = false;
        var sourceSprite = source != null ? source.GetComponent<SpriteRenderer>() : null;
        if (sourceSprite != null) { renderer.sharedMaterial = sourceSprite.sharedMaterial; renderer.sortingLayerID = sourceSprite.sortingLayerID; }
        renderer.sortingOrder = sourceSprite != null ? sourceSprite.sortingOrder + 5 : 5;
        if (settings.showTrail)
        {
            var trail = GetComponent<TrailRenderer>();
            if (trail == null) trail = gameObject.AddComponent<TrailRenderer>();
            var shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            trailMaterial = new Material(shader); trail.sharedMaterial = trailMaterial;
            trail.time = .12f; trail.minVertexDistance = .03f; trail.startWidth = .035f; trail.endWidth = 0;
            trail.startColor = new Color(.3f, .9f, .4f, .35f); trail.endColor = new Color(.2f, .7f, .3f, 0);
            trail.sortingLayerID = renderer.sortingLayerID; trail.sortingOrder = renderer.sortingOrder - 1;
        }
        consumed = false; initialized = true;
    }
    private void FixedUpdate()
    {
        if (!initialized || consumed) return;
        if (ShouldDespawn()) { Consume(); return; }
        velocity += Vector2.down * ThrowGravity * Time.fixedDeltaTime;
        direction = velocity.normalized; speed = velocity.magnitude;
        float travel = speed * Time.fixedDeltaTime;
        float radius = width * .5f, halfSegment = Mathf.Max(0, length * .5f - radius);
        Vector2 start = transform.position;
        Vector2 sweepOrigin = start - direction * halfSegment;
        Vector2 sweep = direction * (travel + halfSegment * 2);
        var filter = new ContactFilter2D { useTriggers = false };
        filter.SetLayerMask(enemyMask | obstacleMask);
        gameObject.scene.GetPhysicsScene2D().CircleCast(sweepOrigin, radius, direction, sweep.magnitude, filter, hits);
        float earliest = float.PositiveInfinity;
        PoisonDaggerTarget victim = default;
        foreach (var hit in hits)
        {
            var collider = hit.collider;
            if (collider == null || owner != null && (collider.transform == owner || collider.transform.IsChildOf(owner))
                || PoisonDaggerTarget.IsFriendly(collider.transform)) continue;
            float fraction;
            PoisonDaggerTarget candidate = default;
            if (PoisonDaggerTarget.TryResolve(collider, enemyMask, out candidate))
            {
                fraction = PoisonDaggerGeometry.Sweep(candidate.Component.transform, sweepOrigin, sweep, radius, shapes, points);
                if (float.IsPositiveInfinity(fraction)) continue;
                fraction = fraction < 0 ? hit.distance / sweep.magnitude : fraction;
            }
            else
            {
                if (!Blocks(collider)) continue;
                fraction = hit.distance / sweep.magnitude;
            }
            float time = Mathf.Clamp01((fraction * sweep.magnitude - halfSegment * 2) / travel);
            if (time < earliest) { earliest = time; victim = candidate; }
        }
        if (!float.IsPositiveInfinity(earliest))
        {
            transform.position = start + direction * (travel * earliest);
            consumed = true; // Guard before invoking any receiver callbacks.
            if (victim.IsAlive)
            {
                victim.Damage(directDamage, true, direction);
                PoisonStatus2D.Apply(victim, poisonDamage, poisonDuration, poisonInterval);
            }
            Shatter(); return;
        }
        transform.position = start + direction * travel;
    }
    private bool Blocks(Collider2D collider)
    {
        if ((obstacleMask & (1 << collider.gameObject.layer)) == 0 || collider.isTrigger) return false;
        var marker = collider.GetComponentInParent<PoisonDaggerSurface2D>();
        if (marker != null) return marker.kind == PoisonDaggerSurface2D.SurfaceKind.Obstacle;
        // The flask breaks on any floor or wall it touches. A one-way platform only catches it while falling.
        if (collider.GetComponent<PlatformEffector2D>() != null) return velocity.y < 0f;
        return true;
    }
    private bool ShouldDespawn()
    {
        if (Time.time >= expiresAt) return true;
        Vector3 position = transform.position;
        if (mapBounds != null && mapBounds.HasHorizontalBounds
            && (position.x < mapBounds.HorizontalBounds.x - length * .5f || position.x > mapBounds.HorizontalBounds.y + length * .5f)) return true;
        if (gameplayCamera == null || !gameplayCamera.isActiveAndEnabled) return false;
        Vector3 viewport = gameplayCamera.WorldToViewportPoint(position);
        if (viewport.z <= 0) return true;
        float height = gameplayCamera.orthographic ? gameplayCamera.orthographicSize * 2
            : 2 * viewport.z * Mathf.Tan(gameplayCamera.fieldOfView * .5f * Mathf.Deg2Rad);
        float marginY = (cameraMargin + length * .5f) / Mathf.Max(.01f, height);
        float marginX = marginY / Mathf.Max(.01f, gameplayCamera.aspect);
        return viewport.x < -marginX || viewport.x > 1 + marginX || viewport.y < -marginY || viewport.y > 1 + marginY;
    }
    private void Consume() { if (consumed) return; consumed = true; Destroy(gameObject); }

    private void Update()
    {
        if (shattering) { AnimateShatter(); return; }
        if (initialized && !consumed && visual != null)
            visual.Rotate(0f, 0f, spinSign * SpinDegreesPerSecond * Time.deltaTime, Space.Self);
    }

    // The flask breaks where it touched: the bottle disappears, glass shards and poison drops burst outward and fall,
    // and the glass-break sound plays (Resources/Audio/SFX/Dark/Poison_Shatter_*.wav through DarkSoundCues).
    private void Shatter()
    {
        consumed = true;
        shattering = true;
        shatterStartedAt = Time.time;
        var bottle = visual != null ? visual.GetComponent<SpriteRenderer>() : null;
        if (bottle != null) bottle.enabled = false;
        if (TryGetComponent<TrailRenderer>(out var trail)) trail.emitting = false;
        transform.rotation = Quaternion.identity;
        DarkSoundCues.PlayCue("Poison_Shatter", .9f);

        var pixel = PixelSprite();
        float unit = FlaskWorldSize / FlaskArt.Length; // one flask pixel in world units
        for (int i = 0; i < 14; i++)
        {
            bool glass = i < 6;
            var piece = new GameObject(glass ? "Glass Shard" : "Poison Drop", typeof(SpriteRenderer));
            piece.transform.SetParent(transform, false);
            piece.layer = gameObject.layer;
            var renderer = piece.GetComponent<SpriteRenderer>();
            renderer.sprite = pixel;
            if (bottle != null)
            {
                renderer.sharedMaterial = bottle.sharedMaterial;
                renderer.sortingLayerID = bottle.sortingLayerID;
                renderer.sortingOrder = bottle.sortingOrder + 1;
            }
            FlaskColor(glass ? (i % 2 == 0 ? 'g' : 'w') : (i % 3 == 0 ? 'P' : i % 3 == 1 ? 'p' : 'b'), out var color);
            renderer.color = color;
            float scale = unit * (glass ? Random.Range(1.5f, 2.5f) : Random.Range(1f, 2f));
            piece.transform.localScale = new Vector3(scale, glass ? scale * .6f : scale, 1f);
            // Burst mostly up and away from the wall / enemy that was hit (back along the flight direction).
            float angle = Random.Range(20f, 160f) * Mathf.Deg2Rad;
            var velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Random.Range(1.5f, 4f) - direction * Random.Range(.5f, 1.5f);
            pieces.Add((piece.transform, renderer, velocity, glass ? Random.Range(-720f, 720f) : 0f));
        }

        // Poison fumes: pixel puffs in three greens float up from the break, swaying, swelling and thinning out.
        for (int i = 0; i < 12; i++)
        {
            var puff = new GameObject("Poison Fume", typeof(SpriteRenderer));
            puff.transform.SetParent(transform, false);
            puff.layer = gameObject.layer;
            var renderer = puff.GetComponent<SpriteRenderer>();
            renderer.sprite = pixel;
            if (bottle != null)
            {
                renderer.sharedMaterial = bottle.sharedMaterial;
                renderer.sortingLayerID = bottle.sortingLayerID;
                renderer.sortingOrder = bottle.sortingOrder + 2;
            }
            FlaskColor(i % 3 == 0 ? 'b' : i % 3 == 1 ? 'P' : 'p', out var color);
            color.a = 0f;
            renderer.color = color;
            var origin = transform.position + new Vector3(Random.Range(-.22f, .22f), Random.Range(-.05f, .1f), 0f);
            puff.transform.position = origin;
            puff.transform.localScale = Vector3.zero;
            fumes.Add((puff.transform, renderer, origin, i * .05f + Random.Range(0f, .06f), Random.Range(.6f, 1.1f),
                Random.Range(.04f, .1f), Random.Range(0f, Mathf.PI * 2f), unit * Random.Range(2f, 3.5f), color));
        }
    }

    private void AnimateFumes(float age)
    {
        foreach (var fume in fumes)
        {
            if (fume.puff == null) continue;
            float life = FumeSeconds - fume.delay;
            float t = Mathf.Clamp01((age - fume.delay) / Mathf.Max(.01f, life));
            if (age < fume.delay) continue;
            // Rise quickly then slow down; sway sideways; swell to full size, then thin out near the top.
            float rise = fume.rise * (1f - (1f - t) * (1f - t));
            float sway = Mathf.Sin(fume.phase + t * Mathf.PI * 2.2f) * fume.sway;
            fume.puff.position = fume.origin + new Vector3(sway, rise, 0f);
            float size = fume.size * Mathf.Lerp(.6f, 1.4f, t);
            // Snap to whole flask pixels so the puffs stay crisp pixel art.
            float unit = FlaskWorldSize / FlaskArt.Length;
            size = Mathf.Max(unit, Mathf.Round(size / unit) * unit);
            fume.puff.localScale = new Vector3(size, size, 1f);
            var c = fume.color;
            c.a = Mathf.Clamp01(t / .15f) * (1f - Mathf.SmoothStep(.45f, 1f, t)) * .85f;
            fume.renderer.color = c;
        }
    }

    private void AnimateShatter()
    {
        float age = Time.time - shatterStartedAt;
        if (age >= Mathf.Max(ShatterSeconds, FumeSeconds)) { Destroy(gameObject); return; }
        AnimateFumes(age);
        if (age >= ShatterSeconds)
        {
            foreach (var shard in pieces) if (shard.piece != null) shard.piece.gameObject.SetActive(false);
            return;
        }
        float dt = Time.deltaTime, fade = 1f - Mathf.Clamp01((age - ShatterSeconds * .5f) / (ShatterSeconds * .5f));
        for (int i = 0; i < pieces.Count; i++)
        {
            var (piece, renderer, velocity, spin) = pieces[i];
            if (piece == null) continue;
            velocity += Vector2.down * 14f * dt;
            piece.position += (Vector3)(velocity * dt);
            if (spin != 0f) piece.Rotate(0f, 0f, spin * dt);
            var c = renderer.color; c.a = fade; renderer.color = c;
            pieces[i] = (piece, renderer, velocity, spin);
        }
    }
    private void OnDestroy() { if (trailMaterial != null) Destroy(trailMaterial); }
}

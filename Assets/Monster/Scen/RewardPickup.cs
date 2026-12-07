using UnityEngine;

/// <summary>An EXP pickup that falls to the ground and credits the player on contact.</summary>
public sealed class RewardPickup : MonoBehaviour
{
    private const float PixelsPerUnit = 11f;
    private const float PickupDelay = .35f;     // let it pop out before it can be collected
    private const float PickupPadding = .2f;    // extra reach around the player's body
    private const float Lifetime = 60f;
    private const float BlinkTime = 4f;

    private static readonly Color ExperienceColor = new(.72f, .61f, 1f);
    private const int LargeExperience = 5;      // EXP pickups worth this much or more use the bigger orb

    private static Sprite experienceShardSprite;
    private static Sprite experienceOrbSprite;
    private static PhysicsMaterial2D bouncy;

    private int amount;
    private SpriteRenderer art;
    private float age;
    private bool collected;

    public static RewardPickup Spawn(int amount, Vector3 position, Vector2 velocity)
    {
        var go = new GameObject("EXP Drop");
        go.transform.position = position;

        var body = go.AddComponent<Rigidbody2D>();
        body.gravityScale = 2.5f;
        body.freezeRotation = true;
        body.interpolation = RigidbodyInterpolation2D.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        body.linearVelocity = velocity;

        var solid = go.AddComponent<CircleCollider2D>();
        solid.radius = .2f;
        if (bouncy == null) bouncy = new PhysicsMaterial2D("Reward Pickup") { bounciness = .3f, friction = .9f };
        solid.sharedMaterial = bouncy;
        int ground = LayerMask.NameToLayer("Ground");
        if (ground >= 0) solid.excludeLayers = ~(1 << ground); // lands on the floor, passes through everything else

        var visual = new GameObject("Art");
        visual.transform.SetParent(go.transform, false);
        var art = visual.AddComponent<SpriteRenderer>();
        art.sprite = ExperienceSprite(amount >= LargeExperience);
        art.sortingOrder = 20;
        var material = Resources.Load<Material>("Effects/WorldItemForeground"); // same look as other world items
        if (material != null) art.sharedMaterial = material;

        var pickup = go.AddComponent<RewardPickup>();
        pickup.amount = Mathf.Max(1, amount);
        pickup.art = art;
        return pickup;
    }

    private void Update()
    {
        if (collected) return;
        age += Time.deltaTime;

        float pulse = .5f + .5f * Mathf.Sin(age * 5.5f);
        art.transform.localScale = Vector3.one * Mathf.Lerp(.86f, 1.12f, pulse);
        float shade = Mathf.Lerp(.82f, 1f, pulse);
        float alpha = 1f;
        if (age > Lifetime - BlinkTime) alpha = Mathf.Repeat(age * 6f, 1f) < .5f ? 1f : .25f;
        art.color = new Color(shade, shade, shade, alpha);
        if (age >= Lifetime) { Destroy(gameObject); return; }

        if (age < PickupDelay || SceneFadeTransition.IsRunning) return;
        var player = PlayerTargetRegistry.Current;
        if (player == null) return;
        var health = player.GetComponent<PlayerHealth>();
        if (health != null && health.IsDead) return;
        if (!Touches(player)) return;
        Collect(player);
    }

    // Shared buffer: every pickup checks the player's colliders every frame, so no array per pickup per frame.
    private static readonly System.Collections.Generic.List<Collider2D> playerBodies = new();

    private bool Touches(Transform player)
    {
        player.GetComponents(playerBodies);
        foreach (var body in playerBodies)
        {
            if (!body.enabled || body.isTrigger) continue;
            var bounds = body.bounds;
            bounds.Expand(new Vector3(PickupPadding * 2f, PickupPadding * 2f, 0f));
            if (bounds.Contains(new Vector3(transform.position.x, transform.position.y, bounds.center.z))) return true;
        }
        return Vector2.Distance(player.position, transform.position) < .6f; // fallback when the body collider is elsewhere
    }

    private void Collect(Transform player)
    {
        collected = true;
        var inventory = player.GetComponentInParent<PlayerInventory>();
        if (inventory == null) inventory = player.GetComponentInChildren<PlayerInventory>();
        var owner = inventory != null ? inventory.gameObject : player.gameObject; // HideOutPlayerBridge lives next to PlayerInventory
        var level = PlayerLevel.EnsureOn(owner);
        if (!level.IsMaxLevel)
        {
            DarkSoundCues.PlayExperiencePickup();
            level.AddExperience(amount, transform.position);
            MonsterDamageNumbers.ShowLabel(transform.position + new Vector3(0f, .35f, 0f), "EXP +" + amount, ExperienceColor, .8f);
        }
        Destroy(gameObject);
    }

    private static Sprite ExperienceSprite(bool large)
    {
        Color32 o = new(60, 38, 112, 255), d = new(124, 92, 214, 255), b = new(183, 155, 255, 255),
            s = new(240, 230, 255, 255), t0 = new(0, 0, 0, 0);
        if (large)
        {
            if (experienceOrbSprite == null) experienceOrbSprite = Build("Experience Orb", new[,]
            {
                { t0, t0, o, o, o, t0, t0 },
                { t0, o, d, b, d, o, t0 },
                { o, d, b, s, b, d, o },
                { o, b, s, s, b, b, o },
                { o, d, b, b, b, d, o },
                { t0, o, d, b, d, o, t0 },
                { t0, t0, o, o, o, t0, t0 },
            });
            return experienceOrbSprite;
        }
        if (experienceShardSprite == null) experienceShardSprite = Build("Experience Shard", new[,]
        {
            { t0, t0, o, t0, t0 },
            { t0, o, s, o, t0 },
            { o, s, b, d, o },
            { t0, o, d, o, t0 },
            { t0, t0, o, t0, t0 },
        });
        return experienceShardSprite;
    }

    // Rows are written top to bottom; textures are bottom-up.
    private static Sprite Build(string spriteName, Color32[,] pixels)
    {
        int h = pixels.GetLength(0), w = pixels.GetLength(1);
        var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = spriteName };
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                texture.SetPixel(x, h - 1 - y, pixels[y, x]);
        texture.Apply();
        var sprite = Sprite.Create(texture, new Rect(0, 0, w, h), new Vector2(.5f, .5f), PixelsPerUnit);
        sprite.name = spriteName;
        return sprite;
    }
}

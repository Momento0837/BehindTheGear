using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The cover of the gang lieutenant "볼트"'s second phase: a log from the pile, driven upright into the ground, that he
/// shoots from behind.
///   - Planting: it comes down from above (falling faster, one pixel at a time), sinks a pixel into the dirt, throws up
///     dust and jolts. It becomes solid once it stands and the player is not inside it.
///   - Solid like the ground (layer Ground): the player has to jump over it, and a thrown poison flask breaks on it
///     without hurting anyone or wearing it down. His bullets pass through it (MonsterBullet ignoreRoot).
///   - Only the player's melee swings wear it down (IMeleeDamageReceiver on a Monster-layer box just inside the solid
///     one, which is what PlayerMeleeAttack looks for). After <see cref="MonsterRifleProfile.coverHits"/> swings it
///     splits: splinters, a sound, and 볼트 reels (the callback). It is never rebuilt.
///   - 볼트's own colliders ignore it, so he is never stuck on it.
/// Sprites: Resources/Monsters/GangLieutenantFx/GangLieutenant_Cover (0 whole, 1 cracked, 2 splitting), pivot at the
/// bottom centre. Made by MonsterRifleTactics; lives in his scene and goes with it.
/// </summary>
public sealed class MonsterVoltCover : MonoBehaviour, IMeleeDamageReceiver
{
    private const float Px = 1f / MonsterPixelLine.PixelsPerUnit;
    private static readonly Color[] DebrisColours =
    {
        new Color32(83, 59, 45, 255), new Color32(60, 41, 30, 255), new Color32(181, 151, 116, 255), new Color32(158, 0, 0, 255),
    };
    private static readonly Color[] DustColours = { new Color32(94, 80, 70, 255), new Color32(120, 104, 90, 255), new Color32(70, 60, 54, 255) };
    private static readonly Collider2D[] Overlaps = new Collider2D[4];

    private Sprite[] frames;
    private SpriteRenderer sprite;
    private BoxCollider2D solid, hitArea;
    private int hitsTotal, hitsLeft;
    private float plantedAt, dropSeconds, dropHeight, lastHitAt = float.NegativeInfinity, shakeUntil;
    private bool landed;
    private Vector3 rest;
    private bool broken;
    private int brokenFrame = -1;
    private Action onBroken;
    private AudioClip plantSound, hitSound, breakSound;
    private readonly List<(Transform piece, Vector2 velocity, float spin)> debris = new();
    private float brokenAt;

    public bool Alive => !broken;
    /// <summary>Still takes a swing in his place: standing, or split by this very swing (the swing that breaks it
    /// reaches both boxes in the same frame and must not go through to him as well).</summary>
    public bool Shields => !broken || Time.frameCount == brokenFrame;
    /// <summary>World x of the cover's middle.</summary>
    public float X => rest.x;
    public int HitsLeft => hitsLeft;
    public bool Landed => landed;

    /// <param name="foot">Where its bottom centre ends up (on the ground).</param>
    /// <param name="ownerColliders">볼트's colliders: they pass through it.</param>
    public static MonsterVoltCover Plant(Vector2 foot, Sprite[] frames, Material material, int sortingLayerId, int sortingOrder,
        Vector2 size, int hits, float dropHeight, float dropSeconds, Collider2D[] ownerColliders,
        AudioClip plantSound, AudioClip hitSound, AudioClip breakSound, Action onBroken)
    {
        var go = new GameObject("Volt Cover") { layer = LayerMask.NameToLayer("Ground") };
        go.transform.position = MonsterPixelLine.Snap(foot);
        var cover = go.AddComponent<MonsterVoltCover>();
        cover.frames = frames ?? Array.Empty<Sprite>();
        cover.rest = go.transform.position;
        cover.hitsTotal = cover.hitsLeft = Mathf.Max(1, hits);
        cover.dropHeight = Mathf.Max(0f, dropHeight);
        cover.dropSeconds = Mathf.Max(.02f, dropSeconds);
        cover.plantedAt = Time.time;
        cover.plantSound = plantSound;
        cover.hitSound = hitSound;
        cover.breakSound = breakSound;
        cover.onBroken = onBroken;

        cover.sprite = go.AddComponent<SpriteRenderer>();
        if (material != null) cover.sprite.sharedMaterial = material;
        cover.sprite.sortingLayerID = sortingLayerId;
        cover.sprite.sortingOrder = sortingOrder;

        // Both boxes start switched off: they come on when it has landed (the solid one once the player is clear).
        cover.solid = go.AddComponent<BoxCollider2D>();
        cover.solid.size = size;
        cover.solid.offset = new Vector2(0f, size.y * .5f);
        cover.solid.enabled = false;
        var area = new GameObject("Hit Area") { layer = LayerMask.NameToLayer("Monster") };
        area.transform.SetParent(go.transform, false);
        cover.hitArea = area.AddComponent<BoxCollider2D>();
        cover.hitArea.size = new Vector2(Mathf.Max(.1f, size.x - .2f), Mathf.Max(.1f, size.y - .2f));
        cover.hitArea.offset = new Vector2(0f, size.y * .5f);
        cover.hitArea.enabled = false;
        if (ownerColliders != null)
            foreach (var other in ownerColliders)
            {
                if (other == null) continue;
                Physics2D.IgnoreCollision(other, cover.solid, true);
                Physics2D.IgnoreCollision(other, cover.hitArea, true);
            }
        cover.Place();
        return cover;
    }

    /// <summary>Lands at once (the planting was cut short).</summary>
    public void FinishPlanting() { if (!landed) plantedAt = Time.time - dropSeconds; }

    private void FixedUpdate()
    {
        if (broken || !landed) return;
        if (!hitArea.enabled) hitArea.enabled = true;
        if (solid.enabled) return;
        // Never close on top of the player: wait until he has stepped out of the spot.
        var filter = new ContactFilter2D { useTriggers = false };
        filter.SetLayerMask(LayerMask.GetMask("Player"));
        Vector2 centre = (Vector2)rest + solid.offset;
        if (Physics2D.OverlapBox(centre, solid.size, 0f, filter, Overlaps) == 0) solid.enabled = true;
    }

    private void Update()
    {
        if (broken)
        {
            float age = Time.time - brokenAt;
            foreach (var (piece, velocity, spin) in debris)
            {
                if (piece == null) continue;
                piece.position += (Vector3)((velocity + Vector2.down * (22f * age)) * Time.deltaTime);
                piece.Rotate(0f, 0f, spin * Time.deltaTime);
            }
            if (age >= .9f) Destroy(gameObject);
            return;
        }
        Place();
    }

    private void Place()
    {
        if (sprite == null) return;
        if (frames.Length > 0)
        {
            int taken = hitsTotal - hitsLeft;
            int index = taken == 0 ? 0 : hitsLeft > 1 ? 1 : 2;
            sprite.sprite = frames[Mathf.Min(index, frames.Length - 1)];
        }
        float k = (Time.time - plantedAt) / dropSeconds;
        if (!landed && k >= 1f) Land();
        Vector3 at = rest;
        if (!landed) at.y += dropHeight * (1f - k * k);                  // driven down, gathering speed
        else
        {
            float since = Time.time - plantedAt - dropSeconds;
            if (since < .08f) at.y -= Px;                                  // sinks a pixel into the dirt, then settles
            if (Time.time < shakeUntil) at.x += Mathf.FloorToInt(Time.time / .03f) % 2 == 0 ? Px : -Px;   // jolt
        }
        transform.position = MonsterPixelLine.Snap(at);
    }

    private void Land()
    {
        landed = true;
        shakeUntil = Time.time + .2f;
        MonsterRifleTactics.PlayAt(plantSound, 1f, rest);
        SpawnDust();
        SpawnShock();
    }

    // The blow on the ground: two lines of dirt race out low along the ground from the foot, a ring of dust rolls out
    // on both sides and a few clods fly high. Ground colours, pixel by pixel.
    private void SpawnShock()
    {
        for (int side = -1; side <= 1; side += 2)
            for (int row = 0; row < 2; row++)
            {
                var line = Piece("Plant Shock", DustColours[row], rest + new Vector3(side * solid.size.x * .5f, row * Px, 0f), Px, Px);
                line.gameObject.AddComponent<ShockLine>().Launch(side, row == 0 ? 2.4f : 1.6f, row == 0 ? .22f : .18f);
            }
        for (int i = 0; i < 6; i++)
        {
            float side = i % 2 == 0 ? -1f : 1f;
            var at = rest + new Vector3(side * UnityEngine.Random.Range(.1f, .4f), .05f, 0f);
            var clod = Piece("Plant Clod", DustColours[2], at, Px * 2f, Px * 2f);
            clod.gameObject.AddComponent<CoverChip>().Launch(new Vector2(side * UnityEngine.Random.Range(1f, 2.5f), UnityEngine.Random.Range(5f, 8f)), .6f);
        }
    }

    // A streak of dirt that grows outward along the ground and fades.
    private sealed class ShockLine : MonoBehaviour
    {
        private float side, reach, life, age;
        private Vector3 start;
        private SpriteRenderer sprite;
        public void Launch(float direction, float distance, float seconds)
        {
            side = direction; reach = distance; life = seconds; start = transform.position; sprite = GetComponent<SpriteRenderer>();
        }
        private void Update()
        {
            age += Time.deltaTime;
            float k = Mathf.Clamp01(age / life);
            float length = Mathf.Max(Px, Mathf.Round(reach * (1f - (1f - k) * (1f - k)) * MonsterPixelLine.PixelsPerUnit) * Px);
            transform.localScale = new Vector3(length, Px, 1f);
            transform.position = MonsterPixelLine.Snap(start + new Vector3(side * length * .5f, 0f, 0f));
            if (sprite != null) { var c = sprite.color; c.a = 1f - k * k; sprite.color = c; }
            if (age >= life) Destroy(gameObject);
        }
    }

    // PlayerMeleeAttack: one call per swing that reaches the hit area.
    public void ReceiveMeleeDamage(int damage)
    {
        if (broken || !landed || damage <= 0 || Time.time - lastHitAt < .08f) return;
        lastHitAt = Time.time;
        hitsLeft--;
        shakeUntil = Time.time + .12f;
        if (hitsLeft > 0) { MonsterRifleTactics.PlayAt(hitSound, .85f, Centre); SpawnChips(4, false); return; }
        Break(true);
    }

    /// <summary>Falls apart without the stagger (볼트 died).</summary>
    public void Collapse() { if (!broken) Break(false); }

    private Vector2 Centre => (Vector2)rest + new Vector2(0f, solid != null ? solid.size.y * .5f : 1f);

    private void Break(bool notify)
    {
        broken = true;
        brokenAt = Time.time;
        brokenFrame = Time.frameCount;
        solid.enabled = false;
        hitArea.enabled = false;
        sprite.enabled = false;
        transform.position = rest;
        MonsterRifleTactics.PlayAt(breakSound, .95f, Centre);
        SpawnChips(18, true);
        if (notify) onBroken?.Invoke();
        onBroken = null;
    }

    private SpriteRenderer Piece(string name, Color colour, Vector3 at, float w, float h)
    {
        var piece = new GameObject(name);
        piece.transform.SetParent(transform, false);
        piece.transform.position = at;
        piece.transform.localScale = new Vector3(w, h, 1f);
        var renderer = piece.AddComponent<SpriteRenderer>();
        renderer.sprite = MonsterPixelLine.Pixel;
        renderer.color = colour;
        renderer.sharedMaterial = sprite.sharedMaterial;
        renderer.sortingLayerID = sprite.sortingLayerID;
        renderer.sortingOrder = sprite.sortingOrder + 1;
        return renderer;
    }

    // Dirt thrown out low to both sides where the log went in.
    private void SpawnDust()
    {
        float half = solid.size.x * .5f;
        for (int i = 0; i < 22; i++)
        {
            float side = i % 2 == 0 ? -1f : 1f;
            var at = rest + new Vector3(side * (half + UnityEngine.Random.Range(0f, .25f)), UnityEngine.Random.Range(0f, .2f), 0f);
            var piece = Piece("Plant Dust", DustColours[i % DustColours.Length], at, Px * UnityEngine.Random.Range(1, 4), Px * UnityEngine.Random.Range(1, 3));
            // Most of it rolls out low and fast along the ground; some is thrown up.
            var velocity = i < 14 ? new Vector2(side * UnityEngine.Random.Range(3f, 7f), UnityEngine.Random.Range(.8f, 2.5f))
                : new Vector2(side * UnityEngine.Random.Range(1f, 3f), UnityEngine.Random.Range(3f, 6f));
            piece.gameObject.AddComponent<CoverChip>().Launch(velocity, UnityEngine.Random.Range(.35f, .6f));
        }
    }

    // Splinters: plain pixels in the log's own colours, thrown up and outward, falling under gravity.
    private void SpawnChips(int count, bool whole)
    {
        float width = solid.size.x, height = solid.size.y;
        for (int i = 0; i < count; i++)
        {
            var at = rest + new Vector3(UnityEngine.Random.Range(-width * .5f, width * .5f),
                whole ? UnityEngine.Random.Range(.1f, height) : UnityEngine.Random.Range(height * .4f, height), 0f);
            var piece = Piece("Cover Splinter", DebrisColours[UnityEngine.Random.Range(0, whole ? DebrisColours.Length : 3)], at,
                Px * UnityEngine.Random.Range(1, whole ? 4 : 2), Px * UnityEngine.Random.Range(1, 3));
            float angle = UnityEngine.Random.Range(25f, 155f) * Mathf.Deg2Rad;
            var velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * UnityEngine.Random.Range(2f, whole ? 7f : 4f);
            if (whole) debris.Add((piece.transform, velocity, UnityEngine.Random.Range(-540f, 540f)));
            else piece.gameObject.AddComponent<CoverChip>().Launch(velocity, .5f);
        }
    }

    // A chip or a puff of dirt: flies, falls, disappears.
    private sealed class CoverChip : MonoBehaviour
    {
        private Vector2 velocity;
        private float age, life;
        public void Launch(Vector2 v, float seconds) { velocity = v; life = seconds; }
        private void Update()
        {
            age += Time.deltaTime;
            velocity += Vector2.down * (22f * Time.deltaTime);
            transform.position += (Vector3)(velocity * Time.deltaTime);
            if (age >= life) Destroy(gameObject);
        }
    }
}

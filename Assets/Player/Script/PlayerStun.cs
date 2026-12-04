using System.Collections;
using UnityEngine;

/// <summary>
/// A short stun on the player: first pushed away (with a small hop), then dazed in place. Controls are held through
/// PlayerControlLock for the whole time (movement, jump, attack, skills) and three stars circle above the head.
/// Used by 볼트's shield shove (MonsterRifleTactics). Added to the player on first use; nothing is saved.
/// </summary>
[DisallowMultipleComponent]
public sealed class PlayerStun : MonoBehaviour
{
    private const float PixelsPerUnit = 11f;
    private const int Stars = 3;
    private const float OrbitX = .42f, OrbitY = .12f, AboveHead = .3f;
    private const float TurnsPerSecond = 1.3f;

    private static Sprite starSprite;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => starSprite = null;

    private PlayerControlLock controlLock;
    private PlayerHealth health;
    private Rigidbody2D body;
    private SpriteRenderer playerSprite;
    private Coroutine running;
    private bool lockHeld;
    private Transform starRoot;
    private SpriteRenderer[] starRenderers;

    public bool IsStunned { get; private set; }
    /// <summary>Time.time when the player can move again.</summary>
    public float StunEndsAt { get; private set; }

    /// <summary>
    /// Pushes the player at pushVelocityX (plus an upward hop) for pushSeconds, then keeps him dazed for stunSeconds.
    /// A new stun while one is running replaces it. Returns null for a dead or missing player.
    /// </summary>
    public static PlayerStun Apply(PlayerHealth player, float pushVelocityX, float hopVelocity, float pushSeconds, float stunSeconds)
    {
        if (player == null || player.IsDead) return null;
        var stun = player.GetComponent<PlayerStun>();
        if (stun == null) stun = player.gameObject.AddComponent<PlayerStun>();
        stun.Begin(pushVelocityX, hopVelocity, Mathf.Max(0f, pushSeconds), Mathf.Max(0f, stunSeconds));
        return stun;
    }

    private void Awake()
    {
        controlLock = GetComponent<PlayerControlLock>();
        health = GetComponent<PlayerHealth>();
        body = GetComponent<Rigidbody2D>();
        playerSprite = GetComponent<SpriteRenderer>();
    }

    private void Begin(float pushVelocityX, float hopVelocity, float pushSeconds, float stunSeconds)
    {
        if (running != null) StopCoroutine(running);
        if (!lockHeld && controlLock != null) { controlLock.Acquire(); lockHeld = true; }
        IsStunned = true;
        StunEndsAt = Time.time + pushSeconds + stunSeconds;
        ShowStars(true);
        running = StartCoroutine(Run(pushVelocityX, hopVelocity, pushSeconds));
    }

    private IEnumerator Run(float pushVelocityX, float hopVelocity, float pushSeconds)
    {
        // The lock (Acquire) zeroes the velocity, so the push is set after it and kept up every physics step:
        // PlayerMovement2D is disabled by the lock and does not fight it.
        if (body != null) body.linearVelocity = new Vector2(pushVelocityX, hopVelocity);
        float pushEnd = Time.time + pushSeconds;
        while (Time.time < pushEnd && !Dead)
        {
            yield return new WaitForFixedUpdate();
            if (body != null) body.linearVelocity = new Vector2(pushVelocityX, body.linearVelocity.y);
        }
        if (body != null) body.linearVelocity = new Vector2(0f, body.linearVelocity.y);
        while (Time.time < StunEndsAt && !Dead) yield return null;
        running = null;
        End();
    }

    private bool Dead => health != null && health.IsDead;

    private void End()
    {
        IsStunned = false;
        ShowStars(false);
        if (lockHeld) { lockHeld = false; controlLock?.Release(); }
    }

    private void OnDisable()
    {
        if (running != null) { StopCoroutine(running); running = null; }
        End();
    }

    private void OnDestroy()
    {
        if (starRoot != null) Destroy(starRoot.gameObject);
    }

    // ------------------------------------------------------------------ stars

    private void ShowStars(bool show)
    {
        if (show && starRoot == null) BuildStars();
        if (starRoot != null) starRoot.gameObject.SetActive(show);
        if (show) LateUpdate();
    }

    private void BuildStars()
    {
        // Not a child of the player: the player's scale / flip must not bend the orbit.
        starRoot = new GameObject("Stun Stars").transform;
        starRenderers = new SpriteRenderer[Stars];
        for (int i = 0; i < Stars; i++)
        {
            var star = new GameObject("Star " + i).AddComponent<SpriteRenderer>();
            star.transform.SetParent(starRoot, false);
            star.sprite = StarSprite();
            if (MonsterPixelLine.Unlit != null) star.sharedMaterial = MonsterPixelLine.Unlit; // readable in the dark forest
            starRenderers[i] = star;
        }
    }

    private void LateUpdate()
    {
        if (starRoot == null || !starRoot.gameObject.activeSelf) return;
        Vector2 head = HeadTop();
        float angle = Time.time * TurnsPerSecond * Mathf.PI * 2f;
        int layer = playerSprite != null ? playerSprite.sortingLayerID : 0;
        int order = playerSprite != null ? playerSprite.sortingOrder : 0;
        for (int i = 0; i < Stars; i++)
        {
            float a = angle + i * Mathf.PI * 2f / Stars;
            var star = starRenderers[i];
            // Pixel-snapped so the stars stay crisp like the rest of the pixel art.
            Vector2 at = head + new Vector2(Mathf.Cos(a) * OrbitX, AboveHead + Mathf.Sin(a) * OrbitY);
            star.transform.position = new Vector3(Mathf.Round(at.x * PixelsPerUnit) / PixelsPerUnit, Mathf.Round(at.y * PixelsPerUnit) / PixelsPerUnit, 0f);
            star.sortingLayerID = layer;
            star.sortingOrder = order + (Mathf.Sin(a) < 0f ? 30 : -1); // the near half of the orbit passes in front of the head
            star.color = new Color(1f, 1f, 1f, Mathf.Sin(a) < 0f ? 1f : .7f);
        }
    }

    private Vector2 HeadTop()
    {
        foreach (var c in GetComponents<Collider2D>())
            if (c.enabled && !c.isTrigger) return new Vector2(c.bounds.center.x, c.bounds.max.y);
        return playerSprite != null ? new Vector2(playerSprite.bounds.center.x, playerSprite.bounds.max.y) : (Vector2)transform.position;
    }

    private static Sprite StarSprite()
    {
        if (starSprite != null) return starSprite;
        Color32 o = new(70, 48, 10, 255), y = new(246, 206, 72, 255), w = new(255, 246, 200, 255), t = new(0, 0, 0, 0);
        var pixels = new[,]
        {
            { t, t, o, t, t },
            { t, o, y, o, t },
            { o, y, w, y, o },
            { t, o, y, o, t },
            { t, t, o, t, t },
        };
        int h = pixels.GetLength(0), wd = pixels.GetLength(1);
        var texture = new Texture2D(wd, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = "Stun Star" };
        for (int row = 0; row < h; row++)
            for (int x = 0; x < wd; x++)
                texture.SetPixel(x, h - 1 - row, pixels[row, x]);
        texture.Apply();
        starSprite = Sprite.Create(texture, new Rect(0, 0, wd, h), new Vector2(.5f, .5f), PixelsPerUnit);
        starSprite.name = "Stun Star";
        return starSprite;
    }
}

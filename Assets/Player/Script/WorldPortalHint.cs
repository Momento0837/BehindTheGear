using UnityEngine;

/// <summary>Map-anchored W prompt with distance fading and the former overlay's projected size.</summary>
[DefaultExecutionOrder(1100)]
[RequireComponent(typeof(SpriteRenderer), typeof(PortalTutorialVisual))]
public sealed class WorldPortalHint : MonoBehaviour
{
    [SerializeField, Min(0f)] private float fullyVisibleDistance = .5f;
    [SerializeField, Min(0f)] private float hiddenDistance = 3f;
    [SerializeField, Min(.01f)] private float fadeSeconds = .25f;
    private ScenePortal2D portal;
    private PlayerMovement2D player;
    private Collider2D area;
    private PortalTutorialVisual frames;
    private SpriteRenderer visual, backdrop;
    private static Sprite backgroundSprite;
    private Vector3 lastAnchor = Vector3.positiveInfinity;
    private bool heightResolved;
    private float fixedY, alpha, hiddenUntil;
    public float Alpha => alpha;
    public SpriteRenderer Visual => visual;
    public float ReferenceWidth => frames.DisplayWidth * ControlTutorialUI.DisplaySizeMultiplier;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSprite()
    {
        if (backgroundSprite != null) Destroy(backgroundSprite);
        backgroundSprite = null;
    }

    private void Awake()
    {
        visual = GetComponent<SpriteRenderer>();
        frames = GetComponent<PortalTutorialVisual>();
        visual.color = Color.clear;
        visual.sortingLayerName = "ForeGround";
        visual.sortingOrder = 100;
        if (backgroundSprite == null)
            backgroundSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), new Vector2(.5f, .5f), 1f);
        var background = new GameObject("Hint Background", typeof(SpriteRenderer));
        background.transform.SetParent(transform, false);
        backdrop = background.GetComponent<SpriteRenderer>();
        backdrop.sprite = backgroundSprite;
        backdrop.sharedMaterial = visual.sharedMaterial;
        backdrop.sortingLayerID = visual.sortingLayerID;
        backdrop.sortingOrder = visual.sortingOrder - 1;
        backdrop.color = Color.clear;
    }

    public void Bind(ScenePortal2D owner, PlayerMovement2D actor)
    {
        portal = owner;
        player = actor;
        area = owner.GetComponent<Collider2D>();
        heightResolved = false;
    }

    public void HideForTravel() => hiddenUntil = Time.unscaledTime + fadeSeconds;

    private void LateUpdate()
    {
        if (portal == null || player == null || area == null || !portal.CanShowWorldHint) { HideImmediately(); return; }
        var bounds = area.bounds;
        if (!heightResolved || lastAnchor != bounds.center)
        {
            lastAnchor = bounds.center;
            heightResolved = WorldInteractionHint.TryResolveHeight(bounds, player, out fixedY);
        }
        var anchor = new Vector3(bounds.center.x, fixedY, portal.transform.position.z);
        var camera = Camera.main;
        if (camera == null) { HideImmediately(); return; }
        Vector3 screen = camera.WorldToScreenPoint(anchor);
        if (screen.z <= 0f) { HideImmediately(); return; }

        float distance = Mathf.Abs(player.transform.position.x - Mathf.Clamp(player.transform.position.x, bounds.min.x, bounds.max.x));
        bool available = portal.CanShowWorldHint && player.enabled
            && !(player.GetComponent<PlayerControlLock>()?.IsLocked ?? false)
            && !SceneFadeTransition.IsRunning && !DeathFadeTransition.IsRunning && !CutsceneVideoSequence.IsAnyVisible
            && Time.unscaledTime >= hiddenUntil;
        float target = available ? 1f - Mathf.SmoothStep(0f, 1f,
            Mathf.InverseLerp(fullyVisibleDistance, Mathf.Max(fullyVisibleDistance + .01f, hiddenDistance), distance)) : 0f;
        alpha = Mathf.MoveTowards(alpha, target, Time.unscaledDeltaTime / Mathf.Max(.01f, fadeSeconds));
        visual.sprite = frames.Frame(Time.unscaledTime);
        var sprite = visual.sprite;
        if (sprite == null) { HideImmediately(); return; }

        // CanvasScaler.Expand used the smaller screen/reference ratio. Inverse projection
        // also supports Forest's perspective camera, zoom and a scaled portal parent.
        float screenScale = Mathf.Min(Screen.width / 1920f, Screen.height / 1080f);
        float pixelsWide = ReferenceWidth * screenScale;
        Vector2 size = frames.Size;
        float pixelsHigh = pixelsWide * size.y / Mathf.Max(1f, size.x);
        Vector3 screenOrigin = camera.ScreenToWorldPoint(screen);
        float worldWidth = (camera.ScreenToWorldPoint(screen + Vector3.right * pixelsWide) - screenOrigin).magnitude;
        float worldHeight = (camera.ScreenToWorldPoint(screen + Vector3.up * pixelsHigh) - screenOrigin).magnitude;
        float scaleX = worldWidth / Mathf.Max(.001f, sprite.bounds.size.x);
        float scaleY = worldHeight / Mathf.Max(.001f, sprite.bounds.size.y);
        transform.rotation = Quaternion.identity;
        Vector3 parentScale = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
        transform.localScale = new Vector3(scaleX / NonZero(parentScale.x), scaleY / NonZero(parentScale.y), 1f / NonZero(parentScale.z));
        transform.position = anchor - new Vector3(sprite.bounds.center.x * scaleX, sprite.bounds.center.y * scaleY, 0f);
        backdrop.transform.localPosition = sprite.bounds.center;
        backdrop.transform.localScale = new Vector3(sprite.bounds.size.x, sprite.bounds.size.y, 1f);
        visual.enabled = backdrop.enabled = alpha > .001f;
        visual.color = new Color(1f, 1f, 1f, alpha);
        backdrop.color = new Color(0f, 0f, 0f, .2f * alpha);
    }

    private static float NonZero(float value) => Mathf.Abs(value) >= .001f ? value : value < 0f ? -.001f : .001f;
    private void HideImmediately()
    {
        alpha = 0f;
        if (visual != null) visual.enabled = false;
        if (backdrop != null) backdrop.enabled = false;
    }
    private void OnDisable() { HideImmediately(); heightResolved = false; hiddenUntil = 0f; }
}

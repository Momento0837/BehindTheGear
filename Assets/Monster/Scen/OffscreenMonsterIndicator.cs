using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Courtesy marker for an important monster (the gang lieutenant "볼트"): once it has noticed the player (engaged) and is
/// then outside the camera view, a pixel speech bubble with its face sits on that side's screen edge, its tail pointing
/// toward it. Not shown before the encounter has started.
/// Height follows the monster's screen height, kept away from the top and bottom HUD. Hidden during dialogue and
/// cutscenes, and fades out as soon as the monster comes into view. Never takes clicks.
/// Sprite: Resources/Monsters/GangLieutenantFx/GangLieutenant_Indicator (Tools/GangLieutenantArt/lieutenant_fx.py).
/// </summary>
[RequireComponent(typeof(MonsterFollowController))]
public sealed class OffscreenMonsterIndicator : MonoBehaviour
{
    private const string SpritePath = "Monsters/GangLieutenantFx/GangLieutenant_Indicator";
    private const float ReferencePixel = 4f;      // one sprite pixel = 4 screen px at 1080p (whole numbers only)
    private const float EdgeMargin = 14f;         // from the screen edge at 1080p
    private const float FadeSeconds = .25f;

    private MonsterFollowController monster;
    private MonsterRifleTactics tactics;
    private SpriteRenderer body;
    private Canvas canvas;
    private Image bubble;
    private float shown;
    private bool appeared;   // he has been on screen at least once (the player has seen him show up)

    private void Awake()
    {
        monster = GetComponent<MonsterFollowController>();
        tactics = GetComponent<MonsterRifleTactics>();
        body = GetComponent<SpriteRenderer>();
    }

    private void OnDestroy()
    {
        if (canvas != null) Destroy(canvas.gameObject);
    }

    private void OnDisable()
    {
        shown = 0f;
        if (bubble != null) bubble.enabled = false;
    }

    private void LateUpdate()
    {
        Camera camera = Camera.main;
        // Only after he has shown up on screen and is hunting the player (engaged), then wandered off screen -
        // never from the start, even though he may notice the player (and snipe) before he is ever on screen.
        if (tactics == null) tactics = GetComponent<MonsterRifleTactics>();
        bool inView = camera != null && InView(camera);
        if (inView && monster != null && monster.enabled) appeared = true;
        bool want = camera != null && monster != null && monster.enabled && monster.CurrentHealth > 0 && appeared
            && (tactics == null || tactics.IsEngaged)
            && !DialoguePresentation.IsActive && !CutsceneVideoSequence.IsAnyVisible && !SceneFadeTransition.IsRunning
            && Time.timeScale > 0f && !inView;
        shown = Mathf.MoveTowards(shown, want ? 1f : 0f, Time.unscaledDeltaTime / FadeSeconds);
        if (shown <= 0f) { if (bubble != null) bubble.enabled = false; return; }
        if (bubble == null && !Build()) return;

        // Which edge, and how high: follow the monster's screen height, clamped clear of the HUD.
        Vector3 screen = camera.WorldToScreenPoint(Centre());
        bool right = screen.z < 0f ? screen.x < Screen.width * .5f : screen.x >= Screen.width * .5f;
        float scale = Mathf.Max(1f, Mathf.Round(Screen.height / 1080f * ReferencePixel));
        float size = 28f * scale;
        float bob = Mathf.Round(Mathf.Sin(Time.unscaledTime * 3.2f) * 1.5f) * scale;   // nudges toward the edge, whole pixels
        float margin = EdgeMargin * Screen.height / 1080f;
        float x = right ? Screen.width - margin - size * .5f + bob : margin + size * .5f - bob;
        float y = Mathf.Clamp(screen.y, Screen.height * .22f, Screen.height * .78f);

        var rect = bubble.rectTransform;
        rect.sizeDelta = new Vector2(size, size);
        rect.position = new Vector3(Mathf.Round(x), Mathf.Round(y), 0f);
        rect.localScale = new Vector3(right ? 1f : -1f, 1f, 1f);        // the tail points at the monster's side
        bubble.color = new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 1f, shown));
        bubble.enabled = true;
    }

    private Vector3 Centre() => body != null && body.sprite != null ? body.bounds.center : transform.position;

    private bool InView(Camera camera)
    {
        if (body == null) return true;
        Bounds b = body.bounds;
        Vector3 min = camera.WorldToViewportPoint(b.min), max = camera.WorldToViewportPoint(b.max);
        return max.x > 0f && min.x < 1f && max.y > 0f && min.y < 1f;
    }

    private bool Build()
    {
        var sprite = Resources.Load<Sprite>(SpritePath);
        if (sprite == null)
        {
            var all = Resources.LoadAll<Sprite>(SpritePath);
            sprite = all.Length > 0 ? all[0] : null;
        }
        if (sprite == null) { enabled = false; Debug.LogWarning("[Indicator] Missing Resources/" + SpritePath, this); return false; }
        var root = new GameObject(name + " Offscreen Indicator", typeof(RectTransform), typeof(Canvas));
        canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30;    // over the world and the HUD, under dialogue / fades (those hide it anyway)
        var go = new GameObject("Bubble", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(root.transform, false);
        bubble = go.GetComponent<Image>();
        bubble.sprite = sprite;
        bubble.raycastTarget = false;
        bubble.enabled = false;
        return true;
    }
}

using UnityEngine;

/// <summary>Plays a short pixel sprite strip once at a fixed spot (unlit, never rotated or scaled), then removes itself.</summary>
public sealed class MonsterFxPlayer : MonoBehaviour
{
    private Sprite[] frames;
    private float frameTime, age;
    private SpriteRenderer spriteRenderer;

    public static MonsterFxPlayer Play(Sprite[] frames, Vector2 position, float frameTime, int sortingLayerId, int sortingOrder)
    {
        if (frames == null || frames.Length == 0) return null;
        var go = new GameObject("Lieutenant FX");
        go.transform.position = position;
        var fx = go.AddComponent<MonsterFxPlayer>();
        fx.frames = frames;
        fx.frameTime = Mathf.Max(.01f, frameTime);
        fx.spriteRenderer = go.AddComponent<SpriteRenderer>();
        if (MonsterPixelLine.Unlit != null) fx.spriteRenderer.sharedMaterial = MonsterPixelLine.Unlit;
        fx.spriteRenderer.sortingLayerID = sortingLayerId;
        fx.spriteRenderer.sortingOrder = sortingOrder;
        fx.spriteRenderer.sprite = frames[0];
        return fx;
    }

    private void Update()
    {
        age += Time.deltaTime;
        int index = Mathf.FloorToInt(age / frameTime);
        if (index >= frames.Length) { Destroy(gameObject); return; }
        spriteRenderer.sprite = frames[index];
    }
}

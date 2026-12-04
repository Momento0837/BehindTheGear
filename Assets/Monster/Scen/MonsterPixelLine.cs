using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A line drawn as whole pixels on the 11-px-per-unit grid (Bresenham), one tiny unlit sprite per pixel.
/// Used for the lieutenant's aim line / laser and the bullet tracer, so nothing is ever rotated or blurred.
/// Lives at the scene root (not under the monster) so the monster's flip and scale never touch it.
/// </summary>
public sealed class MonsterPixelLine
{
    public const float PixelsPerUnit = 11f;
    private static Sprite pixel;
    private static Material unlit;

    private readonly Transform root;
    private readonly List<SpriteRenderer> pool = new();
    private readonly List<Vector2Int> points = new();
    private int sortingLayerId;
    private int sortingOrder;
    private int used;

    public MonsterPixelLine(string name, int layerId, int order)
    {
        root = new GameObject(name).transform;
        sortingLayerId = layerId;
        sortingOrder = order;
    }

    public static Sprite Pixel
    {
        get
        {
            if (pixel == null)
                pixel = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 1f, 1f), new Vector2(.5f, .5f), 1f);
            return pixel;
        }
    }

    public static Material Unlit
    {
        get
        {
            if (unlit == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (shader != null) unlit = new Material(shader);
            }
            return unlit;
        }
    }

    public static Vector2Int ToPixel(Vector2 world) => new(Mathf.RoundToInt(world.x * PixelsPerUnit), Mathf.RoundToInt(world.y * PixelsPerUnit));
    public static Vector3 ToWorld(Vector2Int p) => new(p.x / PixelsPerUnit, p.y / PixelsPerUnit, 0f);
    public static Vector2 Snap(Vector2 world) => ToWorld(ToPixel(world));

    public void SetSorting(int layerId, int order) { sortingLayerId = layerId; sortingOrder = order; }

    /// <summary>
    /// Draws from -> to. colourAt(i) gives the colour of the i-th pixel from the start, or null for a gap.
    /// Pixels within stopRadius pixels of the end are left out (so a reticle there stays readable).
    /// </summary>
    public void Draw(Vector2 from, Vector2 to, Func<int, Color?> colourAt, float stopRadius = 0f)
    {
        Bresenham(ToPixel(from), ToPixel(to), points);
        Vector2Int end = ToPixel(to);
        used = 0;
        for (int i = 0; i < points.Count; i++)
        {
            Vector2Int p = points[i];
            if (stopRadius > 0f && (p - end).sqrMagnitude <= stopRadius * stopRadius) break;
            Color? colour = colourAt(i);
            if (colour == null) continue;
            var renderer = Get(used++);
            renderer.transform.position = ToWorld(p);
            renderer.color = colour.Value;
        }
        for (int i = used; i < pool.Count; i++) if (pool[i].enabled) pool[i].enabled = false;
    }

    public void Hide()
    {
        foreach (var renderer in pool) if (renderer != null) renderer.enabled = false;
        used = 0;
    }

    public void Dispose()
    {
        if (root != null) UnityEngine.Object.Destroy(root.gameObject);
    }

    private SpriteRenderer Get(int index)
    {
        while (pool.Count <= index)
        {
            var go = new GameObject("px");
            go.transform.SetParent(root, false);
            go.transform.localScale = new Vector3(1f / PixelsPerUnit, 1f / PixelsPerUnit, 1f);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = Pixel;
            if (Unlit != null) renderer.sharedMaterial = Unlit;
            pool.Add(renderer);
        }
        var r = pool[index];
        r.enabled = true;
        r.sortingLayerID = sortingLayerId;
        r.sortingOrder = sortingOrder;
        return r;
    }

    private static void Bresenham(Vector2Int a, Vector2Int b, List<Vector2Int> into)
    {
        into.Clear();
        int dx = Mathf.Abs(b.x - a.x), dy = -Mathf.Abs(b.y - a.y);
        int sx = a.x < b.x ? 1 : -1, sy = a.y < b.y ? 1 : -1, err = dx + dy;
        int guard = 4096;
        while (guard-- > 0)
        {
            into.Add(a);
            if (a == b) return;
            int e2 = 2 * err;
            if (e2 >= dy) { err += dy; a.x += sx; }
            if (e2 <= dx) { err += dx; a.y += sy; }
        }
    }
}

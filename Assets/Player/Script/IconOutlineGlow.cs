using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds two sprites that follow a UI icon's own silhouette (not its rectangle): a one-pixel outline just outside the
/// opaque pixels, and a soft glow that fades out over Pad pixels around them. Used by the HUD bag icon's gold emphasis
/// (InventoryOpeningHint). The icon texture does not need to be readable: it is copied through a render texture once
/// per sprite and cached.
/// </summary>
public static class IconOutlineGlow
{
    public const int Pad = 6; // art pixels of glow outside the silhouette
    private static readonly Dictionary<Sprite, (Sprite rim, Sprite glow)> cache = new();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetCache() => cache.Clear();

    public static bool TryGet(Sprite source, out Sprite rim, out Sprite glow)
    {
        rim = glow = null;
        if (source == null || source.texture == null) return false;
        if (cache.TryGetValue(source, out var built) && built.rim != null) { rim = built.rim; glow = built.glow; return true; }

        Rect area = source.textureRect;
        int w = Mathf.RoundToInt(area.width), h = Mathf.RoundToInt(area.height);
        if (w < 2 || h < 2 || w > 512 || h > 512) return false;
        var texture = source.texture;
        var buffer = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32);
        var previous = RenderTexture.active;
        Graphics.Blit(texture, buffer);
        RenderTexture.active = buffer;
        var copy = new Texture2D(w, h, TextureFormat.RGBA32, false);
        copy.ReadPixels(new Rect(area.x, area.y, w, h), 0, 0);
        copy.Apply();
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(buffer);
        Color32[] pixels = copy.GetPixels32();
        Object.Destroy(copy);

        int ow = w + Pad * 2, oh = h + Pad * 2;
        var solid = new bool[ow * oh];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                solid[(y + Pad) * ow + x + Pad] = pixels[y * w + x].a > 60;

        // Distance (in pixels, chamfer 1 / 1.4) from every transparent pixel to the silhouette.
        var distance = new float[ow * oh];
        for (int i = 0; i < distance.Length; i++) distance[i] = solid[i] ? 0f : float.MaxValue;
        for (int pass = 0; pass < 2; pass++)
            for (int k = 0; k < distance.Length; k++)
            {
                int i = pass == 0 ? k : distance.Length - 1 - k, x = i % ow, y = i / ow, step = pass == 0 ? -1 : 1;
                Relax(distance, ow, oh, i, x + step, y, 1f);
                Relax(distance, ow, oh, i, x, y + step, 1f);
                Relax(distance, ow, oh, i, x + step, y + step, 1.414f);
                Relax(distance, ow, oh, i, x - step, y + step, 1.414f);
            }

        var rimPixels = new Color32[ow * oh];
        var glowPixels = new Color32[ow * oh];
        for (int i = 0; i < distance.Length; i++)
        {
            float d = distance[i];
            if (d <= 0f || d > Pad) continue;
            if (d <= 1.01f) rimPixels[i] = new Color32(255, 255, 255, 255);
            float a = Mathf.Pow(Mathf.Clamp01(1f - (d - 1f) / Pad), 1.6f);
            glowPixels[i] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
        }
        rim = Make("Icon Outline", rimPixels, ow, oh, FilterMode.Point, source.pixelsPerUnit);
        glow = Make("Icon Outline Glow", glowPixels, ow, oh, FilterMode.Bilinear, source.pixelsPerUnit);
        cache[source] = (rim, glow);
        return true;
    }

    private static void Relax(float[] distance, int w, int h, int i, int x, int y, float cost)
    {
        if (x < 0 || y < 0 || x >= w || y >= h) return;
        float candidate = distance[y * w + x] + cost;
        if (candidate < distance[i]) distance[i] = candidate;
    }

    private static Sprite Make(string name, Color32[] pixels, int w, int h, FilterMode filter, float ppu)
    {
        var texture = new Texture2D(w, h, TextureFormat.RGBA32, false)
            { name = name, filterMode = filter, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        texture.SetPixels32(pixels);
        texture.Apply();
        var sprite = Sprite.Create(texture, new Rect(0, 0, w, h), Vector2.one * .5f, ppu);
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return sprite;
    }
}

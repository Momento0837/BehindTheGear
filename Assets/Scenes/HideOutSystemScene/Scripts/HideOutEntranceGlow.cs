using System.Collections.Generic;
using UnityEngine;

namespace BehindTheGear.HideOut
{
    /// <summary>
    /// Marks the base entrance (the 개구멍 in the neighbourhood wall) with a thin white line on the rim of the hole,
    /// instead of the blue placeholder icon on the entrance object. The rim is traced from the map art itself: the
    /// transparent gap behind the entrance in a map layer is flood-filled, and the wall pixels around it become a
    /// one-pixel unlit outline. The line "resonates": a low hum swells twice ("우우웅 우우웅"), then rests, and on each
    /// swell the line brightens in place. Sound and picture read the same envelope from
    /// the playing hum, so they stay on the beat. Nothing in the scene or the art is edited; if no hole is found
    /// behind the entrance (art replaced, map not shown yet) the blue icon simply stays.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HideOutEntranceGlow : MonoBehaviour
    {
        private const int HalfWidth = 64, Height = 90, Padding = 4; // search box in art pixels around the entrance
        // One bar: two swells and a rest.
        private const float SwellLength = .95f, SecondSwellAt = 1f, Cycle = 2.7f;
        private const float RestAlpha = .14f, PeakAlpha = .95f; // the thin line
        private const float HumVolume = .6f, HumFullDistance = 3f, HumSilentDistance = 15f;
        private const int HumRate = 44100;
        private static readonly Color GlowColor = Color.white;

        private SpriteRenderer glow;
        private Texture2D texture;
        private Sprite sprite;
        private Material material;
        private AudioSource hum;
        private AudioClip humClip;
        private float nextSearch;
        private int searches;

        private void Update()
        {
            if (glow == null)
            {
                if (Time.unscaledTime < nextSearch) return;
                // The map layers may be switched on after this object. Each try scans the scene's sprites, so after a
                // few misses it only looks again every few seconds.
                nextSearch = Time.unscaledTime + (++searches < 6 ? .5f : 4f);
                if (!TryBuild()) return;
                if (TryGetComponent(out SpriteRenderer icon)) icon.enabled = false; // the blue placeholder icon
            }

            // A source stops when its object is switched off (the entrance is hidden and shown by the scene).
            if (humClip == null) StartHum();
            else if (!hum.isPlaying && !AudioListener.pause) hum.Play();
            // The picture follows the hum that is actually playing; without audio it keeps the same beat on its own.
            float time = hum != null && hum.isPlaying ? hum.timeSamples / (float)HumRate : Time.time % Cycle;
            float local = time >= SecondSwellAt ? time - SecondSwellAt : time; // position inside the current swell
            float level = Swell(local);

            var color = GlowColor;
            color.a = Mathf.Lerp(RestAlpha, PeakAlpha, level);
            glow.color = color;

            if (hum != null) hum.volume = Time.timeScale <= 0f ? 0f : HumVolume * DistanceGain() * GameSettings.SfxVolume;
        }

        private void OnDestroy()
        {
            if (sprite != null) Destroy(sprite);
            if (texture != null) Destroy(texture);
            if (material != null) Destroy(material);
            if (humClip != null) Destroy(humClip);
        }

        // 0..1 loudness of one "우우웅": quick rise, longer fall, silent after SwellLength.
        private static float Swell(float seconds)
        {
            float s = seconds / SwellLength;
            if (s <= 0f || s >= 1f) return 0f;
            return s < .38f ? Mathf.SmoothStep(0f, 1f, s / .38f) : Mathf.SmoothStep(0f, 1f, (1f - s) / .62f);
        }

        // The hum is generated (there is no such sound asset): a low tone with two overtones and a slow wobble,
        // shaped by the same Swell envelope the line uses, looped once per bar.
        private void StartHum()
        {
            int samples = Mathf.RoundToInt(Cycle * HumRate);
            var data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)HumRate, local = t >= SecondSwellAt ? t - SecondSwellAt : t;
                float wobble = 1f + .18f * Mathf.Sin(2f * Mathf.PI * 6.5f * t);
                float tone = .62f * Mathf.Sin(2f * Mathf.PI * 110f * t) + .26f * Mathf.Sin(2f * Mathf.PI * 220f * t)
                    + .12f * Mathf.Sin(2f * Mathf.PI * 331f * t);
                data[i] = tone * wobble * Swell(local) * .8f;
            }
            humClip = AudioClip.Create("HideOut Entrance Hum", samples, 1, HumRate, false);
            // Like the other generated clips (GameSoundService): without this the clip is unloaded with unused assets.
            humClip.hideFlags = HideFlags.HideAndDontSave;
            humClip.SetData(data, 0);
            if (hum == null) hum = gameObject.AddComponent<AudioSource>();
            hum.clip = humClip;
            hum.loop = true;
            hum.playOnAwake = false;
            hum.spatialBlend = 0f; // distance is handled in DistanceGain (2D game, listener sits on the camera)
            hum.volume = 0f;
            hum.Play();
        }

        // Only heard near the hole: full within HumFullDistance of the player, gone at HumSilentDistance.
        private float DistanceGain()
        {
            var player = PlayerTargetRegistry.Current;
            Vector2 listener = player != null ? player.transform.position
                : Camera.main != null ? Camera.main.transform.position : transform.position;
            float distance = Vector2.Distance(listener, transform.position);
            return Mathf.Clamp01(1f - Mathf.InverseLerp(HumFullDistance, HumSilentDistance, distance));
        }

        private bool TryBuild()
        {
            Vector3 position = transform.position;
            // The rim stops at the floor: below it the hole is covered by the ground.
            var ground = Physics2D.Raycast(position, Vector2.down, 6f, LayerMask.GetMask("Ground"));
            float floorY = ground.collider != null ? ground.point.y : position.y - 1.55f;
            foreach (var layer in FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None))
            {
                if (layer.sprite == null || !layer.enabled || layer.transform.IsChildOf(transform)) continue;
                Bounds bounds = layer.bounds;
                if (bounds.size.x < 10f || position.x < bounds.min.x || position.x > bounds.max.x
                    || position.y < bounds.min.y || position.y > bounds.max.y) continue; // large map layers behind the entrance
                if (TryTrace(layer, position, floorY)) return true;
            }
            return false;
        }

        private bool TryTrace(SpriteRenderer layer, Vector3 position, float floorY)
        {
            Sprite art = layer.sprite;
            float ppu = art.pixelsPerUnit;
            Vector3 local = layer.transform.InverseTransformPoint(position);
            Vector3 localFloor = layer.transform.InverseTransformPoint(new Vector3(position.x, floorY, position.z));
            Rect rect = art.textureRect;
            int centerX = Mathf.RoundToInt(rect.x + local.x * ppu + art.pivot.x), centerY = Mathf.RoundToInt(rect.y + local.y * ppu + art.pivot.y);
            int x0 = Mathf.Max((int)rect.xMin, centerX - HalfWidth), x1 = Mathf.Min((int)rect.xMax, centerX + HalfWidth);
            int y0 = Mathf.Max((int)rect.yMin, Mathf.CeilToInt(rect.y + localFloor.y * ppu + art.pivot.y));
            int y1 = Mathf.Min((int)rect.yMax, y0 + Height);
            int width = x1 - x0, height = y1 - y0;
            if (width < 8 || height < 8 || centerX < x0 || centerX >= x1 || centerY < y0 || centerY >= y1) return false;

            // Map textures are not readable: copy through a render texture and read only the search box.
            var source = art.texture;
            var buffer = RenderTexture.GetTemporary(source.width, source.height, 0, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            Graphics.Blit(source, buffer);
            RenderTexture.active = buffer;
            var copy = new Texture2D(width, height, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(x0, y0, width, height), 0, 0);
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(buffer);
            Color32[] pixels = copy.GetPixels32();
            Destroy(copy);

            bool Solid(int x, int y) => pixels[y * width + x].a > 25;
            int startX = centerX - x0, startY = centerY - y0;
            if (Solid(startX, startY)) return false; // this layer has no gap behind the entrance

            // The gap the entrance stands in. A real hole is closed above and at the sides of the search box.
            var hole = new bool[width * height];
            var open = new Stack<int>();
            hole[startY * width + startX] = true; open.Push(startY * width + startX);
            while (open.Count > 0)
            {
                int index = open.Pop(), x = index % width, y = index / width;
                if (x == 0 || x == width - 1 || y == height - 1) return false;
                for (int side = 0; side < 4; side++)
                {
                    int nx = x + (side == 0 ? 1 : side == 1 ? -1 : 0), ny = y + (side == 2 ? 1 : side == 3 ? -1 : 0);
                    if (ny < 0 || hole[ny * width + nx] || Solid(nx, ny)) continue;
                    hole[ny * width + nx] = true; open.Push(ny * width + nx);
                }
            }

            // Rim: wall pixels whose side touches the hole, so the outline is one art pixel thin (no diagonal steps).
            int outWidth = width + Padding * 2, outHeight = height + Padding * 2, count = 0, minX = width, maxX = 0;
            var output = new Color32[outWidth * outHeight]; // transparent
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    if (!Solid(x, y)) continue;
                    bool touches = (x + 1 < width && hole[y * width + x + 1]) || (x > 0 && hole[y * width + x - 1])
                        || (y + 1 < height && hole[(y + 1) * width + x]) || (y > 0 && hole[(y - 1) * width + x]);
                    if (!touches) continue;
                    output[(y + Padding) * outWidth + x + Padding] = new Color32(255, 255, 255, 255);
                    count++; minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x);
                }
            if (count < 8) return false;

            texture = new Texture2D(outWidth, outHeight, TextureFormat.RGBA32, false)
                { name = "HideOut Entrance Rim", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            texture.SetPixels32(output);
            texture.Apply();
            // Pivot at the middle of the hole on the floor line.
            float pivotX = Padding + (minX + maxX + 1) * .5f, pivotY = Padding;
            sprite = Sprite.Create(texture, new Rect(0, 0, outWidth, outHeight),
                new Vector2(pivotX / outWidth, pivotY / outHeight), ppu);

            // Laid exactly over the art: same plane, rotation and scale as the layer it was traced from.
            Vector3 origin = layer.transform.TransformPoint(new Vector3(
                (x0 - Padding + pivotX - rect.x - art.pivot.x) / ppu, (y0 - Padding + pivotY - rect.y - art.pivot.y) / ppu, 0f));
            Vector3 wall = layer.transform.lossyScale, own = transform.lossyScale;
            var scale = new Vector3(wall.x / Mathf.Max(.0001f, own.x), wall.y / Mathf.Max(.0001f, own.y), 1f);
            // Unlit, so the rim reads as its own light in the dark street (same shader the monster health bar uses).
            Shader unlit = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            if (unlit != null) material = new Material(unlit);

            SpriteRenderer Layer(string label, int order)
            {
                var host = new GameObject(label, typeof(SpriteRenderer));
                host.transform.SetParent(transform, false);
                host.transform.SetPositionAndRotation(origin, layer.transform.rotation);
                host.transform.localScale = scale;
                var renderer = host.GetComponent<SpriteRenderer>();
                renderer.sprite = sprite;
                renderer.sortingLayerID = layer.sortingLayerID;
                renderer.sortingOrder = layer.sortingOrder + order;
                if (material != null) renderer.sharedMaterial = material;
                return renderer;
            }
            glow = Layer("Entrance Rim Glow", 2);
            return true;
        }
    }
}

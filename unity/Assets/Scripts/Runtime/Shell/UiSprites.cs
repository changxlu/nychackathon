using System.Collections.Generic;
using UnityEngine;

namespace SurgSim.Shell
{
    /// <summary>
    /// Procedural sprites for the glass look (spec section 2), made once per shape and cached. All are white
    /// with an antialiased alpha edge, so an Image's colour tints them. 9-slice borders are in sprite pixels at
    /// 100 pixels per unit, which is 1:1 with the canvas reference pixels (CanvasScaler.referencePixelsPerUnit 100).
    /// Use them with Image.type = Sliced (UiKit does).
    /// </summary>
    public static class UiSprites
    {
        public const int MaxRadius = 128;
        const float Ppu = 100f;

        static readonly Dictionary<int, Sprite> rounded = new Dictionary<int, Sprite>();
        static readonly Dictionary<int, Sprite> outlines = new Dictionary<int, Sprite>();
        static readonly Dictionary<int, Sprite> sheens = new Dictionary<int, Sprite>();
        static Sprite white;
        static Sprite shadow;

        /// <summary>A 4x4 white square (Image.type Simple), for lines, scrims and radius-0 fills.</summary>
        public static Sprite White()
        {
            if (white != null) return white;
            var tex = NewTexture(4, 4, "UiWhite");
            var px = new Color32[16];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 255);
            tex.SetPixels32(px);
            tex.Apply(false, true);
            white = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), Ppu, 0, SpriteMeshType.FullRect);
            white.name = "UiWhite";
            return white;
        }

        /// <summary>Filled rounded rect, 9-slice border = radius. At least 64x64. Radius 0 gives White().</summary>
        public static Sprite Rounded(int radius)
        {
            radius = Mathf.Clamp(radius, 0, MaxRadius);
            if (radius == 0) return White();
            Sprite s;
            if (rounded.TryGetValue(radius, out s) && s != null) return s;
            int size = Mathf.Max(64, 2 * radius + 2);
            var tex = NewTexture(size, size, "UiRounded" + radius);
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = RoundedBoxDistance(x + 0.5f - size * 0.5f, y + 0.5f - size * 0.5f, size * 0.5f, size * 0.5f, radius);
                    px[y * size + x] = new Color32(255, 255, 255, ToByte(Coverage(d)));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            s = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), Ppu, 0, SpriteMeshType.FullRect,
                new Vector4(radius, radius, radius, radius));
            s.name = tex.name;
            rounded[radius] = s;
            return s;
        }

        /// <summary>Outline-only rounded rect: a stroke of the given width just inside the edge. Border = max(radius, width).</summary>
        public static Sprite Outline(int radius, int width)
        {
            radius = Mathf.Clamp(radius, 0, MaxRadius);
            width = Mathf.Clamp(width, 1, 16);
            int key = radius * 32 + width;
            Sprite s;
            if (outlines.TryGetValue(key, out s) && s != null) return s;
            int border = Mathf.Max(radius, width);
            int size = Mathf.Max(64, 2 * border + 2);
            var tex = NewTexture(size, size, "UiOutline" + radius + "_" + width);
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = RoundedBoxDistance(x + 0.5f - size * 0.5f, y + 0.5f - size * 0.5f, size * 0.5f, size * 0.5f, radius);
                    float a = Coverage(d) - Coverage(d + width);
                    px[y * size + x] = new Color32(255, 255, 255, ToByte(a));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            s = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), Ppu, 0, SpriteMeshType.FullRect,
                new Vector4(border, border, border, border));
            s.name = tex.name;
            outlines[key] = s;
            return s;
        }

        /// <summary>
        /// Soft drop shadow: 128x128, a radius-16 core inset 32 px with a 32 px falloff. 9-slice border 48.
        /// UiKit draws it 24 px larger than the element on each side, offset (0, -8), black at alpha 0.35.
        /// </summary>
        public static Sprite Shadow()
        {
            if (shadow != null) return shadow;
            const int size = 128, falloff = 32, coreRadius = 16;
            var tex = NewTexture(size, size, "UiShadow");
            var px = new Color32[size * size];
            float half = size * 0.5f - falloff;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = RoundedBoxDistance(x + 0.5f - size * 0.5f, y + 0.5f - size * 0.5f, half, half, coreRadius);
                    float t = Mathf.Clamp01(d / falloff);
                    float a = 1f - t * t * (3f - 2f * t); // smoothstep falloff
                    px[y * size + x] = new Color32(255, 255, 255, ToByte(a * a));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            int border = falloff + coreRadius;
            shadow = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), Ppu, 0, SpriteMeshType.FullRect,
                new Vector4(border, border, border, border));
            shadow.name = "UiShadow";
            return shadow;
        }

        /// <summary>
        /// Top sheen for a glass element of the given radius: rounded top corners, full alpha across the top
        /// border, then a vertical fade to 0 at the bottom. Sliced, it is stretched over the top 45% of the
        /// element; the stretched centre keeps the fade. Tint white at alpha 0.07.
        /// </summary>
        public static Sprite Sheen(int radius)
        {
            radius = Mathf.Clamp(radius, 0, MaxRadius);
            Sprite s;
            if (sheens.TryGetValue(radius, out s) && s != null) return s;
            int w = Mathf.Max(4, 2 * radius + 2);
            int fade = 32;
            int h = radius + fade;
            var tex = NewTexture(w, h, "UiSheen" + radius);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++) // y = 0 is the bottom row
                for (int x = 0; x < w; x++)
                {
                    float fromTop = h - (y + 0.5f);
                    // A box twice as tall, centred on the bottom edge, so only the top corners are rounded.
                    float d = radius > 0
                        ? RoundedBoxDistance(x + 0.5f - w * 0.5f, y + 0.5f, w * 0.5f, h, radius)
                        : -1f;
                    float corner = Coverage(d);
                    float grad = fromTop <= radius ? 1f : Mathf.Clamp01(1f - (fromTop - radius) / fade);
                    px[y * w + x] = new Color32(255, 255, 255, ToByte(corner * grad));
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            // Border: left, bottom, right, top. The bottom border is 0 so the centre stretches the fade.
            s = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), Ppu, 0, SpriteMeshType.FullRect,
                new Vector4(radius, 0, radius, radius));
            s.name = tex.name;
            sheens[radius] = s;
            return s;
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>Signed distance from (px, py) to a box of half extents (hx, hy) with rounded corners r. Negative inside.</summary>
        static float RoundedBoxDistance(float px, float py, float hx, float hy, float r)
        {
            float qx = Mathf.Abs(px) - (hx - r);
            float qy = Mathf.Abs(py) - (hy - r);
            float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
            return Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - r;
        }

        static float Coverage(float d) { return Mathf.Clamp01(0.5f - d); }

        static byte ToByte(float a) { return (byte)Mathf.RoundToInt(Mathf.Clamp01(a) * 255f); }

        static Texture2D NewTexture(int w, int h, string name)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
            tex.name = name;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            tex.hideFlags = HideFlags.DontSave;
            return tex;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetCache()
        {
            rounded.Clear();
            outlines.Clear();
            sheens.Clear();
            white = null;
            shadow = null;
        }
    }
}

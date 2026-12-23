using System;
using UnityEngine;

namespace Mocap2D
{
    /// <summary>Other colours for a painting. Light and shadow stay as they were painted.</summary>
    [Serializable]
    public class Recolour
    {
        [Tooltip("Goes round the colour circle.")] [Range(-180f, 180f)] public float hue;
        [Tooltip("0 = grey, 1 = as painted.")] [Range(0f, 2f)] public float strong = 1f;
        [Tooltip("1 = as painted.")] [Range(0.2f, 2f)] public float bright = 1f;
        [Tooltip("A colour over everything.")] public Color tint = Color.white;
        [Range(0f, 1f)] public float tinted;
        [Tooltip("Only a colour like this one changes, such as the cloak and not the skin.")] public bool only;
        public Color which = Color.red;
        [Tooltip("How different a colour may be and still change.")] [Range(5f, 90f)] public float near = 30f;

        public static readonly string[] Names = { "Fire", "Ice", "Poison", "Shadow", "Gold" };

        public static Recolour Ready(int which)
        {
            switch (which)
            {
                case 0: return new Recolour { tint = new Color(1f, 0.36f, 0.1f), tinted = 0.6f, strong = 1.2f, bright = 1.05f };
                case 1: return new Recolour { tint = new Color(0.45f, 0.8f, 1f), tinted = 0.6f, strong = 0.8f, bright = 1.2f };
                case 2: return new Recolour { tint = new Color(0.45f, 0.85f, 0.2f), tinted = 0.55f, strong = 1f, bright = 0.95f };
                case 3: return new Recolour { tint = new Color(0.42f, 0.3f, 0.6f), tinted = 0.6f, strong = 0.45f, bright = 0.5f };
                default: return new Recolour { tint = new Color(1f, 0.8f, 0.25f), tinted = 0.65f, strong = 1f, bright = 1.15f };
            }
        }

        /// <summary>Changes the pixels themselves. How see-through they are stays.</summary>
        public void Do(Color32[] pixels)
        {
            ToHsv(which.r, which.g, which.b, out float wanted, out _, out _);
            // Paintings use the same colours over and over, so the last answer often fits again.
            int before = -1;
            Color32 answer = default;
            for (int i = 0; i < pixels.Length; i++)
            {
                var p = pixels[i];
                if (p.a == 0) continue;
                int key = p.r << 16 | p.g << 8 | p.b;
                if (key != before) { before = key; answer = One(p, wanted); }
                pixels[i] = new Color32(answer.r, answer.g, answer.b, p.a);
            }
        }

        Color32 One(Color32 p, float wanted)
        {
            float r = p.r / 255f, g = p.g / 255f, b = p.b / 255f;
            ToHsv(r, g, b, out float h, out float s, out float v);
            float share = 1f;
            if (only)
            {
                // Greys have no colour of their own, so they stay. The border is soft.
                float away = Math.Abs(Angles.Near(h - wanted, 0f));
                share = Mathf.Clamp01((near - away) / (near * 0.25f)) * Mathf.Clamp01((s - 0.06f) / 0.12f);
                if (share <= 0f) return p;
            }
            FromHsv(h + hue, Mathf.Clamp01(s * strong), Mathf.Clamp01(v * bright), out float nr, out float ng, out float nb);
            if (tinted > 0f)
            {
                // The colour takes over, the painting's light and shadow stay.
                float light = nr * 0.3f + ng * 0.59f + nb * 0.11f, usual = Mathf.Max(0.05f, tint.r * 0.3f + tint.g * 0.59f + tint.b * 0.11f);
                float Over(float mine, float c) => mine + (Mathf.Clamp01(c * light / usual) - mine) * tinted;
                nr = Over(nr, tint.r); ng = Over(ng, tint.g); nb = Over(nb, tint.b);
            }
            byte Mix(float from, float to) => (byte)(Mathf.Clamp01(from + (to - from) * share) * 255f + 0.5f);
            return new Color32(Mix(r, nr), Mix(g, ng), Mix(b, nb), p.a);
        }

        static void ToHsv(float r, float g, float b, out float h, out float s, out float v)
        {
            v = Mathf.Max(r, Mathf.Max(g, b));
            float range = v - Mathf.Min(r, Mathf.Min(g, b));
            s = v <= 0f ? 0f : range / v;
            h = range <= 0f ? 0f : v == r ? (g - b) / range * 60f : v == g ? 120f + (b - r) / range * 60f : 240f + (r - g) / range * 60f;
        }

        static void FromHsv(float h, float s, float v, out float r, out float g, out float b)
        {
            float Channel(float n)
            {
                float k = (n + h / 60f) % 6f;
                if (k < 0f) k += 6f;
                return v - v * s * Mathf.Clamp01(Mathf.Min(k, 4f - k));
            }
            r = Channel(5f); g = Channel(3f); b = Channel(1f);
        }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;

namespace Mocap2D
{
    /// <summary>Work on the picture itself: a photo of a sketch becomes a clean template picture, and a painted one is checked.</summary>
    public static class Paper
    {
        /// <summary>Where the four crosses are on the template, from its bottom left: bottom left, bottom right, top right, top left.</summary>
        public static readonly Vector2[] Crosses = { new Vector2(30f, 30f), new Vector2(2018f, 30f), new Vector2(2018f, 2018f), new Vector2(30f, 2018f) };

        /// <summary>Whether a picture has a see-through background.</summary>
        public static bool SeeThrough(Color32[] pixels)
        {
            int clear = 0, step = Mathf.Max(1, pixels.Length / 20000), all = 0;
            for (int i = 0; i < pixels.Length; i += step) { all++; if (pixels[i].a < 10) clear++; }
            return clear > all / 10;
        }

        /// <summary>Pulls a photo straight. The corners are where the four crosses are in the photo, in its pixels.</summary>
        public static Color32[] Straighten(Color32[] photo, int width, int height, Vector2[] corners, int size)
        {
            var m = Mapping(Crosses, corners);
            var o = new Color32[size * size];
            float scale = Template.Size / (float)size;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    double u = (x + 0.5) * scale, v = (y + 0.5) * scale, w = m[6] * u + m[7] * v + 1.0;
                    float px = (float)((m[0] * u + m[1] * v + m[2]) / w) - 0.5f, py = (float)((m[3] * u + m[4] * v + m[5]) / w) - 0.5f;
                    int x0 = Mathf.Clamp((int)Math.Floor(px), 0, width - 2), y0 = Mathf.Clamp((int)Math.Floor(py), 0, height - 2);
                    float fx = Mathf.Clamp01(px - x0), fy = Mathf.Clamp01(py - y0);
                    Color32 a = photo[y0 * width + x0], b = photo[y0 * width + x0 + 1], c = photo[(y0 + 1) * width + x0], d = photo[(y0 + 1) * width + x0 + 1];
                    byte Mix(byte p, byte q, byte r, byte s) => (byte)((p + (q - p) * fx) * (1f - fy) + (r + (s - r) * fx) * fy + 0.5f);
                    o[y * size + x] = new Color32(Mix(a.r, b.r, c.r, d.r), Mix(a.g, b.g, c.g, d.g), Mix(a.b, b.b, c.b, d.b), 255);
                }
            return o;
        }

        /// <summary>The eight numbers that lay four points on four others, the way a camera sees a flat sheet.</summary>
        static double[] Mapping(Vector2[] from, Vector2[] to)
        {
            var a = new double[8, 9];
            for (int i = 0; i < 4; i++)
            {
                double x = from[i].x, y = from[i].y, u = to[i].x, v = to[i].y;
                double[] one = { x, y, 1, 0, 0, 0, -u * x, -u * y, u }, two = { 0, 0, 0, x, y, 1, -v * x, -v * y, v };
                for (int k = 0; k < 9; k++) { a[i * 2, k] = one[k]; a[i * 2 + 1, k] = two[k]; }
            }
            for (int c = 0; c < 8; c++)
            {
                int best = c;
                for (int r = c + 1; r < 8; r++) if (Math.Abs(a[r, c]) > Math.Abs(a[best, c])) best = r;
                for (int k = 0; k < 9; k++) (a[c, k], a[best, k]) = (a[best, k], a[c, k]);
                double p = Math.Abs(a[c, c]) < 1e-12 ? 1e-12 : a[c, c];
                for (int k = 0; k < 9; k++) a[c, k] /= p;
                for (int r = 0; r < 8; r++)
                {
                    if (r == c) continue;
                    double f = a[r, c];
                    for (int k = 0; k < 9; k++) a[r, k] -= a[c, k] * f;
                }
            }
            var m = new double[8];
            for (int i = 0; i < 8; i++) m[i] = a[i, 8];
            return m;
        }

        /// <summary>
        /// Takes the paper away around a sketch and keeps it inside closed lines. The template's own light blue marks go
        /// too: seen in blue light they look like paper. <paramref name="strength"/>: how dark a line has to be (0.4 to 0.95).
        /// </summary>
        public static void Clear(Color32[] pixels, int size, float strength)
        {
            // How bright the paper is differs over a photo, so it's measured in squares.
            const int cells = 32;
            var paper = new Vector3[cells * cells];
            var values = new List<byte>[3] { new List<byte>(), new List<byte>(), new List<byte>() };
            int cell = Mathf.Max(1, size / cells), step = Mathf.Max(1, cell / 16);
            for (int cy = 0; cy < cells; cy++)
                for (int cx = 0; cx < cells; cx++)
                {
                    foreach (var v in values) v.Clear();
                    for (int y = cy * cell; y < Mathf.Min(size, (cy + 1) * cell); y += step)
                        for (int x = cx * cell; x < Mathf.Min(size, (cx + 1) * cell); x += step)
                        {
                            var p = pixels[y * size + x];
                            values[0].Add(p.r); values[1].Add(p.g); values[2].Add(p.b);
                        }
                    foreach (var v in values) v.Sort();
                    float At(int i) => values[i].Count == 0 ? 255f : Mathf.Max(30f, values[i][values[i].Count * 9 / 10]);
                    paper[cy * cells + cx] = new Vector3(At(0), At(1), At(2));
                }
            // A square that's painted all over has no paper in it: its brightest neighbour knows better.
            for (int round = 0; round < 2; round++)
            {
                var wide = new Vector3[paper.Length];
                for (int y = 0; y < cells; y++)
                    for (int x = 0; x < cells; x++)
                    {
                        var best = Vector3.zero;
                        for (int j = -1; j <= 1; j++)
                            for (int i = -1; i <= 1; i++)
                            {
                                var p = paper[Mathf.Clamp(y + j, 0, cells - 1) * cells + Mathf.Clamp(x + i, 0, cells - 1)];
                                if (p.x + p.y + p.z > best.x + best.y + best.z) best = p;
                            }
                        wide[y * cells + x] = best;
                    }
                paper = wide;
            }
            var dark = new float[pixels.Length];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var p = pixels[y * size + x];
                    float gx = Mathf.Clamp((x + 0.5f) / cell - 0.5f, 0f, cells - 1.001f), gy = Mathf.Clamp((y + 0.5f) / cell - 0.5f, 0f, cells - 1.001f);
                    int ix = (int)gx, iy = (int)gy;
                    var low = paper[iy * cells + ix] + (paper[iy * cells + ix + 1] - paper[iy * cells + ix]) * (gx - ix);
                    var high = paper[(iy + 1) * cells + ix] + (paper[(iy + 1) * cells + ix + 1] - paper[(iy + 1) * cells + ix]) * (gx - ix);
                    var white = low + (high - low) * (gy - iy);
                    float r = Mathf.Min(1f, p.r / white.x), g = Mathf.Min(1f, p.g / white.y), b = Mathf.Min(1f, p.b / white.z);
                    dark[y * size + x] = b;
                    pixels[y * size + x] = new Color32((byte)(r * 255f), (byte)(g * 255f), (byte)(b * 255f), 255);
                }
            // From the edge inwards, as far as there's paper.
            var outside = new bool[pixels.Length];
            var todo = new Stack<int>();
            void Look(int i) { if (!outside[i] && dark[i] > strength) { outside[i] = true; todo.Push(i); } }
            for (int i = 0; i < size; i++) { Look(i); Look((size - 1) * size + i); Look(i * size); Look(i * size + size - 1); }
            while (todo.Count > 0)
            {
                int i = todo.Pop(), x = i % size;
                if (x > 0) Look(i - 1);
                if (x < size - 1) Look(i + 1);
                if (i >= size) Look(i - size);
                if (i < pixels.Length - size) Look(i + size);
            }
            for (int i = 0; i < pixels.Length; i++)
            {
                if (!outside[i])
                {
                    // The template's marks inside a sketch: a little blue, and light. They become paper.
                    if (dark[i] > strength && pixels[i].b > pixels[i].r + 8) pixels[i] = new Color32(pixels[i].b, pixels[i].b, pixels[i].b, 255);
                    continue;
                }
                float edge = (1f - dark[i]) / (1f - strength);
                pixels[i].a = edge < 0.45f ? (byte)0 : (byte)((edge - 0.45f) / 0.55f * 255f);
            }
        }

        /// <summary>
        /// Looks at every part: is it painted, is it cut off, is there paint where it turns? Also sorts out the easy things
        /// itself: a far side that isn't painted uses the near side's picture. Returns what's left, in plain words.
        /// </summary>
        public static List<string> Check(Color32[] pixels, int width, int height, List<DrawnPart> parts)
        {
            var said = new List<string>();
            var usual = Template.Parts();
            float kx = width / (float)Template.Size, ky = height / (float)Template.Size;
            bool Paint(float x, float y)
            {
                int px = (int)(x * kx), py = (int)(y * ky);
                return px >= 0 && py >= 0 && px < width && py < height && pixels[py * width + px].a > 60;
            }
            var painted = new bool[Parts.Count];
            for (int i = 0; i < Parts.Count; i++)
            {
                var p = parts[i];
                if (p.borrowed) // look again at its own place
                {
                    p.area = usual[i].area; p.joint = usual[i].joint; p.tip = usual[i].tip; p.onParent = usual[i].onParent;
                    p.borrowed = false;
                    p.tint = Color.white;
                }
                int found = 0;
                for (float y = p.area.yMin + 3f; y < p.area.yMax; y += 6f) for (float x = p.area.xMin + 3f; x < p.area.xMax; x += 6f) if (Paint(x, y)) found++;
                painted[i] = found > 12;
                p.hidden = !painted[i];
            }
            for (int i = 0; i < Parts.Count; i++)
            {
                var p = parts[i];
                bool farSide = i >= (int)Part.FarUpperArm && i <= (int)Part.FarHand || i >= (int)Part.FarUpperLeg;
                if (!painted[i] && farSide && painted[i - 3])
                {
                    var near = parts[i - 3];
                    p.area = near.area; p.joint = near.joint; p.tip = near.tip;
                    p.borrowed = true;
                    p.hidden = false;
                    p.tint = new Color(0.72f, 0.72f, 0.8f, 1f);
                    int parent = Parts.Parent(i);
                    if (parent == i - 1 && parts[parent].borrowed) p.onParent = near.onParent;
                    said.Add($"{Parts.Name(i)}: not painted, so the near one is used, a little darker.");
                    continue;
                }
                if (!painted[i]) { said.Add($"{Parts.Name(i)}: nothing is painted here, so it's left out."); continue; }

                // Paint on the frame itself means that it goes on outside and is cut off.
                int edge = 0;
                for (float t = 0f; t <= 1f; t += 0.01f)
                {
                    float x = p.area.xMin + p.area.width * t, y = p.area.yMin + p.area.height * t;
                    if (Paint(x, p.area.yMin + 1f)) edge++;
                    if (Paint(x, p.area.yMax - 1f)) edge++;
                    if (Paint(p.area.xMin + 1f, y)) edge++;
                    if (Paint(p.area.xMax - 1f, y)) edge++;
                }
                if (edge > 3) said.Add($"{Parts.Name(i)}: the paint goes over the edge of its frame and is cut off there. Paint it smaller, or make the frame bigger under Move the joints.");

                if (!Around(p.joint)) said.Add($"{Parts.Name(i)}: there's no paint around the {Parts.JointName(i).ToLowerInvariant()}. A gap can open there. Paint past the circle, or move the joint.");
                int next = Parts.Next(i);
                if (i >= 3 && next >= 0 && !Around(parts[next].onParent)) said.Add($"{Parts.Name(i)}: there's no paint around the {Parts.JointName(next).ToLowerInvariant()}. A gap can open there. Paint past the circle, or move the joint.");
            }
            return said;

            bool Around(Vector2 at)
            {
                int hits = Paint(at.x, at.y) ? 1 : 0;
                for (int k = 0; k < 8; k++)
                {
                    var o = at + Angles.Turn(new Vector2(14f, 0f), k * 45f);
                    if (Paint(o.x, o.y)) hits++;
                }
                return hits >= 7;
            }
        }

        /// <summary>The smallest box around the paint in a part's frame, in pixels of the picture. Zero width = nothing there.</summary>
        public static RectInt Painted(Color32[] pixels, int width, int height, Rect area)
        {
            float kx = width / (float)Template.Size, ky = height / (float)Template.Size;
            int x0 = Mathf.Clamp(Mathf.FloorToInt(area.xMin * kx), 0, width), x1 = Mathf.Clamp(Mathf.CeilToInt(area.xMax * kx), 0, width);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(area.yMin * ky), 0, height), y1 = Mathf.Clamp(Mathf.CeilToInt(area.yMax * ky), 0, height);
            int left = x1, right = -1, low = y1, high = -1;
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                {
                    if (pixels[y * width + x].a < 3) continue;
                    if (x < left) left = x;
                    if (x > right) right = x;
                    if (y < low) low = y;
                    if (y > high) high = y;
                }
            return right < left ? new RectInt(x0, y0, 0, 0) : new RectInt(left, low, right - left + 1, high - low + 1);
        }
    }
}

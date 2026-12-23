using System;
using System.Collections.Generic;
using UnityEngine;

namespace Mocap2D
{
    /// <summary>A strip of cloth or hair: a chain of points that hangs on one point and follows it late.</summary>
    public class SwingChain
    {
        public const int Points = 8;
        public readonly Vector2[] at = new Vector2[Points];
        readonly Vector2[] m_Before = new Vector2[Points];
        Vector2 m_Root;

        public void Reset(Vector2 root, Vector2 hang)
        {
            for (int i = 0; i < Points; i++) at[i] = m_Before[i] = root + hang * (i / (Points - 1f));
            m_Root = root;
        }

        /// <summary><paramref name="hang"/>: the whole strip as it would hang if it were stiff.</summary>
        public void Step(float seconds, Vector2 root, Vector2 hang, float stiff, float weight)
        {
            if (seconds <= 0f) return;
            // Small steps of the same size, so it swings the same at every frame rate.
            int steps = Mathf.Clamp(Mathf.CeilToInt(seconds * 120f), 1, 24);
            float dt = seconds / steps, length = hang.magnitude, each = length / (Points - 1);
            float fall = (6f + 24f * weight) * dt * dt, keep = 1f - Mathf.Clamp01((3.2f - 1.6f * weight) * dt), pull = 1f - (float)Math.Exp(-(1f + 40f * stiff * stiff) * dt);
            var start = m_Root;
            for (int s = 1; s <= steps; s++)
            {
                at[0] = m_Before[0] = start + (root - start) * (s / (float)steps);
                for (int i = 1; i < Points; i++)
                {
                    var now = at[i];
                    var next = now + (now - m_Before[i]) * keep;
                    next.y -= fall;
                    // Close to where it's tied it follows the body more.
                    next += (at[0] + hang * (i / (Points - 1f)) - next) * (pull * (1.6f - i / (float)Points));
                    m_Before[i] = now;
                    at[i] = next;
                }
                for (int round = 0; round < 6; round++)
                {
                    for (int i = 1; i < Points; i++)
                    {
                        var d = at[i] - at[i - 1];
                        float far = d.magnitude;
                        if (far < 0.00001f) continue;
                        var fix = d * ((far - each) / far);
                        if (i == 1) at[i] -= fix;
                        else { at[i - 1] += fix * 0.5f; at[i] -= fix * 0.5f; }
                    }
                }
                // Cloth of this size doesn't fold up on itself: each piece can only bend a little from the one before.
                float before = Angles.Of(hang);
                for (int i = 1; i < Points; i++)
                {
                    float most = i == 1 ? 60f : 12f, bend = Angles.Near(Angles.Of(at[i] - at[i - 1]) - before, 0f);
                    before += Mathf.Clamp(bend, -most, most);
                    var place = at[i - 1] + Angles.Turn(new Vector2(each, 0f), before);
                    // Half of the push is forgotten, or it would start to shake.
                    m_Before[i] += (place - at[i]) * 0.5f;
                    at[i] = place;
                }
            }
            m_Root = root;
        }

        /// <summary>The two edges of the strip at each point.</summary>
        public static void Edges(IList<Vector2> points, float left, float right, Vector2[] a, Vector2[] b)
        {
            for (int i = 0; i < Points; i++)
            {
                var along = points[Mathf.Min(i + 1, Points - 1)] - points[Mathf.Max(0, i - 1)];
                along = along.magnitude < 0.00001f ? new Vector2(0f, -1f) : along * (1f / along.magnitude);
                var side = new Vector2(-along.y, along.x); // to the right when it hangs down
                a[i] = points[i] - side * left;
                b[i] = points[i] + side * right;
            }
        }
    }

    /// <summary>Everything that hangs on a character during a movement, worked out frame by frame for the preview and for pictures.</summary>
    public class ExtraMotion
    {
        readonly Drawing m_Drawing;
        readonly Body m_Body;
        readonly FlatMotion m_Motion;
        readonly Vector2[][] m_Chains; // for each extra: frames x points

        public ExtraMotion(Drawing drawing, Body body, FlatMotion motion)
        {
            m_Drawing = drawing;
            m_Body = body;
            m_Motion = motion;
            m_Chains = new Vector2[drawing.extras.Count][];
            for (int e = 0; e < m_Chains.Length; e++) if (drawing.extras[e].swings && !drawing.extras[e].hidden) m_Chains[e] = Hang(drawing.extras[e]);
        }

        /// <summary>Where an extra is held and how it's turned.</summary>
        public void Hold(Extra x, int frame, out Vector2 at, out float turned)
        {
            var joints = s_Joints;
            m_Motion.Joints(m_Body, frame, joints);
            float t = m_Motion.Turned(frame, (int)x.part);
            at = m_Motion.Stretched(joints[(int)x.part] + Angles.Turn(x.place * m_Body.perPixel, t), frame);
            turned = t + x.angle;
        }
        [ThreadStatic] static Vector2[] t_Joints;
        static Vector2[] s_Joints => t_Joints ??= new Vector2[Parts.Count];

        /// <summary>A point of the picture (0 to 1) in the world.</summary>
        public Vector2 PointOf(Extra x, int frame, Vector2 point)
        {
            Hold(x, frame, out var at, out float turned);
            return at + Angles.Turn(new Vector2((point.x - x.grip.x) * x.Wide, (point.y - x.grip.y) * x.tall), turned);
        }

        Vector2[] Hang(Extra x)
        {
            int n = m_Motion.frames;
            var all = new Vector2[n * SwingChain.Points];
            var chain = new SwingChain();
            // The part below the grip hangs. On the spot, the air that passes by still counts.
            var down = new Vector2(0f, -Mathf.Max(0.05f, x.grip.y) * x.tall);
            float speed = Mathf.Abs(m_Motion.hips[n - 1].x - m_Motion.hips[0].x - m_Motion.way * (n - 1f) / n) < Mathf.Abs(m_Motion.way) * 0.5f ? 0f : m_Motion.groundSpeed, dt = 1f / m_Motion.fps;
            Hold(x, 0, out var at, out float turned);
            chain.Reset(at, Angles.Turn(down, turned));
            // A movement that repeats is swung in first. One that plays once hangs still for a moment before.
            int before = m_Motion.loop ? Mathf.Max(n * 2, Mathf.CeilToInt(2f / dt / n) * n) : Mathf.RoundToInt(1f / dt);
            for (int f = -before; f < n; f++)
            {
                int g = m_Motion.loop ? (f % n + n) % n : Mathf.Max(0, f);
                float gone = (m_Motion.loop ? f : Mathf.Max(0, f)) * dt * speed;
                Hold(x, g, out at, out turned);
                chain.Step(dt, at + new Vector2(gone, 0f), Angles.Turn(down, turned), x.stiff, x.weight);
                if (f >= 0) for (int i = 0; i < SwingChain.Points; i++) all[f * SwingChain.Points + i] = chain.at[i] - new Vector2(gone, 0f);
            }
            return all;
        }

        /// <summary>The points of a swinging strip in a frame, or null when it doesn't swing.</summary>
        public Vector2[] Chain(int extra, int frame)
        {
            if (m_Chains[extra] == null) return null;
            var p = new Vector2[SwingChain.Points];
            Array.Copy(m_Chains[extra], frame * SwingChain.Points, p, 0, p.Length);
            return p;
        }

        /// <summary>The swoosh behind a weapon in a frame: pairs of points (handle side, tip) from old to new, with how strong they are.</summary>
        public List<(Vector2 a, Vector2 b, float strength)> Trail(Extra x, int frame)
        {
            var list = new List<(Vector2, Vector2, float)>();
            if (!x.trail || m_Motion.hitFrom < 0f) return list;
            float now = frame / m_Motion.fps, begin = m_Motion.hitFrom - 0.02f, end = m_Motion.hitTo + 0.02f;
            if (now < begin || now > end + TrailShape.Seconds) return list;
            var points = new List<(Vector2 a, Vector2 b, float age)>();
            for (int f = Mathf.Max(0, Mathf.FloorToInt((now - TrailShape.Seconds) * m_Motion.fps)); f <= frame; f++)
            {
                float t = f / m_Motion.fps;
                if (t < begin || t > end) continue;
                points.Add((PointOf(x, f, x.grip + (x.tip - x.grip) * TrailShape.Inner), PointOf(x, f, x.tip), now - t));
            }
            return TrailShape.Smooth(points);
        }
    }

    /// <summary>The shape of a swoosh, the same in the window and in the game.</summary>
    public static class TrailShape
    {
        public const float Seconds = 0.14f, Inner = 0.35f;
        const int k_Between = 5;

        /// <summary>A smooth band through a few positions of the blade. Old ones are narrower and weaker.</summary>
        public static List<(Vector2 a, Vector2 b, float strength)> Smooth(List<(Vector2 a, Vector2 b, float age)> p)
        {
            var o = new List<(Vector2, Vector2, float)>();
            if (p.Count < 2) return o;
            Vector2 Curve(Func<int, Vector2> v, int i, float t)
            {
                Vector2 a = v(Mathf.Max(0, i - 1)), b = v(i), c = v(i + 1), d = v(Mathf.Min(p.Count - 1, i + 2));
                return (b * 2f + (c - a) * t + (a * 2f - b * 5f + c * 4f - d) * (t * t) + (b * 3f - a - c * 3f + d) * (t * t * t)) * 0.5f;
            }
            for (int i = 0; i < p.Count - 1; i++)
                for (int k = 0; k < k_Between + (i == p.Count - 2 ? 1 : 0); k++)
                {
                    float t = k / (float)k_Between, strong = Mathf.Clamp01(1f - (p[i].age + (p[i + 1].age - p[i].age) * t) / Seconds);
                    Vector2 a = Curve(x => p[x].a, i, t), b = Curve(x => p[x].b, i, t);
                    o.Add((b + (a - b) * (0.25f + 0.75f * strong), b, strong));
                }
            return o;
        }
    }
}

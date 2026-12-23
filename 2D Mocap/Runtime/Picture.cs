using System.Collections.Generic;
using UnityEngine;

namespace Mocap2D
{
    /// <summary>One four-sided piece of a picture, ready to be drawn.</summary>
    public struct Piece
    {
        public enum From { Part, Extra, Trail }
        public From from;
        public int number, order;
        /// <summary>Bottom left, top left, top right, bottom right: in the world, and in the picture (0 to 1).</summary>
        public Vector2 a, b, c, d, ua, ub, uc, ud;
        public Color bottom, top;
    }

    /// <summary>Everything that has to be drawn for one frame, from back to front. The window, saved pictures and tests all use this.</summary>
    public static class PoseDrawing
    {
        static readonly Vector2[] s_Joints = new Vector2[Parts.Count], s_Left = new Vector2[SwingChain.Points], s_Right = new Vector2[SwingChain.Points];

        public static List<Piece> Of(Drawing d, Body body, FlatMotion m, ExtraMotion extras, int frame)
        {
            var list = new List<Piece>();
            m.Joints(body, frame, s_Joints);
            for (int i = 0; i < Parts.Count; i++)
            {
                var p = d[i];
                if (p.hidden) continue;
                float turned = m.Turned(frame, i);
                var at = s_Joints[i];
                Vector2 Place(float x, float y) => m.Stretched(at + Angles.Turn((new Vector2(x, y) - p.joint) * body.perPixel, turned), frame);
                var r = p.area;
                const float s = 1f / Template.Size;
                list.Add(new Piece
                {
                    from = Piece.From.Part, number = i, order = Parts.Order(i), a = Place(r.xMin, r.yMin), b = Place(r.xMin, r.yMax), c = Place(r.xMax, r.yMax), d = Place(r.xMax, r.yMin),
                    ua = new Vector2(r.xMin, r.yMin) * s, ub = new Vector2(r.xMin, r.yMax) * s, uc = new Vector2(r.xMax, r.yMax) * s, ud = new Vector2(r.xMax, r.yMin) * s, bottom = p.tint, top = p.tint,
                });
            }
            for (int e = 0; e < d.extras.Count; e++)
            {
                var x = d.extras[e];
                if (x.hidden) continue;
                int order = x.Order(e);
                var chain = extras.Chain(e, frame);
                var piece = new Piece { from = Piece.From.Extra, number = e, order = order, bottom = Color.white, top = Color.white };
                if (chain == null)
                {
                    piece.a = extras.PointOf(x, frame, new Vector2(0f, 0f)); piece.b = extras.PointOf(x, frame, new Vector2(0f, 1f)); piece.c = extras.PointOf(x, frame, new Vector2(1f, 1f)); piece.d = extras.PointOf(x, frame, new Vector2(1f, 0f));
                    piece.ua = new Vector2(0f, 0f); piece.ub = new Vector2(0f, 1f); piece.uc = new Vector2(1f, 1f); piece.ud = new Vector2(1f, 0f);
                    list.Add(piece);
                }
                else
                {
                    SwingChain.Edges(chain, x.grip.x * x.Wide, (1f - x.grip.x) * x.Wide, s_Left, s_Right);
                    // What sticks out above the knot doesn't bend.
                    Vector2 topLeft = extras.PointOf(x, frame, new Vector2(0f, 1f)), topRight = extras.PointOf(x, frame, new Vector2(1f, 1f));
                    float above = 1f;
                    for (int i = 0; i < SwingChain.Points; i++)
                    {
                        float v = x.grip.y * (1f - i / (SwingChain.Points - 1f));
                        piece.b = topLeft; piece.c = topRight; piece.ub = new Vector2(0f, above); piece.uc = new Vector2(1f, above);
                        piece.a = topLeft = s_Left[i]; piece.d = topRight = s_Right[i]; piece.ua = new Vector2(0f, v); piece.ud = new Vector2(1f, v);
                        if (above > v) list.Add(piece);
                        above = v;
                    }
                }
                var trail = extras.Trail(x, frame);
                for (int i = 1; i < trail.Count; i++)
                {
                    Color weak = x.trailColor, strong = x.trailColor;
                    weak.a = 0f;
                    strong.a *= (trail[i].strength + trail[i - 1].strength) * 0.5f;
                    list.Add(new Piece { from = Piece.From.Trail, number = e, order = order - 1, a = trail[i - 1].a, b = trail[i - 1].b, c = trail[i].b, d = trail[i].a, bottom = weak, top = strong });
                }
            }
            // Sorted without changing what's equal, so strips stay whole.
            var sorted = new List<Piece>(list.Count);
            foreach (var p in list)
            {
                int at = sorted.Count;
                while (at > 0 && sorted[at - 1].order > p.order) at--;
                sorted.Insert(at, p);
            }
            return sorted;
        }
    }
}

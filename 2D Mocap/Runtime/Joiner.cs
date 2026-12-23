using System;
using UnityEngine;

namespace Mocap2D
{
    /// <summary>Makes one movement out of two: the second begins where the first ends, at the moment their poses fit best.</summary>
    public static class Joiner
    {
        public static Recording Join(Recording a, int aFrom, int aTo, Recording b, int bFrom, int bTo, float blend, string name)
        {
            aTo = Mathf.Clamp(aTo, 0, a.frames - 1);
            aFrom = Mathf.Clamp(aFrom, 0, aTo);
            float ratio = a.fps / b.fps;
            b = b.At(a.fps);
            bFrom = Mathf.Clamp(Mathf.RoundToInt(bFrom * ratio), 0, b.frames - 1);
            bTo = Mathf.Clamp(bTo > b.frames / ratio ? b.frames - 1 : Mathf.RoundToInt(bTo * ratio), bFrom, b.frames - 1);

            // The best moment: near the end of the first and the beginning of the second.
            var sa = Flattener.LookFromTheSide(a, aFrom, aTo, true, 0f);
            var sb = Flattener.LookFromTheSide(b, bFrom, bTo, true, 0f);
            int near = Mathf.RoundToInt(a.fps * 0.35f), ia = sa.frames - 1, ib = 0;
            float best = float.MaxValue;
            for (int x = Mathf.Max(sa.frames / 2, sa.frames - 1 - near); x < sa.frames; x++)
                for (int y = 0; y <= Mathf.Min(near, sb.frames / 2); y++)
                {
                    float off = 0f;
                    for (int j = 0; j < Recording.Joints; j++) off += (sa[x, (Joint)j] / sa.leg - sb[y, (Joint)j] / sb.leg).magnitude;
                    off += ((sa.frames - 1 - x) + y) / a.fps * 1.5f; // cutting off much costs a little
                    if (off < best) { best = off; ia = x; ib = y; }
                }
            ia += aFrom;
            ib += bFrom;

            // The second actor is made as big as the first, turned the same way and put on the same spot.
            float size = a.LegLength() / b.LegLength();
            float turn = (Flattener.Facing(a, ia) - (b.mirrored == a.mirrored ? 1f : -1f) * Flattener.Facing(b, ib)) / 57.29578f;
            float cos = (float)Math.Cos(turn), sin = (float)Math.Sin(turn), flip = b.mirrored == a.mirrored ? 1f : -1f;
            Vector3 Turned(Vector3 p) { float z = p.z * flip; return new Vector3((p.x * cos - z * sin) * size, p.y * size, (p.x * sin + z * cos) * size); }
            float Low(Recording r, int from, int to)
            {
                float low = float.MaxValue;
                for (int f = from; f <= to; f++) low = Mathf.Min(low, Mathf.Min(r[f, Joint.LeftToes].y, r[f, Joint.RightToes].y));
                return low;
            }
            Vector3 hipsA = a[ia, Joint.Hips], hipsB = Turned(b[ib, Joint.Hips]);
            var move = new Vector3(hipsA.x - hipsB.x, Low(a, aFrom, aTo) - Low(b, bFrom, bTo) * size, hipsA.z - hipsB.z);

            int first = ia - aFrom, second = bTo - ib, soft = Mathf.Clamp(Mathf.RoundToInt(blend * a.fps), 1, Mathf.Max(1, second));
            var r = new Recording { name = name, fps = a.fps, frames = first + second + 1, mirrored = a.mirrored, rest = a.rest, has = a.has, at = new Vector3[(first + second + 1) * Recording.Joints] };
            for (int f = 0; f < r.frames; f++)
            {
                float k = Mathf.Clamp01((f - first) / (float)soft);
                k = k * k * (3f - 2f * k);
                for (int j = 0; j < Recording.Joints; j++)
                {
                    var from = a[Mathf.Min(aFrom + f, a.frames - 1), (Joint)j];
                    if (k <= 0f) { r.at[f * Recording.Joints + j] = from; continue; }
                    var to = Turned(b[ib + f - first, (Joint)j]) + move;
                    r.at[f * Recording.Joints + j] = from + (to - from) * k;
                }
            }
            return r;
        }
    }
}

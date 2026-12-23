using System;
using System.Collections.Generic;
using UnityEngine;

namespace Mocap2D
{
    /// <summary>
    /// Turns 3D mocap into a movement for a drawing: looks at the body from the side, takes the direction of every arm
    /// and leg, and then puts the planted feet back where they belong, because a drawing's legs are never exactly as
    /// long as the actor's.
    /// </summary>
    public static class Flattener
    {
        public const float Fps = 30f;

        // ---------------------------------------------------------------- the view from the side

        /// <summary>The recording seen from the side: forward is to the right.</summary>
        public class Side
        {
            public int frames;
            public float fps, leg;
            public Vector2[] at;       // frames x Joints, from the hips
            public float[] depth;      // how far a joint is towards the viewer
            public float[] travel;     // how far forward the hips have gone
            public float[] height;     // of the hips above the ground
            public float[] speedNear, speedFar; // of the ball of each foot, in leg lengths per second
            public float[] lowNear, lowFar;     // its height above the ground, in leg lengths
            public float restHead;     // which way the head points in the resting pose
            public Vector2 this[int f, Joint j] => at[f * Recording.Joints + (int)j];
        }

        public static Side LookFromTheSide(Recording r, int from, int to, bool followTurns, float turn)
        {
            from = Mathf.Clamp(from, 0, r.frames - 1);
            to = Mathf.Clamp(to, from, r.frames - 1);
            int n = to - from + 1;
            var s = new Side
            {
                frames = n, fps = r.fps, leg = r.LegLength(), at = new Vector2[n * Recording.Joints], depth = new float[n * Recording.Joints],
                travel = new float[n], height = new float[n], speedNear = new float[n], speedFar = new float[n], lowNear = new float[n], lowFar = new float[n],
            };
            // Which way is the body facing? From the line through the hips and shoulders.
            var facing = new float[n];
            for (int f = 0; f < n; f++)
            {
                float a = Facing(r, f + from);
                facing[f] = f == 0 ? a : Angles.Near(a, facing[f - 1]);
            }
            float least = float.MaxValue, most = float.MinValue, sum = 0f;
            foreach (float a in facing) { least = Mathf.Min(least, a); most = Mathf.Max(most, a); sum += a; }
            if (followTurns && most - least > 35f) facing = Smooth(facing, r.fps * 0.2f, false);
            else for (int f = 0; f < n; f++) facing[f] = sum / n;

            // The lowest a foot gets is the ground.
            var heights = new List<float>();
            for (int f = 0; f < n; f++) { heights.Add(r[f + from, Joint.LeftToes].y); heights.Add(r[f + from, Joint.RightToes].y); }
            heights.Sort();
            float ground = heights[heights.Count / 20];

            var hipsBefore = r[from, Joint.Hips];
            for (int f = 0; f < n; f++)
            {
                float angle = (facing[f] + turn) / 57.29578f;
                float fx = (float)Math.Cos(angle), fz = (float)Math.Sin(angle);
                var hips = r[f + from, Joint.Hips];
                float real = facing[f] / 57.29578f;
                s.travel[f] = f == 0 ? 0f : s.travel[f - 1] + (hips.x - hipsBefore.x) * (float)Math.Cos(real) + (hips.z - hipsBefore.z) * (float)Math.Sin(real);
                hipsBefore = hips;
                s.height[f] = hips.y - ground;
                for (int j = 0; j < Recording.Joints; j++)
                {
                    var d = r[f + from, (Joint)j] - hips;
                    s.at[f * Recording.Joints + j] = new Vector2(d.x * fx + d.z * fz, d.y);
                    s.depth[f * Recording.Joints + j] = (d.x * fz - d.z * fx) * (r.mirrored ? -1f : 1f);
                }
                s.lowNear[f] = (r[f + from, Joint.RightToes].y - ground) / s.leg;
                s.lowFar[f] = (r[f + from, Joint.LeftToes].y - ground) / s.leg;
            }
            for (int f = 0; f < n; f++)
            {
                int a = Mathf.Max(0, f - 1), b = Mathf.Min(n - 1, f + 1);
                float t = Mathf.Max(1, b - a) / r.fps * s.leg;
                s.speedNear[f] = (r[b + from, Joint.RightToes] - r[a + from, Joint.RightToes]).magnitude / t;
                s.speedFar[f] = (r[b + from, Joint.LeftToes] - r[a + from, Joint.LeftToes]).magnitude / t;
            }
            // Heads hang differently on every skeleton, so only the change from the resting pose counts.
            var up = r.rest[(int)Joint.HeadTop] - r.rest[(int)Joint.Neck];
            float restFacing = FacingOf(r.rest, r.mirrored) / 57.29578f;
            s.restHead = up.magnitude < 0.0001f ? 90f : Angles.Of(new Vector2(up.x * (float)Math.Cos(restFacing) + up.z * (float)Math.Sin(restFacing), up.y));
            return s;
        }

        /// <summary>The direction the body faces in a frame, in degrees on the floor (x to z).</summary>
        public static float Facing(Recording r, int frame)
        {
            var pose = new Vector3[Recording.Joints];
            Array.Copy(r.at, frame * Recording.Joints, pose, 0, Recording.Joints);
            return FacingOf(pose, r.mirrored);
        }

        /// <summary>The direction the body faces, in degrees on the floor (x to z).</summary>
        static float FacingOf(Vector3[] pose, bool mirrored)
        {
            var across = pose[(int)Joint.RightLeg] - pose[(int)Joint.LeftLeg];
            var shoulders = pose[(int)Joint.RightArm] - pose[(int)Joint.LeftArm];
            float x = across.x + shoulders.x * 0.5f, z = across.z + shoulders.z * 0.5f;
            // A quarter turn from the line left to right. Which way round depends on the file's axes.
            return mirrored ? Angles.Of(new Vector2(z, -x)) : Angles.Of(new Vector2(-z, x));
        }

        // ---------------------------------------------------------------- everything together

        public static FlatMotion Flatten(Recording recording, MotionSettings set, Body body)
        {
            var r = recording;
            int from = Mathf.Clamp(set.from, 0, r.frames - 1), to = Mathf.Clamp(set.to, from, r.frames - 1);
            var s = LookFromTheSide(r, from, to, set.followTurns, set.turn);
            // A loop's last frame is its first one again, so it isn't shown twice.
            bool loop = set.loop && s.frames > 3;
            if (loop) CloseLoop(s);
            int n = loop ? s.frames - 1 : s.frames;

            float sigma = set.smooth * set.smooth * 0.12f * s.fps + 0.35f;
            var turned = new float[Parts.Count][];
            float[] Direction(Joint a, Joint b, float usual) => Directions(s, n, a, b, sigma, loop, usual);

            var chest = Direction(Joint.Hips, Joint.Neck, 90f);
            var head = Direction(Joint.Neck, Joint.HeadTop, s.restHead);
            for (int p = 0; p < Parts.Count; p++) turned[p] = new float[n];
            for (int f = 0; f < n; f++)
            {
                float lean = chest[f] - 90f;
                turned[(int)Part.Chest][f] = lean * set.strength;
                turned[(int)Part.Hips][f] = lean * 0.4f * set.strength;
                turned[(int)Part.Head][f] = recording.Has(Joint.Head) ? Mathf.Clamp(Angles.Near(head[f] - s.restHead, 0f), -70f, 70f) : lean * 0.5f;
            }
            for (int side = 0; side < 2; side++)
            {
                bool near = side == 0;
                int arm = near ? (int)Part.NearUpperArm : (int)Part.FarUpperArm, leg = near ? (int)Part.NearUpperLeg : (int)Part.FarUpperLeg;
                int a = near ? (int)Joint.RightArm : (int)Joint.LeftArm, l = near ? (int)Joint.RightLeg : (int)Joint.LeftLeg;
                Limb(arm, a, body, turned, Direction, n, set.strength);
                Limb(leg, l, body, turned, Direction, n, set.strength);
                // The foot was drawn flat; in the recording, "flat" is how it is while it's planted.
                var foot = Direction((Joint)(l + 2), (Joint)(l + 3), -20f);
                float flat = Flat(s, foot, n, near);
                for (int f = 0; f < n; f++) turned[leg + 2][f] = Mathf.Clamp(Angles.Near(foot[f] - flat, 0f), -100f, 80f);
            }
            Carry(turned, n, body.attitude, loop);

            var m = new FlatMotion { fps = s.fps, frames = n, loop = loop, hips = new Vector2[n], turned = new float[n * Parts.Count], planted = new bool[n * 2] };
            var feel = body.attitude != null && !body.attitude.IsPlain ? body.attitude : null;
            Place(s, m, set, body, turned, feel);
            Fix(m, set, from, body);
            Stretch(s, m, set.stretch);
            return Retime(m, set.kind == MoveKind.Attack ? 60f : Fps, set, from, loop && feel != null ? feel.Much(feel.speed, 0.3f) : 1f);
        }

        /// <summary>The attitude of the upper body. Moves that don't repeat, such as attacks, keep more of their own poses.</summary>
        static void Carry(float[][] turned, int n, Attitude a, bool loop)
        {
            if (a == null || a.IsPlain) return;
            float much = a.amount * (loop ? 1f : 0.55f);
            for (int f = 0; f < n; f++)
            {
                turned[(int)Part.Hips][f] -= a.lean * 0.35f * much;
                turned[(int)Part.Chest][f] -= a.lean * much;
                // The eyes stay on the way ahead, unless the head is told to hang.
                turned[(int)Part.Head][f] += (a.head - a.lean * 0.3f) * much;
            }
            foreach (int arm in new[] { (int)Part.NearUpperArm, (int)Part.FarUpperArm })
            {
                // An elbow that's already bent has less to give, and a strike needs it straight.
                var more = new float[n];
                for (int f = 0; f < n; f++) more[f] = a.elbows * a.amount * (loop ? 1f : 0.2f) * Mathf.Clamp01(1f - (turned[arm + 1][f] - turned[arm][f]) / 120f);
                for (int i = 0; i < 3; i++)
                {
                    var t = turned[arm + i];
                    float middle = 0f, swing = loop ? a.Much(a.swing, 0f) : 1f;
                    for (int f = 0; f < n; f++) middle += t[f] / n;
                    for (int f = 0; f < n; f++) t[f] = middle + (t[f] - middle) * swing + a.arms * much + (i > 0 ? more[f] : 0f);
                }
            }
        }

        /// <summary>A direction frame by frame. Where a limb points at the viewer its direction means little, so its neighbours decide.</summary>
        static float[] Directions(Side s, int n, Joint a, Joint b, float sigma, bool loop, float usual)
        {
            var x = new float[n];
            var y = new float[n];
            for (int f = 0; f < n; f++)
            {
                var d = s[f, b] - s[f, a];
                float side = s.depth[f * Recording.Joints + (int)b] - s.depth[f * Recording.Joints + (int)a];
                float whole = (float)Math.Sqrt(d.sqrMagnitude + side * side);
                if (whole > 0.00001f) { x[f] = d.x / whole; y[f] = d.y / whole; }
            }
            x = Smooth(x, sigma, loop);
            y = Smooth(y, sigma, loop);
            var angles = new float[n];
            // Where it can't be seen at all, more and more neighbours are asked.
            float[] wideX = null, wideY = null;
            float before = usual;
            for (int f = 0; f < n; f++)
            {
                float vx = x[f], vy = y[f], seen = (float)Math.Sqrt(vx * vx + vy * vy);
                if (seen < 0.35f)
                {
                    wideX ??= Smooth(x, sigma + s.fps * 0.12f, loop);
                    wideY ??= Smooth(y, sigma + s.fps * 0.12f, loop);
                    float k = 1f - seen / 0.35f;
                    vx += (wideX[f] - vx) * k;
                    vy += (wideY[f] - vy) * k;
                }
                before = angles[f] = vx * vx + vy * vy < 0.0004f ? before : Angles.Near(Angles.Of(new Vector2(vx, vy)), before);
            }
            return angles;
        }

        static void Limb(int part, int joint, Body body, float[][] turned, Func<Joint, Joint, float, float[]> direction, int n, float strength)
        {
            for (int i = 0; i < 2; i++)
            {
                var d = direction((Joint)(joint + i), (Joint)(joint + i + 1), -90f);
                for (int f = 0; f < n; f++) turned[part + i][f] = -90f + (d[f] + 90f) * strength - body.drawn[part + i];
            }
            if (joint == (int)Joint.LeftLeg || joint == (int)Joint.RightLeg) return;
            var hand = direction((Joint)(joint + 2), (Joint)(joint + 3), -90f);
            for (int f = 0; f < n; f++)
            {
                float lower = turned[part + 1][f] + body.drawn[part + 1] - body.drawn[part + 2]; // straight on from the forearm
                turned[part + 2][f] = lower + Mathf.Clamp(Angles.Near(-90f + (hand[f] + 90f) * strength - body.drawn[part + 2] - lower, 0f), -75f, 75f);
            }
        }

        static float Flat(Side s, float[] foot, int n, bool near)
        {
            var list = new List<float>();
            for (int f = 0; f < n; f++) if (Down(s, f, near, 0.03f, 0.35f)) list.Add(foot[f]);
            if (list.Count == 0) for (int f = 0; f < n; f++) if ((near ? s.lowNear[f] : s.lowFar[f]) < 0.06f) list.Add(foot[f]);
            if (list.Count == 0) return -25f;
            list.Sort();
            // When the heel lifts the foot points further down, so flat is among the higher ones.
            return list[Mathf.Min(list.Count - 1, list.Count * 7 / 10)];
        }

        static bool Down(Side s, int f, bool near, float height, float speed) =>
            (near ? s.lowNear[f] : s.lowFar[f]) < height && (near ? s.speedNear[f] : s.speedFar[f]) < speed;

        // ---------------------------------------------------------------- feet on the ground

        static void Place(Side s, FlatMotion m, MotionSettings set, Body body, float[][] turned, Attitude feel)
        {
            int n = m.frames;
            float scale = body.LegLength / s.leg, steps = feel != null && m.loop ? feel.Much(feel.steps, 0.3f) : 1f;
            // How high the hips are in the recording when the legs are straight.
            float straight = 0f;
            var ankles = new List<float>();
            for (int f = 0; f < s.frames; f++)
            {
                ankles.Add(s.height[f] + Mathf.Min(s[f, Joint.LeftFoot].y, s[f, Joint.RightFoot].y));
                straight -= (s[f, Joint.LeftLeg].y + s[f, Joint.RightLeg].y) * 0.5f / s.frames;
            }
            ankles.Sort();
            straight += ankles[ankles.Count / 10] + s.leg;

            var hips = new Vector2[n];
            for (int f = 0; f < n; f++) hips[f] = new Vector2(s.travel[f] * scale * steps, body.HipsHeight + (s.height[f] - straight) * scale);

            var ankle = new[] { new Vector2[n], new Vector2[n] };
            var weight = new[] { new float[n], new float[n] };
            for (int side = 0; side < 2; side++)
            {
                int leg = side == 0 ? (int)Part.NearUpperLeg : (int)Part.FarUpperLeg;
                for (int f = 0; f < n; f++)
                {
                    var hip = hips[f] + Angles.Turn(body.onParent[leg], turned[0][f]);
                    var knee = hip + Angles.Turn(body.onParent[leg + 1], turned[leg][f]);
                    ankle[side][f] = knee + Angles.Turn(body.onParent[leg + 2], turned[leg + 1][f]);
                    ankle[side][f].x = hips[f].x + (ankle[side][f].x - hips[f].x) * steps;
                }
                bool near = side == 0;
                var down = new bool[n];
                for (int f = 0; f < n; f++) down[f] = Down(s, f, near, 0.07f, 0.9f);
                Tidy(down, Mathf.Max(2, Mathf.RoundToInt(s.fps * 0.06f)), m.loop);
                for (int f = 0; f < n; f++) m.planted[f * 2 + side] = down[f];
                if (set.plantFeet) Plant(down, side, body, turned[leg + 2], ankle[side], weight[side], s.travel[s.frames - 1] * scale * steps, Mathf.Max(1, Mathf.RoundToInt(s.fps * 0.1f)), m.loop);
                // Never below the ground.
                for (int f = 0; f < n; f++) ankle[side][f].y = Mathf.Max(ankle[side][f].y, OnGround(body, side, turned[leg + 2][f]));
            }

            if (feel != null)
            {
                // The feet already have their places, so the knees bend when the body gets lower.
                float middle = 0f, bounce = m.loop ? feel.Much(feel.bounce, 0f) : 1f, low = feel.crouch * feel.amount * (m.loop ? 1f : 0.55f) * body.LegLength;
                for (int f = 0; f < n; f++) middle += hips[f].y / n;
                for (int f = 0; f < n; f++) hips[f].y = middle + (hips[f].y - middle) * bounce - low;
            }

            // If a planted foot is out of reach, the body comes down a little.
            if (set.plantFeet)
            {
                var sink = new float[n];
                for (int f = 0; f < n; f++)
                    for (int side = 0; side < 2; side++)
                    {
                        if (weight[side][f] <= 0f) continue;
                        int leg = side == 0 ? (int)Part.NearUpperLeg : (int)Part.FarUpperLeg;
                        var hip = hips[f] + Angles.Turn(body.onParent[leg], turned[0][f]);
                        float reach = (body.length[leg] + body.length[leg + 1]) * 0.998f, across = ankle[side][f].x - hip.x;
                        float up = (float)Math.Sqrt(Math.Max(0f, reach * reach - across * across));
                        sink[f] = Mathf.Max(sink[f], (hip.y - ankle[side][f].y - up) * weight[side][f]);
                    }
                // The most of the neighbours, then smoothed, so it's always enough and never sudden.
                int wide = Mathf.Max(1, Mathf.RoundToInt(s.fps * 0.08f));
                var most = new float[n];
                for (int f = 0; f < n; f++)
                    for (int k = -wide; k <= wide; k++)
                    {
                        int g = m.loop ? ((f + k) % n + n) % n : Mathf.Clamp(f + k, 0, n - 1);
                        most[f] = Mathf.Max(most[f], sink[g]);
                    }
                most = Smooth(most, wide * 0.5f, m.loop);
                for (int f = 0; f < n; f++) hips[f].y -= Mathf.Min(most[f], body.LegLength * 0.5f);
            }

            for (int side = 0; side < 2; side++)
            {
                int leg = side == 0 ? (int)Part.NearUpperLeg : (int)Part.FarUpperLeg;
                float beforeA = turned[leg][0], beforeB = turned[leg + 1][0];
                for (int f = 0; f < n; f++)
                {
                    var hip = hips[f] + Angles.Turn(body.onParent[leg], turned[0][f]);
                    Reach(ankle[side][f] - hip, body.length[leg], body.length[leg + 1], out float upper, out float lower);
                    beforeA = turned[leg][f] = Angles.Near(upper - body.drawn[leg], beforeA);
                    beforeB = turned[leg + 1][f] = Angles.Near(lower - body.drawn[leg + 1], beforeB);
                }
            }

            if (set.stayLow)
                for (int f = 0; f < n; f++)
                {
                    float low = Mathf.Min(ankle[0][f].y - OnGround(body, 0, turned[(int)Part.NearFoot][f]), ankle[1][f].y - OnGround(body, 1, turned[(int)Part.FarFoot][f]));
                    hips[f].y -= Mathf.Max(0f, low);
                }

            m.way = s.travel[s.frames - 1] * scale * steps;
            for (int f = 0; f < n; f++)
            {
                m.hips[f] = hips[f];
                for (int p = 0; p < Parts.Count; p++) m.turned[f * Parts.Count + p] = turned[p][f];
            }
        }

        /// <summary>How high the ankle is when the foot, turned like this, touches the ground with its heel or its ball.</summary>
        static float OnGround(Body b, int side, float turned) =>
            -Mathf.Min(Angles.Turn(b.heel[side], turned).y, Angles.Turn(b.ball[side], turned).y);

        /// <summary>Holds the ball of the foot in one place for as long as it's planted, and eases in and out of it.</summary>
        static void Plant(bool[] down, int side, Body body, float[] foot, Vector2[] ankle, float[] weight, float way, int ease, bool loop)
        {
            int n = down.Length;
            int start = 0;
            if (loop) { while (start < n && down[start]) start++; if (start == n) start = 0; }
            for (int i = 0; i < n; i++)
            {
                int f = start + i;
                if (!down[f % n]) continue;
                int length = 1;
                while (i + length < n && down[(f + length) % n]) length++;
                // In a loop, frames after the end are one round further along the way.
                Vector2 Ball(int g) => Wrapped(ankle, g, n, way, loop) + new Vector2(Angles.Turn(body.ball[side], foot[loop ? g % n : Mathf.Min(g, n - 1)]).x, 0f);
                float x = 0f;
                for (int k = 0; k < length; k++) x += Ball(f + k).x / length;
                var held = new Vector2[length];
                for (int k = 0; k < length; k++)
                {
                    int g = (f + k) % n;
                    held[k] = new Vector2(x - Angles.Turn(body.ball[side], foot[g]).x - (f + k >= n ? way : 0f), OnGround(body, side, foot[g]));
                }
                Vector2 first = held[0] - ankle[f % n], last = held[length - 1] - ankle[(f + length - 1) % n];
                for (int k = 0; k < length; k++) { ankle[(f + k) % n] = held[k]; weight[(f + k) % n] = 1f; }
                // The correction fades away before and after, so the foot doesn't jump.
                for (int k = 1; k <= ease; k++)
                {
                    float w = 1f - k / (ease + 1f);
                    w = w * w * (3f - 2f * w);
                    int a = f - k, b = f + length - 1 + k;
                    if (loop) { a = (a + n) % n; b %= n; }
                    if (a >= 0 && a < n && !down[a]) { ankle[a] += first * w; weight[a] = Mathf.Max(weight[a], w * 0.5f); }
                    if (b >= 0 && b < n && !down[b]) { ankle[b] += last * w; weight[b] = Mathf.Max(weight[b], w * 0.5f); }
                }
                i += length - 1;
            }
        }

        static Vector2 Wrapped(Vector2[] list, int g, int n, float way, bool loop) => !loop || g < n ? list[Mathf.Min(g, n - 1)] : list[g % n] + new Vector2(way, 0f);

        /// <summary>Short gaps are closed and short touches taken out.</summary>
        static void Tidy(bool[] down, int least, bool loop)
        {
            foreach (bool value in new[] { false, true })
            {
                int n = down.Length, same = 0;
                for (int f = 0; f < n; f++) if (down[f] == down[0]) same++;
                if (same == n) return;
                int start = 0;
                if (loop) while (down[start] == down[(start + n - 1) % n]) start++;
                for (int i = 0; i < n;)
                {
                    int length = 1;
                    while (i + length < n && down[(start + i + length) % n] == down[(start + i) % n]) length++;
                    bool edge = !loop && (i == 0 || i + length == n);
                    if (down[(start + i) % n] == value && length < least && !edge) for (int k = 0; k < length; k++) down[(start + i + k) % n] = !value;
                    i += length;
                }
            }
        }

        /// <summary>The angles of thigh and shin that put the ankle there. The knee always bends forward (to the right).</summary>
        public static void Reach(Vector2 to, float upper, float lower, out float upperAngle, out float lowerAngle)
        {
            float d = Mathf.Clamp(to.magnitude, Math.Abs(upper - lower) + 0.0001f, upper + lower - 0.0001f);
            float along = Angles.Of(to);
            float a = (float)Math.Acos(Mathf.Clamp((upper * upper + d * d - lower * lower) / (2f * upper * d), -1f, 1f)) * 57.29578f;
            upperAngle = along + a;
            var knee = Angles.Turn(new Vector2(upper, 0f), upperAngle);
            lowerAngle = Angles.Of(Angles.Turn(new Vector2(d, 0f), along) - knee);
        }

        // ---------------------------------------------------------------- loops

        /// <summary>Spreads the difference between the last and the first pose over the whole movement.</summary>
        static void CloseLoop(Side s)
        {
            int last = s.frames - 1;
            for (int j = 0; j < Recording.Joints; j++)
            {
                var off = s.at[last * Recording.Joints + j] - s.at[j];
                float deep = s.depth[last * Recording.Joints + j] - s.depth[j];
                for (int f = 0; f <= last; f++)
                {
                    s.at[f * Recording.Joints + j] -= off * (f / (float)last - 0.5f);
                    s.depth[f * Recording.Joints + j] -= deep * (f / (float)last - 0.5f);
                }
            }
            float up = s.height[last] - s.height[0];
            for (int f = 0; f <= last; f++) s.height[f] -= up * (f / (float)last - 0.5f);
        }

        /// <summary>Finds the stretch that repeats best: the shortest one whose end looks like its beginning. False = nothing repeats.</summary>
        public static bool FindLoop(Recording r, int from, int to, out int start, out int end, out float difference, MoveKind kind = MoveKind.Other)
        {
            start = from;
            end = to;
            difference = float.MaxValue;
            var s = LookFromTheSide(r, from, to, true, 0f);
            int least = Mathf.Max(4, Mathf.RoundToInt(s.fps * (kind == MoveKind.Idle ? 1.5f : kind == MoveKind.Walk ? 0.7f : 0.4f))), most = Mathf.Min(s.frames - 2, Mathf.RoundToInt(s.fps * (kind == MoveKind.Idle ? 6f : 3f)));
            if (most < least) return false;
            var joints = new[] { Joint.LeftElbow, Joint.LeftHand, Joint.RightElbow, Joint.RightHand, Joint.LeftKnee, Joint.LeftFoot, Joint.RightKnee, Joint.RightFoot, Joint.Neck };
            // Only a few frames a second have to be compared to find it.
            int step = Mathf.Max(1, Mathf.RoundToInt(s.fps / 30f));
            float Different(int a, int b)
            {
                float sum = 0f;
                foreach (var j in joints)
                {
                    sum += (s[a, j] - s[b, j]).magnitude;
                    var moveA = s[Mathf.Min(a + step, s.frames - 1), j] - s[Mathf.Max(0, a - step), j];
                    var moveB = s[Mathf.Min(b + step, s.frames - 1), j] - s[Mathf.Max(0, b - step), j];
                    sum += (moveA - moveB).magnitude * 1.5f;
                }
                return sum / joints.Length / s.leg;
            }
            var best = new List<(float cost, int start, int length)>();
            for (int length = least; length <= most; length += step)
            {
                var one = (cost: float.MaxValue, start: 0, length);
                for (int a = step; a + length < s.frames - step; a += step)
                {
                    float d = Different(a, a + length);
                    if (d < one.cost) one = (d, a, length);
                }
                if (one.cost < float.MaxValue) best.Add(one);
            }
            if (best.Count == 0) return false;
            float lowest = float.MaxValue;
            foreach (var b in best) lowest = Mathf.Min(lowest, b.cost);
            // The first dip that's about as good as the best one: two rounds match as well as one.
            for (int i = 0; i < best.Count; i++)
            {
                bool dip = (i == 0 || best[i - 1].cost >= best[i].cost) && (i == best.Count - 1 || best[i + 1].cost >= best[i].cost);
                if (!dip || best[i].cost > lowest * 1.5f + 0.05f) continue;
                // Now exactly, frame by frame around it.
                var exact = best[i];
                for (int length = Mathf.Max(least, best[i].length - step); length <= best[i].length + step; length++)
                    for (int a = Mathf.Max(0, best[i].start - step); a <= best[i].start + step && a + length < s.frames; a++)
                    {
                        float d = Different(a, a + length);
                        if (d < exact.cost) exact = (d, a, length);
                    }
                start = from + exact.start;
                end = start + exact.length;
                difference = exact.cost;
                return difference < 0.25f;
            }
            return false;
        }

        /// <summary>Leaves out the standing still before and after a move.</summary>
        public static void Trim(Recording r, out int from, out int to)
        {
            from = 0;
            to = r.frames - 1;
            if (r.frames < 8) return;
            float leg = r.LegLength();
            var busy = new float[r.frames];
            float most = 0f;
            for (int f = 1; f < r.frames; f++)
            {
                foreach (var j in new[] { Joint.Hips, Joint.LeftHand, Joint.RightHand, Joint.LeftFoot, Joint.RightFoot, Joint.Neck }) busy[f] += (r[f, j] - r[f - 1, j]).magnitude * r.fps / leg;
            }
            busy = Smooth(busy, r.fps * 0.08f, false);
            foreach (float b in busy) most = Mathf.Max(most, b);
            float enough = Mathf.Max(most * 0.12f, 0.5f);
            if (most < enough) return; // standing still is the move
            int early = Mathf.RoundToInt(r.fps * 0.1f);
            while (from < r.frames - 5 && busy[from] < enough) from++;
            while (to > from + 4 && busy[to] < enough) to--;
            from = Mathf.Max(0, from - early);
            to = Mathf.Min(r.frames - 1, to + early);
        }

        // ---------------------------------------------------------------- which move is it?

        public static MoveKind Guess(Recording r)
        {
            string n = r.name.ToLowerInvariant();
            foreach (var (word, kind) in new[] { ("idle", MoveKind.Idle), ("breath", MoveKind.Idle), ("walk", MoveKind.Walk), ("sprint", MoveKind.Run), ("jog", MoveKind.Run), ("run", MoveKind.Run), ("jump", MoveKind.Jump), ("leap", MoveKind.Jump), ("hop", MoveKind.Jump),
                ("attack", MoveKind.Attack), ("slash", MoveKind.Attack), ("punch", MoveKind.Attack), ("kick", MoveKind.Attack), ("swing", MoveKind.Attack), ("stab", MoveKind.Attack), ("strike", MoveKind.Attack), ("combo", MoveKind.Attack) })
                if (n.Contains(word)) return kind;
            if (r.frames < 8) return MoveKind.Other;
            var s = LookFromTheSide(r, 0, r.frames - 1, true, 0f);
            float speed = Math.Abs(s.travel[s.frames - 1]) / s.leg / r.Seconds;
            int air = 0, longest = 0, now = 0;
            float hands = 0f, low = float.MaxValue, high = 0f;
            for (int f = 0; f < s.frames; f++)
            {
                bool up = s.lowNear[f] > 0.08f && s.lowFar[f] > 0.08f;
                now = up ? now + 1 : 0;
                longest = Mathf.Max(longest, now);
                if (up) air++;
                low = Mathf.Min(low, s.height[f] / s.leg);
                high = Mathf.Max(high, s.height[f] / s.leg);
                if (f > 0) hands = Mathf.Max(hands, Mathf.Max((s[f, Joint.LeftHand] - s[f - 1, Joint.LeftHand]).magnitude, (s[f, Joint.RightHand] - s[f - 1, Joint.RightHand]).magnitude) * s.fps / s.leg);
            }
            if (speed > 2.4f || speed > 1.5f && air > s.frames * 0.12f) return MoveKind.Run;
            if (speed > 0.5f && longest < s.fps * 0.25f) return MoveKind.Walk;
            if (longest > s.fps * 0.2f) return MoveKind.Jump;
            if (hands > 6f) return MoveKind.Attack;
            return speed < 0.15f && hands < 1.5f && high - low < 0.15f ? MoveKind.Idle : MoveKind.Other;
        }

        /// <summary>"Do it for me": good settings for a recording.</summary>
        public static MotionSettings Suggest(Recording r, MoveKind? kind = null)
        {
            var set = new MotionSettings { kind = kind ?? Guess(r) };
            Trim(r, out set.from, out set.to);
            if (set.kind == MoveKind.Idle || set.kind == MoveKind.Walk || set.kind == MoveKind.Run)
            {
                if (set.kind == MoveKind.Idle) { set.from = 0; set.to = r.frames - 1; }
                set.loop = true;
                if (FindLoop(r, set.from, set.to, out int a, out int b, out _, set.kind)) { set.from = a; set.to = b; }
                else if (set.kind != MoveKind.Idle) set.loop = false;
            }
            set.stayLow = set.kind == MoveKind.Jump;
            if (set.kind == MoveKind.Jump) set.stretch = 0.3f;
            if (set.kind == MoveKind.Attack && FindHit(r, set.from, set.to, out set.hitFrom, out set.hitTo)) Natural(set, r.fps);
            set.smooth = set.kind == MoveKind.Attack ? 0.1f : set.kind == MoveKind.Idle ? 0.45f : 0.2f;
            return set;
        }

        /// <summary>The timing the actor had.</summary>
        public static void Natural(MotionSettings set, float fps)
        {
            set.windup = Mathf.Max(1, set.hitFrom - set.from) / fps;
            set.strike = Mathf.Max(1, set.hitTo - set.hitFrom) / fps;
            set.recovery = Mathf.Max(1, set.to - set.hitTo) / fps;
        }

        // ---------------------------------------------------------------- small tools

        /// <summary>A soft average over neighbours. In a loop, the neighbours of the first frame are the last ones.</summary>
        public static float[] Smooth(float[] v, float sigma, bool loop)
        {
            int n = v.Length, wide = Mathf.Min(n - 1, Mathf.CeilToInt(sigma * 3f));
            if (sigma < 0.05f || wide < 1) return (float[])v.Clone();
            var w = new float[wide + 1];
            for (int k = 0; k <= wide; k++) w[k] = (float)Math.Exp(-k * k / (2f * sigma * sigma));
            var o = new float[n];
            for (int f = 0; f < n; f++)
            {
                float sum = v[f] * w[0], all = w[0];
                for (int k = 1; k <= wide; k++)
                {
                    int a = f - k, b = f + k;
                    if (loop) { a = (a + n) % n; b %= n; }
                    else { a = Mathf.Max(0, a); b = Mathf.Min(n - 1, b); }
                    sum += (v[a] + v[b]) * w[k];
                    all += 2f * w[k];
                }
                o[f] = sum / all;
            }
            return o;
        }

        /// <summary>Adds the poses that were changed by hand.</summary>
        static void Fix(FlatMotion m, MotionSettings set, int from, Body body)
        {
            if (set.fixes == null) return;
            var add = new float[Parts.Count];
            foreach (var fix in set.fixes)
            {
                if (fix?.turn == null || fix.turn.Length != Parts.Count) continue;
                for (int f = 0; f < m.frames; f++)
                {
                    float away = Math.Abs(from + f - fix.at);
                    if (m.loop) away = Mathf.Min(away, m.frames - away);
                    float w = fix.always ? 1f : Mathf.Clamp01(1f - away / Mathf.Max(1f, fix.reach * m.fps));
                    if (w <= 0f) continue;
                    w = w * w * (3f - 2f * w);
                    for (int p = 0; p < Parts.Count; p++)
                    {
                        int parent = Parts.Parent(p);
                        add[p] = fix.turn[p] * w + (parent < 0 ? 0f : add[parent]);
                        m.turned[f * Parts.Count + p] += add[p];
                    }
                    m.hips[f] += fix.hips * (body.LegLength * w);
                }
            }
        }

        /// <summary>Longer while it flies, flatter when it lands or pushes off.</summary>
        static void Stretch(Side s, FlatMotion m, float amount)
        {
            m.tall = new float[m.frames];
            for (int f = 0; f < m.frames; f++) m.tall[f] = 1f;
            if (amount <= 0f || m.frames < 5) return;
            float Height(int f) => (m.loop ? s.height[(f % m.frames + m.frames) % m.frames] : s.height[Mathf.Clamp(f, 0, m.frames - 1)]) / s.leg;
            int step = Mathf.Max(1, Mathf.RoundToInt(s.fps * 0.05f));
            float dt = step / s.fps;
            for (int f = 0; f < m.frames; f++)
            {
                float speed = (Height(f + step) - Height(f - step)) / (2f * dt), push = (Height(f + step) - 2f * Height(f) + Height(f - step)) / (dt * dt);
                m.tall[f] = Mathf.Clamp(1f + amount * (Math.Abs(speed) * 0.07f - Mathf.Max(0f, push) * 0.008f), 1f - 0.25f * amount, 1f + 0.25f * amount);
            }
            m.tall = Smooth(m.tall, s.fps * 0.025f, m.loop);
        }

        /// <summary>How long each step from one frame to the next lasts, in seconds.</summary>
        static float[] Lasts(FlatMotion m, MotionSettings set, int from, float faster)
        {
            int n = m.loop ? m.frames : m.frames - 1;
            var lasts = new float[n];
            for (int i = 0; i < n; i++) lasts[i] = 1f / (m.fps * Mathf.Clamp(set.speed * faster, 0.1f, 5f));
            int a = 0, b = n;
            bool parts = set.HasHit && !m.loop;
            if (parts)
            {
                a = Mathf.Clamp(set.hitFrom - from, 1, Mathf.Max(1, n - 2));
                b = Mathf.Clamp(set.hitTo - from, a + 1, Mathf.Max(a + 1, n - 1));
                if (set.timing && n > 3)
                {
                    for (int i = 0; i < n; i++) lasts[i] = i < a ? Mathf.Max(0.02f, set.windup) / a : i < b ? Mathf.Max(0.02f, set.strike) / (b - a) : Mathf.Max(0.02f, set.recovery) / (n - b);
                }
            }
            // Feet on moving ground need steady time.
            if (set.snappy <= 0f || m.loop && Math.Abs(m.way) > 0.05f) return lasts;
            var busy = new float[n];
            for (int i = 0; i < n; i++)
            {
                int next = (i + 1) % m.frames;
                for (int p = 0; p < Parts.Count; p++) busy[i] += Math.Abs(m.Local(next, p) - m.Local(i, p));
                busy[i] += Math.Abs(m.hips[next].y - m.hips[i].y) * 200f;
            }
            busy = Smooth(busy, m.fps * 0.02f, m.loop);
            // Each part of an attack keeps its length: only the time inside it moves.
            void Within(int start, int end)
            {
                if (end - start < 3) return;
                float mean = 0f, before = 0f, after = 0f;
                for (int i = start; i < end; i++) { mean += busy[i] / (end - start); before += lasts[i]; }
                if (mean < 0.001f) return;
                for (int i = start; i < end; i++)
                {
                    lasts[i] *= Mathf.Clamp((float)Math.Pow((busy[i] + mean * 0.1f) / (mean * 1.1f), -set.snappy * 0.75f), 0.3f, 3.5f);
                    after += lasts[i];
                }
                for (int i = start; i < end; i++) lasts[i] *= before / after;
            }
            if (parts) { Within(0, a); Within(a, b); Within(b, n); } else Within(0, n);
            return lasts;
        }

        /// <summary>The movement as the game shows it: with its final timing, and on the spot if it should be.</summary>
        static FlatMotion Retime(FlatMotion m, float fps, MotionSettings set, int from, float faster)
        {
            var lasts = Lasts(m, set, from, faster);
            var when = new float[lasts.Length + 1];
            for (int i = 0; i < lasts.Length; i++) when[i + 1] = when[i] + lasts[i];
            float seconds = Mathf.Max(0.02f, when[lasts.Length]);
            int n = Mathf.Max(2, Mathf.RoundToInt(seconds * fps) + (m.loop ? 0 : 1));
            // A whole number of frames has to fit, so the last bit goes into the frame rate.
            var o = new FlatMotion { frames = n, loop = m.loop, way = m.way, fps = (m.loop ? n : n - 1) / seconds, groundSpeed = m.way / seconds, turned = new float[n * Parts.Count], hips = new Vector2[n], planted = new bool[n * 2], tall = new float[n], source = new float[n] };
            int a = 0;
            float middle = 0f;
            for (int f = 0; f < n; f++)
            {
                float t = Mathf.Min(seconds, f / o.fps);
                while (a < lasts.Length - 1 && when[a + 1] < t) a++;
                float k = Mathf.Clamp01((t - when[a]) / Mathf.Max(0.000001f, lasts[a]));
                int b = a + 1;
                float round = 0f;
                if (b >= m.frames) { b = 0; round = m.way; }
                var next = new Vector2(m.hips[b].x + round, m.hips[b].y);
                o.source[f] = from + a + k;
                o.hips[f] = m.hips[a] + (next - m.hips[a]) * k;
                o.tall[f] = m.Tall(a) + (m.Tall(b) - m.Tall(a)) * k;
                for (int p = 0; p < Parts.Count; p++)
                {
                    float x = m.Turned(a, p);
                    o.turned[f * Parts.Count + p] = x + (Angles.Near(m.Turned(b, p), x) - x) * k;
                }
                for (int side = 0; side < 2; side++) o.planted[f * 2 + side] = m.planted[(k < 0.5f ? a : b) * 2 + side];
                middle += (o.hips[f].x - o.groundSpeed * t) / n;
            }
            // Only the even part of the way is left to the game. The small to and fro stays, or the feet would slide.
            float start = m.loop ? middle : o.hips[0].x;
            if (set.onTheSpot) for (int f = 0; f < n; f++) o.hips[f].x -= o.groundSpeed * f / o.fps + start;
            for (int f = m.loop ? 0 : 1; f < n; f++)
                for (int side = 0; side < 2; side++)
                    if (o.planted[f * 2 + side] && !o.planted[(f + n - 1) % n * 2 + side]) o.steps.Add((f / o.fps, side));
            if (set.HasHit)
            {
                o.hitFrom = when[Mathf.Clamp(set.hitFrom - from, 0, lasts.Length)];
                o.hitTo = when[Mathf.Clamp(set.hitTo - from, 0, lasts.Length)];
                if (o.hitTo - o.hitFrom < 0.01f) o.hitFrom = o.hitTo = -1f;
            }
            return o;
        }

        /// <summary>
        /// The parts of a jump that a game needs apart, in frames of the mocap: leaving the ground, the highest point and
        /// landing. False = nobody jumps in it.
        /// </summary>
        public static bool FindJump(Recording r, int from, int to, out int leaves, out int top, out int lands)
        {
            var s = LookFromTheSide(r, from, to, true, 0f);
            leaves = top = lands = from;
            int best = 0;
            for (int f = 0; f < s.frames; f++)
            {
                int length = 0;
                while (f + length < s.frames && s.lowNear[f + length] > 0.06f && s.lowFar[f + length] > 0.06f) length++;
                if (length > best) { best = length; leaves = from + f; lands = from + f + length; }
                f += length;
            }
            if (best < s.fps * 0.12f) return false;
            top = leaves;
            for (int f = leaves; f < lands; f++) if (s.height[f - from] > s.height[top - from]) top = f;
            // A piece needs a few frames, even when the file begins or ends in the air.
            leaves = Mathf.Max(from, Mathf.Min(leaves, top - 2));
            lands = Mathf.Min(to, Mathf.Max(lands, top + 2));
            return top > leaves && lands > top;
        }

        /// <summary>Finds when an attack hits: around the fastest moment of a hand or foot.</summary>
        public static bool FindHit(Recording r, int from, int to, out int hitFrom, out int hitTo)
        {
            hitFrom = hitTo = -1;
            if (to - from < 6) return false;
            var fast = new float[to - from + 1];
            foreach (var j in new[] { Joint.LeftHand, Joint.RightHand, Joint.LeftFoot, Joint.RightFoot })
            {
                var one = new float[fast.Length];
                for (int f = 1; f < one.Length; f++) one[f] = ((r[from + f, j] - r[from + f, Joint.Hips]) - (r[from + f - 1, j] - r[from + f - 1, Joint.Hips])).magnitude;
                one = Smooth(one, r.fps * 0.02f, false);
                for (int f = 0; f < one.Length; f++) fast[f] = Mathf.Max(fast[f], one[f]);
            }
            int top = 0;
            for (int f = 1; f < fast.Length; f++) if (fast[f] > fast[top]) top = f;
            int a = top, b = top;
            while (a > 1 && fast[a - 1] > fast[top] * 0.55f) a--;
            while (b < fast.Length - 2 && fast[b + 1] > fast[top] * 0.4f) b++;
            hitFrom = from + a;
            hitTo = from + Mathf.Max(b, a + 1);
            return true;
        }
    }
}

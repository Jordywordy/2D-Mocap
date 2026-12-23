using System;
using UnityEngine;

namespace Mocap2D
{
    /// <summary>Movements that come with the tool, so there's something to try before you look for mocap. Made with sums, so they're free to use.</summary>
    public static class Samples
    {
        public static readonly string[] Names = { "Walk", "Run", "Idle", "Slash attack", "Jump" };
        const float k_Fps = 60f, k_Upper = 0.45f, k_Lower = 0.44f, k_Ankle = 0.08f;

        /// <summary>One pose: hips, leaning, arms and feet. Angles as seen from the side, -90 = hanging down.</summary>
        struct Pose
        {
            public float x, y, lean, head, nearArm, nearFore, farArm, farFore;
            public Vector2 nearFoot, farFoot; // the ball of the foot; x from the hips' starting place
            public float nearPitch, farPitch; // the heel up = negative

            public static Pose Between(Pose a, Pose b, float t)
            {
                float L(float u, float v) => u + (v - u) * t;
                return new Pose
                {
                    x = L(a.x, b.x), y = L(a.y, b.y), lean = L(a.lean, b.lean), head = L(a.head, b.head), nearArm = L(a.nearArm, b.nearArm), nearFore = L(a.nearFore, b.nearFore),
                    farArm = L(a.farArm, b.farArm), farFore = L(a.farFore, b.farFore), nearPitch = L(a.nearPitch, b.nearPitch), farPitch = L(a.farPitch, b.farPitch),
                    nearFoot = a.nearFoot + (b.nearFoot - a.nearFoot) * t, farFoot = a.farFoot + (b.farFoot - a.farFoot) * t,
                };
            }
        }

        public static Recording Make(int which) => which switch
        {
            0 => Build(Names[0], 3f, t => Step(t, 1.05f, 0.62f, 1.35f, false)),
            1 => Build(Names[1], 2f, t => Step(t, 0.66f, 0.36f, 3.6f, true)),
            2 => Build(Names[2], 4f, Idle),
            3 => Build(Names[3], 1.3f, t => Keys(t, s_Slash)),
            _ => Build(Names[4], 1.5f, t => Keys(t, s_Jump)),
        };

        static float Sin(float turns) => (float)Math.Sin(turns * Math.PI * 2.0);
        static float Cos(float turns) => (float)Math.Cos(turns * Math.PI * 2.0);

        static Pose Step(float t, float round, float stand, float speed, bool run)
        {
            float phase = t / round;
            var p = new Pose { x = speed * t, y = run ? 0.86f - 0.035f * Cos(phase * 2f - 0.02f) : 0.945f - 0.018f * Cos(phase * 2f), lean = run ? -11f : -3f, head = run ? 5f : 1f };
            Foot(phase, round, stand, speed, run, out p.nearFoot, out p.nearPitch);
            Foot(phase + 0.5f, round, stand, speed, run, out p.farFoot, out p.farPitch);
            p.nearFoot.x += p.x;
            p.farFoot.x += p.x;
            // Arms go against the legs.
            float swing = Cos(phase - 0.03f), wide = run ? 52f : 27f;
            p.nearArm = -92f - wide * swing + (run ? -6f : 0f);
            p.farArm = -92f + wide * swing + (run ? -6f : 0f);
            p.nearFore = p.nearArm + (run ? 70f - 18f * swing : 22f - 14f * swing);
            p.farFore = p.farArm + (run ? 70f + 18f * swing : 22f + 14f * swing);
            return p;
        }

        static void Foot(float phase, float round, float stand, float speed, bool run, out Vector2 ball, out float pitch)
        {
            phase -= (float)Math.Floor(phase);
            float way = speed * round * stand, front = way * 0.5f + (run ? 0.06f : 0.1f);
            if (phase < stand)
            {
                float t = phase / stand;
                ball = new Vector2(front - way * t, 0f);
                float late = Mathf.Clamp01((t - 0.55f) / 0.45f);
                pitch = t < 0.12f && !run ? 14f * (1f - t / 0.12f) : -late * late * (run ? 52f : 42f);
                return;
            }
            float s = (phase - stand) / (1f - stand);
            // Leaves and arrives at the speed of the ground, so it doesn't stop in the air.
            float v = -speed * round * (1f - stand);
            float s2 = s * s, s3 = s2 * s;
            float x = (2f * s3 - 3f * s2 + 1f) * (front - way) + (s3 - 2f * s2 + s) * v + (3f * s2 - 2f * s3) * front + (s3 - s2) * v;
            float lift = (float)Math.Sin(Math.PI * Math.Pow(s, 0.75)) * (run ? 0.3f : 0.075f);
            ball = new Vector2(x, lift * lift / (lift + 0.01f));
            float from = run ? -52f : -42f, to = run ? 0f : 14f, k = s * s * (3f - 2f * s);
            pitch = from + (to - from) * k + (run ? -30f * (float)Math.Sin(Math.PI * s) * (1f - s) : 0f);
        }

        static Pose Idle(float t)
        {
            float b = Sin(t / 2f), l = Sin(t / 2f - 0.12f);
            return new Pose
            {
                x = 0.006f * Sin(t / 4f), y = 0.93f + 0.008f * b, lean = -4f + 1.2f * b, head = 2f - 1.5f * l, nearArm = -98f + 2.5f * l, nearFore = -72f + 4f * l, farArm = -84f + 2.5f * l, farFore = -58f + 4f * l,
                nearFoot = new Vector2(-0.02f, 0f), farFoot = new Vector2(0.28f, 0f),
            };
        }

        static Pose P(float x, float y, float lean, float head, float na, float nf, float fa, float ff, float nx, float ny, float np, float fx, float fy, float fp) => new Pose
        {
            x = x, y = y, lean = lean, head = head, nearArm = na, nearFore = nf, farArm = fa, farFore = ff, nearFoot = new Vector2(nx, ny), nearPitch = np, farFoot = new Vector2(fx, fy), farPitch = fp,
        };

        static readonly (float, Pose)[] s_Slash =
        {
            (0f, P(0f, 0.93f, -4f, 2f, -98f, -72f, -84f, -58f, -0.05f, 0f, 0f, 0.28f, 0f, 0f)),
            (0.15f, P(0f, 0.93f, -4f, 2f, -98f, -72f, -84f, -58f, -0.05f, 0f, 0f, 0.28f, 0f, 0f)),
            (0.42f, P(-0.08f, 0.84f, 10f, -8f, 118f, 172f, -60f, -5f, -0.05f, 0f, 0f, 0.28f, 0f, 0f)),
            (0.5f, P(0.02f, 0.84f, 2f, -3f, 110f, 135f, -70f, -20f, -0.05f, 0f, -15f, 0.4f, 0.09f, 8f)),
            (0.6f, P(0.24f, 0.76f, -22f, 14f, -28f, -18f, -130f, -105f, -0.05f, 0f, -38f, 0.68f, 0f, 0f)),
            (0.72f, P(0.27f, 0.74f, -27f, 18f, -72f, -58f, -140f, -118f, -0.05f, 0f, -42f, 0.68f, 0f, 0f)),
            (0.88f, P(0.27f, 0.75f, -24f, 16f, -76f, -60f, -135f, -110f, -0.05f, 0f, -40f, 0.68f, 0f, 0f)),
            (1.12f, P(0.34f, 0.93f, -4f, 2f, -98f, -72f, -84f, -58f, 0.35f, 0f, 0f, 0.68f, 0f, 0f)),
            (1.3f, P(0.34f, 0.93f, -4f, 2f, -98f, -72f, -84f, -58f, 0.35f, 0f, 0f, 0.68f, 0f, 0f)),
        };

        static readonly (float, Pose)[] s_Jump =
        {
            (0f, P(0f, 0.93f, -4f, 2f, -98f, -72f, -84f, -58f, 0.05f, 0f, 0f, 0.25f, 0f, 0f)),
            (0.12f, P(0f, 0.93f, -4f, 2f, -98f, -72f, -84f, -58f, 0.05f, 0f, 0f, 0.25f, 0f, 0f)),
            (0.35f, P(0.02f, 0.6f, -34f, 22f, -150f, -130f, -145f, -125f, 0.05f, 0f, -8f, 0.25f, 0f, 0f)),
            (0.47f, P(0.16f, 0.98f, -6f, 8f, 20f, 60f, 10f, 50f, 0.05f, 0f, -58f, 0.25f, 0f, -52f)),
            (0.62f, P(0.38f, 1.28f, -6f, 4f, 45f, 80f, 25f, 65f, 0.1f, 0.42f, -45f, 0.62f, 0.62f, -15f)),
            (0.78f, P(0.6f, 1.38f, -10f, 2f, 15f, 50f, -20f, 25f, 0.38f, 0.58f, -35f, 0.86f, 0.72f, -10f)),
            (0.95f, P(0.84f, 1.12f, -8f, -2f, -10f, 30f, -30f, 15f, 0.82f, 0.22f, 5f, 1.08f, 0.24f, 8f)),
            (1.04f, P(0.95f, 0.86f, -14f, 4f, -40f, 0f, -55f, -10f, 0.95f, 0f, 0f, 1.15f, 0f, 0f)),
            (1.16f, P(1f, 0.64f, -32f, 18f, -110f, -70f, -100f, -60f, 0.95f, 0f, 0f, 1.15f, 0f, 0f)),
            (1.4f, P(0.95f, 0.93f, -4f, 2f, -98f, -72f, -84f, -58f, 0.95f, 0f, 0f, 1.15f, 0f, 0f)),
            (1.5f, P(0.95f, 0.93f, -4f, 2f, -98f, -72f, -84f, -58f, 0.95f, 0f, 0f, 1.15f, 0f, 0f)),
        };

        static Pose Keys(float t, (float time, Pose pose)[] keys)
        {
            for (int i = 1; i < keys.Length; i++)
            {
                if (t > keys[i].time) continue;
                float k = Mathf.Clamp01((t - keys[i - 1].time) / (keys[i].time - keys[i - 1].time));
                return Pose.Between(keys[i - 1].pose, keys[i].pose, k * k * (3f - 2f * k));
            }
            return keys[keys.Length - 1].pose;
        }

        static Recording Build(string name, float seconds, Func<float, Pose> pose)
        {
            int n = Mathf.RoundToInt(seconds * k_Fps) + 1;
            var r = new Recording { name = name, fps = k_Fps, frames = n, at = new Vector3[n * Recording.Joints] };
            for (int j = 0; j < r.has.Length; j++) r.has[j] = true;
            var rest = new Pose { y = 0.97f, nearArm = -90f, nearFore = -90f, farArm = -90f, farFore = -90f, nearFoot = new Vector2(0.12f, 0f), farFoot = new Vector2(0.12f, 0f) };
            Write(rest, r.rest, 0);
            for (int f = 0; f < n; f++) Write(pose(f / k_Fps), r.at, f * Recording.Joints);
            return r;
        }

        static void Write(Pose p, Vector3[] to, int at)
        {
            void Set(Joint j, Vector2 v, float z) => to[at + (int)j] = new Vector3(v.x, v.y, z);
            Vector2 Along(float length, float angle) => Angles.Turn(new Vector2(length, 0f), angle);
            var hips = new Vector2(p.x, p.y);
            var neck = hips + Along(0.5f, 90f + p.lean);
            Set(Joint.Hips, hips, 0f);
            Set(Joint.Spine, hips + Along(0.12f, 90f + p.lean * 0.6f), 0f);
            Set(Joint.Neck, neck, 0f);
            Set(Joint.Head, neck + Along(0.1f, 90f + p.lean + p.head), 0f);
            Set(Joint.HeadTop, neck + Along(0.3f, 90f + p.lean + p.head), 0f);
            for (int side = 0; side < 2; side++)
            {
                bool near = side == 0;
                float z = near ? -1f : 1f; // right = towards the viewer
                int arm = near ? (int)Joint.RightArm : (int)Joint.LeftArm, leg = near ? (int)Joint.RightLeg : (int)Joint.LeftLeg;
                float a = near ? p.nearArm : p.farArm, b = near ? p.nearFore : p.farFore;
                var shoulder = neck - Along(0.05f, 90f + p.lean);
                var elbow = shoulder + Along(0.28f, a);
                var wrist = elbow + Along(0.26f, b);
                Set((Joint)arm, shoulder, z * 0.18f);
                Set((Joint)(arm + 1), elbow, z * 0.22f);
                Set((Joint)(arm + 2), wrist, z * 0.2f);
                Set((Joint)(arm + 3), wrist + Along(0.1f, b + 8f), z * 0.19f);
                var ball = near ? p.nearFoot : p.farFoot;
                float pitch = near ? p.nearPitch : p.farPitch;
                var ankle = ball + new Vector2(0f, 0.02f) - Angles.Turn(new Vector2(0.13f, 0.02f - k_Ankle), pitch);
                Flattener.Reach(ankle - hips, k_Upper, k_Lower, out float thigh, out float shin);
                var knee = hips + Along(k_Upper, thigh);
                ankle = knee + Along(k_Lower, shin);
                Set((Joint)leg, hips, z * 0.09f);
                Set((Joint)(leg + 1), knee, z * 0.1f);
                Set((Joint)(leg + 2), ankle, z * 0.1f);
                Set((Joint)(leg + 3), ankle + Angles.Turn(new Vector2(0.13f, 0.02f - k_Ankle), pitch), z * 0.11f);
            }
        }
    }
}

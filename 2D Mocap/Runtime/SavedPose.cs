using System;
using UnityEngine;

namespace Mocap2D
{
    /// <summary>A pose you can use again, on any character.</summary>
    public class SavedPose : ScriptableObject
    {
        [Tooltip("Which way every part points, in degrees.")] public float[] points = new float[Parts.Count];
        [Tooltip("The height of the hips, in leg lengths.")] public float hips = 1.2f;

        public void Take(FlatMotion m, Body body, int frame)
        {
            points = new float[Parts.Count];
            for (int i = 0; i < Parts.Count; i++) points[i] = m.Turned(frame, i) + body.drawn[i];
            hips = m.hips[frame].y / body.LegLength;
        }

        /// <summary>Changes a fix so that the frame it belongs to shows this pose.</summary>
        public void PutInto(PoseFix fix, FlatMotion now, Body body, int frame) => PutInto(points, hips, fix, now, body, frame);

        public static void PutInto(float[] points, float hips, PoseFix fix, FlatMotion now, Body body, int frame)
        {
            var add = new float[Parts.Count];
            for (int i = 0; i < Parts.Count; i++)
            {
                add[i] = Angles.Near(points[i] - body.drawn[i] - now.Turned(frame, i), 0f);
                fix.turn[i] += add[i] - (Parts.Parent(i) < 0 ? 0f : add[Parts.Parent(i)]);
            }
            fix.hips.y += hips - now.hips[frame].y / body.LegLength;
        }
    }

    /// <summary>Poses that come with the tool, taken from the samples.</summary>
    public static class ReadyPoses
    {
        public static readonly string[] Names = { "Ready", "Wind-up", "Strike", "Crouch", "Jump up", "In the air" };
        static readonly (int sample, float seconds)[] k_From = { (3, 0.05f), (3, 0.42f), (3, 0.62f), (4, 0.36f), (4, 0.49f), (4, 0.78f) };

        public static void Get(int which, Body body, out float[] points, out float hips)
        {
            var r = Samples.Make(k_From[which].sample);
            var m = Flattener.Flatten(r, new MotionSettings { from = 0, to = r.frames - 1, smooth = 0f }, body);
            int f = Mathf.Clamp(Mathf.RoundToInt(k_From[which].seconds * m.fps), 0, m.frames - 1);
            points = new float[Parts.Count];
            for (int i = 0; i < Parts.Count; i++) points[i] = m.Turned(f, i) + body.drawn[i];
            hips = Mathf.Min(m.hips[f].y / body.LegLength, body.HipsHeight / body.LegLength);
        }
    }
}

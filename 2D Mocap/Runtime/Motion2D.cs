using System;
using System.Collections.Generic;
using UnityEngine;

namespace Mocap2D
{
    public enum MoveKind { Idle, Walk, Run, Jump, Attack, Other }

    /// <summary>Everything you can adjust about a motion. Changing it never touches the mocap itself.</summary>
    [Serializable]
    public class MotionSettings
    {
        public MoveKind kind = MoveKind.Other;
        [Tooltip("The first and last frame that are used.")] public int from, to = int.MaxValue;
        [Tooltip("Repeats without a jump.")] public bool loop;
        [Tooltip("Speeds the whole movement up or slows it down.")] [Range(0.25f, 4f)] public float speed = 1f;
        [Tooltip("Takes out the small trembling of mocap. Too much makes it soft.")] [Range(0f, 1f)] public float smooth = 0.2f;
        [Tooltip("Turns the body a little towards (or away from) the viewer.")] [Range(-60f, 60f)] public float turn;
        [Tooltip("Keeps the body side-on, even when the actor turns round.")] public bool followTurns = true;
        [Tooltip("Planted feet stay where they are.")] public bool plantFeet = true;
        [Tooltip("The movement stays on the spot, and the game moves the hero.")] public bool onTheSpot = true;
        [Tooltip("For jumps: the feet stay at the ground, because the game lifts the hero.")] public bool stayLow;
        [Tooltip("Bigger poses.")] [Range(0.5f, 1.6f)] public float strength = 1f;

        [Tooltip("Holds the poses longer and moves faster between them, as in hand-drawn animation. Not for walking, where the feet have to match the ground.")] [Range(0f, 1f)] public float snappy;
        [Tooltip("The body gets longer when it flies up and flatter when it lands.")] [Range(0f, 1f)] public float stretch;
        [Tooltip("The frames of the mocap between which an attack hits.")] public int hitFrom = -1, hitTo = -1;
        [Tooltip("The three parts of an attack last as long as you say.")] public bool timing;
        [Tooltip("In seconds.")] public float windup = 0.25f, strike = 0.07f, recovery = 0.3f;
        [Tooltip("Poses you changed by hand.")] public List<PoseFix> fixes = new List<PoseFix>();

        /// <summary>The same settings to change for one use. The fixed poses are shared.</summary>
        public MotionSettings Copy() => (MotionSettings)MemberwiseClone();

        public bool HasHit => kind == MoveKind.Attack && hitTo > hitFrom && hitFrom >= 0;
    }

    /// <summary>One pose that was changed by hand. The change fades in before it and out after it.</summary>
    [Serializable]
    public class PoseFix
    {
        [Tooltip("The frame of the mocap.")] public float at;
        [Tooltip("How long the change fades in and out, in seconds.")] public float reach = 0.2f;
        [Tooltip("The change counts for the whole movement.")] public bool always;
        [Tooltip("How far each part is turned, on top of the part it hangs on.")] public float[] turn = new float[Parts.Count];
        [Tooltip("How far the whole body is moved, in leg lengths.")] public Vector2 hips;

        /// <summary>Turns a part by this much, and everything that hangs on it unless <paramref name="alone"/>.</summary>
        public void Turn(int part, float degrees, bool alone)
        {
            turn[part] += degrees;
            if (!alone) return;
            for (int i = 0; i < Parts.Count; i++) if (Parts.Parent(i) == part) turn[i] -= degrees;
        }
    }

    /// <summary>A movement for a drawn body: how far each part is turned from how it's drawn, and where the hips are.</summary>
    [Serializable]
    public class FlatMotion
    {
        public float fps = 30f;
        public int frames;
        public bool loop;
        public float[] turned = Array.Empty<float>(); // frames x parts, as seen on the screen
        public Vector2[] hips = Array.Empty<Vector2>();
        /// <summary>Whether the near and far foot are planted.</summary>
        public bool[] planted = Array.Empty<bool>();
        /// <summary>How fast the game has to move the hero for the feet to match the ground, in units per second.</summary>
        public float groundSpeed;

        /// <summary>How far the body gets forward from its beginning to its end.</summary>
        public float way;
        /// <summary>How much longer (above 1) or flatter (below 1) the body is.</summary>
        public float[] tall = Array.Empty<float>();
        /// <summary>The frame of the mocap that each frame shows.</summary>
        public float[] source = Array.Empty<float>();
        /// <summary>When an attack begins and stops hitting, in seconds. -1 = it doesn't hit.</summary>
        public float hitFrom = -1f, hitTo = -1f;
        /// <summary>When a foot lands, in seconds. Side 0 = near, 1 = far.</summary>
        public List<(float time, int side)> steps = new List<(float, int)>();

        public float Seconds => frames / fps;
        public float Tall(int frame) => tall.Length > frame ? tall[frame] : 1f;
        /// <summary>Where a point of the body is when it's stretched or squashed.</summary>
        public Vector2 Stretched(Vector2 p, int frame)
        {
            float t = Tall(frame);
            return t == 1f ? p : new Vector2(hips[frame].x + (p.x - hips[frame].x) / t, p.y * t);
        }
        /// <summary>The frame that shows a frame of the mocap best.</summary>
        public int FrameOf(float mocapFrame)
        {
            int best = 0;
            for (int f = 1; f < source.Length; f++) if (Math.Abs(source[f] - mocapFrame) < Math.Abs(source[best] - mocapFrame)) best = f;
            return best;
        }
        public float Turned(int frame, int part) => turned[frame * Parts.Count + part];

        /// <summary>The angle a part's own Transform needs: its turn without what the part before it already turned.</summary>
        public float Local(int frame, int part)
        {
            int p = Parts.Parent(part);
            return p < 0 ? Turned(frame, part) : Turned(frame, part) - Turned(frame, p);
        }

        /// <summary>Where every part's joint is.</summary>
        public void Joints(Body body, int frame, Vector2[] into)
        {
            for (int i = 0; i < Parts.Count; i++)
            {
                int p = Parts.Parent(i);
                into[i] = p < 0 ? hips[frame] : into[p] + Angles.Turn(body.onParent[i], Turned(frame, p));
            }
        }
    }
}

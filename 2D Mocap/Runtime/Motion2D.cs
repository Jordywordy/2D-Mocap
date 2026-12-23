using System;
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

        public MotionSettings Copy() => (MotionSettings)MemberwiseClone();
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

        public float Seconds => frames / fps;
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

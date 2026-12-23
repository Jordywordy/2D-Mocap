using System;
using UnityEngine;

namespace Mocap2D
{
    /// <summary>
    /// How a character carries itself. It belongs to the drawing, not to the movement, so one walk looks different on
    /// every character. All angles are in degrees.
    /// </summary>
    [Serializable]
    public class Attitude
    {
        [Tooltip("What it's called, only for you.")] public string name = "Normal";
        [Tooltip("How much of it.")] [Range(0f, 1.5f)] public float amount = 1f;
        [Tooltip("The upper body leans forward (or back).")] [Range(-25f, 40f)] public float lean;
        [Tooltip("The head is held up (or hangs down).")] [Range(-40f, 40f)] public float head;
        [Tooltip("The arms are carried in front of the body (or behind it).")] [Range(-30f, 60f)] public float arms;
        [Tooltip("The elbows are bent more.")] [Range(-10f, 80f)] public float elbows;
        [Tooltip("The knees stay bent, so the body is lower. In leg lengths.")] [Range(0f, 0.35f)] public float crouch;
        [Tooltip("How far the arms swing while walking. 1 = as in the mocap.")] [Range(0f, 2f)] public float swing = 1f;
        [Tooltip("How long the steps are. 1 = as in the mocap.")] [Range(0.5f, 1.5f)] public float steps = 1f;
        [Tooltip("How much the body goes up and down. 1 = as in the mocap.")] [Range(0f, 2.5f)] public float bounce = 1f;
        [Tooltip("The speed of standing, walking and running. Attacks keep their own time.")] [Range(0.5f, 1.5f)] public float speed = 1f;

        public static readonly string[] Names = { "Normal", "Heavy brute", "Sneaky", "Tired", "Proud" };

        public static Attitude Ready(int which)
        {
            switch (which)
            {
                case 1: return new Attitude { name = Names[1], lean = 17f, head = 6f, arms = 10f, elbows = 10f, crouch = 0.07f, swing = 0.75f, steps = 0.9f, bounce = 1.7f, speed = 0.78f };
                case 2: return new Attitude { name = Names[2], lean = 24f, head = 18f, arms = 24f, elbows = 58f, crouch = 0.19f, swing = 0.35f, steps = 1.12f, bounce = 0.35f, speed = 0.8f };
                case 3: return new Attitude { name = Names[3], lean = 17f, head = -20f, arms = 8f, elbows = -4f, crouch = 0.06f, swing = 0.5f, steps = 0.72f, bounce = 0.7f, speed = 0.72f };
                case 4: return new Attitude { name = Names[4], lean = -8f, head = 8f, arms = -8f, elbows = 6f, crouch = 0f, swing = 1.25f, steps = 1.05f, bounce = 1.25f, speed = 0.94f };
                default: return new Attitude();
            }
        }

        public Attitude Copy() => (Attitude)MemberwiseClone();

        /// <summary>Whether it changes nothing.</summary>
        public bool IsPlain => amount <= 0f || lean == 0f && head == 0f && arms == 0f && elbows == 0f && crouch == 0f && swing == 1f && steps == 1f && bounce == 1f && speed == 1f;

        /// <summary>A number that is 1 when nothing changes, with the amount counted in.</summary>
        public float Much(float value, float least) => Mathf.Max(least, 1f + (value - 1f) * amount);
    }
}

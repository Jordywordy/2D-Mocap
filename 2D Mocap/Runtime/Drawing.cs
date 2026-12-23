using System;
using System.Collections.Generic;
using UnityEngine;

namespace Mocap2D
{
    /// <summary>The parts a body is drawn in. Near = closer to the viewer when the character faces right.</summary>
    public enum Part
    {
        Hips, Chest, Head,
        NearUpperArm, NearLowerArm, NearHand, FarUpperArm, FarLowerArm, FarHand,
        NearUpperLeg, NearLowerLeg, NearFoot, FarUpperLeg, FarLowerLeg, FarFoot,
    }

    public static class Parts
    {
        public const int Count = 15;
        static readonly int[] k_Parents = { -1, 0, 1, 1, 3, 4, 1, 6, 7, 0, 9, 10, 0, 12, 13 };
        // From back to front.
        static readonly int[] k_Order = { 350, 400, 380, 500, 520, 540, 100, 110, 120, 300, 290, 280, 200, 190, 180 };
        static readonly string[] k_Names = { "Hips", "Chest", "Head", "Near upper arm", "Near forearm", "Near hand", "Far upper arm", "Far forearm", "Far hand", "Near thigh", "Near shin", "Near foot", "Far thigh", "Far shin", "Far foot" };
        static readonly string[] k_Joints = { "Middle of the hips", "Waist", "Neck", "Near shoulder", "Near elbow", "Near wrist", "Far shoulder", "Far elbow", "Far wrist", "Near hip", "Near knee", "Near ankle", "Far hip", "Far knee", "Far ankle" };

        /// <summary>The part this one hangs on (-1 = none).</summary>
        public static int Parent(int part) => k_Parents[part];
        public static int Order(int part) => k_Order[part];
        public static string Name(int part) => k_Names[part];
        /// <summary>What the joint at the start of a part is called.</summary>
        public static string JointName(int part) => k_Joints[part];

        /// <summary>The next part along an arm or leg (upper arm: forearm), or -1.</summary>
        public static int Next(int part) => part >= 3 && part % 3 != 2 ? part + 1 : part == 0 ? 1 : part == 1 ? 2 : -1;
        public static bool IsFoot(int part) => part == (int)Part.NearFoot || part == (int)Part.FarFoot;
        public static bool IsHand(int part) => part == (int)Part.NearHand || part == (int)Part.FarHand;
    }

    /// <summary>One drawn part: its place in the picture and its joints, in pixels from the picture's bottom left.</summary>
    [Serializable]
    public class DrawnPart
    {
        public Part part;
        [Tooltip("Where the part is in the picture.")] public Rect area;
        [Tooltip("The joint it turns around.")] public Vector2 joint;
        [Tooltip("The point on the part before it where that joint sits (an elbow is at the end of the upper arm).")] public Vector2 onParent;
        [Tooltip("The far end of a hand, foot or head: which way it points.")] public Vector2 tip;
        [Tooltip("The cut-out picture of this part. Swap it for another one to change what the character wears.")] public Sprite sprite;
        public Color tint = Color.white;
        [Tooltip("Nothing was painted here, so it's left out.")] public bool hidden;
        [Tooltip("Nothing was painted here, so the near side's picture is used, a little darker.")] public bool borrowed;
    }

    /// <summary>A character drawn in parts, with its joints. Made from the drawing template in the 2D Mocap window.</summary>
    [CreateAssetMenu(menuName = "2D Mocap/Drawing", fileName = "Drawing")]
    public class Drawing : ScriptableObject
    {
        [Tooltip("The painted template. All places below are in the template's own size, 2048 x 2048, however big the picture is.")] public Texture2D picture;
        [Tooltip("How tall the character is in the game, in units (tiles).")] [Min(0.1f)] public float tall = 1.8f;
        public List<DrawnPart> parts = new List<DrawnPart>();
        public GameObject character;
        [Tooltip("Weapons, capes, ponytails and whatever else hangs on the body.")] public List<Extra> extras = new List<Extra>();
        [Tooltip("Other clothes, armour or colours. Each is a template on which only the parts that change are painted.")] public List<Outfit> outfits = new List<Outfit>();

        [Tooltip("How it carries itself. Every movement looks a little different because of it.")] public Attitude attitude = new Attitude();
        [Tooltip("Which movement is used for what in the toolkit.")] public List<Cast> casts = new List<Cast>();

        public DrawnPart this[int part] => parts[part];

        /// <summary>Every part once and in order, whatever happened to the list.</summary>
        public void Tidy()
        {
            var list = new List<DrawnPart>();
            var usual = Template.Parts();
            for (int i = 0; i < Mocap2D.Parts.Count; i++) list.Add(parts.Find(p => p != null && (int)p.part == i) ?? usual[i]);
            parts = list;
        }
    }

    /// <summary>One movement and what it's for, such as the hero's run.</summary>
    [Serializable]
    public class Cast
    {
        [Tooltip("Hero, enemy or boss, and which of its animations.")] public string role;
        [Tooltip("Empty = you chose to leave it out.")] public Movement movement;
    }

    public enum ExtraPlace { InFrontOfPart, BehindPart, BehindEverything }

    /// <summary>A picture that hangs on a part of the body: a sword in the hand, a cape on the chest.</summary>
    [Serializable]
    public class Extra
    {
        public string name = "Weapon";
        public Texture2D picture;
        public Part part = Part.NearHand;
        [Tooltip("The point of the picture that's held or tied, from 0 to 1.")] public Vector2 grip = new Vector2(0.5f, 0.1f);
        [Tooltip("Where on the body, in pixels of the template from the part's joint.")] public Vector2 place;
        public float angle;
        [Tooltip("How tall the picture is in the game, in units (tiles).")] [Min(0.05f)] public float tall = 1f;
        public ExtraPlace layer = ExtraPlace.BehindPart;
        public bool hidden;
        [Tooltip("Hangs down and swings by itself.")] public bool swings;
        [Tooltip("0 = thin cloth, 1 = stiff leather.")] [Range(0f, 1f)] public float stiff = 0.3f;
        [Tooltip("0 = floats like silk, 1 = falls like a chain.")] [Range(0f, 1f)] public float weight = 0.5f;
        [Tooltip("A painted swoosh follows it while it hits.")] public bool trail;
        [Tooltip("The end of the blade, from 0 to 1.")] public Vector2 tip = new Vector2(0.5f, 1f);
        public Color trailColor = new Color(1f, 0.97f, 0.85f, 0.75f);

        public int Order(int number) => layer == ExtraPlace.BehindEverything ? 10 + number : Parts.Order((int)part) + (layer == ExtraPlace.InFrontOfPart ? 1 + number % 5 : -1 - number % 4);
        [Tooltip("The picture's width divided by its height.")] public float ratio = 1f;
        public float Wide => tall * ratio;
    }

    /// <summary>Other pictures for some or all parts.</summary>
    [Serializable]
    public class Outfit
    {
        public string name = "Outfit";
        public Texture2D picture;
        public bool[] has = new bool[Parts.Count];
        public Sprite[] sprites = new Sprite[Parts.Count];
    }

    /// <summary>The drawing template: where each part goes, so that a picture painted on it needs no setting up.</summary>
    public static class Template
    {
        public const int Size = 2048;

        /// <summary>The parts as the template has them, on a picture of 2048 x 2048.</summary>
        public static List<DrawnPart> Parts()
        {
            var list = new List<DrawnPart>();
            // All numbers from the top left, as in a drawing program; turned round at the end.
            void Add(Part p, float x, float y, float w, float h, float jx, float jy, float px, float py, float tx, float ty) => list.Add(new DrawnPart
            {
                part = p, area = new Rect(x, Size - y - h, w, h), joint = new Vector2(jx, Size - jy), onParent = new Vector2(px, Size - py), tip = new Vector2(tx, Size - ty),
            });
            Add(Part.Hips, 1080f, 150f, 420f, 340f, 1290f, 320f, 0f, 0f, 1290f, 200f);
            Add(Part.Chest, 580f, 90f, 440f, 480f, 800f, 490f, 1290f, 225f, 800f, 160f);
            Add(Part.Head, 80f, 70f, 440f, 480f, 285f, 470f, 800f, 165f, 285f, 120f);
            for (int side = 0; side < 2; side++)
            {
                float y = side == 0 ? 640f : 1240f;
                bool near = side == 0;
                Add(near ? Part.NearUpperArm : Part.FarUpperArm, 80f, y, 220f, 400f, 190f, y + 80f, near ? 770f : 840f, 235f, 190f, y + 320f);
                Add(near ? Part.NearLowerArm : Part.FarLowerArm, 350f, y, 220f, 400f, 460f, y + 80f, 190f, y + 320f, 460f, y + 310f);
                Add(near ? Part.NearHand : Part.FarHand, 620f, y, 220f, 260f, 730f, y + 60f, 460f, y + 310f, 730f, y + 200f);
                Add(near ? Part.NearUpperLeg : Part.FarUpperLeg, 890f, y, 280f, 480f, 1030f, y + 100f, near ? 1265f : 1320f, 375f, 1030f, y + 390f);
                Add(near ? Part.NearLowerLeg : Part.FarLowerLeg, 1220f, y, 260f, 480f, 1350f, y + 90f, 1030f, y + 390f, 1350f, y + 385f);
                Add(near ? Part.NearFoot : Part.FarFoot, 1530f, y, 400f, 260f, 1640f, y + 90f, 1350f, y + 385f, 1850f, y + 190f);
            }
            list.Sort((a, b) => a.part.CompareTo(b.part));
            return list;
        }
    }

    /// <summary>The measurements of a drawn body, in units, ready for the sums. Angles are in degrees, turning left (counter-clockwise).</summary>
    public class Body
    {
        /// <summary>From a part's own joint to where each part hangs on it.</summary>
        public readonly Vector2[] onParent = new Vector2[Parts.Count];
        /// <summary>Which way each part points as drawn.</summary>
        public readonly float[] drawn = new float[Parts.Count];
        public readonly float[] length = new float[Parts.Count];
        /// <summary>From the ankle to the heel and to the ball of the foot, on the sole.</summary>
        public readonly Vector2[] heel = new Vector2[2], ball = new Vector2[2];
        public float perPixel;
        /// <summary>How it carries itself. Null = as in the mocap.</summary>
        public Attitude attitude;

        public float LegLength => (length[(int)Part.NearUpperLeg] + length[(int)Part.NearLowerLeg] + length[(int)Part.FarUpperLeg] + length[(int)Part.FarLowerLeg]) * 0.5f;
        public float AnkleHeight => -(ball[0].y + ball[1].y) * 0.5f;
        /// <summary>How high the middle of the hips is when standing straight.</summary>
        public float HipsHeight => AnkleHeight + LegLength - (onParent[(int)Part.NearUpperLeg].y + onParent[(int)Part.FarUpperLeg].y) * 0.5f;

        public static Body Of(Drawing d)
        {
            var b = From(d.parts, d.tall);
            b.attitude = d.attitude;
            return b;
        }

        public static Body From(IList<DrawnPart> parts, float tall)
        {
            var b = new Body();
            // First in pixels: how tall is the character when standing?
            b.Measure(parts, 1f);
            float pixels = b.HipsHeight + b.onParent[(int)Part.Chest].y + b.onParent[(int)Part.Head].y + Mathf.Max(1f, parts[(int)Part.Head].area.yMax - parts[(int)Part.Head].joint.y) * 0.93f;
            b.Measure(parts, tall / Mathf.Max(1f, pixels));
            return b;
        }

        void Measure(IList<DrawnPart> parts, float scale)
        {
            perPixel = scale;
            for (int i = 0; i < Parts.Count; i++)
            {
                int p = Parts.Parent(i), next = Parts.Next(i);
                onParent[i] = p < 0 ? Vector2.zero : (parts[i].onParent - parts[p].joint) * scale;
                var along = ((next >= 0 ? parts[next].onParent : parts[i].tip) - parts[i].joint) * scale;
                length[i] = Mathf.Max(0.0001f, along.magnitude);
                drawn[i] = Angles.Of(along);
            }
            for (int s = 0; s < 2; s++)
            {
                var foot = parts[s == 0 ? (int)Part.NearFoot : (int)Part.FarFoot];
                float sole = foot.tip.y - k_Toes;
                ball[s] = new Vector2((foot.tip.x - foot.joint.x) * 0.88f, sole - foot.joint.y) * scale;
                heel[s] = new Vector2(-(foot.tip.x - foot.joint.x) * 0.25f, sole - foot.joint.y) * scale;
            }
        }

        /// <summary>The point on the toes is this far above the ground, in pixels of the template.</summary>
        const float k_Toes = 10f;
    }

    public static class Angles
    {
        const float k_Degrees = 57.29578f;
        public static float Of(Vector2 v) => (float)Math.Atan2(v.y, v.x) * k_Degrees;
        public static Vector2 Turn(Vector2 v, float degrees)
        {
            float r = degrees / k_Degrees, s = (float)Math.Sin(r), c = (float)Math.Cos(r);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }
        /// <summary>The same angle, as close as possible to another one.</summary>
        public static float Near(float angle, float to) => angle - 360f * (float)Math.Floor((angle - to) / 360f + 0.5f);
    }
}

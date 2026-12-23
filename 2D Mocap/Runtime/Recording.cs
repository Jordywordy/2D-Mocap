using System;
using System.Collections.Generic;
using UnityEngine;

namespace Mocap2D
{
    /// <summary>The joints of a body that are used from a mocap file.</summary>
    public enum Joint
    {
        Hips, Spine, Neck, Head, HeadTop,
        LeftArm, LeftElbow, LeftHand, LeftFingers, RightArm, RightElbow, RightHand, RightFingers,
        LeftLeg, LeftKnee, LeftFoot, LeftToes, RightLeg, RightKnee, RightFoot, RightToes,
    }

    /// <summary>A movement: where the body's joints are, frame by frame. Left and right are the body's own.</summary>
    [Serializable]
    public class Recording
    {
        public const int Joints = 21;

        public string name = "";
        public float fps = 30f;
        public int frames;
        public Vector3[] at = Array.Empty<Vector3>(); // frames x Joints
        public Vector3[] rest = new Vector3[Joints];   // the pose the skeleton was made in
        public bool[] has = new bool[Joints];
        [Tooltip("BVH files measure to the left where Unity measures to the right.")] public bool mirrored;

        public Vector3 this[int frame, Joint joint] => at[frame * Joints + (int)joint];
        public bool Has(Joint joint) => has[(int)joint];
        public float Seconds => frames / fps;

        /// <summary>Takes the used joints out of a BVH file. <paramref name="map"/>: for each Joint its number in the file, or -1.</summary>
        public static Recording From(BvhFile file, int[] map, string name)
        {
            var all = new Vector3[file.names.Count];
            return From(file.Frames, 1f / file.FrameTime, map, name, true, f => { file.Positions(f, all); return all; });
        }

        /// <summary>The same for any source that can say where all its joints are in a frame (-1 = at rest).</summary>
        public static Recording From(int frames, float fps, int[] map, string name, bool mirrored, Func<int, Vector3[]> positions)
        {
            var r = new Recording { name = name, frames = frames, fps = fps, at = new Vector3[frames * Joints], mirrored = mirrored };
            for (int f = -1; f < frames; f++)
            {
                var all = positions(f);
                for (int j = 0; j < Joints; j++)
                {
                    r.has[j] = map[j] >= 0;
                    if (map[j] < 0) continue;
                    if (f < 0) r.rest[j] = all[map[j]]; else r.at[f * Joints + j] = all[map[j]];
                }
            }
            r.FillIn();
            return r;
        }

        /// <summary>Joints that a file doesn't have get a sensible place, so the rest needn't care.</summary>
        void FillIn()
        {
            void Middle(Joint to, Joint a, Joint b, float t)
            {
                if (Has(to)) return;
                rest[(int)to] = rest[(int)a] + (rest[(int)b] - rest[(int)a]) * t;
                for (int f = 0; f < frames; f++) at[f * Joints + (int)to] = this[f, a] + (this[f, b] - this[f, a]) * t;
            }
            Middle(Joint.Hips, Joint.LeftLeg, Joint.RightLeg, 0.5f);
            Middle(Joint.Neck, Joint.LeftArm, Joint.RightArm, 0.5f);
            Middle(Joint.Spine, Joint.Hips, Joint.Neck, 0.35f);
            Middle(Joint.Head, Joint.Spine, Joint.Neck, 1.15f);
            Middle(Joint.HeadTop, Joint.Neck, Joint.Head, 2f);
            Middle(Joint.LeftFingers, Joint.LeftElbow, Joint.LeftHand, 1.3f);
            Middle(Joint.RightFingers, Joint.RightElbow, Joint.RightHand, 1.3f);
        }

        /// <summary>The length of a stretched leg, the ruler for everything else.</summary>
        public float LegLength()
        {
            float sum = 0f;
            for (int i = 0; i < 9 && frames > 0; i++)
            {
                int f = i * (frames - 1) / 8;
                sum += (this[f, Joint.LeftKnee] - this[f, Joint.LeftLeg]).magnitude + (this[f, Joint.LeftFoot] - this[f, Joint.LeftKnee]).magnitude
                     + (this[f, Joint.RightKnee] - this[f, Joint.RightLeg]).magnitude + (this[f, Joint.RightFoot] - this[f, Joint.RightKnee]).magnitude;
            }
            return Mathf.Max(0.0001f, sum / 18f);
        }

        /// <summary>The same movement with another number of frames per second.</summary>
        public Recording At(float newFps)
        {
            if (Mathf.Abs(newFps - fps) < 0.01f || frames < 2) return this;
            int count = Mathf.Max(2, Mathf.FloorToInt((frames - 1) / fps * newFps + 0.001f) + 1);
            var r = new Recording { name = name, fps = newFps, frames = count, at = new Vector3[count * Joints], rest = rest, has = has, mirrored = mirrored };
            for (int f = 0; f < count; f++)
            {
                float t = Mathf.Min(frames - 1f, f / newFps * fps);
                int a = Mathf.Min(frames - 2, (int)t);
                for (int j = 0; j < Joints; j++) r.at[f * Joints + j] = at[a * Joints + j] + (at[(a + 1) * Joints + j] - at[a * Joints + j]) * (t - a);
            }
            return r;
        }
    }

    /// <summary>
    /// Finds the body's joints in a skeleton. Only hands, feet and head are found by name; the rest follows from how
    /// the joints hang together, because files give the same names to different joints (one file's "shoulder" is
    /// another's collarbone).
    /// </summary>
    public static class JointFinder
    {
        public static int[] Find(IList<string> names, IList<int> parents)
        {
            var map = new int[Recording.Joints];
            for (int i = 0; i < map.Length; i++) map[i] = -1;
            foreach (bool left in new[] { true, false })
            {
                int hand = First(names, left, "hand", "wrist"), foot = First(names, left, "foot", "ankle");
                int arm = left ? (int)Joint.LeftArm : (int)Joint.RightArm, leg = left ? (int)Joint.LeftLeg : (int)Joint.RightLeg;
                Limb(names, parents, map, hand, arm);
                Limb(names, parents, map, foot, leg);
                if (hand >= 0) map[arm + 3] = Child(names, parents, hand, "middle", "index", "finger");
                if (foot >= 0) map[leg + 3] = Child(names, parents, foot, "toe", "ball");
            }
            int legs = Meet(parents, map[(int)Joint.LeftLeg], map[(int)Joint.RightLeg]);
            map[(int)Joint.Hips] = legs;
            int chest = Meet(parents, map[(int)Joint.LeftArm], map[(int)Joint.RightArm]);
            int head = First(names, null, "head");
            map[(int)Joint.Head] = head;
            if (head >= 0)
            {
                map[(int)Joint.HeadTop] = Child(names, parents, head, "top", "end", "nub");
                int neck = parents[head];
                // Some files have several neck joints: take the lowest.
                while (neck >= 0 && neck != chest && parents[neck] >= 0 && parents[neck] != chest && Clean(names[parents[neck]]).Contains("neck")) neck = parents[neck];
                if (neck >= 0 && neck != chest && neck != legs) map[(int)Joint.Neck] = neck;
            }
            // The first joint above the hips on the way to the chest.
            for (int j = chest; j >= 0 && j != legs; j = parents[j]) if (parents[j] == legs) map[(int)Joint.Spine] = j;
            return map;
        }

        static void Limb(IList<string> names, IList<int> parents, int[] map, int end, int first)
        {
            if (end < 0) return;
            map[first + 2] = end;
            int middle = Up(names, parents, end);
            if (middle < 0) return;
            map[first + 1] = middle;
            map[first] = Up(names, parents, middle);
        }

        /// <summary>The joint above, leaving out helpers that only twist.</summary>
        static int Up(IList<string> names, IList<int> parents, int j)
        {
            for (j = parents[j]; j >= 0; j = parents[j])
            {
                string n = Clean(names[j]);
                if (!n.Contains("twist") && !n.Contains("roll")) return j;
            }
            return -1;
        }

        static int First(IList<string> names, bool? left, params string[] words)
        {
            foreach (var w in words)
                for (int i = 0; i < names.Count; i++)
                {
                    string n = Clean(names[i]);
                    if (n.Contains(w) && (left == null || Side(names[i]) == (left.Value ? -1 : 1)) && !Extra(n)) return i;
                }
            return -1;
        }

        static bool Extra(string n)
        {
            foreach (var w in new[] { "thumb", "index", "middle", "ring", "pinky", "little", "finger", "end", "top", "nub", "ik", "pole", "target", "toe", "ctrl" }) if (n.Contains(w)) return true;
            return false;
        }

        /// <summary>A joint below this one, by name if possible, otherwise the first that isn't a thumb.</summary>
        static int Child(IList<string> names, IList<int> parents, int j, params string[] words)
        {
            int any = -1;
            for (int i = 0; i < names.Count; i++)
            {
                if (parents[i] != j) continue;
                string n = Clean(names[i]);
                foreach (var w in words) if (n.Contains(w)) return i;
                if (any < 0 && !n.Contains("thumb") && !n.Contains("eye") && !n.Contains("jaw")) any = i;
            }
            return any;
        }

        /// <summary>The joint where two branches come together.</summary>
        static int Meet(IList<int> parents, int a, int b)
        {
            for (int i = a; i >= 0; i = parents[i])
                for (int k = b; k >= 0; k = parents[k])
                    if (i == k) return i;
            return -1;
        }

        static string Clean(string name)
        {
            int colon = name.LastIndexOf(':');
            return (colon >= 0 ? name.Substring(colon + 1) : name).ToLowerInvariant();
        }

        /// <summary>-1 = left, 1 = right, 0 = neither.</summary>
        public static int Side(string name)
        {
            string n = Clean(name);
            if (n.Contains("left")) return -1;
            if (n.Contains("right")) return 1;
            string raw = name.Substring(name.LastIndexOf(':') + 1);
            // LHand, RFoot: a capital right after it.
            if (raw.Length > 1 && char.IsUpper(raw[1]) && (raw[0] == 'L' || raw[0] == 'l')) return -1;
            if (raw.Length > 1 && char.IsUpper(raw[1]) && (raw[0] == 'R' || raw[0] == 'r')) return 1;
            foreach (var part in n.Split('_', '.', ' ', '-', '|'))
            {
                if (part == "l") return -1;
                if (part == "r") return 1;
            }
            return 0;
        }

        /// <summary>What's missing, in plain words. Empty = everything that matters was found.</summary>
        public static List<string> Problems(int[] map)
        {
            var list = new List<string>();
            void Need(Joint j, string text) { if (map[(int)j] < 0) list.Add(text); }
            foreach (var (side, arm, leg) in new[] { ("left", (int)Joint.LeftArm, (int)Joint.LeftLeg), ("right", (int)Joint.RightArm, (int)Joint.RightLeg) })
            {
                if (map[arm + 2] < 0) list.Add($"No {side} hand was found, so that arm can't move.");
                else if (map[arm] < 0) list.Add($"The {side} arm has too few joints.");
                if (map[leg + 2] < 0) list.Add($"No {side} foot was found, so that leg can't move.");
                else if (map[leg] < 0) list.Add($"The {side} leg has too few joints.");
            }
            Need(Joint.Head, "No head was found. It will follow the chest.");
            return list;
        }

        /// <summary>Whether there's enough to work with: both arms and both legs.</summary>
        public static bool Enough(int[] map)
        {
            foreach (var j in new[] { Joint.LeftArm, Joint.LeftElbow, Joint.LeftHand, Joint.RightArm, Joint.RightElbow, Joint.RightHand, Joint.LeftLeg, Joint.LeftKnee, Joint.LeftFoot, Joint.RightLeg, Joint.RightKnee, Joint.RightFoot })
                if (map[(int)j] < 0) return false;
            return true;
        }
    }
}

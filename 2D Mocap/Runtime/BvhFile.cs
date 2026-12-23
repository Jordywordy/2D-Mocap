using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Mocap2D
{
    /// <summary>A mocap file in the common BVH format: its joints, and every joint's turns in every frame.</summary>
    public class BvhFile
    {
        public readonly List<string> names = new List<string>();
        public readonly List<int> parents = new List<int>();
        public readonly List<Vector3> offsets = new List<Vector3>();
        readonly List<char[]> m_Channels = new List<char[]>(); // X Y Z = move, x y z = turn
        readonly List<int> m_First = new List<int>();
        float[] m_Values;
        int m_Width;

        public int Frames { get; private set; }
        public float FrameTime { get; private set; } = 1f / 30f;

        /// <summary>Reads the text of a BVH file. Throws a FormatException with a plain sentence when something is wrong.</summary>
        public static BvhFile Read(string text)
        {
            var file = new BvhFile();
            var words = new Words(text);
            if (!words.Next("HIERARCHY")) throw new FormatException("This isn't a BVH file: it doesn't start with HIERARCHY.");
            var open = new Stack<int>();
            int now = -1;
            while (true)
            {
                string w = words.Next();
                if (w == null) throw new FormatException("The file ends before its movement starts. It may be cut off.");
                switch (w.ToUpperInvariant())
                {
                    case "ROOT":
                    case "JOINT":
                        now = file.Add(words.Line(), open.Count > 0 ? open.Peek() : -1);
                        break;
                    case "END":
                        words.Next(); // Site
                        int parent = open.Peek();
                        now = file.Add(file.names[parent] + " End", parent);
                        break;
                    case "{": open.Push(now); break;
                    case "}": if (open.Count > 0) open.Pop(); break;
                    case "OFFSET": file.offsets[now] = new Vector3(words.Number(), words.Number(), words.Number()); break;
                    case "CHANNELS":
                        int count = (int)words.Number();
                        var list = new char[count];
                        for (int i = 0; i < count; i++)
                        {
                            string c = words.Next() ?? "";
                            if (c.Length < 2) throw new FormatException("A joint's list of channels is broken.");
                            list[i] = c.EndsWith("rotation", StringComparison.OrdinalIgnoreCase) ? char.ToLowerInvariant(c[0]) : char.ToUpperInvariant(c[0]);
                        }
                        file.m_Channels[now] = list;
                        file.m_First[now] = file.m_Width;
                        file.m_Width += count;
                        break;
                    case "MOTION":
                        file.Movement(words);
                        return file;
                }
            }
        }

        int Add(string name, int parent)
        {
            names.Add(name);
            parents.Add(parent);
            offsets.Add(Vector3.zero);
            m_Channels.Add(Array.Empty<char>());
            m_First.Add(0);
            return names.Count - 1;
        }

        void Movement(Words words)
        {
            if (!words.Next("Frames:")) throw new FormatException("The number of frames is missing.");
            int said = (int)words.Number();
            words.Next("Frame");
            words.Next("Time:");
            FrameTime = words.Number();
            if (!(FrameTime > 0.0001f && FrameTime < 1f)) FrameTime = 1f / 30f;
            var values = new List<float>(Mathf.Max(0, Mathf.Min(said * m_Width, 20000000)));
            while (values.Count < (long)said * m_Width && words.TryNumber(out float v)) values.Add(v);
            m_Values = values.ToArray();
            Frames = m_Width > 0 ? m_Values.Length / m_Width : 0; // a file that was cut off keeps the frames it has
            if (Frames == 0) throw new FormatException("There is no movement in this file.");
        }

        /// <summary>Where every joint is in a frame, in the file's own size (often centimetres). Frame -1 = the pose the skeleton was made in.</summary>
        public void Positions(int frame, Vector3[] into)
        {
            var turns = new Turn[names.Count];
            for (int j = 0; j < names.Count; j++)
            {
                var move = offsets[j];
                var turn = Turn.None;
                var channels = m_Channels[j];
                if (frame >= 0)
                {
                    int at = frame * m_Width + m_First[j];
                    bool moved = false;
                    var place = Vector3.zero;
                    for (int c = 0; c < channels.Length; c++)
                    {
                        float v = m_Values[at + c];
                        switch (channels[c])
                        {
                            case 'X': place.x = v; moved = true; break;
                            case 'Y': place.y = v; moved = true; break;
                            case 'Z': place.z = v; moved = true; break;
                            default: turn = turn.Then(Turn.Around(channels[c], v)); break;
                        }
                    }
                    // Most files give the place itself for the root, but a few give it on top of the offset, which is zero then anyway.
                    if (moved) move = parents[j] < 0 || channels.Length >= 6 ? place : offsets[j] + place;
                }
                int p = parents[j];
                into[j] = p < 0 ? move : into[p] + turns[p].Apply(move);
                turns[j] = p < 0 ? turn : turns[p].Then(turn);
            }
        }

        /// <summary>A rotation as three rows. Written out, so it needs nothing from Unity and can be tested anywhere.</summary>
        struct Turn
        {
            Vector3 a, b, c;
            public static Turn None => new Turn { a = new Vector3(1f, 0f, 0f), b = new Vector3(0f, 1f, 0f), c = new Vector3(0f, 0f, 1f) };

            public static Turn Around(char axis, float degrees)
            {
                float r = degrees * ((float)Math.PI / 180f), s = (float)Math.Sin(r), k = (float)Math.Cos(r);
                return axis switch
                {
                    'x' => new Turn { a = new Vector3(1f, 0f, 0f), b = new Vector3(0f, k, -s), c = new Vector3(0f, s, k) },
                    'y' => new Turn { a = new Vector3(k, 0f, s), b = new Vector3(0f, 1f, 0f), c = new Vector3(-s, 0f, k) },
                    _ => new Turn { a = new Vector3(k, -s, 0f), b = new Vector3(s, k, 0f), c = new Vector3(0f, 0f, 1f) },
                };
            }

            public Vector3 Apply(Vector3 v) => new Vector3(Dot(a, v), Dot(b, v), Dot(c, v));

            public Turn Then(Turn o)
            {
                Vector3 x = new Vector3(o.a.x, o.b.x, o.c.x), y = new Vector3(o.a.y, o.b.y, o.c.y), z = new Vector3(o.a.z, o.b.z, o.c.z);
                return new Turn { a = new Vector3(Dot(a, x), Dot(a, y), Dot(a, z)), b = new Vector3(Dot(b, x), Dot(b, y), Dot(b, z)), c = new Vector3(Dot(c, x), Dot(c, y), Dot(c, z)) };
            }

            static float Dot(Vector3 u, Vector3 v) => u.x * v.x + u.y * v.y + u.z * v.z;
        }

        /// <summary>The words of a text, one after the other.</summary>
        class Words
        {
            readonly string m_Text;
            int m_At;
            public Words(string text) { m_Text = text ?? ""; if (m_Text.Length > 0 && m_Text[0] == '\uFEFF') m_At = 1; }

            public string Next()
            {
                while (m_At < m_Text.Length && char.IsWhiteSpace(m_Text[m_At])) m_At++;
                int from = m_At;
                while (m_At < m_Text.Length && !char.IsWhiteSpace(m_Text[m_At])) m_At++;
                return m_At > from ? m_Text.Substring(from, m_At - from) : null;
            }

            /// <summary>Takes the next word if it's this one.</summary>
            public bool Next(string expected)
            {
                int was = m_At;
                if (string.Equals(Next(), expected, StringComparison.OrdinalIgnoreCase)) return true;
                m_At = was;
                return false;
            }

            /// <summary>The rest of the line (joint names can have spaces). An opening bracket on it is left for later.</summary>
            public string Line()
            {
                int end = m_At;
                while (end < m_Text.Length && m_Text[end] != '\n' && m_Text[end] != '\r' && m_Text[end] != '{') end++;
                string line = m_Text.Substring(m_At, end - m_At).Trim();
                m_At = end;
                return line.Length > 0 ? line : "joint";
            }

            public bool TryNumber(out float value)
            {
                value = 0f;
                string w = Next();
                return w != null && float.TryParse(w, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
            }

            public float Number()
            {
                if (TryNumber(out float v)) return v;
                throw new FormatException("A number in the file can't be read.");
            }
        }
    }
}

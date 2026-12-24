using System;
using System.Collections.Generic;
using UnityEngine;

namespace Mocap2D
{
    /// <summary>What the Blender add-on writes next to the pictures or the movement it sends.</summary>
    [Serializable]
    public class BlenderNote
    {
        public string kind = "", character = "", move = "";
        public bool loop;
        public float fps = 12f, pixelsPerMeter = 128f, pivotX = 0.5f, pivotY;
        public int count, width, height;

        public const string Folder = "/My 2D Mocap/From Blender/";

        public bool IsMovement => kind == "movement";
        public bool IsPage => kind == "page";
        public bool Works => move.Length > 0 && character.Length > 0 && fps > 0.1f && (IsMovement || pixelsPerMeter > 0.1f && width > 0 && height > 0);

        /// <summary>The note that belongs to a file from Blender: "Run/Run 003.png" and "Movement/Run.bvh" both have a Run.json next to them. null = not from Blender.</summary>
        public static string NoteOf(string path)
        {
            if (path.IndexOf(Folder, StringComparison.Ordinal) < 0) return null;
            int slash = path.LastIndexOf('/'), dot = path.LastIndexOf('.');
            if (dot < slash) return null;
            string home = path.Substring(0, slash), name = path.Substring(slash + 1, dot - slash - 1);
            switch (path.Substring(dot).ToLowerInvariant())
            {
                case ".json": return path;
                case ".bvh": return $"{home}/{name}.json";
                case ".png":
                    string move = home.Substring(home.LastIndexOf('/') + 1);
                    return Number(name, move) > 0 ? $"{home}/{move}.json" : null;
                default: return null;
            }
        }

        /// <summary>"Run 003" is picture 3 of Run. 0 = it isn't one.</summary>
        public static int Number(string name, string move)
        {
            if (name.Length < move.Length + 4 || !name.StartsWith(move + " ", StringComparison.Ordinal)) return 0;
            return int.TryParse(name.Substring(move.Length + 1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int n) ? n : 0;
        }

        /// <summary>
        /// When each picture is shown. Pictures that aren't there yet are left out, and the one before stays longer. The move always starts at 0.
        /// </summary>
        public static List<(int picture, float time)> Times(IEnumerable<int> there, int count, float fps)
        {
            var list = new List<(int, float)>();
            var sorted = new List<int>(there);
            sorted.Sort();
            foreach (int n in sorted) if (n >= 1 && n <= count) list.Add((n, list.Count == 0 ? 0f : (n - 1) / fps));
            return list;
        }

        /// <summary>Settings the user made, for a movement that was sent again and may be longer or shorter now.</summary>
        public static void Fit(MotionSettings s, int framesBefore, int framesNow)
        {
            bool whole = s.to >= framesBefore - 1;
            s.from = Mathf.Clamp(s.from, 0, Mathf.Max(0, framesNow - 2));
            s.to = whole ? framesNow - 1 : Mathf.Clamp(s.to, s.from + 1, framesNow - 1);
        }
    }
}

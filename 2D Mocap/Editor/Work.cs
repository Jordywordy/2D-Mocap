using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Mocap2D
{
    /// <summary>
    /// Where things go. Everything you make lives in "Assets/My 2D Mocap", apart from the tool, so a newer version of
    /// the tool never touches it.
    /// </summary>
    static class Work
    {
        public const string Folder = "Assets/My 2D Mocap";
        public const string Drawings = Folder + "/Drawings", Movements = Folder + "/Movements", Mocap = Folder + "/Mocap files", Characters = Folder + "/Characters", Pictures = Folder + "/Pictures";

        /// <summary>Makes a folder with all the folders above it.</summary>
        public static void Need(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder)) return;
            string above = Path.GetDirectoryName(folder).Replace('\\', '/');
            Need(above);
            AssetDatabase.CreateFolder(above, Path.GetFileName(folder));
        }

        /// <summary>A name that's allowed for a file.</summary>
        public static string Clean(string name)
        {
            foreach (char c in "/\\:*?\"<>|#%&{}$!'@+`=") name = name.Replace(c, ' ');
            name = name.Trim(' ', '.');
            return name.Length > 0 ? name : "Unnamed";
        }

        /// <summary>The tool's own Art folder, wherever the tool was moved to.</summary>
        public static string Art(string file)
        {
            foreach (var guid in AssetDatabase.FindAssets("Work t:MonoScript"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith("/Editor/Work.cs", StringComparison.Ordinal)) continue;
                string art = path.Substring(0, path.Length - "Editor/Work.cs".Length) + "Art/" + file;
                if (File.Exists(art)) return art;
            }
            return null;
        }

        public static List<T> All<T>() where T : UnityEngine.Object
        {
            var list = new List<T>();
            foreach (var guid in AssetDatabase.FindAssets("t:" + typeof(T).FullName))
            {
                var one = AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(guid));
                if (one != null) list.Add(one);
            }
            list.Sort((a, b) => string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase));
            return list;
        }

        /// <summary>The pixels of a PNG or JPG file, whatever its import settings are.</summary>
        public static Color32[] Load(string path, out int width, out int height)
        {
            width = height = 0;
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!File.Exists(path) || !texture.LoadImage(File.ReadAllBytes(path))) return null;
                width = texture.width;
                height = texture.height;
                return texture.GetPixels32();
            }
            finally { UnityEngine.Object.DestroyImmediate(texture); }
        }

        public static void Save(string path, Color32[] pixels, int width, int height)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            try
            {
                texture.SetPixels32(pixels);
                File.WriteAllBytes(path, texture.EncodeToPNG());
            }
            finally { UnityEngine.Object.DestroyImmediate(texture); }
        }
    }
}

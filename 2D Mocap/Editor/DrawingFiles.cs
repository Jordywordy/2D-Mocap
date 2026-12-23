using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Mocap2D
{
    /// <summary>Gets painted templates into the project, and new versions of them.</summary>
    static class DrawingFiles
    {
        /// <summary>The practice puppet, made once.</summary>
        public static Drawing Puppet()
        {
            const string path = Work.Drawings + "/Practice puppet.asset";
            var had = AssetDatabase.LoadAssetAtPath<Drawing>(path);
            if (had != null && had.picture != null) return had;
            string art = Work.Art("Practice puppet.png");
            if (art == null) { EditorUtility.DisplayDialog("2D Mocap", "The practice puppet's picture is missing from the tool's Art folder. Import the tool again to get it back.", "OK"); return null; }
            return Add(art, out _);
        }

        /// <summary>Copies a painted template into the project. The same name again = a new version of that drawing: its joints and animations stay.</summary>
        public static Drawing Add(string file, out List<string> said)
        {
            string name = Work.Clean(Path.GetFileNameWithoutExtension(file));
            Work.Need(Work.Drawings);
            string picture = $"{Work.Drawings}/{name}.png";
            var pixels = Work.Load(file, out int w, out int h);
            said = new List<string>();
            if (pixels == null) { said.Add("This picture can't be read. Save it as PNG."); return null; }
            if (Path.GetFullPath(file) != Path.GetFullPath(picture))
            {
                if (Path.GetExtension(file).ToLowerInvariant() == ".png") File.Copy(file, picture, true);
                else Work.Save(picture, pixels, w, h);
            }
            return Finish(picture, pixels, w, h, said);
        }

        /// <summary>The same for pixels that were made here, from a photo.</summary>
        public static Drawing Add(string name, Color32[] pixels, int size, out List<string> said)
        {
            Work.Need(Work.Drawings);
            string picture = $"{Work.Drawings}/{Work.Clean(name)}.png";
            Work.Save(picture, pixels, size, size);
            said = new List<string>();
            return Finish(picture, pixels, size, size, said);
        }

        static Drawing Finish(string picture, Color32[] pixels, int w, int h, List<string> said)
        {
            AssetDatabase.ImportAsset(picture, ImportAssetOptions.ForceUpdate);
            Settings(picture, 100f, null, Mathf.Max(w, h));
            string path = Path.ChangeExtension(picture, ".asset");
            var drawing = AssetDatabase.LoadAssetAtPath<Drawing>(path);
            if (drawing == null)
            {
                drawing = ScriptableObject.CreateInstance<Drawing>();
                drawing.parts = Template.Parts();
                AssetDatabase.CreateAsset(drawing, path);
            }
            drawing.Tidy();
            drawing.picture = AssetDatabase.LoadAssetAtPath<Texture2D>(picture);
            if (Mathf.Abs(w - h) > 0.02f * Mathf.Max(w, h)) said.Add("The picture isn't square like the template, so the parts may look stretched. Save the whole template, not only a piece of it.");
            said.AddRange(Paper.Check(pixels, w, h, drawing.parts));
            EditorUtility.SetDirty(drawing);
            AssetDatabase.SaveAssetIfDirty(drawing);
            return drawing;
        }

        public static List<string> Check(Drawing drawing)
        {
            string path = AssetDatabase.GetAssetPath(drawing.picture);
            var pixels = Work.Load(path, out int w, out int h);
            if (pixels == null) return new List<string> { "The picture of this drawing is missing. Add it again with \"Use my own drawing\"." };
            drawing.Tidy();
            var said = Paper.Check(pixels, w, h, drawing.parts);
            EditorUtility.SetDirty(drawing);
            return said;
        }

        /// <summary>Import settings for painted pictures: smooth, sharp when small, and see-through edges without a dark rim.</summary>
        public static void Settings(string path, float perUnit, Vector2? pivot, int size)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter importer)) return;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = perUnit;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = true;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.maxTextureSize = size > 4096 ? 8192 : size > 2048 ? 4096 : 2048;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            var s = new TextureImporterSettings();
            importer.ReadTextureSettings(s);
            if (pivot.HasValue) { s.spriteAlignment = (int)SpriteAlignment.Custom; s.spritePivot = pivot.Value; }
            s.spriteMeshType = SpriteMeshType.Tight;
            importer.SetTextureSettings(s);
            importer.SaveAndReimport();
        }
    }
}

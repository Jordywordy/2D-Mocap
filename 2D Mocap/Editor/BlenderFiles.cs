using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Mocap2D
{
    /// <summary>
    /// Takes in what the Blender add-on sends: sets up the pictures, and makes or updates an animation for each move and a
    /// character with all of them. It happens by itself. Files keep their names, so everything in your game that uses them
    /// shows the new version.
    /// </summary>
    class BlenderFiles : AssetPostprocessor
    {
        public const string Home = Work.Folder + "/From Blender";
        const string k_Off = "Mocap2D.Blender.Wait";

        public static bool ByItself { get => !EditorPrefs.GetBool(k_Off, false); set => EditorPrefs.SetBool(k_Off, !value); }
        public static event Action Changed;
        public static readonly List<string> Said = new List<string>();

        static readonly HashSet<string> s_Waiting = new HashSet<string>();

        // ---------------------------------------------------------------- by itself

        void OnPreprocessTexture()
        {
            string path = BlenderNote.NoteOf(assetPath);
            // The note is written last, so it isn't there yet when Unity looks while Blender is still busy. The pictures get their settings later then.
            var note = path != null ? Read(path) : null;
            if (note != null) Apply((TextureImporter)assetImporter, note);
        }

        static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] movedFrom)
        {
            if (!ByItself) return;
            foreach (var path in imported)
            {
                string note = BlenderNote.NoteOf(path);
                if (note != null) s_Waiting.Add(note);
            }
            // Making assets isn't allowed in the middle of an import.
            if (s_Waiting.Count > 0) { EditorApplication.delayCall -= TakeIn; EditorApplication.delayCall += TakeIn; }
        }

        static void TakeIn()
        {
            var notes = new List<string>(s_Waiting);
            s_Waiting.Clear();
            Take(notes);
        }

        /// <summary>Everything that's in the folder.</summary>
        public static void TakeAll()
        {
            AssetDatabase.Refresh();
            var notes = new List<string>();
            if (Directory.Exists(Home)) foreach (var f in Directory.GetFiles(Home, "*.json", SearchOption.AllDirectories)) notes.Add(f.Replace('\\', '/'));
            Take(notes);
        }

        static void Take(List<string> notes)
        {
            notes.Sort(StringComparer.OrdinalIgnoreCase);
            Said.Clear();
            var characters = new Dictionary<string, List<AnimationClip>>();
            foreach (var path in notes)
            {
                var note = Read(path);
                if (note == null || note.IsPage) continue;
                try
                {
                    if (note.IsMovement) { Movement(path, note); continue; }
                    var clip = Clip(path, note);
                    if (clip == null) continue;
                    string home = Path.GetDirectoryName(Path.GetDirectoryName(path)).Replace('\\', '/');
                    if (!characters.TryGetValue(home, out var list)) characters[home] = list = new List<AnimationClip>();
                    list.Add(clip);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is FormatException) { Said.Add($"{note.character}, {note.move}: {e.Message}"); }
            }
            foreach (var c in characters) Character(c.Key, c.Value);
            if (characters.Count > 0) AssetDatabase.SaveAssets();
            Changed?.Invoke();
        }

        public static BlenderNote Read(string path)
        {
            try
            {
                if (!File.Exists(path)) return null;
                var note = JsonUtility.FromJson<BlenderNote>(File.ReadAllText(path));
                return note != null && note.Works ? note : null;
            }
            catch (Exception e) when (e is IOException || e is ArgumentException || e is UnauthorizedAccessException) { return null; }
        }

        // ---------------------------------------------------------------- pictures

        /// <summary>The size and the feet always follow Blender. Everything else is only set the first time, so your own choices stay.</summary>
        static bool Apply(TextureImporter importer, BlenderNote note)
        {
            bool first = importer.importSettingsMissing || importer.textureType != TextureImporterType.Sprite;
            var pivot = new Vector2(note.pivotX, note.pivotY);
            var s = new TextureImporterSettings();
            importer.ReadTextureSettings(s);
            if (!first && Mathf.Approximately(s.spritePixelsPerUnit, note.pixelsPerMeter) && s.spriteAlignment == (int)SpriteAlignment.Custom && (s.spritePivot - pivot).sqrMagnitude < 1e-8f) return false;
            if (first)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.ReadTextureSettings(s);
                bool pixelArt = note.pixelsPerMeter < 50f;
                s.alphaIsTransparency = true;
                s.mipmapEnabled = !pixelArt;
                s.filterMode = pixelArt ? FilterMode.Point : FilterMode.Bilinear;
                s.wrapMode = TextureWrapMode.Clamp;
                s.spriteMeshType = pixelArt ? SpriteMeshType.FullRect : SpriteMeshType.Tight;
                importer.textureCompression = pixelArt ? TextureImporterCompression.Uncompressed : TextureImporterCompression.CompressedHQ;
            }
            s.spritePixelsPerUnit = note.pixelsPerMeter;
            s.spriteAlignment = (int)SpriteAlignment.Custom;
            s.spritePivot = pivot;
            importer.SetTextureSettings(s);
            int size = Mathf.Max(note.width, note.height);
            if (importer.maxTextureSize < size || first) importer.maxTextureSize = size > 4096 ? 8192 : size > 2048 ? 4096 : 2048;
            return true;
        }

        /// <summary>The pictures of a move that are there, by their number.</summary>
        static SortedDictionary<int, string> Pictures(string note)
        {
            string home = Path.GetDirectoryName(note).Replace('\\', '/'), move = Path.GetFileNameWithoutExtension(note);
            var all = new SortedDictionary<int, string>();
            foreach (var f in Directory.GetFiles(home, "*.png"))
            {
                int n = BlenderNote.Number(Path.GetFileNameWithoutExtension(f), move);
                if (n > 0) all[n] = $"{home}/{Path.GetFileName(f)}";
            }
            return all;
        }

        static AnimationClip Clip(string notePath, BlenderNote note)
        {
            var pictures = Pictures(notePath);
            foreach (var p in pictures.Values)
            {
                if (!(AssetImporter.GetAtPath(p) is TextureImporter importer)) AssetDatabase.ImportAsset(p);
                else if (Apply(importer, note)) importer.SaveAndReimport();
            }
            var keys = new List<ObjectReferenceKeyframe>();
            foreach (var (n, time) in BlenderNote.Times(pictures.Keys, note.count, note.fps))
            {
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(pictures[n]);
                if (sprite != null) keys.Add(new ObjectReferenceKeyframe { time = time, value = sprite });
            }
            if (keys.Count == 0) return null;
            // The last picture stays as long as the others, also when it isn't the last of the move.
            string path = $"{Path.GetDirectoryName(notePath).Replace('\\', '/')}/{Path.GetFileNameWithoutExtension(notePath)}.anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            bool isNew = clip == null;
            if (isNew) clip = new AnimationClip();
            clip.frameRate = note.fps;
            AnimationUtility.SetObjectReferenceCurve(clip, EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite"), keys.ToArray());
            if (isNew)
            {
                var settings = AnimationUtility.GetAnimationClipSettings(clip);
                settings.loopTime = note.loop;
                AnimationUtility.SetAnimationClipSettings(clip, settings);
                AssetDatabase.CreateAsset(clip, path);
            }
            EditorUtility.SetDirty(clip);
            return clip;
        }

        /// <summary>A prefab that shows the moves, and an Animator with one state for each. States and components you added stay.</summary>
        static void Character(string home, List<AnimationClip> clips)
        {
            string name = Path.GetFileName(home), animatorPath = $"{home}/{name} Animator.controller", path = $"{home}/{name}.prefab";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(animatorPath);
            if (controller == null) controller = AnimatorController.CreateAnimatorControllerAtPath(animatorPath);
            var machine = controller.layers[0].stateMachine;
            foreach (var clip in clips)
            {
                if (Array.Exists(machine.states, s => s.state.motion == clip || s.state.name == clip.name)) continue;
                var state = machine.AddState(clip.name);
                state.motion = clip;
                string n = clip.name.ToLowerInvariant();
                if (n.Contains("idle") || n.Contains("stand")) machine.defaultState = state;
            }
            EditorUtility.SetDirty(controller);
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) return;
            var made = new GameObject(name);
            try
            {
                var shown = made.AddComponent<SpriteRenderer>();
                var start = machine.defaultState != null ? machine.defaultState.motion as AnimationClip : clips[0];
                shown.sprite = First(start != null ? start : clips[0]);
                made.AddComponent<Animator>().runtimeAnimatorController = controller;
                PrefabUtility.SaveAsPrefabAsset(made, path);
            }
            finally { UnityEngine.Object.DestroyImmediate(made); }
        }

        /// <summary>The pictures of an animation, with their times.</summary>
        public static ObjectReferenceKeyframe[] Keys(AnimationClip clip) =>
            AnimationUtility.GetObjectReferenceCurve(clip, EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite")) ?? Array.Empty<ObjectReferenceKeyframe>();

        static Sprite First(AnimationClip clip) { var k = Keys(clip); return k.Length > 0 ? k[0].value as Sprite : null; }

        // ---------------------------------------------------------------- movement

        static void Movement(string notePath, BlenderNote note)
        {
            string file = Path.ChangeExtension(notePath, ".bvh");
            if (!File.Exists(file)) return;
            string name = Work.Clean($"{note.character} {note.move}");
            var bvh = BvhFile.Read(File.ReadAllText(file));
            var map = JointFinder.Find(bvh.names, bvh.parents);
            if (!JointFinder.Enough(map)) { Said.Add($"{name}: this skeleton can't move a 2D drawing. {string.Join(" ", JointFinder.Problems(map))} Its pictures do work."); return; }
            var r = Recording.From(bvh, map, name);
            var had = AssetDatabase.LoadAssetAtPath<Movement>($"{Work.Movements}/{name}.asset");
            var mine = had != null ? JsonUtility.FromJson<MotionSettings>(JsonUtility.ToJson(had.settings)) : null;
            int before = had != null ? had.recording.frames : 0;
            var made = MocapFiles.Store(r);
            if (mine != null) { BlenderNote.Fit(mine, before, made.recording.frames); made.settings = mine; }
            else
            {
                // It was made to repeat in Blender, so there's no need to look for the best piece.
                made.settings.loop = note.loop;
                made.settings.from = 0;
                made.settings.to = made.recording.frames - 1;
            }
            EditorUtility.SetDirty(made);
            AssetDatabase.SaveAssetIfDirty(made);
        }

        // ---------------------------------------------------------------- pages that were painted

        /// <summary>Copies the painted pages into the project, as a character of its own. Returns what happened, in words.</summary>
        public static List<string> BringPages(string folder)
        {
            var said = new List<string>();
            int painted = 0, moves = 0;
            try
            {
                var notes = Directory.GetFiles(folder, "*.json", SearchOption.AllDirectories);
                Array.Sort(notes, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < notes.Length; i++)
                {
                    string path = notes[i].Replace('\\', '/');
                    var note = Read(path);
                    if (note == null || !note.IsPage) continue;
                    EditorUtility.DisplayProgressBar("2D Mocap", $"Looking at {note.move}...", i / (float)notes.Length);
                    string character = Work.Clean(note.character) + " painted", move = Work.Clean(note.move), to = $"{Home}/{character}/{move}";
                    int done = 0, white = 0, w = 0, h = 0;
                    foreach (var p in Pictures(path))
                    {
                        if (p.Key > note.count) continue;
                        var pixels = Work.Load(p.Value, out int pw, out int ph);
                        if (pixels == null) { said.Add($"{Path.GetFileName(p.Value)} can't be read. Save it as PNG."); continue; }
                        if (!Paper.SeeThrough(pixels)) { white++; continue; }
                        if (Mathf.Abs(pw / (float)ph - note.width / (float)note.height) > 0.01f) { said.Add($"{Path.GetFileName(p.Value)} has another shape than its page. Save the whole page, without cropping it."); continue; }
                        if (done > 0 && (pw != w || ph != h)) { said.Add($"{Path.GetFileName(p.Value)} has another size than the other pages of {move}. Save them all at the same size."); continue; }
                        w = pw;
                        h = ph;
                        Directory.CreateDirectory(to);
                        File.Copy(p.Value, $"{to}/{move} {p.Key:000}.png", true);
                        done++;
                    }
                    if (done == 0) continue;
                    painted += done;
                    moves++;
                    if (white > 0) said.Add($"{move}: {done} of {note.count} pages are painted. The other pages still have their white background, so the picture before them stays longer for now.");
                    note.pixelsPerMeter *= w / (float)note.width;
                    note.width = w;
                    note.height = h;
                    note.kind = "pictures";
                    note.character = character;
                    note.move = move;
                    File.WriteAllText($"{to}/{move}.json", JsonUtility.ToJson(note, true));
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { said.Add(e.Message); }
            finally { EditorUtility.ClearProgressBar(); }
            if (moves == 0) said.Insert(0, "No painted pages were found. Hide the pale layer before you save, so that the background is see-through, and keep the names of the pages.");
            else
            {
                said.Insert(0, $"{painted} painted {(painted == 1 ? "page" : "pages")} of {moves} {(moves == 1 ? "move" : "moves")} came in.");
                TakeAll();
            }
            return said;
        }
    }
}

using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Mocap2D
{
    /// <summary>Attitudes, colour variants, and work for many files or characters at once.</summary>
    public partial class MocapWindow
    {
        [SerializeField] bool m_ShowAttitude, m_ShowColours;
        [SerializeField] Recolour m_Colour = new Recolour();
        [SerializeField] string m_ColourName = "Red";
        Outfit m_Trying;       // colours that aren't kept yet
        Texture2D m_TryPicture;
        Color32[] m_TryFrom;
        Object m_TryOf;
        int m_TrySize;

        // ---------------------------------------------------------------- how it carries itself

        void AttitudePanel()
        {
            if (m_Drawing.attitude == null) m_Drawing.attitude = new Attitude();
            var a = m_Drawing.attitude;
            using (new EditorGUILayout.HorizontalScope())
            {
                int now = System.Array.IndexOf(Attitude.Names, a.name);
                var names = new List<string>(Attitude.Names);
                if (now < 0) { now = names.Count; names.Add(a.name); }
                int next = EditorGUILayout.Popup(new GUIContent("Attitude", "How this character carries itself. One walk then looks different on every character, without new mocap."), now, names.ToArray());
                if (next != now && next < Attitude.Names.Length)
                {
                    Undo.RecordObject(m_Drawing, "Attitude");
                    m_Drawing.attitude = a = Attitude.Ready(next);
                    Carried();
                }
            }
            if (a.name != Attitude.Names[0] || !a.IsPlain)
            {
                EditorGUI.BeginChangeCheck();
                float much = EditorGUILayout.Slider(new GUIContent("How much", "0 = nothing, 1 = as meant, above 1 = overdone."), a.amount, 0f, 1.5f);
                if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(m_Drawing, "Attitude"); a.amount = much; Carried(); }
            }
            m_ShowAttitude = EditorGUILayout.Foldout(m_ShowAttitude, "Make my own attitude", true);
            if (!m_ShowAttitude) return;
            EditorGUI.BeginChangeCheck();
            var c = a.Copy();
            c.lean = EditorGUILayout.Slider(new GUIContent("Lean forward", "Below zero = leaning back."), a.lean, -25f, 40f);
            c.head = EditorGUILayout.Slider(new GUIContent("Head up", "Below zero = hanging down."), a.head, -40f, 40f);
            c.arms = EditorGUILayout.Slider(new GUIContent("Arms in front", "Below zero = held back."), a.arms, -30f, 60f);
            c.elbows = EditorGUILayout.Slider("Elbows bent", a.elbows, -10f, 80f);
            c.swing = EditorGUILayout.Slider(new GUIContent("Arm swing", "1 = as in the mocap."), a.swing, 0f, 2f);
            c.crouch = EditorGUILayout.Slider(new GUIContent("Low on its knees", "In leg lengths."), a.crouch, 0f, 0.35f);
            c.steps = EditorGUILayout.Slider(new GUIContent("Length of steps", "1 = as in the mocap. The feet still match the ground."), a.steps, 0.5f, 1.5f);
            c.bounce = EditorGUILayout.Slider(new GUIContent("Up and down", "1 = as in the mocap. More feels heavier, less feels like creeping."), a.bounce, 0f, 2.5f);
            c.speed = EditorGUILayout.Slider(new GUIContent("Pace", "Of standing, walking and running. Attacks keep their own time."), a.speed, 0.5f, 1.5f);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(m_Drawing, "Attitude");
                c.name = "My own";
                m_Drawing.attitude = c;
                Carried();
            }
            GUILayout.Label("The knees and feet follow by themselves. A weapon attack keeps most of its own poses, so it still hits where it should.", m_Small);
        }

        void Carried()
        {
            Drawn();
            if (m_Drawing.character != null) Done("The attitude is changed. Press \"Add all movements\" to bring the animations up to date.", null);
        }

        // ---------------------------------------------------------------- other colours

        void Colours()
        {
            bool open = EditorGUILayout.Foldout(m_ShowColours, "Make a colour variant", true);
            if (open != m_ShowColours) { m_ShowColours = open; if (!open) ForgetColours(); else m_Mode = Mode.Watch; }
            if (!m_ShowColours) return;
            GUILayout.Label("The same painting in other colours, for a second kind of enemy or an elite. You see it on the character at once.", m_Small);
            bool changed = m_Trying == null || m_TryOf != (Object)From;
            using (new EditorGUILayout.HorizontalScope())
                for (int i = 0; i < Recolour.Names.Length; i++)
                    if (GUILayout.Button(Recolour.Names[i], EditorStyles.miniButton)) { m_Colour = Recolour.Ready(i); m_ColourName = Recolour.Names[i]; changed = true; }
            EditorGUI.BeginChangeCheck();
            var c = m_Colour;
            c.hue = EditorGUILayout.Slider(new GUIContent("Other colours", "Goes round the colour circle: red, yellow, green, blue and back."), c.hue, -180f, 180f);
            c.strong = EditorGUILayout.Slider(new GUIContent("Strong colours", "0 = grey."), c.strong, 0f, 2f);
            c.bright = EditorGUILayout.Slider("Bright", c.bright, 0.2f, 2f);
            c.tint = EditorGUILayout.ColorField(new GUIContent("One colour over it"), c.tint, true, false, false);
            c.tinted = EditorGUILayout.Slider("How much of it", c.tinted, 0f, 1f);
            c.only = EditorGUILayout.ToggleLeft(new GUIContent("Change only one colour", "For example the cloak and not the skin."), c.only);
            if (c.only)
            {
                c.which = EditorGUILayout.ColorField(new GUIContent("This one", "Use the pipette next to the colour and click the character."), c.which, true, false, false);
                c.near = EditorGUILayout.Slider(new GUIContent("And colours like it", "Higher = more colours count as this one."), c.near, 5f, 90f);
            }
            if (EditorGUI.EndChangeCheck() || changed) TryColours();
            using (new EditorGUILayout.HorizontalScope())
            {
                m_ColourName = EditorGUILayout.TextField(m_ColourName);
                if (GUILayout.Button(new GUIContent("Keep it as an outfit", "Then choose it under Outfit, or for an enemy in the toolkit step."), EditorStyles.miniButton, GUILayout.Width(130f))) { KeepColours(); GUIUtility.ExitGUI(); }
            }
        }

        Texture2D From => Wearing != null && Wearing.picture != null ? Wearing.picture : m_Drawing.picture;

        /// <summary>Shows the colours on a smaller copy, so the sliders stay quick.</summary>
        void TryColours()
        {
            var from = From;
            if (from == null) return;
            if (m_TryFrom == null || m_TryOf != (Object)from)
            {
                ForgetColours();
                var all = Work.Load(AssetDatabase.GetAssetPath(from), out int w, out int h);
                if (all == null) return;
                m_TrySize = Mathf.Min(1024, Mathf.Min(w, h));
                m_TryFrom = new Color32[m_TrySize * m_TrySize];
                for (int y = 0; y < m_TrySize; y++)
                    for (int x = 0; x < m_TrySize; x++) m_TryFrom[y * m_TrySize + x] = all[(int)((y + 0.5f) * h / m_TrySize) * w + (int)((x + 0.5f) * w / m_TrySize)];
                m_TryOf = from;
                m_TryPicture = new Texture2D(m_TrySize, m_TrySize, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp };
            }
            var pixels = (Color32[])m_TryFrom.Clone();
            m_Colour.Do(pixels);
            m_TryPicture.SetPixels32(pixels);
            m_TryPicture.Apply();
            m_Trying = new Outfit { name = m_ColourName, picture = m_TryPicture, has = Wearing != null ? (bool[])Wearing.has.Clone() : Every() };
            Repaint();
        }

        static bool[] Every()
        {
            var all = new bool[Parts.Count];
            for (int i = 0; i < all.Length; i++) all[i] = true;
            return all;
        }

        void ForgetColours()
        {
            if (m_TryPicture != null) DestroyImmediate(m_TryPicture);
            m_TryPicture = null;
            m_Trying = null;
            m_TryFrom = null;
            m_TryOf = null;
        }

        void KeepColours()
        {
            string name = Work.Clean(m_ColourName), folder = $"{Work.Drawings}/{Work.Clean(m_Drawing.name)} outfits", path = $"{folder}/{name}.png";
            // The painting of the outfit that is being changed must not be lost.
            if (AssetDatabase.GetAssetPath(From) == path) { EditorUtility.DisplayDialog("2D Mocap", $"Give it another name. {name} is the painting these colours are made from.", "OK"); return; }
            if (File.Exists(path) && !EditorUtility.DisplayDialog("2D Mocap", $"There is already an outfit named {name}. Replace its picture?", "Replace it", "Cancel")) return;
            var pixels = Work.Load(AssetDatabase.GetAssetPath(From), out int w, out int h);
            if (pixels == null) return;
            m_Colour.Do(pixels);
            Work.Need(folder);
            Work.Save(path, pixels, w, h);
            m_ShowColours = false;
            ForgetColours();
            StoreOutfit(name, path, pixels, w, h);
            Done($"{name} is a new outfit of {m_Drawing.name}. Press \"Make the character\" to have it in the game.", m_Drawing.outfits[m_OutfitNow].picture);
        }

        // ---------------------------------------------------------------- many at once

        /// <summary>Reads many mocap files. One that can't be used doesn't stop the others.</summary>
        void AddMany(List<string> files)
        {
            if (files.Count == 0) { EditorUtility.DisplayDialog("2D Mocap", "There are no FBX or BVH files in this folder.", "OK"); return; }
            var made = new List<Movement>();
            var bad = new List<string>();
            var names = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < files.Count; i++)
            {
                string name = Path.GetFileNameWithoutExtension(files[i]);
                // Each file has its own progress bar, so the place in the list is asked for in between.
                if (EditorUtility.DisplayCancelableProgressBar("2D Mocap", $"{i + 1} of {files.Count}: {name}", i / (float)files.Count)) break;
                if (!names.Add(Work.Clean(name))) { bad.Add($"{name}: there are two files with this name. Rename one."); continue; }
                made.AddRange(MocapFiles.Add(files[i], out string problem));
                if (problem != null) bad.Add(problem.Split('\n')[0]);
            }
            EditorUtility.ClearProgressBar();
            Lists();
            if (made.Count > 0)
            {
                m_Movement = made[0];
                if (m_Drawing == null) SetDrawing(DrawingFiles.Puppet());
                NewMovement();
                Done($"{made.Count} movements are added. \"Add all movements\" gives them to your character.", null);
            }
            if (bad.Count == 0) return;
            var text = new StringBuilder($"{made.Count} movements are added. {bad.Count} files could not be used:\n");
            for (int i = 0; i < Mathf.Min(bad.Count, 8); i++) text.Append("\n").Append(bad[i]);
            if (bad.Count > 8) text.Append($"\n... and {bad.Count - 8} more (see the Console).");
            Debug.Log("2D Mocap, files that could not be used:\n" + string.Join("\n", bad));
            EditorUtility.DisplayDialog("2D Mocap", text.ToString(), "OK");
        }

        void AllMovements(List<Drawing> drawings, List<Movement> movements)
        {
            int n = 0, done = 0, characters = 0;
            var usable = movements.FindAll(m => m != null && m.recording.frames > 1);
            bool stop = false;
            try
            {
                foreach (var d in drawings.FindAll(x => x != null && x.picture != null))
                {
                    CharacterMaker.MakeCharacter(d);
                    characters++;
                    foreach (var m in usable)
                    {
                        if (stop = EditorUtility.DisplayCancelableProgressBar("2D Mocap", $"{d.name}: {m.name}", done++ / (float)(usable.Count * drawings.Count))) break;
                        CharacterMaker.MakeClip(d, m);
                        n++;
                    }
                    if (stop) break;
                }
            }
            finally { EditorUtility.ClearProgressBar(); }
            Done((characters == 1 ? $"{m_Drawing.name} has {n} animations up to date." : $"{n} animations for {characters} characters are up to date.") + (stop ? " You stopped before the end." : ""), m_Drawing.character);
        }

        void AllPictures()
        {
            var usable = m_Movements.FindAll(m => m != null && m.recording.frames > 1);
            var have = usable.FindAll(m => CharacterMaker.HasPictures(m_Drawing, m, Wearing));
            if (have.Count > 0)
            {
                int choice = EditorUtility.DisplayDialogComplex("2D Mocap", $"{have.Count} of these movements already have pictures. If you painted over them, that work is lost when they are saved again.", "Keep those, make the others", "Cancel", "Make all of them again");
                if (choice == 1) return;
                if (choice == 0) usable.RemoveAll(have.Contains);
            }
            int all = 0;
            foreach (var m in usable)
            {
                var clip = CharacterMaker.SavePictures(m_Drawing, m, m_PictureHeight, m_PictureFps, Wearing, out int count);
                if (m_ForFrameData && FrameDataLink.There && m.settings.kind == MoveKind.Attack) FrameDataLink.Make(m_Drawing, m, clip, m_PictureFps);
                all += count;
            }
            Done($"{all} pictures of {usable.Count} movements are saved.", null);
        }

        // ---------------------------------------------------------------- the toolkit

        void ToolkitPanel()
        {
            Heading(5, "Into the Metroidvania Toolkit", GameLink.Now != null && m_Drawing.casts.Count > 0, GameLink.Now == null ? "This step appears when the toolkit (0.21.0 or newer) is in your project. Everything above works without it." : "Puts this character on your hero, an enemy or a boss.");
            GameLink.Now?.Draw(this, m_Drawing, m_Movements);
        }

        /// <summary>For the toolkit's step.</summary>
        internal void Say(string text, Object thing) => Done(text, thing);
        internal void ListsAgain() => Lists();
        internal Outfit OutfitNow => Wearing;
        internal GUIStyle Small => m_Small;
        internal GUIStyle Good => m_Good;
        internal GUIStyle Bad => m_Bad;
    }
}

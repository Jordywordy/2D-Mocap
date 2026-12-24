using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Mocap2D
{
    /// <summary>Everything about Blender on one page: getting the add-on, what came in, and painted pages.</summary>
    class BlenderWindow : EditorWindow
    {
        class Hero { public string name, folder; public GameObject prefab; public readonly List<AnimationClip> clips = new List<AnimationClip>(); }

        Vector2 m_Scroll;
        List<Hero> m_Heroes = new List<Hero>();
        AnimationClip m_Shown;
        ObjectReferenceKeyframe[] m_Keys;
        double m_Last;
        List<string> m_Said = new List<string>();
        GUIStyle m_Head, m_Small;

        [MenuItem("Tools/2D Mocap/From Blender", priority = 3)]
        public static void Open() => GetWindow<BlenderWindow>("From Blender").minSize = new Vector2(420f, 520f);

        void OnEnable()
        {
            BlenderFiles.Changed += Look;
            EditorApplication.update += Tick;
            Sizes();
            Look();
        }

        void OnDisable()
        {
            BlenderFiles.Changed -= Look;
            EditorApplication.update -= Tick;
        }

        void OnProjectChange() => Look();

        void Tick()
        {
            if (m_Keys == null || EditorApplication.timeSinceStartup - m_Last < 1 / 24.0) return;
            m_Last = EditorApplication.timeSinceStartup;
            Repaint();
        }

        void Look()
        {
            m_Heroes.Clear();
            if (AssetDatabase.IsValidFolder(BlenderFiles.Home))
                foreach (var folder in AssetDatabase.GetSubFolders(BlenderFiles.Home))
                {
                    var h = new Hero { name = Path.GetFileName(folder), folder = folder };
                    h.prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{folder}/{h.name}.prefab");
                    foreach (var guid in AssetDatabase.FindAssets("t:AnimationClip", new[] { folder }))
                    {
                        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(AssetDatabase.GUIDToAssetPath(guid));
                        if (clip != null && BlenderFiles.Keys(clip).Length > 0) h.clips.Add(clip);
                    }
                    h.clips.Sort((a, b) => string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase));
                    if (h.clips.Count > 0) m_Heroes.Add(h);
                }
            Show(m_Shown != null ? m_Shown : m_Heroes.Count > 0 ? m_Heroes[0].clips[0] : null);
            Repaint();
        }

        void Show(AnimationClip clip)
        {
            m_Shown = clip;
            m_Keys = clip != null ? BlenderFiles.Keys(clip) : null;
            if (m_Keys != null && m_Keys.Length == 0) m_Keys = null;
        }

        void OnGUI()
        {
            m_Head ??= new GUIStyle(EditorStyles.boldLabel) { fontSize = 14, fixedHeight = 24f };
            m_Small ??= new GUIStyle(EditorStyles.label) { wordWrap = true };
            m_Scroll = EditorGUILayout.BeginScrollView(m_Scroll);

            Head("1. Get Blender ready (once)");
            GUILayout.Label("Blender 4.2 or newer. Save the two files, then drag the add-on's zip file into Blender's window and press OK. Open the starter file to try it with a finished figure.", m_Small);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Save the add-on and the starter file...", GUILayout.Height(26f))) { SaveFiles(); GUIUtility.ExitGUI(); }
                if (GUILayout.Button(new GUIContent("Get Blender", "Opens blender.org. Blender is free."), GUILayout.Width(90f), GUILayout.Height(26f))) Application.OpenURL("https://www.blender.org/download/");
            }

            Head("2. Send from Blender");
            GUILayout.Label("In Blender, press N in the 3D view and open the page 2D Mocap. Paste the folder of your project there once, then press Send to Unity.", m_Small);
            if (GUILayout.Button(new GUIContent("Copy my project's folder", "To paste into Project on Blender's 2D Mocap page.")))
            {
                Sizes();
                EditorGUIUtility.systemCopyBuffer = Directory.GetCurrentDirectory();
                ShowNotification(new GUIContent("Copied. Paste it into Project in Blender."), 3f);
            }

            Head("3. What came in");
            using (new EditorGUILayout.HorizontalScope())
            {
                BlenderFiles.ByItself = EditorGUILayout.ToggleLeft(new GUIContent("Update by itself", "Each time you send from Blender, the animations here and in your game follow."), BlenderFiles.ByItself);
                if (GUILayout.Button(new GUIContent("Take in now", "Reads everything in the folder From Blender again."), EditorStyles.miniButton, GUILayout.Width(90f))) { BlenderFiles.TakeAll(); GUIUtility.ExitGUI(); }
            }
            foreach (var line in BlenderFiles.Said) EditorGUILayout.HelpBox(line, MessageType.Warning);
            if (m_Heroes.Count == 0) GUILayout.Label("Nothing yet.", m_Small);
            else
            {
                if (m_Keys != null) Preview(GUILayoutUtility.GetRect(100f, 10000f, 220f, 220f));
                foreach (var h in m_Heroes) Draw(h);
                GUILayout.Label("Movement for your own drawing is in the 2D Mocap window, under Movement.", m_Small);
                if (GUILayout.Button("Open 2D Mocap")) MocapWindow.Open();
            }

            Head("4. Painted over the pages?");
            GUILayout.Label("In Blender, \"Make pages to draw over\" gives you a pale picture for every moment. Paint on a new layer, hide the pale one and save as PNG under the same name. A few pages at a time is fine.", m_Small);
            if (GUILayout.Button(new GUIContent("Bring in my painted pages...", "Choose the folder Pages to draw over. Your pages are copied, never changed.")))
            {
                string folder = EditorUtility.OpenFolderPanel("The folder with your painted pages", "", "");
                if (!string.IsNullOrEmpty(folder)) { m_Said = BlenderFiles.BringPages(folder); Look(); }
                GUIUtility.ExitGUI();
            }
            foreach (var line in m_Said) GUILayout.Label("\u2022 " + line, m_Small);
            GUILayout.Space(12f);
            EditorGUILayout.EndScrollView();
        }

        void Head(string text) { GUILayout.Space(10f); GUILayout.Label(text, m_Head); }

        void Draw(Hero h)
        {
            GUILayout.Space(4f);
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(h.name, EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(h.prefab == null))
                    if (GUILayout.Button(new GUIContent("Show it in the scene", "Puts it in the open scene. Press Play to see it move."), EditorStyles.miniButton)) PutInScene(h.prefab);
                if (Toolkit && GUILayout.Button(new GUIContent("Use for my hero or enemy", "Opens the toolkit's Animation Setup. Choose these animations there."), EditorStyles.miniButton)) EditorApplication.ExecuteMenuItem("Tools/Metroidvania/Animation Setup");
            }
            const int inRow = 4;
            for (int i = 0; i < h.clips.Count; i += inRow)
                using (new EditorGUILayout.HorizontalScope())
                    for (int k = i; k < Mathf.Min(i + inRow, h.clips.Count); k++)
                    {
                        var clip = h.clips[k];
                        if (clip != null && GUILayout.Toggle(clip == m_Shown, clip.name, EditorStyles.miniButton) && clip != m_Shown) { Show(clip); EditorGUIUtility.PingObject(clip); }
                    }
        }

        static bool? s_Toolkit;
        static bool Toolkit => s_Toolkit ??= Type.GetType("Metroidvania.Movement.MovementProfile, Metroidvania.Movement") != null;

        static void PutInScene(GameObject prefab)
        {
            var made = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            var view = SceneView.lastActiveSceneView;
            var at = view != null ? view.pivot : Vector3.zero;
            made.transform.position = new Vector3(at.x, at.y, 0f);
            Undo.RegisterCreatedObjectUndo(made, "Put " + prefab.name + " in the scene");
            Selection.activeGameObject = made;
        }

        /// <summary>The move as it plays, with its feet on a line.</summary>
        void Preview(Rect area)
        {
            EditorGUI.DrawRect(area, new Color(0.24f, 0.27f, 0.32f));
            if (m_Shown == null || Event.current.type != EventType.Repaint) return;
            float length = Mathf.Max(0.05f, m_Shown.length), time = (float)(EditorApplication.timeSinceStartup % (length + (m_Shown.isLooping ? 0f : 0.5f)));
            var now = m_Keys[0].value as Sprite;
            foreach (var k in m_Keys) if (k.time <= time + 0.0001f && k.value is Sprite s) now = s;
            if (now == null || now.texture == null) return;
            float w = now.rect.width, h = now.rect.height, scale = Mathf.Min((area.width - 16f) / w, (area.height - 24f) / h);
            var at = new Rect(area.center.x - w * scale * 0.5f, area.yMax - 12f - h * scale, w * scale, h * scale);
            float floor = at.yMax - now.pivot.y * scale;
            EditorGUI.DrawRect(new Rect(area.x, floor, area.width, 1f), new Color(1f, 1f, 1f, 0.35f));
            // These pictures aren't packed yet, so the sprite is the whole texture.
            GUI.DrawTexture(at, now.texture, ScaleMode.StretchToFill, true);
            GUI.Label(new Rect(area.x + 8f, area.y + 4f, area.width, 18f), $"{m_Shown.name}, {m_Keys.Length} pictures, {length:0.0} s", EditorStyles.whiteLabel);
        }

        static void SaveFiles()
        {
            string to = EditorUtility.SaveFolderPanel("Where should the Blender files go?", "", "");
            if (string.IsNullOrEmpty(to)) return;
            foreach (var (from, name) in new[] { ("2D Mocap for Blender.zip", "2D Mocap for Blender.zip"), ("Blender starter.bytes", "2D Mocap starter.blend") })
            {
                string art = Work.Art(from);
                if (art == null) { EditorUtility.DisplayDialog("2D Mocap", $"{from} is missing from the tool's Art folder. Import the tool again to get it back.", "OK"); return; }
                string target = $"{to}/{name}";
                if (File.Exists(target) && !EditorUtility.DisplayDialog("2D Mocap", $"There is already a file {name}. If you worked in it, that work is lost when it's replaced.", "Replace it", "Keep mine")) continue;
                try { File.Copy(art, target, true); }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { EditorUtility.DisplayDialog("2D Mocap", $"{name} can't be saved there: {e.Message}", "OK"); return; }
            }
            EditorUtility.RevealInFinder($"{to}/2D Mocap for Blender.zip");
        }

        /// <summary>Tells the add-on the sizes from the toolkit's My Sizes, when that's in the project (0.24.2 or newer).</summary>
        static void Sizes()
        {
            try
            {
                var settings = Type.GetType("Metroidvania.Movement.BuildingSettings, Metroidvania.Movement");
                object active = settings?.GetProperty("Active")?.GetValue(null), sizes = settings?.GetField("sizes")?.GetValue(active);
                if (sizes == null) return;
                float tall = ((Vector2)sizes.GetType().GetField("hero").GetValue(sizes)).y;
                int pixels = (int)sizes.GetType().GetField("pixelsPerMeter").GetValue(sizes);
                Directory.CreateDirectory(BlenderFiles.Home);
                string text = FormattableString.Invariant($"{{ \"tall\": {tall}, \"pixels\": {pixels} }}"), path = BlenderFiles.Home + "/My Sizes.txt";
                if (!File.Exists(path) || File.ReadAllText(path) != text) File.WriteAllText(path, text);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is NullReferenceException || e is InvalidCastException) { } // only a convenience
        }
    }
}

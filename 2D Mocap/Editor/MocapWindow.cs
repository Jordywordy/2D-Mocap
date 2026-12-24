using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Mocap2D
{
    /// <summary>The 2D Mocap window: four steps on the left, the character on the right, the movement's time at the bottom.</summary>
    public partial class MocapWindow : EditorWindow
    {
        [SerializeField] Drawing m_Drawing;
        [SerializeField] Movement m_Movement;
        [SerializeField] bool m_Before = true, m_Playing = true, m_ShowFeet = true, m_MoreSettings;
        [SerializeField] float m_Slow = 1f, m_HeroSpeed = 8.5f;
        [SerializeField] int m_PictureHeight = 512, m_PictureFps = 24;
        [SerializeField] List<string> m_Said = new List<string>();
        [SerializeField] bool m_Checked, m_ForFrameData = true;

        Body m_Body;
        FlatMotion m_Motion;
        Flattener.Side m_Side;
        PuppetView.Show m_Show;
        bool m_Changed = true;
        float m_Time;      // in seconds of the finished movement
        double m_Last;
        Vector2 m_Scroll;
        List<Drawing> m_Drawings = new List<Drawing>();
        List<Movement> m_Movements = new List<Movement>();
        string m_Done;
        UnityEngine.Object m_DoneThing;
        GUIStyle m_Step, m_Small, m_Good, m_Bad, m_Big;

        [MenuItem("Tools/2D Mocap/Open 2D Mocap", priority = 1)]
        public static MocapWindow Open()
        {
            var w = GetWindow<MocapWindow>("2D Mocap");
            w.minSize = new Vector2(860f, 520f);
            return w;
        }

        [MenuItem("Tools/2D Mocap/Save the drawing template...", priority = 2)]
        static void Template_() => SaveTemplate();

        [MenuItem("Tools/2D Mocap/How to use", priority = 20)]
        static void Guide()
        {
            string art = Work.Art("Drawing template.png");
            var guide = art == null ? null : AssetDatabase.LoadAssetAtPath<TextAsset>(art.Replace("Art/Drawing template.png", "How to use.md"));
            if (guide != null) AssetDatabase.OpenAsset(guide);
        }

        public void Show(Movement movement) { m_Movement = movement; NewMovement(); }
        public void Show(Drawing drawing) { SetDrawing(drawing); }

        void OnEnable()
        {
            wantsMouseMove = true;
            Undo.undoRedoPerformed += Again;
            EditorApplication.update += Tick;
            Lists();
        }

        void OnDisable()
        {
            ForgetColours();
            Undo.undoRedoPerformed -= Again;
            EditorApplication.update -= Tick;
            ForgetPhoto();
        }

        void OnProjectChange() { Lists(); m_Changed = true; Repaint(); }
        void Again() { m_Changed = true; Repaint(); }

        void Lists()
        {
            m_Drawings = Work.All<Drawing>();
            m_Movements = Work.All<Movement>();
            m_Poses = Work.All<SavedPose>();
        }

        void Tick()
        {
            double now = EditorApplication.timeSinceStartup;
            float passed = Mathf.Min(0.1f, (float)(now - m_Last));
            if (!m_Playing || m_Motion == null || m_Mode != Mode.Watch) { m_Last = now; return; }
            if (passed < 1f / 60f) return;
            m_Last = now;
            m_Time += passed * m_Slow;
            // A move that doesn't repeat waits a moment before it starts again.
            float length = m_Motion.Seconds + (m_Motion.loop ? 0f : 0.5f);
            if (m_Time >= length) m_Time = Mathf.Repeat(m_Time, length);
            Repaint();
        }

        /// <summary>Works the movement out again after something changed.</summary>
        void Update_()
        {
            if (!m_Changed && m_Body != null) return;
            m_Changed = false;
            if (m_Drawing != null && m_Drawing.parts.Count != Parts.Count) m_Drawing.Tidy();
            m_Body = m_Drawing != null ? Body.Of(m_Drawing) : Body.From(Template.Parts(), 1.8f);
            m_Motion = null;
            m_Side = null;
            m_Show = null;
            if (m_Movement == null || m_Movement.recording.frames < 2) return;
            var s = m_Movement.settings;
            m_Motion = Flattener.Flatten(m_Movement.recording, s, m_Body);
            if (m_Drawing != null) m_Show = new PuppetView.Show(m_Drawing, m_Body, m_Motion);
            m_Side = Flattener.LookFromTheSide(m_Movement.recording, s.from, s.to, s.followTurns, s.turn);
            m_Time = Mathf.Clamp(m_Time, 0f, m_Motion.Seconds);
        }

        int Frame => m_Motion == null ? 0 : Mathf.Clamp((int)(m_Time * m_Motion.fps + 0.001f), 0, m_Motion.frames - 1);

        void OnGUI()
        {
            Styles();
            Drops();
            if (Event.current.type == EventType.Layout) Update_();
            Keys();
            const float left = 330f;
            GUILayout.BeginArea(new Rect(0f, 0f, left, position.height), EditorStyles.helpBox);
            m_Scroll = EditorGUILayout.BeginScrollView(m_Scroll);
            StepDrawing();
            StepMovement();
            StepFit();
            StepUnity();
            EditorGUILayout.EndScrollView();
            GUILayout.EndArea();
            var right = new Rect(left + 4f, 0f, position.width - left - 4f, position.height);
            if (m_Mode == Mode.Photo) PhotoView(right);
            else if (m_Mode == Mode.Joints && m_Drawing != null) JointsView(right);
            else WatchView(right);
        }

        void Styles()
        {
            if (m_Step != null) return;
            m_Step = new GUIStyle(EditorStyles.boldLabel) { fontSize = 14, fixedHeight = 24f };
            m_Small = new GUIStyle(EditorStyles.miniLabel) { wordWrap = true };
            m_Good = new GUIStyle(EditorStyles.label) { wordWrap = true, normal = { textColor = EditorGUIUtility.isProSkin ? new Color(0.5f, 0.85f, 0.5f) : new Color(0.1f, 0.45f, 0.1f) } };
            m_Bad = new GUIStyle(EditorStyles.label) { wordWrap = true, normal = { textColor = EditorGUIUtility.isProSkin ? new Color(1f, 0.75f, 0.35f) : new Color(0.65f, 0.35f, 0f) } };
            m_Big = new GUIStyle(EditorStyles.label) { fontSize = 15, alignment = TextAnchor.MiddleCenter, wordWrap = true };
        }

        // ---------------------------------------------------------------- the steps

        /// <summary>The heading of a step: a tick when it's done, otherwise what to do.</summary>
        void Heading(int number, string title, bool done, string todo)
        {
            GUILayout.Space(8f);
            GUILayout.Label($"{number}. {title}", m_Step);
            GUILayout.Label(done ? "\u2713 " + todo : todo, done ? m_Good : m_Bad);
        }

        void StepDrawing()
        {
            Heading(1, "Your character", m_Drawing != null, m_Drawing != null ? (m_Drawing.name + " is ready to move.") : "Try the practice puppet, or paint your own on the template.");
            int picked = Pick("Character", m_Drawings, m_Drawing);
            if (picked >= 0) SetDrawing(m_Drawings[picked]);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Practice puppet", "A finished character to try things with."))) SetDrawing(DrawingFiles.Puppet());
                if (GUILayout.Button(new GUIContent("Save the template...", "The picture to paint on, for Procreate, Photoshop, Krita or paper."))) { SaveTemplate(); GUIUtility.ExitGUI(); }
            }
            if (GUILayout.Button(new GUIContent("Use my own drawing...", "A PNG painted on the template, or a photo of a sketch. You can also drop it anywhere in this window.")))
            {
                string file = EditorUtility.OpenFilePanelWithFilters("Your drawing on the template", "", new[] { "Pictures", "png,jpg,jpeg" });
                if (!string.IsNullOrEmpty(file)) AddPicture(file);
                GUIUtility.ExitGUI();
            }
            if (m_Drawing == null) return;
            EditorGUI.BeginChangeCheck();
            float tall = EditorGUILayout.Slider(new GUIContent("How tall (meters)", "The height of the character in the game. One tile is one meter."), m_Drawing.tall, 0.5f, 8f);
            if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(m_Drawing, "Height"); m_Drawing.tall = tall; EditorUtility.SetDirty(m_Drawing); m_Changed = true; }
            using (new EditorGUILayout.HorizontalScope())
            {
                bool joints = GUILayout.Toggle(m_Mode == Mode.Joints, new GUIContent("Move the joints", "Drag the circles if your character's knees or elbows are in another place than on the template."), "Button");
                if (joints != (m_Mode == Mode.Joints)) m_Mode = joints ? Mode.Joints : Mode.Watch;
                if (GUILayout.Button(new GUIContent("Check my drawing", "Looks for gaps, cut off paint and missing parts."))) { m_Said = DrawingFiles.Check(m_Drawing); m_Checked = true; m_Changed = true; }
            }
            AttitudePanel();
            Things();
            if (!m_Checked) return;
            if (m_Said.Count == 0) GUILayout.Label("\u2713 Every part is painted, and no gaps can open.", m_Good);
            foreach (var line in m_Said) GUILayout.Label("\u2022 " + line, m_Small);
        }

        void StepMovement()
        {
            Heading(2, "A movement", m_Movement != null, m_Movement != null ? $"{m_Movement.name}: {m_Movement.recording.Seconds:0.0} seconds of mocap." : "Press a sample, or use a mocap file.");
            int picked = Pick("Movement", m_Movements, m_Movement);
            if (picked >= 0) { m_Movement = m_Movements[picked]; NewMovement(); }
            GUILayout.Label("Samples", m_Small);
            using (new EditorGUILayout.HorizontalScope())
                for (int i = 0; i < Samples.Names.Length; i++)
                    if (GUILayout.Button(Samples.Names[i].Split(' ')[0], EditorStyles.miniButton))
                    {
                        m_Movement = MocapFiles.Sample(i);
                        if (m_Drawing == null) SetDrawing(DrawingFiles.Puppet());
                        NewMovement();
                        Lists();
                    }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Use a mocap file...", "FBX or BVH, for example from Mixamo. You can also drop files anywhere in this window.")))
                {
                    string file = EditorUtility.OpenFilePanelWithFilters("A mocap file", "", new[] { "Mocap", "fbx,bvh" });
                    if (!string.IsNullOrEmpty(file)) AddMocap(file);
                    GUIUtility.ExitGUI();
                }
                if (GUILayout.Button(new GUIContent("A whole folder...", "Every FBX and BVH file in it, also in the folders inside. You can also drop a folder anywhere in this window.")))
                {
                    string folder = EditorUtility.OpenFolderPanel("A folder with mocap files", "", "");
                    if (!string.IsNullOrEmpty(folder)) AddMany(MocapFiles.In(folder));
                    GUIUtility.ExitGUI();
                }
            }
            if (GUILayout.Button(new GUIContent("From Blender...", "Characters and moves you make in Blender, as pictures or as movement for your drawing."))) BlenderWindow.Open();
        }

        void StepFit()
        {
            Heading(3, "Make it fit", m_Motion != null && m_Drawing != null, m_Motion == null ? "Choose a movement first." : m_Drawing == null ? "Choose a character first." : m_Movement.settings.loop ? "It repeats, and the feet hold on to the ground." : "It plays once, and the feet hold on to the ground.");
            if (m_Movement == null) return;
            var s = m_Movement.settings;
            if (GUILayout.Button(new GUIContent("Do it for me", "Finds the best piece, turns the body side-on, makes it repeat if it should, and stops the feet from sliding."), GUILayout.Height(30f)))
                Change("Do it for me", x => Again(x, null));
            var kind = (MoveKind)EditorGUILayout.EnumPopup(new GUIContent("What is it?", "Guessed from the name and the movement. Another choice picks the settings that suit it."), s.kind);
            if (kind != s.kind) Change("Kind of movement", x => Again(x, kind));
            s = m_Movement.settings;
            Setting("Repeats", "For standing, walking and running.", s.loop, v => s.loop = v);
            if (s.loop && GUILayout.Button(new GUIContent("Find the best place to repeat", "Looks for the piece whose end looks most like its beginning."), EditorStyles.miniButton))
            {
                if (Flattener.FindLoop(m_Movement.recording, 0, m_Movement.recording.frames - 1, out int a, out int b, out _, s.kind)) Change("Repeat", x => { x.from = a; x.to = b; return x; });
                else ShowNotification(new GUIContent("Nothing in this movement repeats well. Use a longer walk or run."), 4f);
            }
            using (new EditorGUI.DisabledScope(s.timing && s.HasHit)) Setting("Speed", "Faster feels lighter, slower feels heavier.", s.speed, 0.25f, 4f, v => s.speed = v);
            bool walks = m_Motion != null && m_Motion.loop && Mathf.Abs(m_Motion.way) > 0.05f;
            using (new EditorGUI.DisabledScope(walks)) Setting("Snappier", walks ? "Not for walking and running: there the feet have to match the ground." : "Holds the poses longer and moves faster between them, as in hand-drawn animation.", s.snappy, 0f, 1f, v => s.snappy = v);
            Setting("Squash and stretch", "Longer when it flies up, flatter when it lands. For jumps and leaps.", s.stretch, 0f, 1f, v => s.stretch = v);
            Setting("Take out trembling", "Mocap shakes a little. Too much of this makes it soft.", s.smooth, 0f, 1f, v => s.smooth = v);
            Setting("Bigger poses", "Games often look better a little exaggerated.", s.strength, 0.5f, 1.6f, v => s.strength = v);
            Setting("Feet stay on the ground", "A planted foot doesn't slide.", s.plantFeet, v => s.plantFeet = v);
            Setting("Stay on the spot", "On for games: your hero's own movement carries the character.", s.onTheSpot, v => s.onTheSpot = v);
            Timing(s);
            PosesPanel();
            JoinPanel();
            m_MoreSettings = EditorGUILayout.Foldout(m_MoreSettings, "More", true);
            if (m_MoreSettings)
            {
                Setting("Feet stay low", "For jumps: the game lifts the hero, so the animation doesn't.", s.stayLow, v => s.stayLow = v);
                Setting("Keep side-on", "Follows the actor when they turn round.", s.followTurns, v => s.followTurns = v);
                Setting("Turn the body", "Looks at the actor from a little more to the front or the back.", s.turn, -60f, 60f, v => s.turn = v);
            }
            if (m_Motion == null || !m_Motion.loop || Mathf.Abs(m_Motion.groundSpeed) < 0.1f) return;
            GUILayout.Space(4f);
            float ground = Mathf.Abs(m_Motion.groundSpeed);
            GUILayout.Label($"The feet match the ground when your hero moves {ground:0.0} meters a second.", m_Good);
            using (new EditorGUILayout.HorizontalScope())
            {
                m_HeroSpeed = Mathf.Clamp(EditorGUILayout.FloatField(new GUIContent("My hero's speed", "In the toolkit: Max Run Speed in the hero's Movement Profile."), m_HeroSpeed), 0.1f, 50f);
                if (GUILayout.Button(new GUIContent("Match it", "Changes the speed of the animation so that the feet fit your hero.")))
                {
                    float want = s.speed * m_HeroSpeed / ground;
                    if (want > 4f || want < 0.25f) ShowNotification(new GUIContent(want > 4f ? (s.kind == MoveKind.Run ? "That's faster than this run can go. The feet will slide a little. A slower hero or a sprint fits better." : "That's too fast for this movement. Use a run instead of a walk.") : "That's too slow for this movement. Use a walk instead of a run."), 4f);
                    Change("Match the speed", x => { x.speed = Mathf.Clamp(want, 0.25f, 4f); return x; });
                }
            }
        }

        /// <summary>Good settings again. Poses that were changed by hand stay.</summary>
        MotionSettings Again(MotionSettings old, MoveKind? kind)
        {
            var s = Flattener.Suggest(m_Movement.recording, kind);
            s.fixes = old.fixes;
            return s;
        }

        void StepUnity()
        {
            bool made = m_Drawing != null && m_Drawing.character != null;
            Heading(4, "Into your game", made, made ? $"{m_Drawing.name} is in the project. Press again after changes." : "Turns it into a character with real Unity animations.");
            using (new EditorGUI.DisabledScope(m_Drawing == null || m_Motion == null))
            {
                if (GUILayout.Button(new GUIContent("Make the character with this movement", "Makes a prefab and an animation, or updates them."), GUILayout.Height(30f)))
                {
                    CharacterMaker.MakeCharacter(m_Drawing);
                    var clip = CharacterMaker.MakeClip(m_Drawing, m_Movement);
                    Done($"{m_Drawing.name} has the animation {clip.name}.", clip);
                    GUIUtility.ExitGUI();
                }
                if (made)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        if (GUILayout.Button(new GUIContent("Show it in the scene", "Puts the character in the open scene. Press Play to see it move."))) { CharacterMaker.PutInScene(m_Drawing); Done("It's in the scene. Press Play to see it move.", m_Drawing.character); }
                        if (GUILayout.Button(new GUIContent("Add all movements", "Makes an animation of every movement in the list."))) { AllMovements(new List<Drawing> { m_Drawing }, m_Movements); GUIUtility.ExitGUI(); }
                    }
                    if (GUILayout.Button(new GUIContent("Try it in the practice room", "Walk, jump and attack with your character. Your own scene comes back when you stop."), GUILayout.Height(26f))) { Practice.Go(m_Drawing, m_Movements); GUIUtility.ExitGUI(); }
                }
                if (m_Drawings.Count > 1)
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label(new GUIContent($"All {m_Drawings.Count} characters", "Every character carries itself in its own way, see Attitude in step 1."), GUILayout.Width(110f));
                        if (GUILayout.Button(new GUIContent("Get this movement", "Makes or updates this one animation for every character."), EditorStyles.miniButton)) { AllMovements(m_Drawings, new List<Movement> { m_Movement }); GUIUtility.ExitGUI(); }
                        if (GUILayout.Button(new GUIContent("Get all of them", "Makes or updates every animation of every character."), EditorStyles.miniButton)) { AllMovements(m_Drawings, m_Movements); GUIUtility.ExitGUI(); }
                    }
                GUILayout.Space(6f);
                m_PictureHeight = EditorGUILayout.IntPopup("Picture height", m_PictureHeight, new[] { "128 pixels", "256 pixels", "512 pixels", "1024 pixels" }, new[] { 128, 256, 512, 1024 });
                m_PictureFps = EditorGUILayout.IntPopup("Pictures a second", m_PictureFps, new[] { "12 (hand-drawn look)", "15", "24 (film)", "30 (smooth)" }, new[] { 12, 15, 24, 30 });
                if (Wearing != null) GUILayout.Label($"The pictures will show the outfit {Wearing.name}.", m_Small);
                if (FrameDataLink.There && m_Movement != null && m_Movement.settings.kind == MoveKind.Attack)
                    m_ForFrameData = GUILayout.Toggle(m_ForFrameData, new GUIContent("Also make a Frame Data attack", "With hit boxes on the weapon while it hits. Boxes you draw later are kept when you save again."));
                if (GUILayout.Button(new GUIContent("Save as pictures", "One PNG for every frame, and an animation that shows them. For Frame Data, the toolkit's Animation Setup, or to paint over.")))
                {
                    if (CharacterMaker.HasPictures(m_Drawing, m_Movement, Wearing) && !EditorUtility.DisplayDialog("2D Mocap", $"There are already pictures of {m_Movement.name}. If you painted over them, that work is lost when they are saved again.", "Save them again", "Cancel")) GUIUtility.ExitGUI();
                    var clip = CharacterMaker.SavePictures(m_Drawing, m_Movement, m_PictureHeight, m_PictureFps, Wearing, out int count);
                    if (m_ForFrameData && FrameDataLink.There && m_Movement.settings.kind == MoveKind.Attack) FrameDataLink.Make(m_Drawing, m_Movement, clip, m_PictureFps);
                    Done($"{count} pictures saved, with an animation.", clip);
                    GUIUtility.ExitGUI();
                }
                if (m_Movements.Count > 1 && GUILayout.Button(new GUIContent($"Save all {m_Movements.Count} movements as pictures", "Each in a folder of its own."), EditorStyles.miniButton)) { AllPictures(); GUIUtility.ExitGUI(); }
            }
            if (!string.IsNullOrEmpty(m_Done))
            {
                GUILayout.Label("\u2713 " + m_Done, m_Good);
                if (m_DoneThing != null && GUILayout.Button("Show me where", EditorStyles.miniButton)) { Selection.activeObject = m_DoneThing; EditorGUIUtility.PingObject(m_DoneThing); }
            }
            if (m_Drawing != null) ToolkitPanel();
            GUILayout.Space(12f);
        }

        // ---------------------------------------------------------------- small helpers

        void Done(string text, UnityEngine.Object thing) { m_Done = text; m_DoneThing = thing; }

        void SetDrawing(Drawing d)
        {
            if (d == null) return;
            m_Drawing = d;
            m_Changed = true;
            m_Said = DrawingFiles.Check(d);
            m_Checked = true;
            m_Done = null;
            if (m_Mode == Mode.Photo) m_Mode = Mode.Watch;
            Lists();
            Repaint();
        }

        void NewMovement()
        {
            m_Time = 0f;
            m_Playing = true;
            m_Done = null;
            m_Changed = true;
            if (m_Mode != Mode.Photo) m_Mode = Mode.Watch;
            Repaint();
        }

        static int Pick<T>(string label, List<T> list, T now) where T : UnityEngine.Object
        {
            list.RemoveAll(x => x == null);
            if (list.Count == 0) return -1;
            var names = new string[list.Count];
            for (int i = 0; i < names.Length; i++) names[i] = list[i].name;
            int at = list.IndexOf(now), next = EditorGUILayout.Popup(label, at, names);
            return next != at ? next : -1;
        }

        void Change(string what, Func<MotionSettings, MotionSettings> how)
        {
            Undo.RecordObject(m_Movement, what);
            m_Movement.settings = how(m_Movement.settings);
            EditorUtility.SetDirty(m_Movement);
            m_Changed = true;
        }

        void Setting(string label, string help, bool value, Action<bool> set)
        {
            bool now = EditorGUILayout.ToggleLeft(new GUIContent(label, help), value);
            if (now != value) Change(label, x => { set(now); return x; });
        }

        void Setting(string label, string help, float value, float least, float most, Action<float> set)
        {
            EditorGUI.BeginChangeCheck();
            float now = EditorGUILayout.Slider(new GUIContent(label, help), value, least, most);
            if (EditorGUI.EndChangeCheck()) Change(label, x => { set(now); return x; });
        }

        static void SaveTemplate()
        {
            string art = Work.Art("Drawing template.png");
            if (art == null) { EditorUtility.DisplayDialog("2D Mocap", "The template is missing from the tool's Art folder. Import the tool again to get it back.", "OK"); return; }
            string to = EditorUtility.SaveFilePanel("Save the drawing template", "", "My character", "png");
            if (string.IsNullOrEmpty(to)) return;
            File.Copy(art, to, true);
            EditorUtility.RevealInFinder(to);
        }

        void AddMocap(string file)
        {
            var made = MocapFiles.Add(file, out string problem);
            if (problem != null) EditorUtility.DisplayDialog("2D Mocap", problem, "OK");
            if (made.Count == 0) return;
            m_Movement = made[0];
            if (m_Drawing == null) SetDrawing(DrawingFiles.Puppet());
            Lists();
            NewMovement();
        }

        void AddPicture(string file)
        {
            var pixels = Work.Load(file, out int w, out int h);
            if (pixels == null) { EditorUtility.DisplayDialog("2D Mocap", "This picture can't be read. Save it as PNG or JPG.", "OK"); return; }
            // No see-through background: it's a photo or a scan.
            if (!Paper.SeeThrough(pixels)) { StartPhoto(Path.GetFileNameWithoutExtension(file), pixels, w, h); return; }
            string name = Work.Clean(Path.GetFileNameWithoutExtension(file));
            if (File.Exists($"{Work.Drawings}/{name}.png") && Path.GetFullPath(file) != Path.GetFullPath($"{Work.Drawings}/{name}.png") && !EditorUtility.DisplayDialog("2D Mocap", $"There is already a drawing named {name}. Is this a new version of it?\n\nThe old picture is replaced. Joints and movements stay.", "Yes, replace it", "Cancel")) return;
            var d = DrawingFiles.Add(file, out var said);
            if (d == null) { EditorUtility.DisplayDialog("2D Mocap", string.Join("\n", said), "OK"); return; }
            SetDrawing(d);
            m_Said = said;
        }

        /// <summary>Files can be dropped anywhere in the window.</summary>
        void Drops()
        {
            var e = Event.current;
            if (e.type != EventType.DragUpdated && e.type != EventType.DragPerform) return;
            var files = new List<string>();
            foreach (var path in DragAndDrop.paths)
            {
                if (Directory.Exists(path)) { files.AddRange(MocapFiles.In(path)); continue; }
                string kind = Path.GetExtension(path).ToLowerInvariant();
                if (MocapFiles.Takes(path) || kind == ".png" || kind == ".jpg" || kind == ".jpeg") files.Add(path);
            }
            if (files.Count == 0) return;
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            if (e.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                // After this event, because questions and progress bars can't be shown in the middle of it.
                EditorApplication.delayCall += () =>
                {
                    var mocap = files.FindAll(MocapFiles.Takes);
                    if (mocap.Count == 1) AddMocap(mocap[0]); else if (mocap.Count > 1) AddMany(mocap);
                    foreach (var file in files) if (!MocapFiles.Takes(file)) AddPicture(file);
                };
            }
            e.Use();
        }

        void Keys()
        {
            var e = Event.current;
            if (e.type != EventType.KeyDown || EditorGUIUtility.editingTextField || m_Motion == null || m_Mode != Mode.Watch) return;
            switch (e.keyCode)
            {
                case KeyCode.Space: m_Playing = !m_Playing; break;
                case KeyCode.LeftArrow: Step(-1); break;
                case KeyCode.RightArrow: Step(1); break;
                case KeyCode.Home: m_Playing = false; m_Time = 0f; break;
                case KeyCode.End: m_Playing = false; m_Time = (m_Motion.frames - 1) / m_Motion.fps; break;
                default: return;
            }
            e.Use();
            Repaint();
        }

        void Step(int by)
        {
            m_Playing = false;
            int f = Frame + by;
            f = m_Motion.loop ? (f + m_Motion.frames) % m_Motion.frames : Mathf.Clamp(f, 0, m_Motion.frames - 1);
            m_Time = f / m_Motion.fps;
        }
    }
}

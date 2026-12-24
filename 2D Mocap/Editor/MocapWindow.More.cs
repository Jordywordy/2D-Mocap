using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Mocap2D
{
    public partial class MocapWindow
    {
        [SerializeField] bool m_ShowExtras, m_ShowPoses, m_ShowJoin, m_Ghosts;
        [SerializeField] int m_Extra = -1, m_OutfitNow = -1, m_ReadyPose;
        [SerializeField] Movement m_JoinWith;
        List<SavedPose> m_Poses = new List<SavedPose>();

        Outfit Wearing => m_Drawing != null && m_OutfitNow >= 0 && m_OutfitNow < m_Drawing.outfits.Count ? m_Drawing.outfits[m_OutfitNow] : null;

        // ---------------------------------------------------------------- weapon, cape and clothes

        void Things()
        {
            m_ShowExtras = EditorGUILayout.Foldout(m_ShowExtras, "Weapon, cape, hair and outfits", true);
            if (!m_ShowExtras) return;
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Practice sword", "A sword to try things with."), EditorStyles.miniButton)) AddExtra(Work.Art("Practice sword.png"), "Sword", false);
                if (GUILayout.Button(new GUIContent("Practice cape", "A cape that swings."), EditorStyles.miniButton)) AddExtra(Work.Art("Practice cape.png"), "Cape", true);
            }
            if (GameLink.Now != null && EditorGUILayout.DropdownButton(new GUIContent("A weapon from the Weapon Studio", "Puts one of your game's weapons in the hand, at its own size and held where the Weapon Studio holds it."), FocusType.Keyboard, EditorStyles.miniPullDown))
            {
                var menu = new GenericMenu();
                var weapons = GameLink.Now.Weapons();
                if (weapons == null || weapons.Count == 0) menu.AddDisabledItem(new GUIContent("No weapons yet. Make one with Tools > Metroidvania > Weapon Studio (toolkit 0.23.0 or newer)"));
                else foreach (var w in weapons) { var one = w; menu.AddItem(new GUIContent(one.name.Replace('/', '-')), false, () => TakeWeapon(one.name, one.picture)); }
                menu.ShowAsContext();
            }
            if (GUILayout.Button(new GUIContent("Add my own picture...", "A PNG of only the weapon, cape, scarf or hair, with a see-through background."), EditorStyles.miniButton))
            {
                string file = EditorUtility.OpenFilePanelWithFilters("A weapon, cape or hair", "", new[] { "Pictures", "png" });
                if (!string.IsNullOrEmpty(file))
                {
                    int kind = EditorUtility.DisplayDialogComplex("2D Mocap", $"What is {Path.GetFileNameWithoutExtension(file)}?", "It's held, like a sword", "Cancel", "It hangs, like a cape or hair");
                    if (kind != 1) AddExtra(file, Work.Clean(Path.GetFileNameWithoutExtension(file)), kind == 2);
                }
                GUIUtility.ExitGUI();
            }
            var list = m_Drawing.extras;
            if (list.Count > 0)
            {
                m_Extra = Mathf.Clamp(m_Extra, 0, list.Count - 1);
                var names = new string[list.Count];
                for (int i = 0; i < names.Length; i++) names[i] = list[i].name;
                m_Extra = EditorGUILayout.Popup("Change", m_Extra, names);
                One(list[m_Extra]);
            }
            Outfits();
        }

        void One(Extra x)
        {
            EditorGUI.BeginChangeCheck();
            using (new EditorGUILayout.HorizontalScope())
            {
                // The point where it's held, chosen on the picture itself.
                var box = GUILayoutUtility.GetRect(96f, 120f, GUILayout.Width(96f));
                Pad(box, x);
                using (new EditorGUILayout.VerticalScope())
                {
                    GUILayout.Label(x.trail ? "Click where the hand holds it. Shift-click the tip of the blade." : "Click where it's held or tied.", m_Small);
                    bool shown = GUILayout.Toggle(!x.hidden, "Wear it");
                    bool swings = GUILayout.Toggle(x.swings, new GUIContent("Swings by itself", "For capes, scarves and hair."));
                    bool trail = GUILayout.Toggle(x.trail, new GUIContent("Swoosh while hitting", "A painted trail behind the blade."));
                    if (GUI.changed) { Undo.RecordObject(m_Drawing, "Change " + x.name); x.hidden = !shown; x.swings = swings; x.trail = trail; }
                }
            }
            var part = (Part)EditorGUILayout.Popup("On which part", (int)x.part, PartNames);
            var layer = (ExtraPlace)EditorGUILayout.EnumPopup(new GUIContent("Where", "A sword is mostly behind the hand, a cape behind everything."), x.layer);
            float tall = EditorGUILayout.Slider(new GUIContent("Size (meters)", "How tall the picture is in the game."), x.tall, 0.1f, m_Drawing.tall * 2f);
            float angle = EditorGUILayout.Slider("Angle", x.angle, -180f, 180f);
            float stiff = x.stiff, weight = x.weight;
            if (x.swings)
            {
                stiff = EditorGUILayout.Slider(new GUIContent("Stiff", "0 = thin cloth, 1 = thick leather."), stiff, 0f, 1f);
                weight = EditorGUILayout.Slider(new GUIContent("Heavy", "0 = floats like silk, 1 = falls like a chain."), weight, 0f, 1f);
            }
            var color = x.trail ? EditorGUILayout.ColorField("Swoosh colour", x.trailColor) : x.trailColor;
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(m_Drawing, "Change " + x.name);
                x.part = part; x.layer = layer; x.tall = tall; x.angle = angle; x.stiff = stiff; x.weight = weight; x.trailColor = color;
                Drawn();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Drag the white circle in the view to move it.", m_Small);
                if (GUILayout.Button("Remove", EditorStyles.miniButton, GUILayout.Width(64f)))
                {
                    Undo.RecordObject(m_Drawing, "Remove " + x.name);
                    m_Drawing.extras.Remove(x);
                    Drawn();
                    GUIUtility.ExitGUI();
                }
            }
        }

        static string[] s_PartNames;
        static string[] PartNames
        {
            get
            {
                if (s_PartNames != null) return s_PartNames;
                s_PartNames = new string[Parts.Count];
                for (int i = 0; i < Parts.Count; i++) s_PartNames[i] = Parts.Name(i);
                return s_PartNames;
            }
        }

        void Pad(Rect box, Extra x)
        {
            EditorGUI.DrawRect(box, k_Back);
            if (x.picture == null) return;
            float k = Mathf.Min(box.width / x.ratio, box.height), w = k * x.ratio;
            var r = new Rect(box.center.x - w * 0.5f, box.center.y - k * 0.5f, w, k);
            GUI.DrawTexture(r, x.picture, ScaleMode.StretchToFill, true);
            void Dot(Vector2 p, Color c)
            {
                var at = new Vector2(r.x + p.x * r.width, r.yMax - p.y * r.height);
                EditorGUI.DrawRect(new Rect(at.x - 4f, at.y - 4f, 8f, 8f), Color.black);
                EditorGUI.DrawRect(new Rect(at.x - 3f, at.y - 3f, 6f, 6f), c);
            }
            Dot(x.grip, k_Near);
            if (x.trail) Dot(x.tip, new Color(0.5f, 0.9f, 0.5f));
            var e = Event.current;
            if (e.type != EventType.MouseDown || e.button != 0 || !box.Contains(e.mousePosition)) return;
            var to = new Vector2(Mathf.Clamp01((e.mousePosition.x - r.x) / r.width), Mathf.Clamp01((r.yMax - e.mousePosition.y) / r.height));
            Undo.RecordObject(m_Drawing, "Hold " + x.name);
            if (x.trail && e.shift) x.tip = to; else x.grip = to;
            Drawn();
            e.Use();
        }

        void TakeWeapon(string name, Sprite picture)
        {
            if (m_Drawing == null || picture == null) return;
            string file = AssetDatabase.GetAssetPath(picture.texture);
            name = Work.Clean(name);
            if (!file.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || (AssetImporter.GetAtPath(file) is TextureImporter t && t.spriteImportMode != SpriteImportMode.Single))
            {
                EditorUtility.DisplayDialog("2D Mocap", $"The picture of {name} has to be a PNG with only the weapon in it.", "OK");
                return;
            }
            bool isNew = !m_Drawing.extras.Exists(e => e.name == name);
            AddExtra(file, name, false);
            var x = m_Drawing.extras.Find(e => e.name == name);
            if (x == null) return;
            if (isNew)
            {
                x.grip = new Vector2(picture.pivot.x / picture.rect.width, picture.pivot.y / picture.rect.height);
                x.tall = picture.rect.height / picture.pixelsPerUnit;
                x.trail = x.grip.y < 0.45f; // a bow is held in its middle and leaves no swoosh
            }
            x.hidden = false;
            // One weapon in the hand at a time. The others are only taken off: "Wear it" brings them back.
            foreach (var other in m_Drawing.extras) if (other != x && !other.swings && other.part == x.part) other.hidden = true;
            Drawn();
        }

        void AddExtra(string file, string name, bool hangs)
        {
            if (file == null) { ShowNotification(new GUIContent("This picture is missing from the tool's Art folder. Import the tool again."), 4f); return; }
            string folder = Work.Drawings + "/Extras";
            Work.Need(folder);
            string path = $"{folder}/{name}.png";
            if (Path.GetFullPath(file) != Path.GetFullPath(path)) File.Copy(file, path, true);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var pixels = Work.Load(path, out int w, out int h);
            if (pixels == null) { EditorUtility.DisplayDialog("2D Mocap", "This picture can't be read. Save it as PNG.", "OK"); return; }
            DrawingFiles.Settings(path, 100f, null, Mathf.Max(w, h));
            var picture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            Undo.RecordObject(m_Drawing, "Add " + name);
            // The same name again: a new picture for it.
            var x = m_Drawing.extras.Find(e => e.name == name);
            if (x == null)
            {
                x = hangs
                    ? new Extra { name = name, part = Part.Chest, grip = new Vector2(0.5f, 0.96f), place = new Vector2(-45f, 290f), tall = m_Drawing.tall * 0.53f, swings = true, stiff = 0.2f, weight = 0.45f, layer = ExtraPlace.BehindEverything }
                    : new Extra { name = name, part = Part.NearHand, grip = new Vector2(0.5f, 0.14f), place = new Vector2(0f, -75f), angle = -90f, tall = m_Drawing.tall * 0.58f, trail = true, tip = new Vector2(0.5f, 0.97f) };
                m_Drawing.extras.Add(x);
            }
            x.picture = picture;
            x.ratio = w / (float)Mathf.Max(1, h);
            m_Extra = m_Drawing.extras.IndexOf(x);
            Drawn();
        }

        void Outfits()
        {
            GUILayout.Space(4f);
            var list = m_Drawing.outfits;
            var names = new string[list.Count + 1];
            names[0] = "The first drawing";
            for (int i = 0; i < list.Count; i++) names[i + 1] = list[i].name;
            m_OutfitNow = Mathf.Clamp(EditorGUILayout.Popup(new GUIContent("Outfit", "Armour, other clothes or other colours. In the game: MocapCharacter.Wear(\"name\")."), Mathf.Clamp(m_OutfitNow, -1, list.Count - 1) + 1, names) - 1, -1, list.Count - 1);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Add an outfit...", "Paint only the parts that change, on the same template, and choose that PNG here."), EditorStyles.miniButton))
                {
                    string file = EditorUtility.OpenFilePanelWithFilters("An outfit painted on the template", "", new[] { "Pictures", "png" });
                    if (!string.IsNullOrEmpty(file)) AddOutfit(file);
                    GUIUtility.ExitGUI();
                }
                using (new EditorGUI.DisabledScope(Wearing == null))
                    if (GUILayout.Button("Remove it", EditorStyles.miniButton, GUILayout.Width(80f)))
                    {
                        ForgetColours();
                        Undo.RecordObject(m_Drawing, "Remove outfit");
                        list.RemoveAt(m_OutfitNow);
                        m_OutfitNow = -1;
                        Drawn();
                    }
            }
            Colours();
        }

        void AddOutfit(string file)
        {
            string name = Work.Clean(Path.GetFileNameWithoutExtension(file)), folder = $"{Work.Drawings}/{Work.Clean(m_Drawing.name)} outfits";
            var pixels = Work.Load(file, out int w, out int h);
            if (pixels == null || !Paper.SeeThrough(pixels)) { EditorUtility.DisplayDialog("2D Mocap", "An outfit has to be a PNG with a see-through background, painted on the same template as the character.", "OK"); return; }
            Work.Need(folder);
            string path = $"{folder}/{name}.png";
            if (Path.GetFullPath(file) != Path.GetFullPath(path)) File.Copy(file, path, true);
            StoreOutfit(name, path, pixels, w, h);
        }

        /// <summary>Adds an outfit from a picture that is already in the project, or brings one up to date.</summary>
        void StoreOutfit(string name, string path, Color32[] pixels, int w, int h)
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            DrawingFiles.Settings(path, 100f, null, Mathf.Max(w, h));
            Undo.RecordObject(m_Drawing, "Outfit " + name);
            var o = m_Drawing.outfits.Find(x => x.name == name);
            if (o == null) m_Drawing.outfits.Add(o = new Outfit { name = name });
            o.picture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            int count = 0;
            for (int i = 0; i < Parts.Count; i++)
            {
                o.has[i] = !m_Drawing[i].hidden && Paper.Painted(pixels, w, h, m_Drawing[i].area).width > 10;
                if (o.has[i]) count++;
            }
            m_OutfitNow = m_Drawing.outfits.IndexOf(o);
            Drawn();
            Done($"{name} changes {count} of {Parts.Count} parts.", o.picture);
        }

        void Drawn() { EditorUtility.SetDirty(m_Drawing); m_Changed = true; Repaint(); }

        // ---------------------------------------------------------------- timing of an attack

        void Timing(MotionSettings s)
        {
            if (s.kind != MoveKind.Attack) return;
            GUILayout.Space(4f);
            if (!s.HasHit)
            {
                GUILayout.Label("No hit is marked.", m_Small);
                if (GUILayout.Button("Find the hit", EditorStyles.miniButton)) FindHit();
                return;
            }
            bool own = EditorGUILayout.ToggleLeft(new GUIContent("My own timing", "Say how long the wind-up, the hit and the recovery last. The orange piece in the bar at the bottom is the hit: drag its ends."), s.timing);
            if (own != s.timing) Change("Timing", x => { if (own && !x.timing) Flattener.Natural(x, m_Movement.recording.fps); x.timing = own; return x; });
            if (!s.timing) return;
            Frames("Wind-up", "The warning: longer is easier to read and feels heavier.", s.windup, v => s.windup = v);
            Frames("Hit", "Short is powerful.", s.strike, v => s.strike = v);
            Frames("Recovery", "The time in which the attacker is open.", s.recovery, v => s.recovery = v);
            using (new EditorGUILayout.HorizontalScope())
            {
                foreach (var (name, a, b, c) in new[] { ("Light", 8, 3, 12), ("Normal", 14, 4, 18), ("Heavy", 28, 5, 30), ("Boss", 45, 6, 45) })
                    if (GUILayout.Button(new GUIContent(name, $"{a}, {b} and {c} frames."), EditorStyles.miniButton)) Change(name + " timing", x => { x.windup = a / 60f; x.strike = b / 60f; x.recovery = c / 60f; return x; });
                if (GUILayout.Button(new GUIContent("Find the hit", "Looks for the fastest moment again."), EditorStyles.miniButton)) FindHit();
            }
            GUILayout.Label("60 frames are one second.", m_Small);
        }

        void FindHit() => Change("Find the hit", x => { Flattener.FindHit(m_Movement.recording, x.from, x.to, out x.hitFrom, out x.hitTo); return x; });

        void Frames(string label, string help, float seconds, Action<float> set)
        {
            EditorGUI.BeginChangeCheck();
            int now = EditorGUILayout.IntSlider(new GUIContent(label, help), Mathf.RoundToInt(seconds * 60f), 1, 90);
            if (EditorGUI.EndChangeCheck()) Change(label, x => { set(now / 60f); return x; });
        }

        // ---------------------------------------------------------------- fixing a pose

        void PosesPanel()
        {
            m_ShowPoses = EditorGUILayout.Foldout(m_ShowPoses, "Fix a pose, and saved poses", true);
            if (!m_ShowPoses || m_Motion == null) return;
            GUILayout.Label("Go to a frame with the arrow keys, then drag the circles on the character. The movement flows into your pose and out of it again.", m_Small);
            m_Ghosts = GUILayout.Toggle(m_Ghosts, new GUIContent("Show the poses before and after", "Ghosts, as animators use them."));
            var fix = FixHere();
            if (fix != null)
            {
                EditorGUI.BeginChangeCheck();
                bool always = GUILayout.Toggle(fix.always, new GUIContent("Change the whole movement like this", "For example to hold the sword arm higher all the time."));
                float reach = fix.always ? fix.reach : EditorGUILayout.Slider(new GUIContent("Blend (seconds)", "How long before and after the pose the change can be felt."), fix.reach, 0.03f, 1f);
                if (EditorGUI.EndChangeCheck()) Change("Pose", x => { fix.always = always; fix.reach = reach; return x; });
                if (GUILayout.Button("Undo my change on this frame", EditorStyles.miniButton)) Change("Remove pose", x => { x.fixes.Remove(fix); return x; });
            }
            GUILayout.Label("Use a pose on this frame", m_Small);
            using (new EditorGUILayout.HorizontalScope())
            {
                var names = new List<string>(ReadyPoses.Names);
                m_Poses.RemoveAll(p => p == null);
                foreach (var p in m_Poses) names.Add(p.name);
                m_ReadyPose = EditorGUILayout.Popup(Mathf.Clamp(m_ReadyPose, 0, names.Count - 1), names.ToArray());
                if (GUILayout.Button("Use it", EditorStyles.miniButton, GUILayout.Width(56f))) UsePose();
            }
            if (GUILayout.Button(new GUIContent("Save this pose...", "Keeps it in the list above, for every character and movement."), EditorStyles.miniButton)) { SavePose(); GUIUtility.ExitGUI(); }
        }

        /// <summary>The change that belongs to the frame on screen.</summary>
        PoseFix FixHere()
        {
            foreach (var f in m_Movement.settings.fixes) if (m_Motion.FrameOf(f.at) == Frame) return f;
            return null;
        }

        PoseFix FixOrNew()
        {
            var fix = FixHere();
            if (fix != null) return fix;
            fix = new PoseFix { at = m_Motion.source[Frame] };
            m_Movement.settings.fixes.Add(fix);
            return fix;
        }

        void UsePose()
        {
            m_Playing = false;
            Change("Use a pose", x =>
            {
                var fix = FixOrNew();
                if (m_ReadyPose < ReadyPoses.Names.Length) { ReadyPoses.Get(m_ReadyPose, m_Body, out var points, out float hips); SavedPose.PutInto(points, hips, fix, m_Motion, m_Body, Frame); }
                else m_Poses[m_ReadyPose - ReadyPoses.Names.Length].PutInto(fix, m_Motion, m_Body, Frame);
                return x;
            });
        }

        void SavePose()
        {
            string folder = Work.Folder + "/Poses";
            Work.Need(folder);
            string path = EditorUtility.SaveFilePanelInProject("Save this pose", "My pose", "asset", "Give the pose a name.", folder);
            if (string.IsNullOrEmpty(path)) return;
            var pose = AssetDatabase.LoadAssetAtPath<SavedPose>(path);
            bool isNew = pose == null;
            if (isNew) pose = CreateInstance<SavedPose>();
            pose.Take(m_Motion, m_Body, Frame);
            if (isNew) AssetDatabase.CreateAsset(pose, path); else EditorUtility.SetDirty(pose);
            AssetDatabase.SaveAssets();
            Lists();
        }

        // What can be dragged: the part that's turned, and how.
        enum Grab { Move, Turn, Reach }
        int m_GrabPart = -1;
        Grab m_Grab;

        void Handles_(Rect view, Rect world, float perUnit)
        {
            int frame = Frame;
            Vector2 Gui(Vector2 p) { p = m_Motion.Stretched(p, frame); return new Vector2(view.x + (p.x - world.xMin) * perUnit, view.yMax - (p.y - world.yMin) * perUnit); }
            Vector2 World_(Vector2 p) => new Vector2(world.xMin + (p.x - view.x) / perUnit, (world.yMin + (view.yMax - p.y) / perUnit) / m_Motion.Tall(frame));
            var joints = new Vector2[Parts.Count];
            m_Motion.Joints(m_Body, frame, joints);
            Vector2 End(int p) => joints[p] + Angles.Turn(new Vector2(m_Body.length[p], 0f), m_Motion.Turned(frame, p) + m_Body.drawn[p]);
            var all = new List<(int part, Grab grab, Vector2 at)> { (0, Grab.Move, joints[0]), ((int)Part.Chest, Grab.Turn, joints[(int)Part.Head]), ((int)Part.Head, Grab.Turn, End((int)Part.Head)) };
            foreach (int limb in new[] { 6, 12, 3, 9 })
            {
                all.Add((limb, Grab.Turn, joints[limb + 1]));
                all.Add((limb, Grab.Reach, joints[limb + 2]));
                all.Add((limb + 2, Grab.Turn, End(limb + 2)));
            }
            var e = Event.current;
            int near = -1;
            float best = 13f;
            for (int i = 0; i < all.Count; i++)
            {
                float d = Vector2.Distance(Gui(all[i].at), e.mousePosition);
                if (d <= best) { best = d; near = i; }
            }
            if (e.type == EventType.Repaint)
            {
                Handles.BeginGUI();
                for (int i = 0; i < all.Count; i++)
                {
                    int p = all[i].part;
                    bool held = m_GrabPart == p && m_Grab == all[i].grab;
                    Handles.color = held || i == near && m_GrabPart < 0 ? Color.white : p >= 6 && p <= 8 || p >= 12 ? k_Far : p >= 3 ? k_Near : k_Middle;
                    Handles.DrawWireDisc(Gui(all[i].at), Vector3.forward, held || i == near ? 8f : 5.5f, 2.5f);
                }
                Handles.EndGUI();
            }
            if (e.type == EventType.MouseMove) Repaint();
            int id = GUIUtility.GetControlID(FocusType.Passive);
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown when e.button == 0 && view.Contains(e.mousePosition) && near >= 0:
                    m_GrabPart = all[near].part;
                    m_Grab = all[near].grab;
                    m_Playing = false;
                    m_Time = frame / m_Motion.fps;
                    GUIUtility.hotControl = id;
                    e.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id && m_GrabPart >= 0:
                    Pull(World_(e.mousePosition), joints, all.Find(a => a.part == m_GrabPart && a.grab == m_Grab).at, frame);
                    e.Use();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    m_GrabPart = -1;
                    e.Use();
                    break;
            }
        }

        void Pull(Vector2 to, Vector2[] joints, Vector2 at, int frame)
        {
            int p = m_GrabPart;
            Change("Change a pose", x =>
            {
                var fix = FixOrNew();
                if (m_Grab == Grab.Move) fix.hips += (to - at) * (1f / m_Body.LegLength);
                else if (m_Grab == Grab.Turn) fix.Turn(p, Angles.Near(Angles.Of(to - joints[p]) - Angles.Of(at - joints[p]), 0f), false);
                else
                {
                    // A hand or foot is pulled: the elbow or knee bends the way it already did.
                    Vector2 middle = joints[p + 1] - joints[p], end = at - joints[p], goal = to - joints[p];
                    float a = m_Body.length[p], b = m_Body.length[p + 1], d = Mathf.Clamp(goal.magnitude, Mathf.Abs(a - b) + 0.001f, a + b - 0.001f);
                    float side = middle.x * end.y - middle.y * end.x <= 0f ? 1f : -1f;
                    float bend = Mathf.Acos(Mathf.Clamp((a * a + d * d - b * b) / (2f * a * d), -1f, 1f)) * Mathf.Rad2Deg * side;
                    float upper = Angles.Of(goal) + bend;
                    float lower = Angles.Of(Angles.Turn(new Vector2(d, 0f), Angles.Of(goal)) - Angles.Turn(new Vector2(a, 0f), upper));
                    fix.Turn(p, Angles.Near(upper - m_Body.drawn[p] - m_Motion.Turned(frame, p), 0f), true);
                    fix.Turn(p + 1, Angles.Near(lower - m_Body.drawn[p + 1] - m_Motion.Turned(frame, p + 1), 0f), true);
                }
                return x;
            });
            // The next pull has to start from the new pose.
            Update_();
            Repaint();
        }

        /// <summary>The circle that moves a weapon or cape.</summary>
        void ExtraHandle(Rect view, Rect world, float perUnit)
        {
            if (m_Extra < 0 || m_Extra >= m_Drawing.extras.Count || m_Drawing.extras[m_Extra].hidden || m_Show == null) return;
            var x = m_Drawing.extras[m_Extra];
            m_Show.extras.Hold(x, Frame, out var at, out _);
            var gui = new Vector2(view.x + (at.x - world.xMin) * perUnit, view.yMax - (at.y - world.yMin) * perUnit);
            var e = Event.current;
            if (e.type == EventType.Repaint)
            {
                Handles.BeginGUI();
                Handles.color = Color.white;
                Handles.DrawWireDisc(gui, Vector3.forward, 8f, 2.5f);
                Handles.EndGUI();
            }
            int id = GUIUtility.GetControlID(FocusType.Passive);
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown when e.button == 0 && Vector2.Distance(gui, e.mousePosition) < 13f:
                    m_Playing = false;
                    GUIUtility.hotControl = id;
                    e.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    Undo.RecordObject(m_Drawing, "Move " + x.name);
                    x.place += Angles.Turn(new Vector2(e.mousePosition.x - gui.x, gui.y - e.mousePosition.y) * (1f / (perUnit * m_Body.perPixel)), -m_Motion.Turned(Frame, (int)x.part));
                    Drawn();
                    Update_();
                    e.Use();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    e.Use();
                    break;
            }
        }

        // ---------------------------------------------------------------- joining

        void JoinPanel()
        {
            m_ShowJoin = EditorGUILayout.Foldout(m_ShowJoin, "Join with another movement", true);
            if (!m_ShowJoin) return;
            GUILayout.Label($"{m_Movement.name} goes over into the next one, for example a run into a slash. Both stay as they are, and the result is a new movement.", m_Small);
            int picked = Pick("And then", m_Movements, m_JoinWith);
            if (picked >= 0) m_JoinWith = m_Movements[picked];
            using (new EditorGUI.DisabledScope(m_JoinWith == null))
                if (GUILayout.Button("Join them", EditorStyles.miniButton))
                {
                    MotionSettings a = m_Movement.settings, b = m_JoinWith.settings;
                    string name = $"{m_Movement.name} then {m_JoinWith.name}";
                    var made = MocapFiles.Store(Joiner.Join(m_Movement.recording, a.from, a.to, m_JoinWith.recording, b.from, b.to, 0.2f, name), a.kind == MoveKind.Attack || b.kind == MoveKind.Attack ? MoveKind.Attack : MoveKind.Other);
                    Undo.RecordObject(made, "Join");
                    made.settings.from = 0;
                    made.settings.to = made.recording.frames - 1;
                    EditorUtility.SetDirty(made);
                    m_Movement = made;
                    NewMovement();
                    Lists();
                }
        }

        // ---------------------------------------------------------------- switches

        [MenuItem("Tools/2D Mocap/Switches", priority = 21)]
        static void Switches()
        {
            const string folder = Work.Folder + "/Resources", path = folder + "/" + MocapSettings.ResourceName + ".asset";
            var had = Resources.Load<MocapSettings>(MocapSettings.ResourceName);
            if (had == null)
            {
                Work.Need(folder);
                had = CreateInstance<MocapSettings>();
                AssetDatabase.CreateAsset(had, path);
            }
            had.AddMissing();
            EditorUtility.SetDirty(had);
            AssetDatabase.SaveAssets();
            Selection.activeObject = had;
            EditorGUIUtility.PingObject(had);
        }
    }

    /// <summary>The four switches of every part that runs in the game, as a table.</summary>
    [CustomEditor(typeof(MocapSettings))]
    class MocapSettingsInspector : Editor
    {
        public override void OnInspectorGUI()
        {
            var s = (MocapSettings)target;
            s.AddMissing();
            EditorGUILayout.HelpBox("Included = part of the game. On = on at the start. Player = may be changed in your options menu. Dev = only while you test, never in the finished game.", MessageType.None);
            EditorGUI.BeginChangeCheck();
            foreach (var one in s.switches)
            {
                string tip = ((TooltipAttribute)Attribute.GetCustomAttribute(typeof(MocapFeature).GetField(one.feature.ToString()), typeof(TooltipAttribute)))?.tooltip;
                EditorGUILayout.LabelField(new GUIContent(ObjectNames.NicifyVariableName(one.feature.ToString()), tip), EditorStyles.boldLabel);
                Undo.RecordObject(s, "Switches");
                using (new EditorGUILayout.HorizontalScope())
                {
                    one.included = GUILayout.Toggle(one.included, "Included");
                    using (new EditorGUI.DisabledScope(!one.included))
                    {
                        one.on = GUILayout.Toggle(one.on, "On");
                        one.player = GUILayout.Toggle(one.player, "Player");
                        one.devOnly = GUILayout.Toggle(one.devOnly, "Dev");
                    }
                }
            }
            if (EditorGUI.EndChangeCheck()) EditorUtility.SetDirty(s);
        }
    }
}

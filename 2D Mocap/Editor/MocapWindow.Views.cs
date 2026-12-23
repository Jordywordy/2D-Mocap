using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Mocap2D
{
    public partial class MocapWindow
    {
        enum Mode { Watch, Joints, Photo }
        [SerializeField] Mode m_Mode;

        static readonly Color k_Near = new Color(1f, 0.62f, 0.25f), k_Far = new Color(0.4f, 0.7f, 1f), k_Middle = new Color(0.85f, 0.85f, 0.85f), k_Back = new Color(0.2f, 0.215f, 0.24f);

        // ---------------------------------------------------------------- watching

        void WatchView(Rect all)
        {
            var bar = new Rect(all.x, all.y + 2f, all.width, 22f);
            GUILayout.BeginArea(bar);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(m_Playing ? "Pause (space)" : "Play (space)", EditorStyles.toolbarButton, GUILayout.Width(100f))) m_Playing = !m_Playing;
                foreach (var (name, slow) in new[] { ("25%", 0.25f), ("50%", 0.5f), ("100%", 1f) })
                    if (GUILayout.Toggle(Mathf.Approximately(m_Slow, slow), name, EditorStyles.toolbarButton, GUILayout.Width(44f)) && !Mathf.Approximately(m_Slow, slow)) m_Slow = slow;
                m_Before = GUILayout.Toggle(m_Before, new GUIContent("Show the mocap too", "Before and after, side by side."), EditorStyles.toolbarButton, GUILayout.Width(130f));
                m_ShowFeet = GUILayout.Toggle(m_ShowFeet, new GUIContent("Show planted feet", "Green under a foot that holds on to the ground."), EditorStyles.toolbarButton, GUILayout.Width(120f));
                GUILayout.FlexibleSpace();
                if (m_Motion != null) GUILayout.Label($"Frame {Frame + 1} of {m_Motion.frames}   {m_Motion.Seconds:0.00} s", EditorStyles.miniLabel);
            }
            GUILayout.EndArea();
            var time = new Rect(all.x + 8f, all.yMax - 62f, all.width - 16f, 56f);
            var view = new Rect(all.x, all.y + 26f, all.width - 4f, time.y - all.y - 32f);
            if (m_Motion == null)
            {
                EditorGUI.DrawRect(view, k_Back);
                GUI.Label(new Rect(view.x + 40f, view.center.y - 60f, view.width - 80f, 120f), "Press Walk under \"Samples\" on the left to see something move.\n\nOr drop your painted template and a mocap file here.", m_Big);
                return;
            }
            var after = view;
            if (m_Before)
            {
                var before = new Rect(view.x, view.y, view.width * 0.4f - 2f, view.height);
                after = new Rect(before.xMax + 4f, view.y, view.width - before.width - 4f, view.height);
                Stick(before);
                GUI.Label(new Rect(before.x + 8f, before.y + 4f, 200f, 20f), "Before: the mocap", EditorStyles.whiteLabel);
            }
            Puppet(after);
            if (m_Drawing != null)
            {
                var world = World(after, out float perUnit);
                if (m_ShowPoses) Handles_(after, world, perUnit); else if (m_ShowExtras) ExtraHandle(after, world, perUnit);
            }
            GUI.Label(new Rect(after.x + 8f, after.y + 4f, 300f, 20f), m_Drawing != null ? "After: " + m_Drawing.name : "Choose a character on the left", EditorStyles.whiteLabel);
            Timeline(time);
        }

        /// <summary>The piece of the world a view shows: the character, with room for a raised arm or a jump.</summary>
        Rect World(Rect view, out float perUnit)
        {
            float tall = m_Drawing != null ? m_Drawing.tall : 1.8f, high = tall * 1.65f, wide = tall * 1.5f;
            perUnit = Mathf.Max(1f, Mathf.Min(view.height / high, view.width / wide));
            float w = view.width / perUnit, h = view.height / perUnit, x = 0f;
            // Follows the character, unless it stays on the spot anyway.
            if (!m_Movement.settings.onTheSpot || !m_Motion.loop) x = m_Motion.hips[Frame].x;
            return new Rect(x - w * 0.5f, -tall * 0.18f, w, h);
        }

        void Puppet(Rect view)
        {
            if (Event.current.type != EventType.Repaint || view.width < 8f || view.height < 8f) return;
            var world = World(view, out float perUnit);
            float dots = EditorGUIUtility.pixelsPerPoint;
            var texture = RenderTexture.GetTemporary(Mathf.CeilToInt(view.width * dots), Mathf.CeilToInt(view.height * dots), 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB, 4);
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            int frame = Frame;
            float line = 1.5f / perUnit;
            if (m_Show != null) m_Show.outfit = m_Trying ?? Wearing;
            PuppetView.Draw(texture, world, linear ? k_Back.linear : k_Back, m_Show, frame, () =>
            {
                PuppetView.Box(world.xMin, world.yMin, world.xMax, 0f, new Color(0.15f, 0.16f, 0.18f));
                PuppetView.Box(world.xMin, -line, world.xMax, 0f, new Color(0.6f, 0.62f, 0.66f));
                // The ground passes by at the speed your hero should move, so sliding feet would show.
                float gone = m_Movement.settings.onTheSpot ? m_Motion.groundSpeed * m_Time : 0f;
                float step = 0.5f, first = Mathf.Ceil((world.xMin + gone) / step) * step - gone;
                for (float x = first; x < world.xMax; x += step) PuppetView.Box(x, -line * 7f, x + line, 0f, new Color(0.6f, 0.62f, 0.66f));
                if (!m_ShowFeet) return;
                m_Motion.Joints(m_Body, frame, s_Joints);
                for (int side = 0; side < 2; side++)
                {
                    if (!m_Motion.planted[frame * 2 + side]) continue;
                    int foot = side == 0 ? (int)Part.NearFoot : (int)Part.FarFoot;
                    float x = s_Joints[foot].x + Angles.Turn(m_Body.ball[side], m_Motion.Turned(frame, foot)).x, wide = m_Body.LegLength * 0.12f;
                    PuppetView.Box(x - wide, -line * 4f, x + wide, -line * 1.5f, new Color(0.4f, 0.9f, 0.45f));
                }
            }, m_ShowPoses && m_Ghosts ? Around(frame) : null);
            GUI.DrawTexture(view, texture, ScaleMode.StretchToFill, false);
            RenderTexture.ReleaseTemporary(texture);
        }

        /// <summary>Two poses before this one and two after it.</summary>
        int[] Around(int frame)
        {
            int step = Mathf.Max(1, Mathf.RoundToInt(m_Motion.fps * 0.08f));
            var list = new List<int>();
            foreach (int k in new[] { -2, 2, -1, 1 })
            {
                int f = frame + k * step;
                if (m_Motion.loop) f = (f % m_Motion.frames + m_Motion.frames) % m_Motion.frames;
                if (f >= 0 && f < m_Motion.frames) list.Add(f);
            }
            return list.ToArray();
        }

        static readonly Vector2[] s_Joints = new Vector2[Parts.Count];

        void Stick(Rect view)
        {
            EditorGUI.DrawRect(view, k_Back);
            if (Event.current.type != EventType.Repaint || m_Side == null) return;
            int last = m_Side.frames - 1;
            int f = Mathf.Clamp(Mathf.RoundToInt(m_Motion.source[Frame]) - Mathf.Max(0, m_Movement.settings.from), 0, last);
            float scale = Mathf.Min(view.height / (m_Side.leg * 3.1f), view.width / (m_Side.leg * 2.8f));
            var ground = new Vector2(view.center.x, view.yMax - view.height * 0.11f);
            Vector3 At(Joint j) { var p = m_Side[f, j]; return new Vector3(ground.x + p.x * scale, ground.y - (p.y + m_Side.height[f]) * scale); }
            Handles.BeginGUI();
            Handles.color = k_Middle * 0.7f;
            Handles.DrawLine(new Vector3(view.x, ground.y), new Vector3(view.xMax, ground.y));
            void Line(Color color, params Joint[] joints)
            {
                Handles.color = color;
                var points = new Vector3[joints.Length];
                for (int i = 0; i < joints.Length; i++) points[i] = At(joints[i]);
                Handles.DrawAAPolyLine(5f, points);
            }
            Line(k_Far, Joint.Neck, Joint.LeftArm, Joint.LeftElbow, Joint.LeftHand, Joint.LeftFingers);
            Line(k_Far, Joint.Hips, Joint.LeftLeg, Joint.LeftKnee, Joint.LeftFoot, Joint.LeftToes);
            Line(k_Middle, Joint.Hips, Joint.Spine, Joint.Neck, Joint.Head, Joint.HeadTop);
            Line(k_Near, Joint.Hips, Joint.RightLeg, Joint.RightKnee, Joint.RightFoot, Joint.RightToes);
            Line(k_Near, Joint.Neck, Joint.RightArm, Joint.RightElbow, Joint.RightHand, Joint.RightFingers);
            Handles.EndGUI();
        }

        // ---------------------------------------------------------------- the time

        int m_Drag; // 1 = the time, 2 = the beginning, 3 = the end, 4 and 5 = the ends of the hit

        void Timeline(Rect r)
        {
            var set = m_Movement.settings;
            int all = m_Movement.recording.frames - 1;
            int from = Mathf.Clamp(set.from, 0, all), to = Mathf.Clamp(set.to, from, all);
            var track = new Rect(r.x + 8f, r.y + 8f, r.width - 16f, 26f);
            float X(float frame) => track.x + track.width * frame / all;
            EditorGUI.DrawRect(track, new Color(0f, 0f, 0f, 0.35f));
            EditorGUI.DrawRect(Rect.MinMaxRect(X(from), track.y, X(to), track.yMax), new Color(0.35f, 0.55f, 0.85f, 0.7f));
            bool hit = set.HasHit;
            var hitBegin = new Rect(X(set.hitFrom) - 4f, track.y, 8f, track.height);
            var hitEnd = new Rect(X(set.hitTo) - 4f, track.y, 8f, track.height);
            if (hit) EditorGUI.DrawRect(Rect.MinMaxRect(X(set.hitFrom), track.y, X(set.hitTo), track.yMax), new Color(1f, 0.55f, 0.2f, 0.9f));
            foreach (var fix in set.fixes) EditorGUI.DrawRect(new Rect(X(fix.at) - 3f, track.center.y - 3f, 6f, 6f), Color.white);
            var begin = new Rect(X(from) - 5f, track.y - 4f, 10f, track.height + 8f);
            var end = new Rect(X(to) - 5f, track.y - 4f, 10f, track.height + 8f);
            EditorGUI.DrawRect(new Rect(X(from) - 2f, begin.y, 4f, begin.height), Color.white);
            EditorGUI.DrawRect(new Rect(X(to) - 2f, end.y, 4f, end.height), Color.white);
            float now = m_Motion.source[Frame];
            EditorGUI.DrawRect(new Rect(X(now) - 1f, track.y, 2f, track.height), new Color(1f, 0.45f, 0.3f));
            GUI.Label(new Rect(track.x, track.yMax + 4f, track.width, 18f), (hit ? "Orange = the hit, drag its ends.   " : "") + "Drag the white ends to choose which piece is used.   Arrows: one frame.   Space: play or pause.", EditorStyles.miniLabel);
            EditorGUIUtility.AddCursorRect(begin, MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(end, MouseCursor.ResizeHorizontal);

            var e = Event.current;
            int id = GUIUtility.GetControlID(FocusType.Passive);
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown when e.button == 0 && new Rect(r.x, r.y, r.width, 40f).Contains(e.mousePosition):
                    m_Drag = end.Contains(e.mousePosition) ? 3 : begin.Contains(e.mousePosition) ? 2 : hit && hitEnd.Contains(e.mousePosition) ? 5 : hit && hitBegin.Contains(e.mousePosition) ? 4 : 1;
                    GUIUtility.hotControl = id;
                    GUI.FocusControl(null);
                    Drag(e);
                    e.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    Drag(e);
                    e.Use();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    m_Drag = 0;
                    e.Use();
                    break;
            }

            void Drag(Event at)
            {
                float frame = Mathf.Clamp01((at.mousePosition.x - track.x) / track.width) * all;
                int least = Mathf.Min(all, 4);
                m_Playing &= m_Drag != 1;
                if (m_Drag == 2) Change("Beginning", x => { x.from = Mathf.Clamp(Mathf.RoundToInt(frame), 0, to - least); x.to = to; return x; });
                else if (m_Drag == 3) Change("End", x => { x.to = Mathf.Clamp(Mathf.RoundToInt(frame), from + least, all); return x; });
                else if (m_Drag == 4) Change("Beginning of the hit", x => { x.hitFrom = Mathf.Clamp(Mathf.RoundToInt(frame), from + 1, x.hitTo - 1); return x; });
                else if (m_Drag == 5) Change("End of the hit", x => { x.hitTo = Mathf.Clamp(Mathf.RoundToInt(frame), x.hitFrom + 1, to); return x; });
                else m_Time = m_Motion.FrameOf(frame) / m_Motion.fps;
                Repaint();
            }
        }

        // ---------------------------------------------------------------- moving the joints

        int m_Part = -1, m_Handle;

        void JointsView(Rect all)
        {
            GUILayout.BeginArea(new Rect(all.x, all.y + 2f, all.width, 22f));
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Done", EditorStyles.toolbarButton, GUILayout.Width(60f))) { m_Mode = Mode.Watch; m_Said = DrawingFiles.Check(m_Drawing); }
                if (GUILayout.Button(new GUIContent("Back to the template's places", "Puts every joint and frame back."), EditorStyles.toolbarButton, GUILayout.Width(190f)))
                {
                    Undo.RecordObject(m_Drawing, "Template places");
                    var usual = Template.Parts();
                    for (int i = 0; i < Parts.Count; i++) { var p = m_Drawing[i]; p.area = usual[i].area; p.joint = usual[i].joint; p.onParent = usual[i].onParent; p.tip = usual[i].tip; p.borrowed = false; }
                    m_Said = DrawingFiles.Check(m_Drawing);
                    m_Changed = true;
                }
                GUILayout.Label(m_Part < 0 ? "Drag a circle to where that part turns." : Parts.Name(m_Part), EditorStyles.miniLabel);
            }
            GUILayout.EndArea();
            var room = new Rect(all.x + 4f, all.y + 28f, all.width - 12f, all.height - 34f);
            float size = Mathf.Min(room.width, room.height);
            var view = new Rect(room.center.x - size * 0.5f, room.center.y - size * 0.5f, size, size);
            EditorGUI.DrawRect(room, k_Back);
            if (m_Drawing.picture != null) GUI.DrawTexture(view, m_Drawing.picture, ScaleMode.StretchToFill, true);
            float k = size / Mocap2D.Template.Size;
            Vector2 Screen_(Vector2 p) => new Vector2(view.x + p.x * k, view.yMax - p.y * k);
            Vector2 Picture(Vector2 p) => new Vector2((p.x - view.x) / k, (view.yMax - p.y) / k);

            var handles = new List<(int part, int what, Vector2 at)>();
            for (int i = 0; i < Parts.Count; i++)
            {
                var p = m_Drawing[i];
                if (p.borrowed || p.hidden) continue;
                handles.Add((i, 0, p.joint));
                if (Parts.Parent(i) >= 0) handles.Add((i, 1, p.onParent));
                if (Parts.Next(i) < 0 && i != (int)Part.Head) handles.Add((i, 2, p.tip));
            }
            if (m_Part >= 0 && !m_Drawing[m_Part].borrowed)
            {
                handles.Add((m_Part, 3, m_Drawing[m_Part].area.min));
                handles.Add((m_Part, 4, m_Drawing[m_Part].area.max));
            }
            var e = Event.current;
            int near = -1;
            float best = 14f;
            for (int i = 0; i < handles.Count; i++)
            {
                float d = Vector2.Distance(Screen_(handles[i].at), e.mousePosition);
                if (d < best) { best = d; near = i; }
            }
            if (e.type == EventType.Repaint)
            {
                Handles.BeginGUI();
                for (int i = 0; i < Parts.Count; i++)
                {
                    if (m_Drawing[i].borrowed) continue;
                    var a = m_Drawing[i].area;
                    Vector2 low = Screen_(a.min), high = Screen_(a.max);
                    Handles.color = i == m_Part ? Color.white : new Color(1f, 1f, 1f, 0.25f);
                    Handles.DrawPolyLine(new Vector3(low.x, low.y), new Vector3(low.x, high.y), new Vector3(high.x, high.y), new Vector3(high.x, low.y), new Vector3(low.x, low.y));
                }
                for (int i = 0; i < handles.Count; i++)
                {
                    var h = handles[i];
                    var at = Screen_(h.at);
                    Handles.color = h.what == 0 ? k_Near : h.what == 1 ? k_Far : h.what == 2 ? new Color(0.5f, 0.9f, 0.5f) : Color.white;
                    Handles.DrawWireDisc(at, Vector3.forward, i == near ? 9f : 6f, 2.5f);
                    if (i == near)
                    {
                        string text = h.what switch { 0 => Parts.JointName(h.part), 1 => $"{Parts.JointName(h.part)}: the {Parts.Name(h.part).ToLowerInvariant()} hangs here", 2 => Parts.IsFoot(h.part) ? "Toes, on the ground" : "Which way it points", _ => "Corner of the frame" };
                        EditorGUI.DropShadowLabel(new Rect(at.x + 10f, at.y - 22f, 320f, 20f), text, EditorStyles.whiteLabel);
                    }
                }
                Handles.EndGUI();
            }
            if (e.type == EventType.MouseMove) Repaint();
            int id = GUIUtility.GetControlID(FocusType.Passive);
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown when e.button == 0 && room.Contains(e.mousePosition):
                    if (near >= 0) { m_Part = handles[near].part; m_Handle = handles[near].what; GUIUtility.hotControl = id; }
                    else
                    {
                        m_Part = -1;
                        for (int i = 0; i < Parts.Count; i++) if (!m_Drawing[i].borrowed && m_Drawing[i].area.Contains(Picture(e.mousePosition))) m_Part = i;
                    }
                    e.Use();
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id && m_Part >= 0:
                    Undo.RecordObject(m_Drawing, "Move a joint");
                    var to = Picture(e.mousePosition);
                    to = new Vector2(Mathf.Clamp(to.x, 0f, Mocap2D.Template.Size), Mathf.Clamp(to.y, 0f, Mocap2D.Template.Size));
                    var part = m_Drawing[m_Part];
                    if (m_Handle == 0) part.joint = to;
                    else if (m_Handle == 1) part.onParent = to;
                    else if (m_Handle == 2) part.tip = to;
                    else if (m_Handle == 3) part.area = Rect.MinMaxRect(Mathf.Min(to.x, part.area.xMax - 20f), Mathf.Min(to.y, part.area.yMax - 20f), part.area.xMax, part.area.yMax);
                    else part.area = Rect.MinMaxRect(part.area.xMin, part.area.yMin, Mathf.Max(to.x, part.area.xMin + 20f), Mathf.Max(to.y, part.area.yMin + 20f));
                    // The far side that uses the near side's picture follows it.
                    if (m_Part + 3 < Parts.Count && m_Part >= 3 && m_Drawing[m_Part + 3].borrowed)
                    {
                        var other = m_Drawing[m_Part + 3];
                        other.area = part.area; other.joint = part.joint; other.tip = part.tip;
                        if (Parts.Parent(m_Part) == m_Part - 1) other.onParent = part.onParent;
                    }
                    EditorUtility.SetDirty(m_Drawing);
                    m_Changed = true;
                    e.Use();
                    Repaint();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    e.Use();
                    break;
            }
        }

        // ---------------------------------------------------------------- a photo of a sketch

        string m_PhotoName;
        Color32[] m_PhotoPixels;
        int m_PhotoWidth, m_PhotoHeight, m_Corner = -1;
        Texture2D m_Photo;
        Vector2[] m_Corners;
        float m_Dark = 0.72f;

        void StartPhoto(string name, Color32[] pixels, int w, int h)
        {
            ForgetPhoto();
            m_PhotoName = name;
            m_PhotoPixels = pixels;
            m_PhotoWidth = w;
            m_PhotoHeight = h;
            m_Photo = new Texture2D(w, h, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            m_Photo.SetPixels32(pixels);
            m_Photo.Apply();
            bool square = Mathf.Abs(w - h) < 0.02f * w;
            // A square picture is most likely the saved template itself, so its crosses are where they always are.
            m_Corners = new Vector2[4];
            for (int i = 0; i < 4; i++)
            {
                var at = Paper.Crosses[i] / Mocap2D.Template.Size;
                if (!square) at = new Vector2(at.x < 0.5f ? 0.1f : 0.9f, at.y < 0.5f ? 0.1f : 0.9f);
                m_Corners[i] = new Vector2(at.x * w, at.y * h);
            }
            m_Mode = Mode.Photo;
            Repaint();
        }

        void ForgetPhoto()
        {
            if (m_Photo != null) DestroyImmediate(m_Photo);
            m_Photo = null;
            m_PhotoPixels = null;
            if (m_Mode == Mode.Photo) m_Mode = Mode.Watch;
        }

        void PhotoView(Rect all)
        {
            if (m_Photo == null) { m_Mode = Mode.Watch; return; }
            GUILayout.BeginArea(new Rect(all.x + 4f, all.y + 4f, all.width - 8f, 66f));
            GUILayout.Label("This picture has no see-through background, so it's treated as a photo of a sketch. Drag the four circles onto the four crosses in the corners of the template.", m_Small);
            using (new EditorGUILayout.HorizontalScope())
            {
                m_Dark = EditorGUILayout.Slider(new GUIContent("Faint lines count", "Higher keeps thinner and lighter lines. Lower ignores smudges."), m_Dark, 0.45f, 0.93f, GUILayout.Width(330f));
                if (GUILayout.Button("Straighten and clean it", GUILayout.Width(160f)))
                {
                    EditorUtility.DisplayProgressBar("2D Mocap", "Taking the paper away...", 0.5f);
                    try
                    {
                        var clean = Paper.Straighten(m_PhotoPixels, m_PhotoWidth, m_PhotoHeight, m_Corners, Mocap2D.Template.Size);
                        Paper.Clear(clean, Mocap2D.Template.Size, m_Dark);
                        var d = DrawingFiles.Add(m_PhotoName + " sketch", clean, Mocap2D.Template.Size, out var said);
                        ForgetPhoto();
                        SetDrawing(d);
                        m_Said = said;
                    }
                    finally { EditorUtility.ClearProgressBar(); }
                    GUIUtility.ExitGUI();
                }
                if (GUILayout.Button("Cancel", GUILayout.Width(70f))) { ForgetPhoto(); GUIUtility.ExitGUI(); }
            }
            GUILayout.EndArea();
            var room = new Rect(all.x + 4f, all.y + 76f, all.width - 12f, all.height - 84f);
            EditorGUI.DrawRect(room, k_Back);
            float k = Mathf.Min(room.width / m_PhotoWidth, room.height / m_PhotoHeight);
            var view = new Rect(room.center.x - m_PhotoWidth * k * 0.5f, room.center.y - m_PhotoHeight * k * 0.5f, m_PhotoWidth * k, m_PhotoHeight * k);
            GUI.DrawTexture(view, m_Photo, ScaleMode.StretchToFill, false);
            var points = new Vector3[5];
            for (int i = 0; i < 5; i++) points[i] = new Vector3(view.x + m_Corners[i % 4].x * k, view.yMax - m_Corners[i % 4].y * k);
            var e = Event.current;
            if (e.type == EventType.Repaint)
            {
                Handles.BeginGUI();
                Handles.color = k_Near;
                Handles.DrawAAPolyLine(2f, points);
                for (int i = 0; i < 4; i++) Handles.DrawWireDisc(points[i], Vector3.forward, 11f, 2.5f);
                Handles.EndGUI();
            }
            int id = GUIUtility.GetControlID(FocusType.Passive);
            switch (e.GetTypeForControl(id))
            {
                case EventType.MouseDown when e.button == 0 && room.Contains(e.mousePosition):
                    m_Corner = -1;
                    float best = 40f;
                    for (int i = 0; i < 4; i++)
                    {
                        float d = Vector2.Distance(points[i], e.mousePosition);
                        if (d < best) { best = d; m_Corner = i; }
                    }
                    if (m_Corner >= 0) { GUIUtility.hotControl = id; e.Use(); }
                    break;
                case EventType.MouseDrag when GUIUtility.hotControl == id:
                    m_Corners[m_Corner] = new Vector2(Mathf.Clamp((e.mousePosition.x - view.x) / k, 0f, m_PhotoWidth), Mathf.Clamp((view.yMax - e.mousePosition.y) / k, 0f, m_PhotoHeight));
                    e.Use();
                    Repaint();
                    break;
                case EventType.MouseUp when GUIUtility.hotControl == id:
                    GUIUtility.hotControl = 0;
                    e.Use();
                    break;
            }
        }
    }
}

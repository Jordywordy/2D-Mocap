using System.Collections.Generic;
using System.Text;
using Metroidvania.Movement;
using UnityEditor;
using UnityEngine;

namespace Mocap2D
{
    /// <summary>Step 5 of the window: which movement is for what, what's still missing, and the button that connects it all.</summary>
    [InitializeOnLoad]
    class ToolkitStep : GameLink
    {
        static ToolkitStep() { Now = new ToolkitStep(); }

#if MOCAP_WEAPONS
        public override List<(string name, Sprite picture)> Weapons()
        {
            var list = new List<(string, Sprite)>();
            foreach (var id in AssetDatabase.FindAssets("t:" + nameof(EquipmentDefinition)))
            {
                var w = AssetDatabase.LoadAssetAtPath<EquipmentDefinition>(AssetDatabase.GUIDToAssetPath(id));
                if (w == null || w.slot != EquipmentSlot.Weapon) continue;
                var picture = w.inHand != null ? w.inHand : w.icon;
                if (picture != null) list.Add((string.IsNullOrEmpty(w.displayName) ? w.name : w.displayName, picture));
            }
            return list;
        }
#endif

        static readonly string[] k_Kinds = { "The hero", "An enemy", "A boss" };

        GameObject m_Target;
        AnimatedKind m_Kind;
        bool m_All, m_Exact = true, m_Feet = true, m_Fit = true;
        readonly List<Blow> m_Blows = new List<Blow>();

        public override void Draw(MocapWindow window, Drawing d, List<Movement> movements)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                var dropped = (GameObject)EditorGUILayout.ObjectField(new GUIContent("Who gets it?", "Your hero, or an enemy or boss: from the scene, or its prefab from the Project window."), m_Target, typeof(GameObject), true);
                if (dropped != m_Target) Take(window, dropped);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(Selection.activeGameObject == null))
                    if (GUILayout.Button(new GUIContent("The selected one", "Click your hero or an enemy in the scene first."), EditorStyles.miniButton)) Take(window, Selection.activeGameObject);
                if (GUILayout.Button(new GUIContent("My hero", "Looks for the hero in the open scene."), EditorStyles.miniButton))
                {
                    var hero = Object.FindAnyObjectByType<MetroidvaniaCharacter2D>();
                    if (hero != null) Take(window, hero.gameObject); else window.ShowNotification(new GUIContent("There's no hero in this scene."), 3f);
                }
            }
            if (m_Target == null) m_Kind = (AnimatedKind)EditorGUILayout.Popup(new GUIContent("See the list for", "The list of motions below."), (int)m_Kind, k_Kinds);
            else if (Connect.Find(m_Target, out m_Kind) == null) { m_Target = null; return; }

            var roles = Connect.Roles(m_Kind, m_Target, false, m_Blows);
            var cast = Casting.Fill(m_Kind, roles, movements, d.casts, m => m.name);
            Checklist(window, d, movements, roles, cast);
            if (m_Target == null) { GUILayout.Label("Choose who gets it, and the button to connect appears here.", window.Small); return; }

            GUILayout.Space(4f);
            m_Exact = EditorGUILayout.ToggleLeft(new GUIContent("Attacks last exactly as long as in the toolkit", "The wind-up, the hit and the recovery match the numbers in the attack or enemy profile, so what you see is what hurts."), m_Exact);
            using (new EditorGUI.DisabledScope(m_Kind == AnimatedKind.Boss))
                m_Feet = EditorGUILayout.ToggleLeft(new GUIContent("Feet match its real speed", m_Kind == AnimatedKind.Boss ? "Bosses move at many speeds, so this is for heroes and enemies." : "Walking and running get the pace of its profile."), m_Feet);
            if (Connect.BodyOf(m_Target, out _, out float tall))
                m_Fit = EditorGUILayout.ToggleLeft(new GUIContent($"As tall as its body ({tall:0.0} tiles)", "The body is what gets hit and what stands on the ground. Off = the height from step 1."), m_Fit);
            GUILayout.Label(window.OutfitNow != null ? $"It will wear {window.OutfitNow.name}." : "It wears the first drawing. Choose another outfit or colour in step 1.", window.Small);
            using (new EditorGUI.DisabledScope(cast.Count == 0 || EditorApplication.isPlaying))
                if (GUILayout.Button(new GUIContent(Connect.IsOn(m_Target) ? $"Bring {m_Target.name} up to date" : $"Put {d.name} on {m_Target.name}", "Makes the animations, the Animator and the connection. Cmd+Z (Ctrl+Z on Windows) takes it off again."), GUILayout.Height(30f)))
                {
                    var said = Connect.Put(d, m_Kind, m_Target, movements, new Connect.Wishes { exactAttacks = m_Exact, matchFeet = m_Feet, fitBody = m_Fit, outfit = window.OutfitNow });
                    if (said != null) window.Say(said + (EditorUtility.IsPersistent(m_Target) ? "" : " Save the scene, then press Play."), m_Target);
                    GUIUtility.ExitGUI();
                }
        }

        void Take(MocapWindow window, GameObject from)
        {
            m_Target = Connect.Find(from, out var kind);
            if (m_Target != null) m_Kind = kind;
            else if (from != null) window.ShowNotification(new GUIContent($"{from.name} isn't a hero, enemy or boss of the toolkit."), 4f);
        }

        // ---------------------------------------------------------------- the list

        void Checklist(MocapWindow window, Drawing d, List<Movement> movements, List<AnimationRole> roles, Dictionary<string, Movement> cast)
        {
            int important = 0, have = 0, all = 0;
            foreach (var r in roles)
            {
                bool has = cast.ContainsKey(r.id);
                if (has) all++;
                if (!r.important) continue;
                important++;
                if (has) have++;
            }
            GUILayout.Label(have == important ? $"\u2713 All {important} important motions are there. {all} of {roles.Count} in total." : $"{have} of {important} important motions are there. The list shows what's missing.", have == important ? window.Good : window.Bad);
            foreach (var r in roles) if (r.important) Row(window, d, movements, roles, cast, r);

            // A game plays going up, falling and landing at different moments. One jump has all three in it.
            if (cast.TryGetValue("jump", out var jump) && jump.settings.kind == MoveKind.Jump && !cast.ContainsKey("fall"))
            {
                if (GUILayout.Button(new GUIContent($"Take {jump.name} apart into up, falling and landing", "Makes three movements out of it. The jump itself stays as it is."), EditorStyles.miniButton)) { Apart(window, d, jump); GUIUtility.ExitGUI(); }
            }
            m_All = EditorGUILayout.Foldout(m_All, $"The other {roles.Count - important}, which are nice to have", true);
            if (m_All) foreach (var r in roles) if (!r.important) Row(window, d, movements, roles, cast, r);
            if (all < roles.Count && GUILayout.Button(new GUIContent("Copy the list of what's missing", "To paste in your notes, with words to search for."), EditorStyles.miniButton))
            {
                var text = new StringBuilder($"Motions still missing for {(m_Target != null ? m_Target.name : k_Kinds[(int)m_Kind].ToLowerInvariant())}:\n");
                foreach (bool first in new[] { true, false })
                    foreach (var r in roles) if (r.important == first && !cast.ContainsKey(r.id)) text.Append($"- {r.label}{(first ? " (important)" : "")}: search for \"{Casting.SearchFor(r)}\"\n");
                EditorGUIUtility.systemCopyBuffer = text.ToString();
                window.ShowNotification(new GUIContent("Copied. Paste it in your notes."), 2f);
            }
        }

        void Row(MocapWindow window, Drawing d, List<Movement> movements, List<AnimationRole> roles, Dictionary<string, Movement> cast, AnimationRole r)
        {
            bool has = cast.TryGetValue(r.id, out var now);
            string key = Casting.Key(m_Kind, r.id);
            var choice = d.casts.Find(c => c.role == key);
            string instead = "missing";
            if (!has)
            {
                var shown = AnimationPlan.Shown(roles, r, x => cast.ContainsKey(x.id));
                instead = (choice != null ? "left out" : "missing") + (shown != null ? ", shows " + shown.label.ToLowerInvariant() : r.trigger.Length > 0 ? ", shows nothing" : "");
            }
            var names = new List<string> { has ? "(leave it out)" : $"({instead})" };
            foreach (var m in movements) names.Add(m.name);
            if (choice != null) names.Add("(choose by itself)");
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent((has ? "\u2713 " : "\u25CB ") + r.label, r.tip), has ? window.Good : EditorStyles.label, GUILayout.Width(128f));
                int at = has ? movements.IndexOf(now) + 1 : 0, next = EditorGUILayout.Popup(at, names.ToArray());
                if (next != at)
                {
                    Undo.RecordObject(d, "Choose a motion");
                    d.casts.RemoveAll(c => c.role == key);
                    if (next <= movements.Count) d.casts.Add(new Cast { role = key, movement = next == 0 ? null : movements[next - 1] });
                    EditorUtility.SetDirty(d);
                }
                if (has) { if (GUILayout.Button(new GUIContent("See", "Shows this movement in the window."), EditorStyles.miniButton, GUILayout.Width(38f))) window.Show(now); }
                else if (GUILayout.Button(new GUIContent("Find", $"Opens Mixamo in your browser. Search there for: {Casting.SearchFor(r)}"), EditorStyles.miniButton, GUILayout.Width(38f)))
                {
                    string words = Casting.SearchFor(r);
                    EditorGUIUtility.systemCopyBuffer = words;
                    window.ShowNotification(new GUIContent($"\"{words}\" is copied. Paste it in Mixamo's search box."), 4f);
                    Application.OpenURL("https://www.mixamo.com/#/?page=1&query=" + System.Uri.EscapeDataString(words));
                }
            }
        }

        void Apart(MocapWindow window, Drawing d, Movement jump)
        {
            var s = jump.settings;
            if (!Flattener.FindJump(jump.recording, s.from, s.to, out int leaves, out int top, out int lands)) { window.ShowNotification(new GUIContent("Both feet never leave the ground in this movement."), 4f); return; }
            Undo.RecordObject(d, "Take a jump apart");
            void Piece(string name, string role, int from, int to)
            {
                // The same mocap, only another piece of it.
                string path = $"{Work.Movements}/{Work.Clean(jump.name + " " + name)}.asset";
                var m = AssetDatabase.LoadAssetAtPath<Movement>(path);
                bool isNew = m == null;
                if (isNew) m = ScriptableObject.CreateInstance<Movement>(); else Undo.RecordObject(m, "Take a jump apart");
                EditorUtility.CopySerialized(jump, m);
                m.name = System.IO.Path.GetFileNameWithoutExtension(path);
                m.recording.name = m.name;
                m.settings.from = from;
                m.settings.to = to;
                m.settings.loop = false;
                m.settings.stayLow = true;
                if (isNew) AssetDatabase.CreateAsset(m, path);
                EditorUtility.SetDirty(m);
                string key = Casting.Key(m_Kind, role);
                d.casts.RemoveAll(c => c.role == key);
                d.casts.Add(new Cast { role = key, movement = m });
            }
            Piece("up", "jump", leaves, top);
            Piece("falling", "fall", top, lands);
            if (s.to - lands >= 4) Piece("landing", "land", lands, s.to);
            EditorUtility.SetDirty(d);
            AssetDatabase.SaveAssets();
            window.ListsAgain();
            window.Say($"{jump.name} is now also in pieces, for going up, falling and landing.", null);
        }
    }
}

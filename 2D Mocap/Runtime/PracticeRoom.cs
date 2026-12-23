using System;
using System.Collections.Generic;
using UnityEngine;

namespace Mocap2D
{
    /// <summary>What the practice room needs to know about one movement.</summary>
    [Serializable]
    public class PracticeMove
    {
        public string name;
        public MoveKind kind;
        public bool loop;
        /// <summary>Tiles a second at which the feet match the ground.</summary>
        public float speed;
        public float seconds;
        /// <summary>For a jump: when it leaves the ground and lands, in seconds. The same = not known.</summary>
        public float leaves, lands;
        public bool hits;
    }

    /// <summary>
    /// A small room to walk, jump and hit in with a character that was just made. Started from the 2D Mocap window. It
    /// builds everything when it starts, and isn't part of your game.
    /// </summary>
    [AddComponentMenu("")]
    public class PracticeRoom : MonoBehaviour
    {
        public GameObject character;
        public float tall = 1.8f;
        public List<PracticeMove> moves = new List<PracticeMove>();

        class Dummy { public Transform at; public SpriteRenderer shown; public float shake; public int hits, lastBlow = -1; }

        const float k_Half = 14f;
        static readonly float[] k_Speeds = { 1f, 0.5f, 0.25f };

        readonly List<Dummy> m_Dummies = new List<Dummy>();
        readonly List<(SpriteRenderer shown, float born)> m_Puffs = new List<(SpriteRenderer, float)>();
        MocapCharacter m_Hero;
        Animator m_Animator;
        WeaponTrail[] m_Blades;
        Camera m_Camera;
        Sprite m_White;
        Texture2D m_Picture;
        PracticeMove m_Now, m_Once;
        PracticeMove m_Idle, m_Walk, m_Run, m_Jump;
        readonly List<PracticeMove> m_Others = new List<PracticeMove>();
        bool m_Left, m_Right, m_Shift;
        float m_Up, m_Gravity, m_OnceUntil;
        int m_Blow, m_Steps, m_Outfit;
        float m_Speed = 1f;
        GUIStyle m_Label, m_Button, m_Number;

        void Start()
        {
            m_Picture = new Texture2D(4, 4) { hideFlags = HideFlags.HideAndDontSave };
            var white = new Color32[16];
            for (int i = 0; i < 16; i++) white[i] = new Color32(255, 255, 255, 255);
            m_Picture.SetPixels32(white);
            m_Picture.Apply();
            m_White = Sprite.Create(m_Picture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0f), 4f);

            m_Camera = Camera.main;
            if (m_Camera == null) m_Camera = new GameObject("Camera") { tag = "MainCamera" }.AddComponent<Camera>();
            m_Camera.orthographic = true;
            m_Camera.orthographicSize = tall * 1.55f;
            m_Camera.clearFlags = CameraClearFlags.SolidColor;
            m_Camera.backgroundColor = new Color(0.62f, 0.68f, 0.76f);

            Box("Ground", new Vector2(0f, -tall * 2f), new Vector2(k_Half * 2f + 40f, tall * 2f), new Color(0.27f, 0.3f, 0.35f), -100);
            for (int x = (int)-k_Half - 6; x <= k_Half + 6; x++) Box("Tile", new Vector2(x, -0.08f), new Vector2(0.03f, 0.08f), new Color(0.55f, 0.6f, 0.68f), -99);
            for (int i = 0; i < 3; i++)
            {
                var d = new Dummy { shown = Box("Dummy", new Vector2(3f + i * 3.5f, 0f), new Vector2(tall * 0.24f, tall * 0.95f), new Color(0.8f, 0.62f, 0.4f), -10) };
                d.at = d.shown.transform;
                m_Dummies.Add(d);
            }
            if (character == null) return;
            var hero = Instantiate(character, Vector3.zero, Quaternion.identity);
            m_Animator = hero.GetComponentInChildren<Animator>();
            m_Hero = hero.GetComponentInChildren<MocapCharacter>();
            if (m_Hero != null) m_Hero.footstep.AddListener(Step);
            m_Blades = hero.GetComponentsInChildren<WeaponTrail>();
            foreach (var m in moves)
            {
                if (m.kind == MoveKind.Idle && m_Idle == null) m_Idle = m;
                else if (m.kind == MoveKind.Walk && m_Walk == null) m_Walk = m;
                else if (m.kind == MoveKind.Run && m_Run == null) m_Run = m;
                else if (m.kind == MoveKind.Jump && m_Jump == null) m_Jump = m;
                else m_Others.Add(m);
            }
            m_Others.Sort((a, b) => (a.kind == MoveKind.Attack ? 0 : 1).CompareTo(b.kind == MoveKind.Attack ? 0 : 1));
            Show(m_Idle, 0f, 0f);
        }

        void OnDestroy()
        {
            Time.timeScale = 1f;
            if (m_White != null) Destroy(m_White);
            if (m_Picture != null) Destroy(m_Picture);
        }

        SpriteRenderer Box(string name, Vector2 foot, Vector2 size, Color color, int order)
        {
            var r = new GameObject(name).AddComponent<SpriteRenderer>();
            r.sprite = m_White;
            r.color = color;
            r.sortingOrder = order;
            r.transform.SetParent(transform, false);
            r.transform.position = foot;
            r.transform.localScale = new Vector3(size.x, size.y, 1f);
            return r;
        }

        void Show(PracticeMove m, float blend, float from)
        {
            m_Now = m;
            if (m == null || m_Animator == null) return;
            int state = Animator.StringToHash(m.name);
            if (m_Animator.HasState(0, state)) m_Animator.CrossFadeInFixedTime(state, blend, 0, from);
        }

        bool InTheAir => m_Animator != null && (m_Up > 0f || m_Animator.transform.position.y > 0.001f);

        void Do(PracticeMove m)
        {
            if (m == null || InTheAir || m_Once != null && m_Once.kind == MoveKind.Attack && Time.time < m_OnceUntil - 0.15f) return;
            m_Once = m;
            m_OnceUntil = Time.time + (m.loop ? Mathf.Max(2f, m.seconds * 2f) : m.seconds);
            m_Blow++;
            Show(m, 0.05f, 0f);
        }

        void Jump()
        {
            if (InTheAir || m_Animator == null) return;
            m_Once = null;
            // As long in the air as the actor was, so the landing fits.
            float seconds = m_Jump != null && m_Jump.lands > m_Jump.leaves ? Mathf.Clamp(m_Jump.lands - m_Jump.leaves, 0.35f, 1.2f) : 0.6f, high = tall * 0.8f;
            m_Gravity = 8f * high / (seconds * seconds);
            m_Up = m_Gravity * seconds * 0.5f;
            if (m_Jump != null) Show(m_Jump, 0.05f, m_Jump.leaves);
        }

        void Update()
        {
            if (m_Animator == null) return;
            var hero = m_Animator.transform;
            float side = (m_Right ? 1f : 0f) - (m_Left ? 1f : 0f), dt = Time.deltaTime;
            var pace = m_Shift && m_Run != null || m_Walk == null ? m_Run : m_Walk;
            if (m_Once != null && Time.time >= m_OnceUntil) m_Once = null;
            bool still = m_Once != null, air = InTheAir;
            if (!still && side != 0f)
            {
                hero.localScale = new Vector3(Mathf.Abs(hero.localScale.x) * side, hero.localScale.y, 1f);
                float speed = pace != null ? Mathf.Max(0.5f, Mathf.Abs(pace.speed)) : tall;
                hero.position = new Vector3(Mathf.Clamp(hero.position.x + side * speed * dt, -k_Half, k_Half), hero.position.y, 0f);
            }
            if (air)
            {
                m_Up -= m_Gravity * dt;
                float y = hero.position.y + m_Up * dt;
                if (y <= 0f) { y = 0f; m_Up = 0f; air = false; }
                hero.position = new Vector3(hero.position.x, y, 0f);
            }
            if (!still && !air)
            {
                var want = side != 0f && pace != null ? pace : m_Idle;
                if (want != null && want != m_Now) Show(want, 0.12f, 0f);
            }
            var c = m_Camera.transform;
            float width = m_Camera.orthographicSize * m_Camera.aspect, far = Mathf.Max(0f, k_Half + 2f - width);
            float x = Mathf.Lerp(c.position.x, Mathf.Clamp(hero.position.x, -far, far), 1f - Mathf.Exp(-6f * Time.unscaledDeltaTime));
            c.position = new Vector3(x, tall * 0.85f, -10f);

            for (int i = m_Puffs.Count - 1; i >= 0; i--)
            {
                float age = (Time.time - m_Puffs[i].born) / 0.35f;
                if (age >= 1f) { Destroy(m_Puffs[i].shown.gameObject); m_Puffs.RemoveAt(i); continue; }
                var t = m_Puffs[i].shown.transform;
                t.localScale = new Vector3(tall * (0.08f + age * 0.14f), tall * (0.05f - age * 0.03f), 1f);
                m_Puffs[i].shown.color = new Color(1f, 1f, 1f, 0.7f * (1f - age));
            }
        }

        /// <summary>After the animation has moved the hands and the blade.</summary>
        void LateUpdate()
        {
            foreach (var d in m_Dummies)
            {
                d.shake = Mathf.MoveTowards(d.shake, 0f, Time.deltaTime * 3f);
                d.at.rotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 45f) * 9f * d.shake);
                d.shown.color = Color.Lerp(new Color(0.8f, 0.62f, 0.4f), new Color(1f, 0.35f, 0.25f), d.shake);
            }
            if (m_Hero == null || !m_Hero.Hitting) return;
            // A hand, a foot or the blade itself has to get there.
            foreach (int p in new[] { (int)Part.NearHand, (int)Part.FarHand, (int)Part.NearFoot, (int)Part.FarFoot })
                if (m_Hero.parts.Length > p && m_Hero.parts[p] != null) Touch(m_Hero.parts[p].transform.position);
            foreach (var b in m_Blades)
                if (b != null) for (int i = 1; i <= 4; i++) Touch(b.transform.TransformPoint(b.tip * (i / 4f)));
        }

        void Touch(Vector3 at)
        {
            float ahead = Mathf.Sign(m_Animator.transform.localScale.x);
            foreach (var d in m_Dummies)
            {
                if (d.lastBlow == m_Blow || (d.at.position.x - m_Animator.transform.position.x) * ahead < 0f) continue;
                if (Mathf.Abs(at.x - d.at.position.x) > tall * 0.16f || at.y > tall * 1.05f || at.y < -0.1f) continue;
                d.lastBlow = m_Blow;
                d.shake = 1f;
                d.hits++;
            }
        }

        void Step(Vector3 at)
        {
            m_Steps++;
            m_Puffs.Add((Box("Puff", new Vector2(at.x, m_Animator.transform.position.y), Vector2.zero, Color.white, 50), Time.time));
        }

        void OnGUI()
        {
            var e = Event.current;
            if (e.type == EventType.KeyDown || e.type == EventType.KeyUp) Key(e);
            m_Shift = e.shift;
            if (m_Label == null)
            {
                m_Label = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = false, normal = { textColor = new Color(0.1f, 0.12f, 0.16f) } };
                m_Button = new GUIStyle(GUI.skin.button) { fontSize = 14 };
                m_Number = new GUIStyle(m_Label) { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            }
            float scale = Mathf.Max(0.5f, Screen.height / 720f);
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            GUILayout.BeginArea(new Rect(14f, 10f, Screen.width / scale - 28f, 170f));
            GUILayout.Label(Help(), m_Label);
            GUILayout.BeginHorizontal();
            for (int i = 0; i < m_Others.Count && i < 9; i++)
                if (GUILayout.Button($"{i + 1}  {m_Others[i].name}", m_Button, GUILayout.Height(30f), GUILayout.ExpandWidth(false))) Do(m_Others[i]);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Speed", m_Label, GUILayout.Width(52f));
            foreach (float s in k_Speeds)
                if (GUILayout.Toggle(Mathf.Approximately(m_Speed, s), $"{s * 100f:0}%", m_Button, GUILayout.Width(60f)) && !Mathf.Approximately(m_Speed, s)) Time.timeScale = m_Speed = s;
            if (m_Hero != null && m_Hero.outfits.Count > 0 && GUILayout.Button("Outfit: " + (m_Outfit == 0 ? "first drawing" : m_Hero.outfits[m_Outfit - 1].name), m_Button, GUILayout.ExpandWidth(false)))
            {
                m_Outfit = (m_Outfit + 1) % (m_Hero.outfits.Count + 1);
                m_Hero.Wear(m_Outfit == 0 ? "" : m_Hero.outfits[m_Outfit - 1].name);
            }
            GUILayout.EndHorizontal();
            GUILayout.Label($"Footsteps: {m_Steps}{(m_Once != null && m_Once.kind == MoveKind.Attack && !m_Once.hits ? "     This attack has no hit yet. Press \"Find the hit\" in the 2D Mocap window." : "")}", m_Label);
            GUILayout.EndArea();
            if (m_Camera == null) return;
            foreach (var d in m_Dummies)
            {
                if (d.hits == 0) continue;
                var at = m_Camera.WorldToScreenPoint(d.at.position + Vector3.up * (tall * 1.12f));
                GUI.Label(new Rect(at.x / scale - 40f, (Screen.height - at.y) / scale - 15f, 80f, 30f), d.hits == 1 ? "1 hit" : d.hits + " hits", m_Number);
            }
        }

        string Help()
        {
            string text = m_Walk != null || m_Run != null ? "A and D or the arrow keys: move." : "There is no walk or run yet.";
            if (m_Walk != null && m_Run != null) text += " Hold Shift: run.";
            text += m_Jump != null ? " Space: jump." : " Space: jump (no jump movement yet).";
            return text + (m_Others.Count > 0 ? " Numbers: the moves below. Stop with Unity's Play button." : " Stop with Unity's Play button.");
        }

        void Key(Event e)
        {
            bool down = e.type == EventType.KeyDown;
            switch (e.keyCode)
            {
                case KeyCode.A: case KeyCode.LeftArrow: m_Left = down; break;
                case KeyCode.D: case KeyCode.RightArrow: m_Right = down; break;
                case KeyCode.Space: case KeyCode.W: case KeyCode.UpArrow: if (down) Jump(); break;
                default:
                    int n = e.keyCode - KeyCode.Alpha1;
                    if (down && n >= 0 && n < Mathf.Min(9, m_Others.Count)) Do(m_Others[n]);
                    return;
            }
            // Otherwise a button that was clicked before would be pressed again by the space bar.
            GUIUtility.keyboardControl = 0;
            e.Use();
        }

        void OnApplicationFocus(bool there) { if (!there) m_Left = m_Right = false; }
    }
}

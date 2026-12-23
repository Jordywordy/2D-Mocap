using UnityEngine;

namespace Mocap2D
{
    /// <summary>
    /// Lets a character made of parts take the place of one picture. The picture's Sprite Renderer stays, because the
    /// game talks to it: when it flashes, turns round or hides, the character does the same. The picture itself isn't shown.
    /// </summary>
    [ExecuteAlways]
    [DefaultExecutionOrder(500)] // after the game has changed the picture
    [DisallowMultipleComponent]
    [AddComponentMenu("2D Mocap/Stand In For A Picture")]
    public class StandIn : MonoBehaviour
    {
        [Tooltip("The picture this character takes the place of.")] public SpriteRenderer picture;
        [Tooltip("What the picture shows while the character takes its place. When the game shows another one, such as a disguise, the character steps aside.")] public Sprite usual;
        [Tooltip("The character was drawn facing left.")] public bool drawnLeft;

        Renderer[] m_All;
        SpriteRenderer[] m_Parts;
        Color[] m_Colors;
        Color m_Before = Color.white;
        bool m_Shown = true;

        void OnEnable()
        {
            if (picture != null) picture.forceRenderingOff = true;
        }

        void OnDisable()
        {
            if (picture != null) picture.forceRenderingOff = false;
        }

        void Find()
        {
            var mine = GetComponentsInChildren<Renderer>(true);
            var parts = GetComponentsInChildren<SpriteRenderer>(true);
            if (m_All != null && mine.Length == m_All.Length) return;
            m_All = mine;
            m_Parts = parts;
            m_Colors = new Color[parts.Length];
            for (int i = 0; i < parts.Length; i++) m_Colors[i] = parts[i].color;
            m_Before = Color.white;
            foreach (var r in m_All) r.forceRenderingOff = !m_Shown;
        }

        void LateUpdate()
        {
            if (picture == null) return;
            bool aside = picture.sprite != null && picture.sprite != usual, show = picture.enabled && !aside;
            picture.forceRenderingOff = !aside;
            // In the Editor only the picture is hidden. Nothing is changed that would be saved.
            if (!Application.isPlaying) return;
            if (m_All == null) Find();
            if (show != m_Shown)
            {
                m_Shown = show;
                foreach (var r in m_All) if (r != null) r.forceRenderingOff = !show;
            }
            if (picture.color != m_Before)
            {
                m_Before = picture.color;
                for (int i = 0; i < m_Parts.Length; i++) if (m_Parts[i] != null) m_Parts[i].color = m_Colors[i] * m_Before;
            }
            var size = transform.localScale;
            float side = Mathf.Abs(size.x) * (picture.flipX != drawnLeft ? -1f : 1f);
            if (size.x != side) transform.localScale = new Vector3(side, size.y, size.z);
        }

        void Start() { if (Application.isPlaying) Find(); }
    }
}

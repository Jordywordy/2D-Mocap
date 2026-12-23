using System.Collections.Generic;
using UnityEngine;

namespace Mocap2D
{
    /// <summary>A swoosh behind a weapon while its attack hits.</summary>
    [AddComponentMenu("2D Mocap/Weapon Trail")]
    public class WeaponTrail : MonoBehaviour
    {
        [Tooltip("The end of the blade, measured from this object.")] public Vector2 tip = new Vector2(0f, 1f);
        public Color color = new Color(1f, 0.97f, 0.85f, 0.75f);
        [Tooltip("What the swoosh is painted with.")] public Material material;
        [Tooltip("The order among the parts of the character.")] public int order;

        readonly List<(Vector2 a, Vector2 b, float time)> m_Places = new List<(Vector2, Vector2, float)>();
        MocapCharacter m_Owner;
        Mesh m_Mesh;
        MeshRenderer m_Shown;
        readonly List<Vector3> m_Points = new List<Vector3>();
        readonly List<Color> m_Colors = new List<Color>();
        readonly List<int> m_Corners = new List<int>();

        void Awake()
        {
            m_Owner = GetComponentInParent<MocapCharacter>();
            var go = new GameObject("Trail");
            go.transform.SetParent(m_Owner != null ? m_Owner.transform : transform.root, false);
            m_Mesh = new Mesh { name = "Trail", hideFlags = HideFlags.HideAndDontSave };
            m_Mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = m_Mesh;
            m_Shown = go.AddComponent<MeshRenderer>();
            m_Shown.sharedMaterial = material;
            m_Shown.sortingOrder = order;
            m_Shown.enabled = false;
        }

        void OnDestroy()
        {
            if (m_Shown != null) Destroy(m_Shown.gameObject);
            if (m_Mesh != null) Destroy(m_Mesh);
        }

        void OnDisable() { m_Places.Clear(); if (m_Shown != null) m_Shown.enabled = false; }

        void LateUpdate()
        {
            if (m_Shown == null) return;
            float now = Time.time;
            m_Places.RemoveAll(p => now - p.time > TrailShape.Seconds);
            if (m_Owner != null && m_Owner.Hitting && Time.deltaTime > 0f && MocapSettings.IsOn(MocapFeature.WeaponTrail))
                m_Places.Add((transform.TransformPoint(tip * TrailShape.Inner), transform.TransformPoint(tip), now));
            var aged = new List<(Vector2, Vector2, float)>();
            foreach (var p in m_Places) aged.Add((p.a, p.b, now - p.time));
            var band = TrailShape.Smooth(aged);
            m_Shown.enabled = band.Count > 1;
            if (band.Count < 2) return;
            m_Points.Clear();
            m_Colors.Clear();
            m_Corners.Clear();
            var space = m_Shown.transform;
            for (int i = 0; i < band.Count; i++)
            {
                m_Points.Add(space.InverseTransformPoint(new Vector3(band[i].a.x, band[i].a.y, transform.position.z)));
                m_Points.Add(space.InverseTransformPoint(new Vector3(band[i].b.x, band[i].b.y, transform.position.z)));
                m_Colors.Add(new Color(color.r, color.g, color.b, 0f));
                m_Colors.Add(new Color(color.r, color.g, color.b, color.a * band[i].strength));
                if (i == 0) continue;
                int p = i * 2;
                m_Corners.Add(p - 2); m_Corners.Add(p - 1); m_Corners.Add(p);
                m_Corners.Add(p - 1); m_Corners.Add(p + 1); m_Corners.Add(p);
            }
            m_Mesh.Clear();
            m_Mesh.SetVertices(m_Points);
            m_Mesh.SetColors(m_Colors);
            m_Mesh.SetTriangles(m_Corners, 0);
            m_Mesh.RecalculateBounds();
        }
    }
}

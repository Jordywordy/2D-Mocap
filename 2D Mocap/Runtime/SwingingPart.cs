using UnityEngine;

namespace Mocap2D
{
    /// <summary>A cape, scarf or ponytail that swings behind the movement of whatever it hangs on.</summary>
    [AddComponentMenu("2D Mocap/Swinging Part")]
    [ExecuteAlways]
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class SwingingPart : MonoBehaviour
    {
        [Tooltip("The size of the picture, in units.")] public Vector2 size = new Vector2(0.4f, 1f);
        [Tooltip("The point of the picture where it's tied, from 0 to 1.")] public Vector2 grip = new Vector2(0.5f, 1f);
        [Tooltip("0 = thin cloth, 1 = stiff leather.")] [Range(0f, 1f)] public float stiff = 0.3f;
        [Tooltip("0 = floats like silk, 1 = falls like a chain.")] [Range(0f, 1f)] public float weight = 0.5f;
        [Tooltip("The order among the parts of the character.")] public int order;

        readonly SwingChain m_Chain = new SwingChain();
        readonly Vector2[] m_Left = new Vector2[SwingChain.Points], m_Right = new Vector2[SwingChain.Points], m_Local = new Vector2[SwingChain.Points];
        readonly Vector3[] m_Places = new Vector3[(SwingChain.Points + 1) * 2];
        Mesh m_Mesh;
        bool m_Hung;

        void OnEnable()
        {
            if (m_Mesh == null)
            {
                m_Mesh = new Mesh { name = "Swinging part", hideFlags = HideFlags.HideAndDontSave };
                m_Mesh.MarkDynamic();
            }
            // Row 0 is what sticks out above the knot. It doesn't bend.
            var uv = new Vector2[m_Places.Length];
            var colors = new Color[m_Places.Length];
            for (int i = 0; i <= SwingChain.Points; i++)
            {
                float v = i == 0 ? 1f : grip.y * (1f - (i - 1f) / (SwingChain.Points - 1f));
                uv[i * 2] = new Vector2(0f, v);
                uv[i * 2 + 1] = new Vector2(1f, v);
                colors[i * 2] = colors[i * 2 + 1] = Color.white;
            }
            var corners = new int[SwingChain.Points * 6];
            for (int i = 0; i < SwingChain.Points; i++)
            {
                int c = i * 6, p = i * 2;
                corners[c] = p; corners[c + 1] = p + 1; corners[c + 2] = p + 2;
                corners[c + 3] = p + 1; corners[c + 4] = p + 3; corners[c + 5] = p + 2;
            }
            m_Mesh.Clear();
            m_Mesh.vertices = m_Places;
            m_Mesh.uv = uv;
            m_Mesh.colors = colors;
            m_Mesh.triangles = corners;
            GetComponent<MeshFilter>().sharedMesh = m_Mesh;
            GetComponent<MeshRenderer>().sortingOrder = order;
            m_Hung = false;
        }

        void OnDestroy()
        {
            if (m_Mesh == null) return;
            if (Application.isPlaying) Destroy(m_Mesh); else DestroyImmediate(m_Mesh);
        }

        void LateUpdate()
        {
            Vector2 root = transform.position, hang = transform.TransformVector(new Vector3(0f, -Mathf.Max(0.05f, grip.y) * size.y, 0f));
            // After a jump to another place it hangs still again instead of flying after it.
            if (!Application.isPlaying || !m_Hung || (root - m_Chain.at[0]).magnitude > Mathf.Max(2f, hang.magnitude * 3f) || !MocapSettings.IsOn(MocapFeature.SwingingParts)) { m_Chain.Reset(root, hang); m_Hung = true; }
            else m_Chain.Step(Time.deltaTime, root, hang, stiff, weight);
            for (int i = 0; i < SwingChain.Points; i++) m_Local[i] = transform.InverseTransformPoint(new Vector3(m_Chain.at[i].x, m_Chain.at[i].y, transform.position.z));
            SwingChain.Edges(m_Local, grip.x * size.x, (1f - grip.x) * size.x, m_Left, m_Right);
            float above = (1f - grip.y) * size.y;
            m_Places[0] = new Vector3(-grip.x * size.x, above, 0f);
            m_Places[1] = new Vector3((1f - grip.x) * size.x, above, 0f);
            for (int i = 0; i < SwingChain.Points; i++) { m_Places[i * 2 + 2] = m_Left[i]; m_Places[i * 2 + 3] = m_Right[i]; }
            m_Mesh.vertices = m_Places;
            m_Mesh.RecalculateBounds();
        }
    }
}

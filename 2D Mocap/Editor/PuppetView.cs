using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Mocap2D
{
    /// <summary>Draws a puppet in a pose: for the window, and for saving as pictures. What you see in both is the same.</summary>
    static class PuppetView
    {
        static Material s_Material;
        static Material Look
        {
            get
            {
                if (s_Material == null) s_Material = new Material(Shader.Find("Sprites/Default")) { hideFlags = HideFlags.HideAndDontSave };
                return s_Material;
            }
        }

        static int[] s_BackToFront;
        static int[] BackToFront
        {
            get
            {
                if (s_BackToFront != null) return s_BackToFront;
                s_BackToFront = new int[Parts.Count];
                for (int i = 0; i < Parts.Count; i++) s_BackToFront[i] = i;
                Array.Sort(s_BackToFront, (a, b) => Parts.Order(a).CompareTo(Parts.Order(b)));
                return s_BackToFront;
            }
        }

        static readonly Vector2[] s_Joints = new Vector2[Parts.Count];

        /// <summary>The four corners of a part's picture in the pose: bottom left, top left, top right, bottom right.</summary>
        static void Corners(DrawnPart part, Body body, Vector2 joint, float turned, Vector2[] into)
        {
            var a = part.area;
            into[0] = new Vector2(a.xMin, a.yMin);
            into[1] = new Vector2(a.xMin, a.yMax);
            into[2] = new Vector2(a.xMax, a.yMax);
            into[3] = new Vector2(a.xMax, a.yMin);
            for (int i = 0; i < 4; i++) into[i] = joint + Angles.Turn((into[i] - part.joint) * body.perPixel, turned);
        }

        static readonly Vector2[] s_Corners = new Vector2[4];

        /// <summary>Draws one frame into a texture that shows this piece of the world (in units).</summary>
        public static void Draw(RenderTexture into, Rect world, Color back, Drawing drawing, Body body, FlatMotion motion, int frame, Action behind = null)
        {
            var before = RenderTexture.active;
            RenderTexture.active = into;
            GL.PushMatrix();
            try
            {
                GL.Clear(true, true, back);
                GL.LoadPixelMatrix(world.xMin, world.xMax, world.yMin, world.yMax);
                behind?.Invoke();
                if (drawing != null && drawing.picture != null)
                {
                    var look = Look;
                    look.mainTexture = drawing.picture;
                    motion.Joints(body, frame, s_Joints);
                    look.SetPass(0);
                    GL.Begin(GL.QUADS);
                    foreach (int i in BackToFront)
                    {
                        var p = drawing[i];
                        if (p.hidden) continue;
                        Corners(p, body, s_Joints[i], motion.Turned(frame, i), s_Corners);
                        float s = 1f / Template.Size;
                        GL.Color(Seen(p.tint));
                        for (int k = 0; k < 4; k++)
                        {
                            GL.TexCoord2((k < 2 ? p.area.xMin : p.area.xMax) * s, (k == 0 || k == 3 ? p.area.yMin : p.area.yMax) * s);
                            GL.Vertex3(s_Corners[k].x, s_Corners[k].y, 0f);
                        }
                    }
                    GL.End();
                }
            }
            finally
            {
                GL.PopMatrix();
                RenderTexture.active = before;
            }
        }

        /// <summary>A colour the way a sprite would show it: projects that count light in a linear way need another number.</summary>
        static Color Seen(Color c) => QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c;

        /// <summary>A plain box, for use while drawing.</summary>
        public static void Box(float x0, float y0, float x1, float y1, Color color)
        {
            var look = Look;
            look.mainTexture = Texture2D.whiteTexture;
            look.SetPass(0);
            GL.Begin(GL.QUADS);
            GL.Color(Seen(color));
            GL.Vertex3(x0, y0, 0f);
            GL.Vertex3(x0, y1, 0f);
            GL.Vertex3(x1, y1, 0f);
            GL.Vertex3(x1, y0, 0f);
            GL.End();
        }

        /// <summary>The piece of the world that a whole movement needs, painted parts only.</summary>
        public static Rect Room(Drawing drawing, Body body, FlatMotion motion)
        {
            float x0 = float.MaxValue, y0 = 0f, x1 = float.MinValue, y1 = 0.1f;
            for (int f = 0; f < motion.frames; f++)
            {
                motion.Joints(body, f, s_Joints);
                for (int i = 0; i < Parts.Count; i++)
                {
                    if (drawing[i].hidden) continue;
                    Corners(drawing[i], body, s_Joints[i], motion.Turned(f, i), s_Corners);
                    foreach (var c in s_Corners) { x0 = Mathf.Min(x0, c.x); x1 = Mathf.Max(x1, c.x); y0 = Mathf.Min(y0, c.y); y1 = Mathf.Max(y1, c.y); }
                }
            }
            return x1 < x0 ? new Rect(-1f, 0f, 2f, 2f) : Rect.MinMaxRect(x0, y0, x1, y1);
        }

        /// <summary>One frame as pixels with a see-through background.</summary>
        public static Color32[] Pixels(Rect world, int width, int height, Drawing drawing, Body body, FlatMotion motion, int frame)
        {
            // Drawn twice as big and then made smaller, so the edges are smooth.
            var big = RenderTexture.GetTemporary(width * 2, height * 2, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var small = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var before = RenderTexture.active;
            try
            {
                big.filterMode = FilterMode.Bilinear;
                Draw(big, world, Color.clear, drawing, body, motion, frame);
                Graphics.Blit(big, small);
                RenderTexture.active = small;
                texture.ReadPixels(new Rect(0f, 0f, width, height), 0, 0);
                var pixels = texture.GetPixels32();
                bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
                // The colours come out multiplied by how solid they are: undo that, or soft edges get a dark rim.
                for (int i = 0; i < pixels.Length; i++)
                {
                    var p = pixels[i];
                    if (p.a == 0 || p.a == 255) continue;
                    float a = p.a / 255f;
                    byte Whole(byte v)
                    {
                        float c = v / 255f;
                        c = linear ? Mathf.LinearToGammaSpace(Mathf.Clamp01(Mathf.GammaToLinearSpace(c) / a)) : Mathf.Clamp01(c / a);
                        return (byte)Mathf.RoundToInt(c * 255f);
                    }
                    pixels[i] = new Color32(Whole(p.r), Whole(p.g), Whole(p.b), p.a);
                }
                return pixels;
            }
            finally
            {
                RenderTexture.active = before;
                RenderTexture.ReleaseTemporary(big);
                RenderTexture.ReleaseTemporary(small);
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }
    }
}

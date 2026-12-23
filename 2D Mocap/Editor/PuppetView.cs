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

        /// <summary>What there is to draw: a character with its things, in one movement.</summary>
        public class Show
        {
            public Drawing drawing;
            public Body body;
            public FlatMotion motion;
            public ExtraMotion extras;
            public Outfit outfit;

            public Show(Drawing d, Body b, FlatMotion m, Outfit o = null) { drawing = d; body = b; motion = m; extras = new ExtraMotion(d, b, m); outfit = o; }
        }

        /// <summary>Draws one frame into a texture that shows this piece of the world (in units). Ghosts are other frames, drawn faintly behind it.</summary>
        public static void Draw(RenderTexture into, Rect world, Color back, Show show, int frame, Action behind = null, int[] ghosts = null)
        {
            var before = RenderTexture.active;
            RenderTexture.active = into;
            GL.PushMatrix();
            try
            {
                GL.Clear(true, true, back);
                GL.LoadPixelMatrix(world.xMin, world.xMax, world.yMin, world.yMax);
                behind?.Invoke();
                if (show != null && show.drawing.picture != null)
                {
                    if (ghosts != null) foreach (int g in ghosts) Pieces(show, g, 0.16f);
                    Pieces(show, frame, 1f);
                }
            }
            finally
            {
                GL.PopMatrix();
                RenderTexture.active = before;
            }
        }

        static void Pieces(Show show, int frame, float solid)
        {
            var look = Look;
            Texture now = null;
            bool open = false;
            foreach (var p in PoseDrawing.Of(show.drawing, show.body, show.motion, show.extras, frame))
            {
                Texture texture = p.from == Piece.From.Trail ? Texture2D.whiteTexture : p.from == Piece.From.Extra ? show.drawing.extras[p.number].picture
                    : show.outfit != null && show.outfit.picture != null && show.outfit.has[p.number] ? show.outfit.picture : show.drawing.picture;
                if (texture == null) continue;
                if (!open || texture != now)
                {
                    if (open) GL.End();
                    look.mainTexture = now = texture;
                    look.SetPass(0);
                    GL.Begin(GL.QUADS);
                    open = true;
                }
                Color bottom = Seen(p.bottom), top = Seen(p.top);
                bottom.a *= solid;
                top.a *= solid;
                Corner(p.a, p.ua, bottom); Corner(p.b, p.ub, top); Corner(p.c, p.uc, top); Corner(p.d, p.ud, bottom);
            }
            if (open) GL.End();
        }

        static void Corner(Vector2 at, Vector2 uv, Color color)
        {
            GL.Color(color);
            GL.TexCoord2(uv.x, uv.y);
            GL.Vertex3(at.x, at.y, 0f);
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

        /// <summary>The piece of the world that a whole movement needs.</summary>
        public static Rect Room(Show show)
        {
            float x0 = float.MaxValue, y0 = 0f, x1 = float.MinValue, y1 = 0.1f;
            void Add(Vector2 c) { x0 = Mathf.Min(x0, c.x); x1 = Mathf.Max(x1, c.x); y0 = Mathf.Min(y0, c.y); y1 = Mathf.Max(y1, c.y); }
            for (int f = 0; f < show.motion.frames; f++)
                foreach (var p in PoseDrawing.Of(show.drawing, show.body, show.motion, show.extras, f)) { Add(p.a); Add(p.b); Add(p.c); Add(p.d); }
            return x1 < x0 ? new Rect(-1f, 0f, 2f, 2f) : Rect.MinMaxRect(x0, y0, x1, y1);
        }

        /// <summary>One frame as pixels with a see-through background.</summary>
        public static Color32[] Pixels(Rect world, int width, int height, Show show, int frame)
        {
            // Drawn twice as big and then made smaller, so the edges are smooth.
            var big = RenderTexture.GetTemporary(width * 2, height * 2, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var small = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            var before = RenderTexture.active;
            try
            {
                big.filterMode = FilterMode.Bilinear;
                Draw(big, world, Color.clear, show, frame);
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

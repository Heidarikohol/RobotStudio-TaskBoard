using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using ABB.Robotics.Math;
using ABB.Robotics.RobotStudio.Stations;

namespace TaskBoard
{
    /// <summary>Small mesh and picture helpers for the task table's drawn parts (labels, signs, reach zone).</summary>
    internal static class Gfx
    {
        /// <summary>A textured quad. Corners are given as seen by the viewer: bottom-left first, counter-clockwise.
        /// Texture v = 0 is the TOP image row (same mapping as the Flexpendant scene, confirmed on screen).</summary>
        public static MeshFace Quad(Vector3 bl, Vector3 br, Vector3 tr, Vector3 tl, Vector3 normal, Material material)
        {
            var face = new MeshFace();
            face.Vertices.AddRange(new[] { bl, br, tr, tl });
            face.Normals.AddRange(new[] { normal, normal, normal, normal });
            face.TextureCoordinates.AddRange(new[] { new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0) });
            face.TriangleIndices.AddRange(new[] { 0, 1, 2, 0, 2, 3 });
            face.Material = material;
            face.Flags |= MeshFlags.DisableBackFaceCull;
            return face;
        }

        public static Material PictureMaterial(Texture texture)
        {
            return new Material(texture)
            {
                TextureLuminosity = 1f,
                Specular = Color.Black,
                BlendMode = BlendMode.Disable
            };
        }

        /// <summary>A label lying flat (in the XY plane, centred on the origin) that reads correctly for
        /// someone standing on the +X side looking towards -X. <paramref name="width"/> runs along Y.</summary>
        public static MeshPart FlatLabel(double width, double depth, Material material)
        {
            double w = width / 2, d = depth / 2;
            var body = new MeshBody();
            body.Faces.Add(Quad(new Vector3(d, -w, 0), new Vector3(d, w, 0), new Vector3(-d, w, 0), new Vector3(-d, -w, 0),
                                new Vector3(0, 0, 1), material));
            var mesh = new MeshPart();
            mesh.Bodies.Add(body);
            return mesh;
        }

        /// <summary>A standing sign (in the YZ plane, centred on the origin) facing +X.</summary>
        public static MeshPart StandingSign(double width, double height, Material material)
        {
            double w = width / 2, h = height / 2;
            var body = new MeshBody();
            body.Faces.Add(Quad(new Vector3(0, -w, -h), new Vector3(0, w, -h), new Vector3(0, w, h), new Vector3(0, -w, h),
                                new Vector3(1, 0, 0), material));
            var mesh = new MeshPart();
            mesh.Bodies.Add(body);
            return mesh;
        }

        /// <summary>A flat ring sector in the XY plane at height z (angles in radians, 0 = +X).</summary>
        public static MeshPart RingSector(double r0, double r1, double a0, double a1, int segments, double z, Color color)
        {
            var face = new MeshFace();
            var up = new Vector3(0, 0, 1);
            for (int i = 0; i <= segments; i++)
            {
                double a = a0 + (a1 - a0) * i / segments;
                double c = Math.Cos(a), s = Math.Sin(a);
                face.Vertices.Add(new Vector3(r0 * c, r0 * s, z));
                face.Vertices.Add(new Vector3(r1 * c, r1 * s, z));
                face.Normals.Add(up);
                face.Normals.Add(up);
                face.TextureCoordinates.Add(new Vector2(0, 0));
                face.TextureCoordinates.Add(new Vector2(0, 0));
                if (i == segments) continue;
                int k = 2 * i;
                face.TriangleIndices.AddRange(new[] { k, k + 1, k + 3, k, k + 3, k + 2 });
            }
            face.Material = new Material(color) { Specular = Color.Black };
            face.Flags |= MeshFlags.DisableBackFaceCull;
            var body = new MeshBody();
            body.Faces.Add(face);
            var mesh = new MeshPart();
            mesh.Bodies.Add(body);
            return mesh;
        }

        /// <summary>A picture with centred text, e.g. a number for a pad or the name of a task.
        /// Text that is too long for the picture is drawn smaller so that it fits on one line.</summary>
        public static Bitmap TextPicture(string text, int width, int height, Color background, Color foreground, float emSize, bool border)
        {
            var bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            using (var brush = new SolidBrush(foreground))
            using (var format = new StringFormat(StringFormatFlags.NoWrap) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                g.Clear(background);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                if (border)
                {
                    using (var pen = new Pen(foreground, Math.Max(2, height / 20)))
                        g.DrawRectangle(pen, pen.Width / 2, pen.Width / 2, width - pen.Width, height - pen.Width);
                }
                using (Font font = FitFont(g, text, emSize, FontStyle.Bold, width * 0.92f))
                    g.DrawString(text, font, brush, new RectangleF(0, 0, width, height), format);
            }
            return bmp;
        }

        /// <summary>Segoe UI at <paramref name="emSize"/> pixels, or smaller if the text would be wider than <paramref name="maxWidth"/>.</summary>
        public static Font FitFont(Graphics g, string text, float emSize, FontStyle style, float maxWidth)
        {
            var font = new Font("Segoe UI", emSize, style, GraphicsUnit.Pixel);
            if (string.IsNullOrEmpty(text)) return font;
            float width = g.MeasureString(text, font, PointF.Empty, StringFormat.GenericTypographic).Width;
            if (width <= maxWidth) return font;
            float smaller = Math.Max(10f, emSize * maxWidth / width);
            font.Dispose();
            return new Font("Segoe UI", smaller, style, GraphicsUnit.Pixel);
        }

        /// <summary>Text drawn from (x, y), made smaller if needed so that it is not wider than <paramref name="maxWidth"/>.
        /// A smaller text is moved down a little so that it stays centred on the same line.</summary>
        public static void DrawFitted(Graphics g, string text, float emSize, FontStyle style, Brush brush, float x, float y, float maxWidth)
        {
            if (string.IsNullOrEmpty(text)) return;
            using (Font font = FitFont(g, text, emSize, style, maxWidth))
                g.DrawString(text, font, brush, x, y + (emSize - font.Size) * 0.6f);
        }
    }
}

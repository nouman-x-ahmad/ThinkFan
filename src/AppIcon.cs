using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

namespace ThinkFan
{
    /// <summary>The fan rotor artwork, shared by the app icon, tray icon and the animated header badge.</summary>
    public static class FanArt
    {
        static GraphicsPath Blade()
        {
            // A swept scimitar blade: it widens and curls forward towards the tip, like a real case fan.
            System.Collections.Generic.List<PointF> pts = new System.Collections.Generic.List<PointF>();
            const int n = 18;
            for (int i = 0; i <= n; i++)
            {
                double r = 0.14 + 0.84 * i / n;
                double c = -90 + 58 * r * r, w = 4 + 17 * r * r;
                double a = (c + w) * Math.PI / 180;
                pts.Add(new PointF((float)(Math.Cos(a) * r), (float)(Math.Sin(a) * r)));
            }
            for (int i = n; i >= 0; i--)
            {
                double r = 0.14 + 0.84 * i / n;
                double c = -90 + 58 * r * r, w = 4 + 17 * r * r;
                double a = (c - w * 0.55) * Math.PI / 180;
                pts.Add(new PointF((float)(Math.Cos(a) * r), (float)(Math.Sin(a) * r)));
            }
            GraphicsPath p = new GraphicsPath();
            p.AddClosedCurve(pts.ToArray(), 0.25f);
            return p;
        }

        public static void Draw(Graphics g, float cx, float cy, float r, float angle, int blades, Color c1, Color c2)
        {
            GraphicsState st = g.Save();
            g.TranslateTransform(cx, cy);
            g.RotateTransform(angle);
            g.ScaleTransform(r, r);
            using (GraphicsPath blade = Blade())
            {
                for (int i = 0; i < blades; i++)
                {
                    GraphicsState s2 = g.Save();
                    g.RotateTransform(i * 360f / blades);
                    using (LinearGradientBrush lg = new LinearGradientBrush(new PointF(0.0f, -0.9f), new PointF(0.4f, 0.0f), c1, c2))
                        g.FillPath(lg, blade);
                    using (Pen pen = new Pen(Color.FromArgb(110, 70, 0, 40), 0.035f))
                        g.DrawPath(pen, blade);
                    g.Restore(s2);
                }
            }
            g.Restore(st);
        }
    }

    public static class AppIcon
    {
        /// <summary>Glossy 2001-style chrome badge with a pink rotor. Used for icons and the header logo.</summary>
        public static void DrawBadge(Graphics g, float cx, float cy, float R, float angle, bool led)
        {
            DrawBase(g, cx, cy, R);
            DrawRotor(g, cx, cy, R, angle);
            DrawOver(g, cx, cy, R, led);
        }

        // The badge is drawn in three layers so the animated header can cache the static ones
        // and only re-draw the (cheap) rotated rotor each frame.
        public static void DrawBase(Graphics g, float cx, float cy, float R)
        {
            // drop shadow
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(60, 10, 14, 24)))
                g.FillEllipse(sh, cx - R + R * 0.04f, cy - R + R * 0.10f, 2 * R, 2 * R);

            // chrome bezel
            RectangleF outer = new RectangleF(cx - R, cy - R, 2 * R, 2 * R);
            using (LinearGradientBrush bz = new LinearGradientBrush(outer, Color.White, Color.Gray, 55f))
            {
                ColorBlend cb = new ColorBlend(4);
                cb.Positions = new float[] { 0f, 0.38f, 0.62f, 1f };
                cb.Colors = new Color[] { Color.FromArgb(252, 253, 255), Color.FromArgb(168, 174, 188),
                                          Color.FromArgb(96, 102, 116), Color.FromArgb(228, 232, 240) };
                bz.InterpolationColors = cb;
                g.FillEllipse(bz, outer);
            }
            using (Pen rim = new Pen(Color.FromArgb(150, 40, 46, 60), Math.Max(0.6f, R * 0.035f)))
                g.DrawEllipse(rim, outer.X, outer.Y, outer.Width, outer.Height);

            // dark dial
            float d = R * 0.83f;
            RectangleF disc = new RectangleF(cx - d, cy - d, 2 * d, 2 * d);
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddEllipse(disc);
                using (PathGradientBrush pg = new PathGradientBrush(gp))
                {
                    pg.CenterPoint = new PointF(cx - d * 0.2f, cy - d * 0.3f);
                    pg.CenterColor = Color.FromArgb(58, 66, 82);
                    pg.SurroundColors = new Color[] { Color.FromArgb(8, 10, 16) };
                    g.FillPath(pg, gp);
                }
            }

        }

        public static void DrawRotor(Graphics g, float cx, float cy, float R, float angle)
        {
            float d = R * 0.83f;
            int blades = R < 11f ? 5 : 7;
            FanArt.Draw(g, cx, cy, d * 0.94f, angle, blades, Color.FromArgb(255, 134, 200), Color.FromArgb(222, 20, 120));

            // hub
            float hr = d * 0.2f;
            RectangleF hub = new RectangleF(cx - hr, cy - hr, 2 * hr, 2 * hr);
            using (LinearGradientBrush hb = new LinearGradientBrush(hub, Color.FromArgb(250, 251, 253), Color.FromArgb(120, 126, 140), 60f))
                g.FillEllipse(hb, hub);

        }

        public static void DrawOver(Graphics g, float cx, float cy, float R, bool led)
        {
            float d = R * 0.83f;
            RectangleF disc = new RectangleF(cx - d, cy - d, 2 * d, 2 * d);
            // glass gloss across the top of the dial
            GraphicsState st = g.Save();
            using (GraphicsPath clip = new GraphicsPath())
            {
                clip.AddEllipse(disc);
                g.SetClip(clip, CombineMode.Intersect);
                RectangleF gl = new RectangleF(cx - d * 1.1f, cy - d * 1.05f, d * 2.2f, d * 1.25f);
                using (GraphicsPath gp2 = new GraphicsPath())
                {
                    gp2.AddEllipse(gl);
                    using (LinearGradientBrush gb = new LinearGradientBrush(new RectangleF(gl.X, gl.Y - 1, gl.Width, gl.Height + 2),
                        Color.FromArgb(120, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                        g.FillPath(gb, gp2);
                }
            }
            g.Restore(st);

            if (led)
            {
                float lr = Math.Max(1.4f, R * 0.085f);
                float lx = cx + R * 0.66f, ly = cy + R * 0.66f;
                using (SolidBrush halo = new SolidBrush(Color.FromArgb(70, 150, 255, 40)))
                    g.FillEllipse(halo, lx - lr * 1.9f, ly - lr * 1.9f, lr * 3.8f, lr * 3.8f);
                using (SolidBrush lamp = new SolidBrush(Color.FromArgb(176, 255, 70)))
                    g.FillEllipse(lamp, lx - lr, ly - lr, 2 * lr, 2 * lr);
                using (SolidBrush spec = new SolidBrush(Color.FromArgb(200, 255, 255, 255)))
                    g.FillEllipse(spec, lx - lr * 0.5f, ly - lr * 0.6f, lr * 0.7f, lr * 0.6f);
            }
        }

        public static Bitmap Render(int size)
        {
            Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.Clear(Color.Transparent);
                float s = size;
                DrawBadge(g, s / 2f, s / 2f - s * 0.01f, s * 0.46f, 14f, size >= 32);
            }
            return bmp;
        }

        /// <summary>A multi-resolution .ico (PNG frames).</summary>
        public static byte[] IcoBytes(int[] sizes)
        {
            byte[][] png = new byte[sizes.Length][];
            for (int i = 0; i < sizes.Length; i++)
            {
                using (Bitmap b = Render(sizes[i]))
                using (MemoryStream ms = new MemoryStream())
                {
                    b.Save(ms, ImageFormat.Png);
                    png[i] = ms.ToArray();
                }
            }
            using (MemoryStream o = new MemoryStream())
            using (BinaryWriter w = new BinaryWriter(o))
            {
                w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                    w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                    w.Write((byte)0); w.Write((byte)0);
                    w.Write((ushort)1); w.Write((ushort)32);
                    w.Write((uint)png[i].Length);
                    w.Write((uint)offset);
                    offset += png[i].Length;
                }
                for (int i = 0; i < sizes.Length; i++) w.Write(png[i]);
                w.Flush();
                return o.ToArray();
            }
        }

        public static readonly int[] IconSizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };

        /// <summary>The app icon with all sizes, so Windows picks a crisp one for the title bar, taskbar and tray.</summary>
        public static Icon Create()
        {
            try { return new Icon(new MemoryStream(IcoBytes(IconSizes))); }
            catch (Exception)
            {
                using (Bitmap b = Render(32))
                {
                    IntPtr h = b.GetHicon();
                    Icon ic = (Icon)Icon.FromHandle(h).Clone();
                    DestroyIcon(h);
                    return ic;
                }
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr h);
    }
}

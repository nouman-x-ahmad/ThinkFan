using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace ThinkFan
{
    /// <summary>One shared ~30 fps clock. Controls animate only while they have something moving.</summary>
    public static class Anim
    {
        static readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        static DateTime last = DateTime.UtcNow;
        static bool inited;

        public static event Action Frame;
        /// <summary>Idle decoration (ticker, spinning logo, pulsing lamps) runs only while this is true.
        /// The UI clears it when the window is in the background or Calm mode is on, to keep CPU use near zero.</summary>
        public static bool Ambient = true;
        public static double Dt = 0.033;
        public static double Now;
        public static double FanRpm;        // set by the UI; drives the spinning logo
        public static double FanSpeed;      // visual degrees per second, eased so the rotor spins up and coasts down
        public static float FanAngle;

        public static void Init()
        {
            if (inited) return;
            inited = true;
            timer.Interval = 33;
            timer.Tick += OnTick;
            last = DateTime.UtcNow;
            timer.Start();
        }

        public static bool Active
        {
            get { return timer.Enabled; }
            set
            {
                if (!inited) return;
                if (value == timer.Enabled) return;
                if (value) { last = DateTime.UtcNow; timer.Start(); } else timer.Stop();
            }
        }

        static void OnTick(object sender, EventArgs e)
        {
            DateTime n = DateTime.UtcNow;
            double dt = (n - last).TotalSeconds;
            last = n;
            dt = Math.Max(0.001, Math.Min(0.1, dt));
            Dt = dt; Now += dt;

            double target = FanRpm > 0 ? 90 + FanRpm * 0.045 : 0;   // capped low enough to avoid wagon-wheel aliasing at 20 fps
            FanSpeed += (target - FanSpeed) * (1 - Math.Exp(-dt * 1.4));
            if (target == 0 && FanSpeed < 0.5) FanSpeed = 0;
            FanAngle = (float)((FanAngle + FanSpeed * dt) % 360.0);

            Action f = Frame;
            if (f == null) return;
            foreach (Delegate d in f.GetInvocationList())
            {
                try { ((Action)d)(); } catch (Exception) { }   // one bad control must not spam errors at 30 fps
            }
        }

        public static float Approach(float cur, float target, float step)
        {
            if (cur < target) return Math.Min(target, cur + step);
            return Math.Max(target, cur - step);
        }
    }

    /// <summary>Hardware-style drawing helpers: brushed metal, bevelled keys, wells, LEDs, screws.</summary>
    public static class Skin
    {
        static TextureBrush brushed;

        public static TextureBrush Brushed
        {
            get
            {
                if (brushed == null)
                {
                    Bitmap b = new Bitmap(128, 128, PixelFormat.Format32bppArgb);
                    Random rnd = new Random(2001);
                    for (int y = 0; y < 128; y++)
                    {
                        int tone = rnd.Next(2) == 0 ? 255 : 0;
                        int ra = rnd.Next(6, 30);
                        for (int x = 0; x < 128; x++)
                        {
                            int a = Math.Max(0, Math.Min(255, ra + rnd.Next(-5, 6)));
                            b.SetPixel(x, y, Color.FromArgb(a, tone, tone, tone));
                        }
                    }
                    brushed = new TextureBrush(b, WrapMode.Tile);
                }
                return brushed;
            }
        }

        static TextureBrush metalTile;

        /// <summary>Opaque brushed-aluminium tile for page backgrounds.</summary>
        public static TextureBrush MetalTile
        {
            get
            {
                if (metalTile == null)
                {
                    Bitmap b = new Bitmap(128, 128, PixelFormat.Format32bppRgb);
                    Random rnd = new Random(1999);
                    Color baseC = Color.FromArgb(194, 199, 208);
                    for (int y = 0; y < 128; y++)
                    {
                        int tone = rnd.Next(2) == 0 ? 255 : 0;
                        double ra = rnd.Next(6, 30) / 255.0;
                        for (int x = 0; x < 128; x++)
                        {
                            double a = Math.Max(0, ra + rnd.Next(-5, 6) / 255.0);
                            b.SetPixel(x, y, Theme.Mix(baseC, Color.FromArgb(tone, tone, tone), a));
                        }
                    }
                    metalTile = new TextureBrush(b, WrapMode.Tile);
                }
                return metalTile;
            }
        }

        public static Color Spectrum(double p)
        {
            p = Math.Max(0, Math.Min(1, p));
            Color a = Color.FromArgb(0, 200, 224), b = Color.FromArgb(132, 232, 40),
                  c = Color.FromArgb(255, 176, 0), d = Color.FromArgb(255, 56, 56);
            if (p < 0.5) return Theme.Mix(a, b, p / 0.5);
            if (p < 0.78) return Theme.Mix(b, c, (p - 0.5) / 0.28);
            return Theme.Mix(c, d, (p - 0.78) / 0.22);
        }

        public static void Metal(Graphics g, GraphicsPath p, RectangleF r, Color top, Color bot)
        {
            using (LinearGradientBrush lg = new LinearGradientBrush(
                new RectangleF(r.X, r.Y - 1, Math.Max(1, r.Width), Math.Max(2, r.Height + 2)), top, bot, 90f))
                g.FillPath(lg, p);
            g.FillPath(Brushed, p);
        }

        public static void Engrave(Graphics g, string s, Font f, Color c, RectangleF r, StringFormat fmt)
        {
            RectangleF r2 = r; r2.Offset(0, 1);
            using (SolidBrush w = new SolidBrush(Color.FromArgb(190, 255, 255, 255))) g.DrawString(s, f, w, r2, fmt);
            using (SolidBrush b = new SolidBrush(c)) g.DrawString(s, f, b, r, fmt);
        }

        public static void Engrave(Graphics g, string s, Font f, Color c, float x, float y)
        {
            using (SolidBrush w = new SolidBrush(Color.FromArgb(190, 255, 255, 255))) g.DrawString(s, f, w, x, y + 1);
            using (SolidBrush b = new SolidBrush(c)) g.DrawString(s, f, b, x, y);
        }

        /// <summary>A chunky bevelled key. press 0..1 sinks it, glow 0..1 is hover, tintAmt washes it with a colour.</summary>
        public static void Key(Graphics g, RectangleF r, float radius, float press, float glow, Color tint, float tintAmt)
        {
            if (press < 0.95f)
            {
                RectangleF sr = r; sr.Offset(0, 2.2f - press * 1.6f);
                using (GraphicsPath sp = Theme.Round(sr, radius))
                using (SolidBrush sb = new SolidBrush(Color.FromArgb((int)(80 * (1 - press)), 20, 24, 34)))
                    g.FillPath(sb, sp);
            }
            RectangleF k = r; k.Offset(0, press * 1.6f);
            Color top = Theme.Mix(Color.FromArgb(252, 253, 255), Color.FromArgb(170, 176, 188), press);
            Color bot = Theme.Mix(Color.FromArgb(188, 194, 205), Color.FromArgb(216, 220, 228), press);
            top = Theme.Mix(top, Color.White, glow * 0.45);
            bot = Theme.Mix(bot, Color.White, glow * 0.30);
            if (tintAmt > 0)
            {
                top = Theme.Mix(top, tint, tintAmt * 0.20);
                bot = Theme.Mix(bot, tint, tintAmt * 0.42);
            }
            using (GraphicsPath p = Theme.Round(k, radius))
            {
                using (LinearGradientBrush lg = new LinearGradientBrush(
                    new RectangleF(k.X, k.Y - 1, k.Width, k.Height + 2), top, bot, 90f))
                    g.FillPath(lg, p);

                RectangleF gl = new RectangleF(k.X + 1, k.Y + 1, k.Width - 2, k.Height * 0.46f);
                using (GraphicsPath gp = Theme.Round(gl, Math.Max(2f, radius - 1)))
                using (LinearGradientBrush gb = new LinearGradientBrush(
                    new RectangleF(gl.X, gl.Y - 1, gl.Width, gl.Height + 2),
                    Color.FromArgb((int)(125 * (1 - press * 0.7f)), 255, 255, 255), Color.FromArgb(8, 255, 255, 255), 90f))
                    g.FillPath(gb, gp);

                Color edge = Theme.Mix(Color.FromArgb(84, 90, 104), tint, tintAmt * 0.55);
                using (Pen pen = new Pen(edge, 1f)) g.DrawPath(pen, p);
            }
            RectangleF ins = RectangleF.Inflate(k, -1.2f, -1.2f);
            using (GraphicsPath ip = Theme.Round(ins, Math.Max(2f, radius - 1.2f)))
            using (Pen hp = new Pen(Color.FromArgb((int)(150 * (1 - press)), 255, 255, 255), 1f))
                g.DrawPath(hp, ip);
        }

        /// <summary>Dark recessed display window with a lit lower lip.</summary>
        public static void Well(Graphics g, RectangleF r, float radius)
        {
            RectangleF lip = r; lip.Offset(0, 1f);
            using (GraphicsPath lp = Theme.Round(lip, radius))
            using (Pen lpen = new Pen(Color.FromArgb(190, 255, 255, 255), 1f))
                g.DrawPath(lpen, lp);
            using (GraphicsPath p = Theme.Round(r, radius))
            {
                using (LinearGradientBrush lg = new LinearGradientBrush(
                    new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), Color.FromArgb(10, 15, 12), Color.FromArgb(26, 34, 30), 90f))
                    g.FillPath(lg, p);
                using (Pen pen = new Pen(Color.FromArgb(52, 58, 70), 1f)) g.DrawPath(pen, p);
            }
            RectangleF sh = new RectangleF(r.X + 1, r.Y + 1, r.Width - 2, 3f);
            using (LinearGradientBrush sb = new LinearGradientBrush(new RectangleF(sh.X, sh.Y - 1, sh.Width, sh.Height + 2),
                Color.FromArgb(110, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), 90f))
                g.FillRectangle(sb, sh);
        }

        public static void Led(Graphics g, float cx, float cy, float r, Color c, float lit)
        {
            lit = Math.Max(0, Math.Min(1, lit));
            if (lit > 0.02f)
            {
                for (int i = 3; i >= 1; i--)
                {
                    int a = (int)(lit * 46 / i);
                    using (SolidBrush halo = new SolidBrush(Color.FromArgb(a, c)))
                        g.FillEllipse(halo, cx - r - i * 1.7f, cy - r - i * 1.7f, 2 * (r + i * 1.7f), 2 * (r + i * 1.7f));
                }
            }
            Color on = Theme.Mix(c, Color.White, 0.25);
            Color off = Theme.Mix(Color.FromArgb(40, 44, 50), c, 0.16);
            Color body = Theme.Mix(off, on, lit);
            using (SolidBrush ring = new SolidBrush(Color.FromArgb(58, 64, 76)))
                g.FillEllipse(ring, cx - r - 1.2f, cy - r - 1.2f, 2 * r + 2.4f, 2 * r + 2.4f);
            using (GraphicsPath gp = new GraphicsPath())
            {
                gp.AddEllipse(cx - r, cy - r, 2 * r, 2 * r);
                using (PathGradientBrush pg = new PathGradientBrush(gp))
                {
                    pg.CenterPoint = new PointF(cx - r * 0.3f, cy - r * 0.35f);
                    pg.CenterColor = Theme.Mix(body, Color.White, 0.55 * lit + 0.12);
                    pg.SurroundColors = new Color[] { Theme.Mix(body, Color.Black, 0.28) };
                    g.FillPath(pg, gp);
                }
            }
            using (SolidBrush spec = new SolidBrush(Color.FromArgb((int)(150 + 60 * lit), 255, 255, 255)))
                g.FillEllipse(spec, cx - r * 0.55f, cy - r * 0.7f, r * 0.8f, r * 0.55f);
        }

        public static void Screw(Graphics g, float cx, float cy, float r, int seed)
        {
            RectangleF b = new RectangleF(cx - r, cy - r, 2 * r, 2 * r);
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(70, 255, 255, 255)))
                g.FillEllipse(sh, b.X, b.Y + 1, b.Width, b.Height);
            using (LinearGradientBrush lg = new LinearGradientBrush(b, Color.FromArgb(246, 248, 252), Color.FromArgb(118, 124, 138), 60f))
                g.FillEllipse(lg, b);
            using (Pen pen = new Pen(Color.FromArgb(96, 102, 116), 1f)) g.DrawEllipse(pen, b);
            GraphicsState st = g.Save();
            g.TranslateTransform(cx, cy);
            g.RotateTransform((seed * 53) % 180);
            using (Pen slot = new Pen(Color.FromArgb(70, 76, 88), Math.Max(1f, r * 0.30f))) g.DrawLine(slot, -r * 0.7f, 0, r * 0.7f, 0);
            using (Pen hi = new Pen(Color.FromArgb(200, 255, 255, 255), 0.8f)) g.DrawLine(hi, -r * 0.7f, r * 0.28f, r * 0.7f, r * 0.28f);
            g.Restore(st);
        }
    }

    /// <summary>Seven-segment LCD digits, drawn as polygons so they scale cleanly.</summary>
    public static class Seg7
    {
        // a=1 b=2 c=4 d=8 e=16 f=32 g=64
        static readonly int[] Digits = { 0x3F, 0x06, 0x5B, 0x4F, 0x66, 0x6D, 0x7D, 0x07, 0x7F, 0x6F };

        static PointF[] HBar(float x1, float x2, float y, float t)
        {
            return new PointF[] {
                new PointF(x1, y + t / 2), new PointF(x1 + t / 2, y), new PointF(x2 - t / 2, y),
                new PointF(x2, y + t / 2), new PointF(x2 - t / 2, y + t), new PointF(x1 + t / 2, y + t) };
        }

        static PointF[] VBar(float x, float y1, float y2, float t)
        {
            return new PointF[] {
                new PointF(x + t / 2, y1), new PointF(x + t, y1 + t / 2), new PointF(x + t, y2 - t / 2),
                new PointF(x + t / 2, y2), new PointF(x, y2 - t / 2), new PointF(x, y1 + t / 2) };
        }

        public static void Draw(Graphics g, string text, RectangleF box, Color on, Color off)
        {
            float h = box.Height;
            float cw = h * 0.54f, gap = h * 0.24f, t = Math.Max(1.2f, h * 0.14f);
            float total = text.Length * cw + Math.Max(0, text.Length - 1) * gap;
            float x = box.Right - total;
            foreach (char ch in text)
            {
                int mask = ch >= '0' && ch <= '9' ? Digits[ch - '0'] : (ch == '-' ? 0x40 : 0);
                float x0 = x, x1 = x + cw, y0 = box.Y, ym = box.Y + (h - t) / 2f, y2 = box.Bottom - t;
                float s = t * 0.35f;
                PointF[][] segs = new PointF[][] {
                    HBar(x0 + s, x1 - s, y0, t),
                    VBar(x1 - t, y0 + s, ym + t / 2 - s * 0.2f, t),
                    VBar(x1 - t, ym + t / 2 + s * 0.2f, y2 + t - s, t),
                    HBar(x0 + s, x1 - s, y2, t),
                    VBar(x0, ym + t / 2 + s * 0.2f, y2 + t - s, t),
                    VBar(x0, y0 + s, ym + t / 2 - s * 0.2f, t),
                    HBar(x0 + s, x1 - s, ym, t) };
                for (int i = 0; i < 7; i++)
                {
                    bool lit = (mask & (1 << i)) != 0;
                    if (lit)
                    {
                        using (Pen glow = new Pen(Color.FromArgb(46, on), t * 1.7f)) { glow.LineJoin = LineJoin.Round; g.DrawPolygon(glow, segs[i]); }
                    }
                    using (SolidBrush b = new SolidBrush(lit ? on : off)) g.FillPolygon(b, segs[i]);
                }
                x += cw + gap;
            }
        }
    }
}

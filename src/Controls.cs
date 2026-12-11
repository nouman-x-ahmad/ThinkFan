using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace ThinkFan
{
    /// <summary>
    /// All custom drawing is done in "logical" pixels (96 dpi) and scaled by Theme.Scale, so the UI
    /// stays sharp and proportionate at any display scaling. Look: 2001 hardware, brushed metal,
    /// bevelled keys, LCD wells and LEDs, with modern springy motion.
    /// </summary>
    public static class Theme
    {
        public static float Scale = 1f;

        // chassis
        public static readonly Color Bg = Color.FromArgb(190, 195, 204);
        public static readonly Color Panel = Color.FromArgb(214, 218, 225);
        public static readonly Color PanelLo = Color.FromArgb(190, 195, 205);
        public static readonly Color Raised = Color.FromArgb(236, 239, 244);
        public static readonly Color Border = Color.FromArgb(96, 102, 116);
        public static readonly Color Text = Color.FromArgb(26, 30, 38);
        public static readonly Color Muted = Color.FromArgb(84, 91, 105);
        // lamps and ink
        public static readonly Color Accent = Color.FromArgb(255, 52, 150);   // hot pink: the "selected" colour
        public static readonly Color Cool = Color.FromArgb(0, 196, 214);
        public static readonly Color Lime = Color.FromArgb(150, 236, 40);
        public static readonly Color Warn = Color.FromArgb(255, 166, 0);
        public static readonly Color WarnText = Color.FromArgb(166, 92, 0);
        public static readonly Color Danger = Color.FromArgb(240, 56, 56);
        public static readonly Color Ok = Color.FromArgb(104, 220, 36);
        // LCD
        public static readonly Color Well = Color.FromArgb(16, 22, 18);
        public static readonly Color WellText = Color.FromArgb(188, 255, 124);
        public static readonly Color WellDim = Color.FromArgb(32, 48, 34);
        public static readonly Color WellMuted = Color.FromArgb(104, 150, 84);

        static readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
        public const string Face = "Tahoma";

        public static void InitScale()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
                Scale = Math.Max(1f, g.DpiX / 96f);
        }

        /// <summary>Font for custom drawing: pixel units in the logical (pre-scale) space.</summary>
        public static Font F(float pt, FontStyle style)
        {
            string key = "L" + pt + "/" + (int)style;
            Font f;
            if (!fonts.TryGetValue(key, out f))
            {
                f = new Font(Face, pt * 96f / 72f, style, GraphicsUnit.Pixel);
                fonts[key] = f;
            }
            return f;
        }

        public static Font F(float pt) { return F(pt, FontStyle.Regular); }

        public static Font Mono(float pt, FontStyle style)
        {
            string key = "M" + pt + "/" + (int)style;
            Font f;
            if (!fonts.TryGetValue(key, out f))
            {
                f = new Font("Consolas", pt * 96f / 72f, style, GraphicsUnit.Pixel);
                fonts[key] = f;
            }
            return f;
        }

        /// <summary>Font for standard WinForms controls: point units, scaled by the OS.</summary>
        public static Font P(float pt)
        {
            string key = "P" + pt;
            Font f;
            if (!fonts.TryGetValue(key, out f))
            {
                f = new Font(Face, pt, FontStyle.Regular, GraphicsUnit.Point);
                fonts[key] = f;
            }
            return f;
        }

        public static int S(double v) { return (int)Math.Round(v * Scale); }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            if (r.Width < 1) r.Width = 1;
            if (r.Height < 1) r.Height = 1;
            radius = Math.Max(0.5f, Math.Min(radius, Math.Min(r.Width, r.Height) / 2f - 0.01f));
            float d = radius * 2;
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static Color Mix(Color a, Color b, double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static Color TempColor(int t, int limit)
        {
            if (t < 0) return Muted;
            if (t >= limit - 5) return Danger;
            if (t >= limit - 18) return Warn;
            return Cool;
        }

        public static string Clean(string s) { return s.Replace("&&", "&"); }
    }

    public abstract class Surface : Control
    {
        protected Surface()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected int LW { get { return (int)(Width / Theme.Scale); } }
        protected int LH { get { return (int)(Height / Theme.Scale); } }
        protected PointF ToLogical(Point p) { return new PointF(p.X / Theme.Scale, p.Y / Theme.Scale); }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Anim.Frame += OnFrame;
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            Anim.Frame -= OnFrame;
            if (cacheBmp != null) { cacheBmp.Dispose(); cacheBmp = null; }
            base.OnHandleDestroyed(e);
        }

        Bitmap cacheBmp;
        string cacheKey;

        /// <summary>
        /// Paint static artwork (brushed metal is slow in GDI+) once into a bitmap, then blit it. Transparent
        /// children repaint their parent on every frame, so the parent's cost matters.
        /// </summary>
        protected void DrawCached(Graphics g, float w, float h, string key, Action<Graphics, float, float> paint)
        {
            string k = key + "|" + Width + "x" + Height + "|" + Theme.Scale;
            if (cacheBmp == null || cacheKey != k)
            {
                if (cacheBmp != null) cacheBmp.Dispose();
                cacheBmp = new Bitmap(Math.Max(1, Width), Math.Max(1, Height));
                using (Graphics gg = Graphics.FromImage(cacheBmp))
                {
                    gg.SmoothingMode = SmoothingMode.AntiAlias;
                    gg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    gg.ScaleTransform(Theme.Scale, Theme.Scale);
                    paint(gg, Width / Theme.Scale, Height / Theme.Scale);
                }
                cacheKey = k;
            }
            GraphicsState st = g.Save();
            g.ResetTransform();
            g.DrawImageUnscaled(cacheBmp, 0, 0);
            g.Restore(st);
        }

        void OnFrame()
        {
            if (!Visible) return;
            if (Step(Anim.Dt)) Invalidate();
        }

        /// <summary>Advance animation state. Return true if the control needs repainting.</summary>
        protected virtual bool Step(double dt) { return false; }

        /// <summary>Invalidate a logical-pixel rectangle.</summary>
        protected void InvalidateLogical(RectangleF r)
        {
            Invalidate(new Rectangle((int)(r.X * Theme.Scale) - 1, (int)(r.Y * Theme.Scale) - 1,
                (int)(r.Width * Theme.Scale) + 3, (int)(r.Height * Theme.Scale) + 3));
        }

        protected sealed override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.ScaleTransform(Theme.Scale, Theme.Scale);
            Draw(g, Width / Theme.Scale, Height / Theme.Scale);
        }

        protected abstract void Draw(Graphics g, float w, float h);
    }

    /// <summary>Page background: brushed aluminium.</summary>
    public class MetalPanel : Panel
    {
        public MetalPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // one opaque pre-rendered tile: a plain tiled fill is far cheaper than gradient + translucent texture
            e.Graphics.FillRectangle(Skin.MetalTile, e.ClipRectangle);
        }
    }

    public class Card : Surface
    {
        public string Title = "";

        protected override void Draw(Graphics g, float w, float h)
        {
            DrawCached(g, w, h, Title, PaintBody);
        }

        void PaintBody(Graphics g, float w, float h)
        {
            RectangleF r = new RectangleF(1f, 1f, w - 3f, h - 3.5f);
            RectangleF shadow = r; shadow.Offset(1.2f, 2.2f);
            using (GraphicsPath sp = Theme.Round(shadow, 8))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(52, 24, 30, 44)))
                g.FillPath(sb, sp);
            using (GraphicsPath p = Theme.Round(r, 8))
            {
                Skin.Metal(g, p, r, Color.FromArgb(226, 229, 235), Color.FromArgb(196, 201, 211));
                using (Pen pen = new Pen(Color.FromArgb(104, 110, 124), 1f)) g.DrawPath(pen, p);
            }
            RectangleF ins = RectangleF.Inflate(r, -1.3f, -1.3f);
            using (GraphicsPath ip = Theme.Round(ins, 7))
            using (Pen hp = new Pen(Color.FromArgb(170, 255, 255, 255), 1f))
                g.DrawPath(hp, ip);

            if (Title.Length > 0)
            {
                Skin.Engrave(g, Theme.Clean(Title).ToUpperInvariant(), Theme.F(8f, FontStyle.Bold), Theme.Muted, 15, 10);
                using (Pen dark = new Pen(Color.FromArgb(70, 40, 46, 60), 1f))
                using (Pen light = new Pen(Color.FromArgb(200, 255, 255, 255), 1f))
                {
                    g.DrawLine(dark, 14, 23.5f, w - 40, 23.5f);
                    g.DrawLine(light, 14, 24.5f, w - 40, 24.5f);
                }
            }
            Skin.Screw(g, w - 16, 14, 4.6f, Title.Length);
        }
    }

    /// <summary>Analogue dial with a springy needle and a seven-segment RPM readout.</summary>
    public class Gauge : Surface
    {
        public double Value;           // 0..1
        public string Big = "--";
        public string Unit = "RPM";
        public string Caption = "";
        public Color Tint = Theme.Cool;
        double pos, vel, bootT = -1;

        /// <summary>Power-on self test: the needle sweeps to full scale and back.</summary>
        public void Boot() { bootT = 0; }

        double Target
        {
            get
            {
                if (bootT >= 0) return bootT < 0.55 ? 1 : 0;
                return Math.Max(0, Math.Min(1, Value));
            }
        }

        protected override bool Step(double dt)
        {
            if (bootT >= 0) { bootT += dt; if (bootT > 1.25) bootT = -1; }
            double t = Target;
            int n = (int)Math.Ceiling(dt / 0.01);
            double h = dt / n;
            for (int i = 0; i < n; i++)
            {
                vel += (115 * (t - pos) - 12.5 * vel) * h;
                pos += vel * h;
            }
            pos = Math.Max(-0.04, Math.Min(1.06, pos));
            return Math.Abs(vel) > 0.002 || Math.Abs(t - pos) > 0.0007 || bootT >= 0;
        }

        protected override void Draw(Graphics g, float w, float h)
        {
            if (Math.Min(w - 6, h - 22) < 60) return;
            DrawCached(g, w, h, "gauge", PaintStatic);   // bezel, face, scale and LCD window never change
            DrawLive(g, w, h);
        }

        void PaintStatic(Graphics g, float w, float h)
        {
            float size = Math.Min(w - 6, h - 22);
            if (size < 60) return;
            float R = size / 2f, cx = w / 2f, cy = 4 + R;

            // body: shadow, chrome bezel, dark face
            using (SolidBrush sh = new SolidBrush(Color.FromArgb(56, 20, 26, 40)))
                g.FillEllipse(sh, cx - R + 2, cy - R + 4, 2 * R, 2 * R);
            RectangleF outer = new RectangleF(cx - R, cy - R, 2 * R, 2 * R);
            using (LinearGradientBrush bz = new LinearGradientBrush(outer, Color.White, Color.Gray, 55f))
            {
                ColorBlend cb = new ColorBlend(4);
                cb.Positions = new float[] { 0f, 0.36f, 0.64f, 1f };
                cb.Colors = new Color[] { Color.FromArgb(252, 253, 255), Color.FromArgb(170, 176, 190),
                                          Color.FromArgb(98, 104, 118), Color.FromArgb(230, 234, 242) };
                bz.InterpolationColors = cb;
                g.FillEllipse(bz, outer);
            }
            using (Pen rim = new Pen(Color.FromArgb(150, 40, 46, 60), 1.2f)) g.DrawEllipse(rim, outer);
            float F = R * 0.9f;
            RectangleF face = new RectangleF(cx - F, cy - F, 2 * F, 2 * F);
            using (GraphicsPath fp = new GraphicsPath())
            {
                fp.AddEllipse(face);
                using (PathGradientBrush pg = new PathGradientBrush(fp))
                {
                    pg.CenterPoint = new PointF(cx - F * 0.15f, cy - F * 0.3f);
                    pg.CenterColor = Color.FromArgb(54, 62, 76);
                    pg.SurroundColors = new Color[] { Color.FromArgb(10, 12, 18) };
                    g.FillPath(pg, fp);
                }
            }
            using (Pen inner = new Pen(Color.FromArgb(120, 0, 0, 0), 1.5f)) g.DrawEllipse(inner, face);

            // ticks and labels
            float lblPt = Math.Max(6.2f, F * 0.085f * 0.75f);
            StringFormat cf = new StringFormat();
            cf.Alignment = StringAlignment.Center; cf.LineAlignment = StringAlignment.Center;
            using (Pen minor = new Pen(Color.FromArgb(150, 190, 196, 208), 1f))
            using (Pen major = new Pen(Color.FromArgb(240, 236, 240, 248), 1.8f))
            using (SolidBrush lb = new SolidBrush(Color.FromArgb(220, 214, 220, 232)))
            {
                for (int i = 0; i <= 24; i++)
                {
                    bool isMajor = i % 4 == 0;
                    double a = (135 + 270.0 * i / 24) * Math.PI / 180;
                    float r1 = F * (isMajor ? 0.64f : 0.72f), r2 = F * 0.76f;
                    g.DrawLine(isMajor ? major : minor,
                        cx + (float)Math.Cos(a) * r1, cy + (float)Math.Sin(a) * r1,
                        cx + (float)Math.Cos(a) * r2, cy + (float)Math.Sin(a) * r2);
                    if (isMajor)
                    {
                        float lr = F * 0.50f;
                        g.DrawString((i / 4).ToString(), Theme.F(lblPt, FontStyle.Bold), lb,
                            new RectangleF(cx + (float)Math.Cos(a) * lr - 8, cy + (float)Math.Sin(a) * lr - 8, 16, 16), cf);
                    }
                }
            }
            using (SolidBrush ub = new SolidBrush(Color.FromArgb(150, 190, 196, 208)))
                g.DrawString("x1000", Theme.F(Math.Max(5.5f, lblPt - 1)), ub, new RectangleF(cx - 24, cy - F * 0.34f, 48, 12), cf);

            // LCD readout in the gap at the bottom of the dial
            RectangleF lcd = new RectangleF(cx - F * 0.47f, cy + F * 0.54f, F * 0.94f, F * 0.30f);
            Skin.Well(g, lcd, 3.5f);
            using (SolidBrush ub = new SolidBrush(Color.FromArgb(170, 196, 202, 214)))
                g.DrawString(Unit, Theme.F(Math.Max(5.5f, lblPt - 0.5f), FontStyle.Bold), ub,
                    new RectangleF(cx - 20, lcd.Y - 14, 40, 12), cf);
        }

        void DrawLive(Graphics g, float w, float h)
        {
            float size = Math.Min(w - 6, h - 22);
            float R = size / 2f, cx = w / 2f, cy = 4 + R;
            float F = R * 0.9f;
            RectangleF face = new RectangleF(cx - F, cy - F, 2 * F, 2 * F);
            RectangleF lcd = new RectangleF(cx - F * 0.47f, cy + F * 0.54f, F * 0.94f, F * 0.30f);
            StringFormat cf = new StringFormat();
            cf.Alignment = StringAlignment.Center; cf.LineAlignment = StringAlignment.Center;

            // lit scale band: glows up to the needle
            float bandR = F * 0.86f;
            RectangleF band = new RectangleF(cx - bandR, cy - bandR, 2 * bandR, 2 * bandR);
            const int steps = 54;
            float stepDeg = 270f / steps;
            for (int i = 0; i < steps; i++)
            {
                double f = (i + 0.5) / steps;
                bool lit = f <= pos;
                Color c = Skin.Spectrum(f);
                if (lit)
                    using (Pen glow = new Pen(Color.FromArgb(46, c), F * 0.12f))
                        g.DrawArc(glow, band, 135f + i * stepDeg, stepDeg + 0.6f);
                using (Pen pen = new Pen(lit ? c : Theme.Mix(Color.FromArgb(30, 34, 42), c, 0.2), F * 0.05f))
                    g.DrawArc(pen, band, 135f + i * stepDeg, stepDeg + 0.6f);
            }

            string digits = Big == "--" || Big.Length == 0 ? "----" : Big;
            RectangleF dbox = new RectangleF(lcd.X + 5, lcd.Y + lcd.Height * 0.21f, lcd.Width - 10, lcd.Height * 0.58f);
            Seg7.Draw(g, digits.PadLeft(4), dbox, Theme.WellText, Theme.WellDim);

            // needle
            float ang = (float)(135 + 270 * pos);
            GraphicsState st = g.Save();
            g.TranslateTransform(cx + 1.6f, cy + 2.6f);
            g.RotateTransform(ang);
            using (SolidBrush nsh = new SolidBrush(Color.FromArgb(90, 0, 0, 0)))
                g.FillPolygon(nsh, Needle(F));
            g.Restore(st);
            st = g.Save();
            g.TranslateTransform(cx, cy);
            g.RotateTransform(ang);
            PointF[] nd = Needle(F);
            using (LinearGradientBrush nb = new LinearGradientBrush(new PointF(0, -F * 0.04f), new PointF(0, F * 0.04f),
                Theme.Mix(Theme.Accent, Color.White, 0.45), Theme.Mix(Theme.Accent, Color.Black, 0.2)))
                g.FillPolygon(nb, nd);
            g.Restore(st);

            // hub
            float hr = F * 0.09f;
            RectangleF hub = new RectangleF(cx - hr, cy - hr, 2 * hr, 2 * hr);
            using (LinearGradientBrush hb = new LinearGradientBrush(hub, Color.FromArgb(250, 251, 253), Color.FromArgb(110, 116, 130), 60f))
                g.FillEllipse(hb, hub);
            using (SolidBrush hd = new SolidBrush(Color.FromArgb(70, 76, 90)))
                g.FillEllipse(hd, cx - hr * 0.35f, cy - hr * 0.35f, hr * 0.7f, hr * 0.7f);

            // glass
            st = g.Save();
            using (GraphicsPath clip = new GraphicsPath())
            {
                clip.AddEllipse(face);
                g.SetClip(clip, CombineMode.Intersect);
                RectangleF gl = new RectangleF(cx - F * 1.1f, cy - F * 1.08f, F * 2.2f, F * 1.12f);
                using (GraphicsPath gp = new GraphicsPath())
                {
                    gp.AddEllipse(gl);
                    using (LinearGradientBrush gb = new LinearGradientBrush(new RectangleF(gl.X, gl.Y - 1, gl.Width, gl.Height + 2),
                        Color.FromArgb(54, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f))
                        g.FillPath(gb, gp);
                }
            }
            g.Restore(st);

            // caption plate under the dial
            float capY = cy + R + 3;
            string cap = Caption;
            if (cap.Length > 0)
            {
                Font cfnt = Theme.F(8.5f, FontStyle.Bold);
                SizeF tw = g.MeasureString(cap, cfnt);
                Skin.Led(g, cx - tw.Width / 2f - 10, capY + 8, 3.4f, Tint, 1f);
                Skin.Engrave(g, cap, cfnt, Theme.Text, new RectangleF(0, capY, w, 16), cf);
            }
        }

        static PointF[] Needle(float F)
        {
            float L = F * 0.80f, bw = F * 0.035f, tail = F * 0.17f;
            return new PointF[] { new PointF(L, 0), new PointF(0, -bw), new PointF(-tail, -bw * 0.55f),
                                  new PointF(-tail, bw * 0.55f), new PointF(0, bw) };
        }
    }

    public class Btn : Surface
    {
        public string Title = "";
        public string Sub = "";
        public bool Selected;
        public bool Primary;            // permanently tinted call-to-action key
        public bool Led;                // small indicator lamp (used by the tab keys)
        public Color Tint = Theme.Accent;
        public bool Compact;
        public Color Backdrop = Theme.Panel;   // kept for callers; the key draws over its parent
        public bool LeftAlign;
        public string Chevron = "▾";
        bool hover, down;
        float hov, sel, prs;
        readonly List<float[]> ripples = new List<float[]>();   // x, y, age 0..1

        public Btn() { Cursor = Cursors.Hand; }

        protected override void OnMouseEnter(EventArgs e) { hover = true; base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            down = true;
            if (Enabled)
            {
                PointF p = ToLogical(e.Location);
                ripples.Add(new float[] { p.X, p.Y, 0f });
            }
            base.OnMouseDown(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; base.OnMouseUp(e); }

        bool IsSwitch { get { return LeftAlign && (Chevron == "ON" || Chevron == "OFF"); } }

        protected override bool Step(double dt)
        {
            float f = (float)dt;
            float h0 = hov, s0 = sel, p0 = prs;
            hov = Anim.Approach(hov, hover && Enabled ? 1f : 0f, f * 8f);
            sel = Anim.Approach(sel, Selected ? 1f : 0f, f * 5f);
            prs = Anim.Approach(prs, down && Enabled ? 1f : 0f, f * 20f);
            bool moving = h0 != hov || s0 != sel || p0 != prs;
            for (int i = ripples.Count - 1; i >= 0; i--)
            {
                ripples[i][2] += f / 0.5f;
                if (ripples[i][2] >= 1f) ripples.RemoveAt(i);
                moving = true;
            }
            return moving;
        }

        protected override void Draw(Graphics g, float w, float h)
        {
            RectangleF k = new RectangleF(1.5f, 1f, w - 3f, h - 4f);
            float press = IsSwitch ? prs : Math.Max(prs, Math.Min(1f, sel * 0.85f));
            float tintAmt = Primary ? 1f : (IsSwitch ? 0f : sel);
            if (!Enabled) { press = 0; tintAmt = 0; }
            Skin.Key(g, k, 7f, press, hov, Tint, tintAmt);
            float dy = press * 1.6f;

            // ripples
            if (ripples.Count > 0)
            {
                GraphicsState st = g.Save();
                using (GraphicsPath cp = Theme.Round(new RectangleF(k.X, k.Y + dy, k.Width, k.Height), 7f))
                {
                    g.SetClip(cp, CombineMode.Intersect);
                    foreach (float[] rp in ripples)
                    {
                        float t = rp[2];
                        float rad = (1f - (1f - t) * (1f - t)) * Math.Max(w, h) * 0.9f;
                        using (Pen rpen = new Pen(Color.FromArgb((int)(150 * (1 - t)), Theme.Mix(Tint, Color.White, 0.35)), 2.2f))
                            g.DrawEllipse(rpen, rp[0] - rad, rp[1] - rad, rad * 2, rad * 2);
                        using (SolidBrush rb = new SolidBrush(Color.FromArgb((int)(50 * (1 - t)), Tint)))
                            g.FillEllipse(rb, rp[0] - rad, rp[1] - rad, rad * 2, rad * 2);
                    }
                }
                g.Restore(st);
            }

            Color tc = Enabled ? Theme.Text : Color.FromArgb(138, 144, 156);
            string title = Theme.Clean(Title);

            if (IsSwitch)
            {
                StringFormat lc = new StringFormat();
                lc.LineAlignment = StringAlignment.Center; lc.Trimming = StringTrimming.EllipsisCharacter;
                lc.FormatFlags = StringFormatFlags.NoWrap;
                Skin.Engrave(g, title, Theme.F(9.5f), tc, new RectangleF(12, dy, w - 76, h - 3), lc);
                RectangleF tr = new RectangleF(w - 58, h / 2f - 11f, 44, 19);
                Skin.Well(g, tr, 9f);
                Color track = Theme.Mix(Color.FromArgb(20, 26, 22), Tint == Theme.Danger ? Theme.Danger : Theme.Lime, sel * 0.32);
                using (GraphicsPath tp = Theme.Round(RectangleF.Inflate(tr, -1.5f, -1.5f), 8f))
                using (SolidBrush tb = new SolidBrush(track)) g.FillPath(tb, tp);
                StringFormat cf2 = new StringFormat();
                cf2.Alignment = StringAlignment.Center; cf2.LineAlignment = StringAlignment.Center;
                Color lamp = Tint == Theme.Danger ? Theme.Danger : Theme.WellText;
                using (SolidBrush ob = new SolidBrush(Theme.Mix(Theme.WellMuted, lamp, sel)))
                    g.DrawString(Selected ? "ON" : "OFF", Theme.F(6.5f, FontStyle.Bold), ob,
                        new RectangleF(sel > 0.5f ? tr.X + 2 : tr.X + 20, tr.Y, 22, tr.Height), cf2);
                float kx = tr.X + 1.5f + sel * (tr.Width - 19f);
                Skin.Key(g, new RectangleF(kx, tr.Y + 1.5f, 16, tr.Height - 3), 6f, 0, hov, Color.White, 0);
            }
            else if (LeftAlign)
            {
                StringFormat lc = new StringFormat();
                lc.LineAlignment = StringAlignment.Center; lc.Trimming = StringTrimming.EllipsisCharacter;
                lc.FormatFlags = StringFormatFlags.NoWrap;
                Skin.Engrave(g, title, Theme.F(9.5f), tc, new RectangleF(12, dy, w - 50, h - 3), lc);
                RectangleF arrow = new RectangleF(w - 28, 5, 20, h - 13);
                Skin.Well(g, arrow, 3f);
                float ax = arrow.X + arrow.Width / 2f, ay = arrow.Y + arrow.Height / 2f;
                using (SolidBrush ab = new SolidBrush(Enabled ? Theme.WellText : Theme.WellMuted))
                    g.FillPolygon(ab, new PointF[] { new PointF(ax - 4, ay - 2), new PointF(ax + 4, ay - 2), new PointF(ax, ay + 3) });
            }
            else if (Compact || string.IsNullOrEmpty(Sub))
            {
                StringFormat c = new StringFormat();
                c.Alignment = StringAlignment.Center; c.LineAlignment = StringAlignment.Center;
                float x0 = Led ? 18 : 0;
                Skin.Engrave(g, title, Theme.F(9.5f, FontStyle.Bold), tc, new RectangleF(x0, dy, w - x0, h - 3), c);
                if (Led) Skin.Led(g, 16, h / 2f - 1 + dy, 3.4f, Tint, sel);
            }
            else
            {
                float top = (h - 4 - 34) / 2f + dy;
                Skin.Engrave(g, title, Theme.F(10.5f, FontStyle.Bold), tc, 14, top);
                using (SolidBrush m = new SolidBrush(Enabled ? Theme.Muted : Color.FromArgb(150, 156, 168)))
                    g.DrawString(Sub, Theme.F(8.5f), m, 14, top + 19);
                Skin.Led(g, w - 20, h / 2f - 1.5f + dy, 4.6f, Tint, sel);
            }
        }
    }

    class DarkColors : ProfessionalColorTable
    {
        static readonly Color Face = Color.FromArgb(238, 241, 246);
        static readonly Color Hot = Color.FromArgb(255, 196, 224);
        public override Color ToolStripDropDownBackground { get { return Face; } }
        public override Color MenuBorder { get { return Theme.Border; } }
        public override Color MenuItemBorder { get { return Theme.Accent; } }
        public override Color MenuItemSelected { get { return Hot; } }
        public override Color MenuItemSelectedGradientBegin { get { return Hot; } }
        public override Color MenuItemSelectedGradientEnd { get { return Hot; } }
        public override Color ImageMarginGradientBegin { get { return Face; } }
        public override Color ImageMarginGradientMiddle { get { return Face; } }
        public override Color ImageMarginGradientEnd { get { return Face; } }
        public override Color SeparatorDark { get { return Theme.Border; } }
    }

    public static class DarkMenu
    {
        public static void Style(ContextMenuStrip m)
        {
            m.Renderer = new ToolStripProfessionalRenderer(new DarkColors());
            m.BackColor = Color.FromArgb(238, 241, 246); m.ForeColor = Theme.Text; m.Font = Theme.P(9f);
            m.ShowImageMargin = false;
        }
    }

    /// <summary>Drop-down: a key that opens a styled menu of choices.</summary>
    public class Picker : Btn
    {
        public string[] Items = new string[0];
        int index;
        public event EventHandler UserChanged;

        public Picker() { LeftAlign = true; }

        public int SelectedIndex
        {
            get { return index; }
            set { index = Math.Max(0, Math.Min(Items.Length - 1, value)); Title = Items.Length > 0 ? Items[index] : ""; Invalidate(); }
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            ContextMenuStrip menu = new ContextMenuStrip();
            DarkMenu.Style(menu);
            for (int i = 0; i < Items.Length; i++)
            {
                int pick = i;
                ToolStripItem it = menu.Items.Add(Items[i], null, delegate
                {
                    SelectedIndex = pick;
                    if (UserChanged != null) UserChanged(this, EventArgs.Empty);
                });
                it.Padding = new Padding(Theme.S(6), Theme.S(5), Theme.S(6), Theme.S(5));
            }
            menu.MinimumSize = new Size(Width, 0);
            menu.Show(this, new Point(0, Height + 2));
        }
    }

    /// <summary>Seven-lamp level meter. Click a lamp to set the level; lamps light in a quick cascade.</summary>
    public class LevelBar : Surface
    {
        public int Value = 3;
        public bool Active;
        public event EventHandler Changed;
        readonly float[] lit = new float[7];
        double bootT = -1;

        public LevelBar() { Cursor = Cursors.Hand; }

        public void Boot() { bootT = 0; }

        RectangleF Seg(int i, float w, float h)
        {
            float gap = 5f;
            float sw = (w - gap * 6) / 7f;
            return new RectangleF(i * (sw + gap), 0, sw, h - 3);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            PointF p = ToLogical(e.Location);
            for (int i = 0; i < 7; i++)
            {
                if (Seg(i, Width / Theme.Scale, Height / Theme.Scale).Contains(p))
                {
                    Value = i + 1;
                    Invalidate();
                    if (Changed != null) Changed(this, EventArgs.Empty);
                    break;
                }
            }
            base.OnMouseDown(e);
        }

        float TargetFor(int i)
        {
            if (bootT >= 0) return bootT >= i * 0.07 && bootT < i * 0.07 + 0.22 ? 1f : 0f;
            return i < Value ? (Active ? 1f : 0.38f) : 0f;
        }

        protected override bool Step(double dt)
        {
            if (bootT >= 0) { bootT += dt; if (bootT > 0.07 * 7 + 0.3) bootT = -1; }
            bool moving = bootT >= 0;
            for (int i = 0; i < 7; i++)
            {
                float n = Anim.Approach(lit[i], TargetFor(i), (float)dt * (bootT >= 0 ? 9f : 6f));
                if (n != lit[i]) moving = true;
                lit[i] = n;
            }
            return moving;
        }

        protected override void Draw(Graphics g, float w, float h)
        {
            StringFormat c = new StringFormat();
            c.Alignment = StringAlignment.Center; c.LineAlignment = StringAlignment.Center;
            for (int i = 0; i < 7; i++)
            {
                RectangleF s = Seg(i, w, h);
                Skin.Well(g, s, 3.5f);
                Color col = Skin.Spectrum(i / 6.0);
                RectangleF lamp = RectangleF.Inflate(s, -2.4f, -2.4f);
                float l = lit[i];
                if (l > 0.02f)
                {
                    RectangleF halo = RectangleF.Inflate(s, 2.5f, 2.5f);
                    using (GraphicsPath hp = Theme.Round(halo, 5))
                    using (SolidBrush hb = new SolidBrush(Color.FromArgb((int)(55 * l), col)))
                        g.FillPath(hb, hp);
                }
                using (GraphicsPath lpth = Theme.Round(lamp, 2.5f))
                {
                    Color body = Theme.Mix(Theme.Mix(Color.FromArgb(18, 24, 20), col, 0.16), Theme.Mix(col, Color.White, 0.18), l);
                    using (LinearGradientBrush lb = new LinearGradientBrush(
                        new RectangleF(lamp.X, lamp.Y - 1, lamp.Width, lamp.Height + 2),
                        Theme.Mix(body, Color.White, 0.30 * l), Theme.Mix(body, Color.Black, 0.22), 90f))
                        g.FillPath(lb, lpth);
                }
                using (SolidBrush t = new SolidBrush(l > 0.5f ? Color.FromArgb(20, 26, 22) : Theme.WellMuted))
                    g.DrawString((i + 1).ToString(), Theme.F(8.5f, FontStyle.Bold), t, s, c);
            }
        }
    }

    /// <summary>Spectrum-analyser style temperature meters.</summary>
    public class TempBars : Surface
    {
        public int[] Values = new int[] { -1, -1, -1, -1, -1, -1, -1, -1 };
        public string[] Names = FanController.SensorNames();
        public int Limit = 75;
        readonly float[] disp = new float[8];

        float Frac(int v)
        {
            return Math.Max(0, Math.Min(1, (v - 20) / (float)(Limit + 10 - 20)));
        }

        protected override bool Step(double dt)
        {
            bool moving = false;
            float k = (float)(1 - Math.Exp(-dt * 9));
            for (int i = 0; i < 8; i++)
            {
                float t = Values[i] >= 0 ? Frac(Values[i]) : 0;
                float d = t - disp[i];
                if (Math.Abs(d) > 0.002f) { disp[i] += d * k; moving = true; } else disp[i] = t;
            }
            return moving;
        }

        protected override void Draw(Graphics g, float w, float h)
        {
            int shown = 0;
            for (int i = 0; i < 8; i++) if (Values[i] >= 0) shown++;
            float rowH = shown > 0 ? Math.Min(30f, h / shown) : 30f;
            float y = 0;
            StringFormat cf = new StringFormat();
            cf.Alignment = StringAlignment.Center; cf.LineAlignment = StringAlignment.Center;
            for (int i = 0; i < 8; i++)
            {
                if (Values[i] < 0) continue;
                Color col = Theme.TempColor(Values[i], Limit);
                Skin.Engrave(g, Names[i], Theme.F(9.5f, i == 0 ? FontStyle.Bold : FontStyle.Regular),
                    i == 0 ? Theme.Text : Theme.Muted, 0, y + 4);

                RectangleF track = new RectangleF(76, y + 5, Math.Max(40, w - 76 - 64), Math.Min(rowH - 6, 16));
                Skin.Well(g, track, 3f);
                float inner = track.Width - 6;
                int blocks = Math.Max(4, (int)(inner / 6.5f));
                float bw = inner / blocks;
                float litF = disp[i] * blocks;
                for (int b = 0; b < blocks; b++)
                {
                    float amt = Math.Max(0, Math.Min(1, litF - b));
                    Color bc = Skin.Spectrum((b + 0.5) / blocks);
                    Color body = Theme.Mix(Color.FromArgb(24, 32, 26), bc, 0.14 + 0.86 * amt);
                    RectangleF br = new RectangleF(track.X + 3 + b * bw + 0.6f, track.Y + 3, bw - 1.4f, track.Height - 6);
                    if (amt > 0.6f)
                        using (SolidBrush glow = new SolidBrush(Color.FromArgb((int)(40 * amt), bc)))
                            g.FillRectangle(glow, RectangleF.Inflate(br, 1.2f, 1.2f));
                    using (SolidBrush bb = new SolidBrush(body)) g.FillRectangle(bb, br);
                }

                RectangleF val = new RectangleF(w - 56, y + 4, 56, Math.Min(rowH - 4, 19));
                Skin.Well(g, val, 3f);
                using (SolidBrush t = new SolidBrush(Theme.Mix(Theme.WellText, col, col == Theme.Cool ? 0 : 0.7)))
                    g.DrawString(Values[i] + "°C", Theme.Mono(10.5f, FontStyle.Bold), t, val, cf);
                y += rowH;
            }
            if (shown == 0)
                using (SolidBrush m = new SolidBrush(Theme.Muted))
                    g.DrawString("No sensor data", Theme.F(10f), m, 0, 4);
        }
    }

    /// <summary>Phosphor oscilloscope: glowing traces, graticule, scan lines and a pulsing live dot.</summary>
    public class Graph : Surface
    {
        public List<int> Temps = new List<int>();
        public List<int> Rpms = new List<int>();
        public const int Capacity = 180;
        public int Limit = 75;
        PointF dot = PointF.Empty;
        RectangleF plotCache;

        public void Push(int temp, int rpm)
        {
            Temps.Add(temp); Rpms.Add(rpm);
            while (Temps.Count > Capacity) { Temps.RemoveAt(0); Rpms.RemoveAt(0); }
            Invalidate();
        }

        double acc;

        protected override bool Step(double dt)
        {
            if (!Anim.Ambient) return false;
            acc += dt;
            if (acc < 0.1) return false;   // the live dot pulses at 10 fps; repainting this scope is the costly part
            acc = 0;
            if (dot != PointF.Empty) InvalidateLogical(new RectangleF(dot.X - 9, dot.Y - 9, 18, 18));
            return false;
        }

        List<PointF> Points(List<int> data, double min, double max, RectangleF plot)
        {
            List<PointF> pts = new List<PointF>();
            for (int i = 0; i < data.Count; i++)
            {
                if (data[i] < 0) continue;
                float x = plot.Right - (data.Count - 1 - i) * plot.Width / (Capacity - 1);
                double v = Math.Max(min, Math.Min(max, data[i]));
                float y = plot.Bottom - (float)((v - min) / (max - min)) * plot.Height;
                pts.Add(new PointF(x, y));
            }
            return pts;
        }

        void Trace(Graphics g, List<PointF> pts, Color col)
        {
            if (pts.Count < 2) return;
            PointF[] a = pts.ToArray();
            using (Pen p = new Pen(Color.FromArgb(34, col), 7f)) { p.LineJoin = LineJoin.Round; g.DrawLines(p, a); }
            using (Pen p = new Pen(Color.FromArgb(78, col), 3.6f)) { p.LineJoin = LineJoin.Round; g.DrawLines(p, a); }
            using (Pen p = new Pen(Theme.Mix(col, Color.White, 0.35), 1.5f)) { p.LineJoin = LineJoin.Round; g.DrawLines(p, a); }
        }

        protected override void Draw(Graphics g, float w, float h)
        {
            RectangleF box = new RectangleF(0.5f, 0.5f, w - 1.5f, h - 2.5f);
            Skin.Well(g, box, 6f);
            RectangleF plot = new RectangleF(34, 10, Math.Max(40, w - 34 - 44), Math.Max(20, h - 34));
            plotCache = plot;
            Color grid = Color.FromArgb(50, 120, 200, 110);
            using (Pen gp = new Pen(grid))
            using (SolidBrush m = new SolidBrush(Theme.WellMuted))
            {
                for (int i = 0; i <= 4; i++)
                {
                    float y = plot.Top + plot.Height * i / 4f;
                    g.DrawLine(gp, plot.Left, y, plot.Right, y);
                    g.DrawString((100 - i * 20).ToString(), Theme.Mono(8f, FontStyle.Regular), m, 6, y - 7);
                    g.DrawString((6000 - i * 1500).ToString(), Theme.Mono(8f, FontStyle.Regular), m, plot.Right + 5, y - 7);
                }
                for (int i = 0; i <= 6; i++)
                {
                    float x = plot.Left + plot.Width * i / 6f;
                    g.DrawLine(gp, x, plot.Top, x, plot.Bottom);
                }
                g.DrawString("°C", Theme.Mono(8f, FontStyle.Bold), m, 6, plot.Bottom + 4);
                g.DrawString("RPM", Theme.Mono(8f, FontStyle.Bold), m, plot.Right + 5, plot.Bottom + 4);
                g.DrawString("3 min ago", Theme.Mono(8f, FontStyle.Regular), m, plot.Left, plot.Bottom + 4);
            }
            float ly = plot.Bottom - (Limit / 100f) * plot.Height;
            using (Pen lim = new Pen(Color.FromArgb(170, Theme.Danger)))
            {
                lim.DashStyle = DashStyle.Dash;
                g.DrawLine(lim, plot.Left, ly, plot.Right, ly);
            }

            GraphicsState st = g.Save();
            using (GraphicsPath cp = new GraphicsPath())
            {
                cp.AddRectangle(RectangleF.Inflate(plot, 3, 4));
                g.SetClip(cp, CombineMode.Intersect);
                Trace(g, Points(Rpms, 0, 6000, plot), Color.FromArgb(255, 176, 40));
                List<PointF> tp = Points(Temps, 0, 100, plot);
                Trace(g, tp, Theme.WellText);
                dot = tp.Count > 0 ? tp[tp.Count - 1] : PointF.Empty;
            }
            g.Restore(st);

            if (dot != PointF.Empty)
            {
                float pulse = (float)(0.5 + 0.5 * Math.Sin(Anim.Now * 5));
                using (SolidBrush hb = new SolidBrush(Color.FromArgb((int)(40 + 70 * pulse), Theme.WellText)))
                    g.FillEllipse(hb, dot.X - 6 - pulse * 2, dot.Y - 6 - pulse * 2, 12 + pulse * 4, 12 + pulse * 4);
                using (SolidBrush db = new SolidBrush(Color.White))
                    g.FillEllipse(db, dot.X - 2.2f, dot.Y - 2.2f, 4.4f, 4.4f);
            }

            // CRT scan lines
            st = g.Save();
            using (GraphicsPath cp = Theme.Round(box, 6f))
            {
                g.SetClip(cp, CombineMode.Intersect);
                using (Pen sl = new Pen(Color.FromArgb(34, 0, 0, 0), 1f))
                    for (float y = box.Top + 2; y < box.Bottom; y += 3f)
                        g.DrawLine(sl, box.Left, y, box.Right, y);
            }
            g.Restore(st);

            using (SolidBrush a = new SolidBrush(Theme.WellText))
            using (SolidBrush wb = new SolidBrush(Color.FromArgb(255, 176, 40)))
            using (SolidBrush m = new SolidBrush(Theme.WellMuted))
            {
                float lx = plot.Right - 152;
                g.FillEllipse(a, lx, plot.Bottom + 8, 7, 7);
                g.DrawString("CPU temp", Theme.F(8f), m, lx + 10, plot.Bottom + 4);
                g.FillEllipse(wb, lx + 77, plot.Bottom + 8, 7, 7);
                g.DrawString("Fan RPM", Theme.F(8f), m, lx + 87, plot.Bottom + 4);
            }
        }
    }

    public class StatusRow
    {
        public string Name = "", Detail = "";
        public int State;   // 0 neutral, 1 ok, 2 attention
        public StatusRow(string name, string detail, int state) { Name = name; Detail = detail; State = state; }
    }

    /// <summary>A short list of "lamp - name - status" rows.</summary>
    public class StatusList : Surface
    {
        public List<StatusRow> Rows = new List<StatusRow>();

        protected override bool Step(double dt)
        {
            if (!Anim.Ambient) return false;
            foreach (StatusRow r in Rows) if (r.State == 2) return true;   // attention lamps blink
            return false;
        }

        protected override void Draw(Graphics g, float w, float h)
        {
            float rowH = 24, y = 0;
            StringFormat vc = new StringFormat();
            vc.LineAlignment = StringAlignment.Center; vc.Trimming = StringTrimming.EllipsisCharacter;
            vc.FormatFlags = StringFormatFlags.NoWrap;
            foreach (StatusRow r in Rows)
            {
                Color c = r.State == 1 ? Theme.Ok : (r.State == 2 ? Theme.Warn : Color.FromArgb(120, 126, 140));
                float lit = r.State == 0 ? 0.1f : (r.State == 1 ? 1f : (float)(0.55 + 0.45 * Math.Sin(Anim.Now * 4)));
                Skin.Led(g, 7, y + rowH / 2f, 3.6f, c, lit);
                Skin.Engrave(g, r.Name, Theme.F(9.5f, FontStyle.Bold), Theme.Text, new RectangleF(20, y, 150, rowH), vc);
                using (SolidBrush m = new SolidBrush(r.State == 2 ? Theme.WarnText : Theme.Muted))
                    g.DrawString(r.Detail, Theme.F(9f), m, new RectangleF(172, y, Math.Max(20, w - 172), rowH), vc);
                y += rowH;
            }
        }
    }

    /// <summary>Status plate: a lamp and a line of LCD text.</summary>
    public class Pill : Surface
    {
        public string Label = "";
        public Color Tint = Theme.Muted;
        public bool Pulse;
        double acc;

        protected override bool Step(double dt)
        {
            if (!Pulse || !Anim.Ambient) return false;
            acc += dt;
            if (acc < 0.1) return false;
            acc = 0;
            return true;
        }

        protected override void Draw(Graphics g, float w, float h)
        {
            RectangleF r = new RectangleF(0.5f, 0.5f, w - 1.5f, h - 2.5f);
            Skin.Well(g, r, h / 2.2f);
            float lit = Pulse ? (float)(0.62 + 0.38 * Math.Sin(Anim.Now * 3.2)) : 0.35f;
            Skin.Led(g, 17, h / 2f - 1, 4.8f, Tint, lit);
            StringFormat c = new StringFormat();
            c.LineAlignment = StringAlignment.Center; c.Trimming = StringTrimming.EllipsisCharacter;
            c.FormatFlags = StringFormatFlags.NoWrap;
            using (SolidBrush t = new SolidBrush(Theme.WellText))
                g.DrawString(Label, Theme.F(9f, FontStyle.Bold), t, new RectangleF(32, 0, w - 38, h - 2), c);
        }
    }

    /// <summary>Header strip: brushed metal, the spinning chrome fan badge and the model plate.</summary>
    public class HeaderBar : Surface
    {
        const float LogoX = 40, LogoY = 33, LogoR = 24;

        protected override bool Step(double dt)
        {
            if (!Anim.Ambient) return false;
            acc += dt;
            if (acc < 0.048) return false;   // the rotor turns at 20 fps
            acc = 0;
            if (Anim.FanSpeed > 0.5 || spinning)
            {
                spinning = Anim.FanSpeed > 0.5;
                InvalidateLogical(new RectangleF(LogoX - LogoR - 4, LogoY - LogoR - 4, LogoR * 2 + 10, LogoR * 2 + 10));
            }
            return false;
        }
        bool spinning;
        double acc;
        Bitmap under, rotor, over;

        static Bitmap Layer(float size, Action<Graphics, float> draw)
        {
            int px = (int)Math.Ceiling(size * Theme.Scale);
            Bitmap b = new Bitmap(px, px);
            using (Graphics gg = Graphics.FromImage(b))
            {
                gg.SmoothingMode = SmoothingMode.AntiAlias;
                gg.ScaleTransform(px / size, px / size);
                draw(gg, size / 2f);
            }
            return b;
        }

        void BuildLayers()
        {
            float size = LogoR * 2 + 12;
            under = Layer(size, delegate(Graphics gg, float c) { AppIcon.DrawBase(gg, c, c, LogoR); });
            rotor = Layer(size, delegate(Graphics gg, float c) { AppIcon.DrawRotor(gg, c, c, LogoR, 0); });
            over = Layer(size, delegate(Graphics gg, float c) { AppIcon.DrawOver(gg, c, c, LogoR, true); });
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (under != null) { under.Dispose(); rotor.Dispose(); over.Dispose(); under = rotor = over = null; }
            base.OnHandleDestroyed(e);
        }

        void PaintChrome(Graphics g, float w, float h)
        {
            RectangleF r = new RectangleF(0, 0, w, h);
            using (GraphicsPath p = new GraphicsPath())
            {
                p.AddRectangle(r);
                Skin.Metal(g, p, r, Color.FromArgb(236, 239, 244), Color.FromArgb(184, 190, 201));
            }
            using (Pen hi = new Pen(Color.FromArgb(200, 255, 255, 255), 1f)) g.DrawLine(hi, 0, 0.5f, w, 0.5f);
            using (Pen dk = new Pen(Color.FromArgb(120, 50, 56, 70), 1f)) g.DrawLine(dk, 0, h - 1.5f, w, h - 1.5f);
            using (Pen lt = new Pen(Color.FromArgb(180, 255, 255, 255), 1f)) g.DrawLine(lt, 0, h - 0.5f, w, h - 0.5f);
            Skin.Engrave(g, "ThinkFan", Theme.F(19f, FontStyle.Bold | FontStyle.Italic), Theme.Text, 72, 8);
            Skin.Engrave(g, "FAN CONTROL UNIT   MODEL TF-2001", Theme.F(6.5f, FontStyle.Bold), Theme.Muted, 74, 41);
        }

        protected override void Draw(Graphics g, float w, float h)
        {
            DrawCached(g, w, h, "hdr", PaintChrome);
            if (under == null) BuildLayers();
            float size = LogoR * 2 + 12;
            RectangleF dst = new RectangleF(LogoX - size / 2, LogoY - size / 2, size, size);
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            g.DrawImage(under, dst);
            GraphicsState st = g.Save();
            g.TranslateTransform(LogoX, LogoY);
            g.RotateTransform(Anim.FanAngle);
            g.DrawImage(rotor, new RectangleF(-size / 2, -size / 2, size, size));
            g.Restore(st);
            g.DrawImage(over, dst);
        }
    }

    /// <summary>
    /// LCD status bar with a scrolling ticker. The chrome and the text strip are pre-rendered into bitmaps,
    /// so each frame is only a cheap integer-pixel blit (this runs all the time, so it must stay light).
    /// </summary>
    public class Ticker : Surface
    {
        public string Message = "";
        Bitmap chrome, strip;
        Size chromeSize;
        string stripText = "";
        float scrollPx;
        double acc;

        protected override bool Step(double dt)
        {
            if (!Anim.Ambient) return false;
            scrollPx += (float)(dt * 40 * Theme.Scale);
            acc += dt;
            if (acc < 0.05) return false;
            acc = 0;
            return true;
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (chrome != null) { chrome.Dispose(); chrome = null; }
            if (strip != null) { strip.Dispose(); strip = null; }
            base.OnHandleDestroyed(e);
        }

        void BuildChrome()
        {
            if (chrome != null) chrome.Dispose();
            chromeSize = new Size(Math.Max(1, Width), Math.Max(1, Height));
            chrome = new Bitmap(chromeSize.Width, chromeSize.Height);
            using (Graphics gg = Graphics.FromImage(chrome))
            {
                gg.SmoothingMode = SmoothingMode.AntiAlias;
                gg.ScaleTransform(Theme.Scale, Theme.Scale);
                float w = chromeSize.Width / Theme.Scale, h = chromeSize.Height / Theme.Scale;
                RectangleF r = new RectangleF(0, 0, w, h);
                using (GraphicsPath p = new GraphicsPath())
                {
                    p.AddRectangle(r);
                    Skin.Metal(gg, p, r, Color.FromArgb(214, 219, 227), Color.FromArgb(182, 188, 199));
                }
                using (Pen hi = new Pen(Color.FromArgb(200, 255, 255, 255), 1f)) gg.DrawLine(hi, 0, 0.5f, w, 0.5f);
                Skin.Well(gg, new RectangleF(10, 4, w - 20, h - 9), 4f);
            }
            if (strip != null) { strip.Dispose(); strip = null; stripText = ""; }
        }

        void BuildStrip(string t)
        {
            Font f = Theme.Mono(10f, FontStyle.Bold);
            float wl, hl = Height / Theme.Scale - 11;
            using (Graphics m = Graphics.FromHwnd(IntPtr.Zero))
                wl = m.MeasureString(t, f).Width + 60;
            Bitmap b = new Bitmap(Math.Max(8, (int)Math.Ceiling(wl * Theme.Scale)), Math.Max(8, (int)Math.Ceiling(hl * Theme.Scale)));
            using (Graphics gg = Graphics.FromImage(b))
            {
                gg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                gg.ScaleTransform(Theme.Scale, Theme.Scale);
                StringFormat vc = new StringFormat();
                vc.LineAlignment = StringAlignment.Center; vc.FormatFlags = StringFormatFlags.NoWrap;
                using (SolidBrush glow = new SolidBrush(Color.FromArgb(50, Theme.WellText)))
                {
                    gg.DrawString(t, f, glow, new RectangleF(-0.8f, 0, wl, hl), vc);
                    gg.DrawString(t, f, glow, new RectangleF(0.8f, 0, wl, hl), vc);
                }
                using (SolidBrush br = new SolidBrush(Theme.WellText)) gg.DrawString(t, f, br, new RectangleF(0, 0, wl, hl), vc);
            }
            if (strip != null) strip.Dispose();
            strip = b;
            stripText = t;
        }

        protected override void Draw(Graphics g, float w, float h)
        {
            if (chrome == null || chromeSize.Width != Width || chromeSize.Height != Height) BuildChrome();
            string t = Message.Length > 0 ? Message : "ThinkFan";
            if (strip == null || t != stripText) BuildStrip(t);

            g.ResetTransform();
            g.DrawImageUnscaled(chrome, 0, 0);

            float s = Theme.Scale;
            Rectangle clip = new Rectangle((int)(48 * s), (int)(5 * s), (int)((w - 66) * s), (int)((h - 11) * s));
            GraphicsState st = g.Save();
            g.SetClip(clip, CombineMode.Intersect);
            int sw = strip.Width;
            scrollPx %= sw;
            int x = clip.X - (int)scrollPx;
            for (; x < clip.Right; x += sw) g.DrawImageUnscaled(strip, x, clip.Y);
            g.Restore(st);

            g.ScaleTransform(s, s);
            Skin.Led(g, 24, h / 2f - 0.5f, 3.2f, Theme.Lime, (float)(0.6 + 0.4 * Math.Sin(Anim.Now * 4)));
        }
    }
}

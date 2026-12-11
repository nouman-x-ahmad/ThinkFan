using System;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace ThinkFan
{
    public class MainForm : Form
    {
        static readonly Font CapFont = new Font(Theme.Face, 7.5f, FontStyle.Bold, GraphicsUnit.Point);
        static readonly Font StrongFont = new Font(Theme.Face, 10f, FontStyle.Bold, GraphicsUnit.Point);

        Settings cfg;
        IEc ec;
        FanController ctl;
        System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        int errorStreak;
        const int MaxErrorStreak = 10;      // consecutive failed ticks before the link is considered lost
        const int MaxReconnectTries = 10;
        bool reconnecting;
        int reconnectTries, reconnectWait;
        FanMode resumeMode;
        int resumeLevel;
        bool offWarned;
        bool busy;
        Snapshot last;
        bool forceSim, noElevate;

        Panel[] pages = new Panel[3];
        Btn[] tabs = new Btn[3];
        HeaderBar header;
        Ticker ticker;
        Pill pill;
        Card cardFan, cardTemps, cardHist, cardMode, cardDrv, cardLog, cardSafe, cardAbout;
        Gauge gauge;
        Label lblAlert, lblFoot, lblNote, lblSafeNote, lblAbout;
        TempBars tempBars;
        Graph graph;
        Btn btnAuto, btnSmart, btnManual, btnFull, btnOff;
        LevelBar levels;

        StatusList statusList;
        Btn btnSetup, btnRescan, btnLicenses;
        Picker cbProfile;
        TextBox tbPath, tbService, tbDevice, tbRead, tbWrite, tbSize, log;
        Label capDetect, capManual, capProfile, capPath, capService, capDevice, capRead, capWrite, capSize, capMachine, capLimit, capOff;
        Btn btnBrowse, btnInstall, btnTest, btnRemove, btnSim;
        NumericUpDown nudLimit, nudOff;
        Btn chkRemove, chkNonTp, chkCalm;
        Label lblMachine, lblAdmin;
        NotifyIcon tray;

        const int HeaderH = 64;
        const int FooterH = 28;
        const int Pad = 14;

        public MainForm(bool forceSimulation, bool noElevate)
        {
            forceSim = forceSimulation;
            this.noElevate = noElevate;
            cfg = Settings.Load();
            if (forceSim) cfg.Backend = Profiles.All[Profiles.IndexOf(DriverKind.Simulation)].Name;
            MachineInfo.Load();

            Text = "ThinkFan";
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.P(9f);
            AutoScaleMode = AutoScaleMode.None;

            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            ClientSize = new Size(Math.Min(Theme.S(980), wa.Width - Theme.S(30)),
                                  Math.Min(Theme.S(600), wa.Height - Theme.S(60)));
            MinimumSize = SizeFromClientSize(new Size(Theme.S(900), Theme.S(540)));

            Anim.Init();
            Anim.Ambient = !cfg.Calm;
            DoubleBuffered = true;
            Icon ico = AppIcon.Create();
            Icon = ico;
            BuildHeader();
            BuildControlPage();
            BuildDriverPage();
            BuildSettingsPage();
            ticker = new Ticker();
            Controls.Add(ticker);
            BuildTray(ico);
            LoadFields();
            ShowPage(0);
            DoLayout();

            timer.Interval = 1000;
            timer.Tick += delegate { if (ctl == null && reconnecting) ReconnectStep(); else Tick(); };
            Microsoft.Win32.SystemEvents.PowerModeChanged += OnPowerModeChanged;
            Resize += delegate
            {
                if (WindowState == FormWindowState.Minimized) { Anim.Active = false; Hide(); tray.Visible = true; }
                else { Anim.Active = true; DoLayout(); }
            };
            FormClosing += OnClosing;
            // ambient animation only while the window is in front (and Calm mode is off)
            Activated += delegate { Anim.Ambient = !cfg.Calm; };
            Deactivate += delegate { Anim.Ambient = false; };
            Shown += delegate
            {
                // power-on self test, like a real instrument cluster
                gauge.Boot(); levels.Boot();
                Startup();
            };
        }

        // ---------- construction ----------

        // Logical-pixel placement.
        static void At(Control c, double x, double y, double w, double h)
        {
            c.SetBounds(Theme.S(x), Theme.S(y), Theme.S(w), Theme.S(h));
        }

        Label Lbl(Control parent, string text, Font f, Color c)
        {
            Label l = new Label();
            l.UseMnemonic = false;
            l.Text = Theme.Clean(text); l.Font = f; l.ForeColor = c; l.BackColor = Color.Transparent;
            parent.Controls.Add(l);
            return l;
        }

        Label Cap(Control parent, string text) { return Lbl(parent, text, CapFont, Theme.Muted); }

        TextBox Box(Control parent)
        {
            TextBox t = new TextBox();
            t.BackColor = Theme.Well; t.ForeColor = Theme.WellText;
            t.BorderStyle = BorderStyle.Fixed3D; t.Font = new Font("Consolas", 9f, FontStyle.Regular, GraphicsUnit.Point);
            parent.Controls.Add(t);
            return t;
        }

        Btn Button(Control parent, string title, EventHandler click)
        {
            Btn b = new Btn();
            b.Title = title; b.Compact = true; b.Backdrop = parent.BackColor;
            b.Click += click;
            parent.Controls.Add(b);
            return b;
        }

        Btn ModeButton(Control parent, string title, string sub, Color tint, EventHandler click)
        {
            Btn b = new Btn();
            b.Title = title; b.Sub = sub; b.Tint = tint; b.Backdrop = parent.BackColor;
            b.Click += click;
            parent.Controls.Add(b);
            return b;
        }

        Card MakeCard(Control parent, string title)
        {
            Card c = new Card();
            c.Title = title;
            parent.Controls.Add(c);
            return c;
        }

        void BuildHeader()
        {
            header = new HeaderBar();
            Controls.Add(header);
            string[] names = { "Control", "Driver", "Settings" };
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                tabs[i] = Button(header, names[i], delegate { ShowPage(idx); });
                tabs[i].Led = true;
                pages[i] = new MetalPanel();
                Controls.Add(pages[i]);
            }
            pill = new Pill();
            header.Controls.Add(pill);
        }

        void BuildControlPage()
        {
            Control page = pages[0];
            cardFan = MakeCard(page, "Fan");
            gauge = new Gauge(); cardFan.Controls.Add(gauge);
            lblAlert = Lbl(cardFan, "", Theme.P(8.5f), Theme.WarnText);

            cardTemps = MakeCard(page, "Temperatures");
            tempBars = new TempBars(); cardTemps.Controls.Add(tempBars);

            cardHist = MakeCard(page, "History");
            graph = new Graph(); cardHist.Controls.Add(graph);

            cardMode = MakeCard(page, "Fan mode");
            btnAuto = ModeButton(cardMode, "Auto", "Lenovo firmware decides", Theme.Accent, delegate { ApplyMode(FanMode.Auto); });
            btnSmart = ModeButton(cardMode, "Smart curve", "Off when cool, ramps with heat", Theme.Accent, delegate { ApplyMode(FanMode.Smart); });
            btnManual = ModeButton(cardMode, "Manual level", "Hold a fixed speed 1 - 7", Theme.Accent, delegate { ApplyMode(FanMode.Manual); });
            levels = new LevelBar();
            levels.Changed += delegate
            {
                if (ctl == null) return;
                ctl.SetManualLevel(levels.Value);
                cfg.ManualLevel = levels.Value;
                if (ctl.Mode != FanMode.Manual) ApplyMode(FanMode.Manual);
            };
            cardMode.Controls.Add(levels);
            btnFull = ModeButton(cardMode, "Full speed", "Maximum cooling", Theme.Warn, delegate { ApplyMode(FanMode.Full); });
            btnOff = ModeButton(cardMode, "Fan off", "Silent. Auto-releases when warm", Theme.Danger, delegate { ApplyMode(FanMode.Off); });
            lblFoot = Lbl(cardMode, "", Theme.P(8.5f), Theme.Muted);
        }

        void BuildDriverPage()
        {
            Control page = pages[1];
            cardDrv = MakeCard(page, "Driver setup");
            capDetect = Cap(cardDrv, "DETECTED ON THIS PC");
            btnRescan = Button(cardDrv, "Rescan", delegate { RefreshDetection(null); });
            statusList = new StatusList();
            cardDrv.Controls.Add(statusList);
            btnSetup = Button(cardDrv, "Auto-setup  (detect, install if needed, connect)", delegate { AutoSetup(); });
            btnSetup.Tint = Theme.Accent; btnSetup.Primary = true;

            capManual = Cap(cardDrv, "MANUAL / ADVANCED");
            capProfile = Cap(cardDrv, "DRIVER PROFILE");
            cbProfile = new Picker();
            cbProfile.Backdrop = Theme.Panel;
            string[] names = new string[Profiles.All.Length];
            for (int i = 0; i < names.Length; i++) names[i] = Profiles.All[i].Name;
            cbProfile.Items = names;
            cbProfile.UserChanged += delegate { ApplyProfile(true); };
            cardDrv.Controls.Add(cbProfile);

            capPath = Cap(cardDrv, "DRIVER FILE (.SYS)");
            tbPath = Box(cardDrv);
            btnBrowse = Button(cardDrv, "Browse...", delegate { Browse(); });
            capService = Cap(cardDrv, "SERVICE NAME"); tbService = Box(cardDrv);
            capDevice = Cap(cardDrv, "DEVICE PATH"); tbDevice = Box(cardDrv);
            capRead = Cap(cardDrv, "READ IOCTL"); tbRead = Box(cardDrv);
            capWrite = Cap(cardDrv, "WRITE IOCTL"); tbWrite = Box(cardDrv);
            capSize = Cap(cardDrv, "WRITE BYTES"); tbSize = Box(cardDrv);

            btnInstall = Button(cardDrv, "Install && connect", delegate { InstallAndConnect(); });
            btnTest = Button(cardDrv, "Self-test", delegate { SelfTest(); });
            btnRemove = Button(cardDrv, "Remove driver", delegate { RemoveDriver(); });
            btnSim = Button(cardDrv, "Use simulation", delegate { UseSimulation(); });

            cardLog = MakeCard(page, "Activity");
            log = new TextBox();
            log.Multiline = true; log.ReadOnly = true; log.ScrollBars = ScrollBars.Vertical;
            log.BackColor = Theme.Well; log.ForeColor = Theme.WellText; log.BorderStyle = BorderStyle.Fixed3D;
            log.Font = new Font("Consolas", 9f, FontStyle.Regular, GraphicsUnit.Point);
            cardLog.Controls.Add(log);
            lblNote = Lbl(cardLog, "PawnIO is a signed, open-source driver whose EC module only allows I/O ports 0x62 and 0x66, " +
                "so it can reach the embedded controller and nothing else. Its installer is built into ThinkFan. " +
                "To use a different driver, pick a profile or file, then Install && connect; the old service is re-pointed automatically.",
                Theme.P(8.5f), Theme.Muted);
        }

        void BuildSettingsPage()
        {
            Control page = pages[2];
            cardSafe = MakeCard(page, "Safety && machine");
            capMachine = Cap(cardSafe, "THIS MACHINE");
            lblMachine = Lbl(cardSafe, "", StrongFont, Theme.Text);
            lblAdmin = Lbl(cardSafe, "", Theme.P(8.5f), Theme.Muted);
            capLimit = Cap(cardSafe, "RETURN TO AUTO AT (°C)");
            nudLimit = Nud(cardSafe, 55, 95);
            capOff = Cap(cardSafe, "ALLOW FAN OFF BELOW (°C)");
            nudOff = Nud(cardSafe, 30, 65);
            nudLimit.ValueChanged += delegate { cfg.LimitC = (int)nudLimit.Value; graph.Limit = cfg.LimitC; tempBars.Limit = cfg.LimitC; if (!forceSim) cfg.Save(); };
            nudOff.ValueChanged += delegate { cfg.OffMaxC = (int)nudOff.Value; if (!forceSim) cfg.Save(); };

            chkRemove = Toggle(cardSafe, "Remove WinRing0-style driver on exit", on => { cfg.RemoveOnExit = on; if (!forceSim) cfg.Save(); });
            chkNonTp = Toggle(cardSafe, "Allow writes on non-ThinkPad", on => { cfg.AllowNonThinkPad = on; if (!forceSim) cfg.Save(); });
            chkNonTp.Tint = Theme.Danger;
            chkCalm = Toggle(cardSafe, "Calm mode (no idle animation)", on => { cfg.Calm = on; Anim.Ambient = !on && Form.ActiveForm == this; if (!forceSim) cfg.Save(); });

            lblSafeNote = Lbl(cardSafe, "Fan control is always handed back to the firmware when you close the app, and the " +
                "firmware's own emergency shutdown stays active. If the CPU sensor cannot be read, or temperature " +
                "reaches the limit above, ThinkFan switches to Auto immediately.",
                Theme.P(8.5f), Theme.Muted);

            cardAbout = MakeCard(page, "About");
            lblAbout = Lbl(cardAbout, "ThinkFan controls the fan on Lenovo ThinkPads through the embedded controller " +
                "(register 0x2F for mode and level, 0x78-0x7F for temperatures, 0x84/0x85 for fan speed), the same interface " +
                "used by Linux thinkpad_acpi and TPFanControl.\r\n\r\n" +
                "Bundled: PawnIO driver installer and its LpcACPIEC module (GPL-2.0 with exception / LGPL-2.1), unmodified, " +
                "verified by SHA-256 before use.",
                Theme.P(9f), Theme.Muted);
            btnLicenses = Button(cardAbout, "View third-party licenses", delegate { ShowLicenses(); });
        }

        NumericUpDown Nud(Control parent, int min, int max)
        {
            NumericUpDown n = new NumericUpDown();
            n.Minimum = min; n.Maximum = max; n.Font = new Font("Consolas", 9f, FontStyle.Regular, GraphicsUnit.Point);
            n.BackColor = Theme.Well; n.ForeColor = Theme.WellText; n.BorderStyle = BorderStyle.Fixed3D;
            parent.Controls.Add(n);
            return n;
        }

        /// <summary>Dark on/off switch built from a button; Selected = on.</summary>
        Btn Toggle(Control parent, string text, Action<bool> changed)
        {
            Btn b = new Btn();
            b.Title = text; b.LeftAlign = true; b.Backdrop = parent.BackColor;
            b.Click += delegate
            {
                b.Selected = !b.Selected;
                b.Chevron = b.Selected ? "ON" : "OFF";
                b.Invalidate();
                changed(b.Selected);
            };
            b.Chevron = "OFF";
            parent.Controls.Add(b);
            return b;
        }

        static void SetToggle(Btn b, bool on)
        {
            b.Selected = on; b.Chevron = on ? "ON" : "OFF"; b.Invalidate();
        }

        void BuildTray(Icon ico)
        {
            tray = new NotifyIcon();
            tray.Icon = new Icon(ico, SystemInformation.SmallIconSize); tray.Text = "ThinkFan";
            tray.DoubleClick += delegate { Show(); WindowState = FormWindowState.Normal; Activate(); };
            ContextMenuStrip m = new ContextMenuStrip();
            m.Items.Add("Open", null, delegate { Show(); WindowState = FormWindowState.Normal; Activate(); });
            m.Items.Add("Fan: Auto", null, delegate { ApplyMode(FanMode.Auto); });
            m.Items.Add("Exit", null, delegate { Close(); });
            DarkMenu.Style(m);
            tray.ContextMenuStrip = m;
        }

        // ---------- layout ----------

        void DoLayout()
        {
            double W = ClientSize.Width / (double)Theme.Scale;
            double H = ClientSize.Height / (double)Theme.Scale;
            if (W < 100 || H < 100) return;
            SuspendLayout();

            At(header, 0, 0, W, HeaderH);
            for (int i = 0; i < 3; i++) At(tabs[i], 262 + i * 106, 16, 100, 34);
            double pillW = Math.Min(290, Math.Max(150, W - 262 - 3 * 106 - 24));
            At(pill, W - 18 - pillW, 17, pillW, 32);

            double ph = H - HeaderH - FooterH;
            for (int i = 0; i < 3; i++) pages[i].SetBounds(0, Theme.S(HeaderH), ClientSize.Width, Theme.S(ph));
            At(ticker, 0, H - FooterH, W, FooterH);

            LayoutControlPage(W, ph);
            LayoutDriverPage(W, ph);
            LayoutSettingsPage(W, ph);
            ResumeLayout(true);
        }

        void LayoutControlPage(double W, double ph)
        {
            double modeW = 250, gap = 14;
            double leftW = W - Pad * 2 - gap - modeW;
            double topH = Math.Round((ph - Pad * 2 - gap) * 0.60);
            double fanW = Math.Min(260, Math.Max(220, leftW * 0.42));
            double tempW = leftW - fanW - gap;
            double histH = ph - Pad * 2 - topH - gap;

            At(cardFan, Pad, Pad, fanW, topH);
            At(gauge, 8, 24, fanW - 16, topH - 24 - 44);
            At(lblAlert, 14, topH - 44, fanW - 28, 40);

            At(cardTemps, Pad + fanW + gap, Pad, tempW, topH);
            At(tempBars, 14, 34, tempW - 28, topH - 44);

            At(cardHist, Pad, Pad + topH + gap, leftW, histH);
            At(graph, 10, 26, leftW - 20, histH - 34);

            At(cardMode, W - Pad - modeW, Pad, modeW, ph - Pad * 2);
            double bw = modeW - 28;
            At(btnAuto, 14, 34, bw, 50);
            At(btnSmart, 14, 90, bw, 50);
            At(btnManual, 14, 146, bw, 50);
            At(levels, 14, 202, bw, 26);
            At(btnFull, 14, 238, bw, 50);
            At(btnOff, 14, 294, bw, 50);
            At(lblFoot, 14, 352, bw, Math.Max(20, ph - Pad * 2 - 352 - 8));
        }

        void LayoutDriverPage(double W, double ph)
        {
            double gap = 14;
            double logW = Math.Max(250, Math.Round((W - Pad * 2 - gap) * 0.36));
            double drvW = W - Pad * 2 - gap - logW;
            double ch = ph - Pad * 2;

            At(cardDrv, Pad, Pad, drvW, ch);
            double fw = drvW - 32;
            At(capDetect, 16, 34, 200, 16);
            At(btnRescan, 16 + fw - 70, 30, 70, 22);
            At(statusList, 16, 52, fw, 72);
            At(btnSetup, 16, 128, fw, 34);

            At(capManual, 16, 170, fw, 16);
            At(capProfile, 16, 185, fw, 16);
            At(cbProfile, 16, 200, fw, 26);
            At(capPath, 16, 232, fw, 16);
            At(tbPath, 16, 248, fw - 100, 24);
            At(btnBrowse, 16 + fw - 90, 245, 90, 30);
            double half = (fw - 12) / 2;
            At(capService, 16, 278, half, 16);
            At(tbService, 16, 294, half, 24);
            At(capDevice, 28 + half, 278, half, 16);
            At(tbDevice, 28 + half, 294, half, 24);
            double third = (fw - 24) / 3;
            At(capRead, 16, 324, third, 16);
            At(tbRead, 16, 340, third, 24);
            At(capWrite, 28 + third, 324, third, 16);
            At(tbWrite, 28 + third, 340, third, 24);
            At(capSize, 40 + 2 * third, 324, third, 16);
            At(tbSize, 40 + 2 * third, 340, third, 24);
            double by = 372, bh = 30, bw4 = (fw - 24) / 4;
            At(btnInstall, 16, by, bw4 + 14, bh);
            At(btnTest, 16 + bw4 + 22, by, bw4 - 26, bh);
            At(btnRemove, 16 + 2 * bw4 + 8, by, bw4 + 4, bh);
            At(btnSim, 16 + 3 * bw4 + 20, by, bw4 - 4, bh);

            At(cardLog, Pad + drvW + gap, Pad, logW, ch);
            double noteH = 118;
            At(log, 12, 28, logW - 24, Math.Max(40, ch - 28 - noteH - 22));
            At(lblNote, 14, ch - noteH - 10, logW - 28, noteH);
        }

        void LayoutSettingsPage(double W, double ph)
        {
            double gap = 14;
            double aboutW = Math.Max(280, Math.Round((W - Pad * 2 - gap) * 0.42));
            double safeW = W - Pad * 2 - gap - aboutW;
            double ch = ph - Pad * 2;

            At(cardSafe, Pad, Pad, safeW, ch);
            double sw = safeW - 32;
            At(capMachine, 16, 34, sw, 16);
            At(lblMachine, 16, 52, sw, 28);
            At(lblAdmin, 16, 82, sw, 34);
            At(capLimit, 16, 118, sw, 16);
            At(nudLimit, 16, 136, 90, 24);
            At(capOff, 16, 168, sw, 16);
            At(nudOff, 16, 186, 90, 24);
            At(chkRemove, 16, 220, sw, 32);
            At(chkNonTp, 16, 256, sw, 32);
            At(chkCalm, 16, 292, sw, 32);
            At(lblSafeNote, 16, 332, sw, Math.Max(40, ch - 332 - 10));

            At(cardAbout, Pad + safeW + gap, Pad, aboutW, ch);
            At(lblAbout, 16, 34, aboutW - 32, Math.Max(40, ch - 34 - 62));
            At(btnLicenses, 16, ch - 50, aboutW - 32, 34);
        }

        // ---------- pages / fields ----------

        void ShowPage(int index)
        {
            for (int i = 0; i < 3; i++)
            {
                pages[i].Visible = i == index;
                tabs[i].Selected = i == index;
                tabs[i].Invalidate();
            }
        }

        void LoadFields()
        {
            int idx = 0;
            for (int i = 0; i < Profiles.All.Length; i++) if (Profiles.All[i].Name == cfg.Backend) idx = i;
            cbProfile.SelectedIndex = idx;
            tbPath.Text = cfg.DriverPath; tbService.Text = cfg.Service; tbDevice.Text = cfg.Device;
            tbRead.Text = cfg.ReadCode.ToString("X8"); tbWrite.Text = cfg.WriteCode.ToString("X8");
            tbSize.Text = cfg.WriteSize.ToString();
            ApplyProfile(false);
            nudLimit.Value = cfg.LimitC; nudOff.Value = cfg.OffMaxC;
            SetToggle(chkRemove, cfg.RemoveOnExit); SetToggle(chkNonTp, cfg.AllowNonThinkPad); SetToggle(chkCalm, cfg.Calm);
            levels.Value = cfg.ManualLevel;
            graph.Limit = cfg.LimitC; tempBars.Limit = cfg.LimitC;
            lblMachine.Text = (MachineInfo.Vendor + " " + MachineInfo.Model).Trim();
            if (lblMachine.Text.Length == 0) lblMachine.Text = "Unknown machine";
            lblAdmin.Text = (MachineInfo.IsThinkPad ? "ThinkPad detected. " : "Not recognised as a ThinkPad. ") +
                (MachineInfo.IsAdmin() ? "Running as administrator." : "Not running as administrator.");
            lblAdmin.ForeColor = MachineInfo.IsThinkPad ? Theme.Muted : Theme.WarnText;
        }

        /// <summary>Apply the selected profile; fillDefaults copies its service/device/IOCTLs into the fields.</summary>
        void ApplyProfile(bool fillDefaults)
        {
            DriverProfile p = Profiles.All[Math.Max(0, cbProfile.SelectedIndex)];
            cfg.Backend = p.Name;
            bool manual = p.Kind == DriverKind.Ols;
            foreach (Control c in new Control[] { tbPath, tbService, tbDevice, tbRead, tbWrite, tbSize, btnBrowse })
                c.Enabled = manual;
            if (manual && fillDefaults)
            {
                tbService.Text = p.Service; tbDevice.Text = p.Device;
                tbRead.Text = p.ReadCode.ToString("X8"); tbWrite.Text = p.WriteCode.ToString("X8");
                tbSize.Text = p.WriteSize.ToString();
            }
        }

        static uint ParseHex(string s, uint fallback)
        {
            s = s.Trim();
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s.Substring(2);
            uint r; return uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r) ? r : fallback;
        }

        void ReadFields()
        {
            cfg.Backend = Profiles.All[Math.Max(0, cbProfile.SelectedIndex)].Name;
            cfg.DriverPath = tbPath.Text.Trim(); cfg.Service = tbService.Text.Trim(); cfg.Device = tbDevice.Text.Trim();
            cfg.ReadCode = ParseHex(tbRead.Text, cfg.ReadCode); cfg.WriteCode = ParseHex(tbWrite.Text, cfg.WriteCode);
            int sz; cfg.WriteSize = int.TryParse(tbSize.Text, out sz) ? Math.Max(5, sz) : cfg.WriteSize;
            if (!forceSim) cfg.Save();
        }

        static readonly string LogFile = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ThinkFan", "thinkfan.log");

        void Log(string text)
        {
            log.AppendText("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + text.Replace("\r\n", "\r\n           ") + "\r\n");
            if (forceSim) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogFile));
                FileInfo fi = new FileInfo(LogFile);
                if (fi.Exists && fi.Length > 512 * 1024) File.Copy(LogFile, LogFile + ".old", true);
                if (fi.Exists && fi.Length > 512 * 1024) File.Delete(LogFile);
                File.AppendAllText(LogFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " +
                    text.Replace("\r\n", " | ") + "\r\n");
            }
            catch (Exception) { }   // logging must never break the app
        }

        // Thread helpers for the background setup work.
        void UiLog(string text) { BeginInvoke((Action)delegate { Log(text); }); }
        T Ui<T>(Func<T> f) { return (T)Invoke((Delegate)f); }

        void SetBusy(bool on, string text)
        {
            busy = on;
            foreach (Btn b in new Btn[] { btnSetup, btnInstall, btnTest, btnRemove, btnSim, btnRescan }) { b.Enabled = !on; b.Invalidate(); }
            if (on) SetPill(text, Theme.Accent);
        }

        void ShowLicenses()
        {
            try
            {
                string dir = Path.Combine(Path.GetTempPath(), "ThinkFan-notices");
                Directory.CreateDirectory(dir);
                string f = Path.Combine(dir, "NOTICE.txt");
                File.WriteAllText(f, Assets.Notice());
                Process.Start("notepad.exe", "\"" + f + "\"");
            }
            catch (Exception ex) { Log("Could not open notices: " + ex.Message); }
        }

        // ---------- detection and setup ----------

        void RefreshDetection(Action after)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                Detection d = null;
                try { d = DriverDetector.Detect(cfg); } catch (Exception) { }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        if (d != null) ShowDetection(d);
                        if (after != null) after();
                    });
                }
                catch (Exception) { }   // form closed while scanning
            });
        }

        static string ShortPath(string p)
        {
            return p.Length <= 46 ? p : p.Substring(0, 18) + "..." + p.Substring(p.Length - 24);
        }

        void ShowDetection(Detection d)
        {
            statusList.Rows.Clear();
            if (d.Pawn == PawnState.Running)
                statusList.Rows.Add(new StatusRow("PawnIO", "Running" + (d.PawnVersion.Length > 0 ? " (v" + d.PawnVersion + ")" : "") + " - ready", 1));
            else if (d.Pawn == PawnState.Stopped)
                statusList.Rows.Add(new StatusRow("PawnIO", "Installed, not running - Auto-setup will start it", 2));
            else
                statusList.Rows.Add(new StatusRow("PawnIO", "Not installed - built-in installer will be used", 2));

            if (d.OlsLoaded)
                statusList.Rows.Add(new StatusRow("WinRing0-style", "Driver service is running", 1));
            else if (d.OlsFiles.Count > 0)
                statusList.Rows.Add(new StatusRow("WinRing0-style", "Found " + ShortPath(d.OlsFiles[0]), 0));
            else
                statusList.Rows.Add(new StatusRow("WinRing0-style", "None found", 0));

            statusList.Rows.Add(new StatusRow("Bundled", "PawnIO installer + EC module, hash-verified", 1));
            statusList.Invalidate();
        }

        /// <summary>One-click path: detect, install PawnIO from the embedded installer if needed, then connect.</summary>
        void AutoSetup()
        {
            if (busy) return;
            ReadFields();
            if (Profiles.Find(cfg.Backend).Simulation) { Connect(false); return; }
            if (!MachineInfo.IsAdmin())
            {
                if (noElevate) { Log("Administrator rights are required for hardware access."); return; }
                RestartElevated();
                return;
            }
            SetBusy(true, "Detecting drivers...");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string failure = null;
                bool usePawn = true;
                try { failure = RunSetup(out usePawn); }
                catch (Exception ex) { failure = "Setup failed: " + ex.Message; }
                try
                {
                    BeginInvoke((Action)delegate
                    {
                        SetBusy(false, null);
                        RefreshDetection(null);
                        if (failure != null)
                        {
                            Log(failure);
                            SetPill("Driver not ready", Theme.Warn);
                            Render(null);
                            ShowPage(1);
                            return;
                        }
                        cbProfile.SelectedIndex = usePawn ? Profiles.IndexOf(DriverKind.Pawn) : 1;
                        ApplyProfile(!usePawn);
                        Connect(true);
                    });
                }
                catch (Exception) { }
            });
        }

        /// <summary>Runs on a worker thread. Returns null when a driver is ready, else a failure message.</summary>
        string RunSetup(out bool usePawn)
        {
            usePawn = true;
            Detection d = DriverDetector.Detect(cfg);
            UiLog("Detected: PawnIO " + d.Pawn + (d.PawnVersion.Length > 0 ? " v" + d.PawnVersion : "") +
                "; WinRing0-style service " + (d.OlsService.Length > 0 ? d.OlsService : "absent") + ", " + d.OlsFiles.Count + " file(s) found.");

            if (d.Pawn == PawnState.Running) return null;
            if (d.Pawn == PawnState.Stopped)
            {
                UiLog(DriverManager.Start("PawnIO"));
                if (DriverDetector.Detect(cfg).Pawn == PawnState.Running) return null;
            }
            if (d.Pawn == PawnState.NotInstalled)
            {
                bool yes = Ui<bool>(delegate
                {
                    return MessageBox.Show(this,
                        "ThinkFan needs a driver to reach the fan controller.\r\n\r\n" +
                        "Install PawnIO now? It is a signed, open-source driver whose module only allows the " +
                        "embedded-controller ports (0x62 and 0x66). The installer is built into ThinkFan and verified before it runs.",
                        "Install driver", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
                });
                if (!yes) return "Setup cancelled. Pick a driver manually, or use Simulation.";
                UiLog("Installing PawnIO...");
                UiLog(PawnInstaller.Install(cfg));
                d = DriverDetector.Detect(cfg);
                if (d.Pawn == PawnState.Stopped) UiLog(DriverManager.Start("PawnIO"));
                if (DriverDetector.Detect(cfg).Pawn == PawnState.Running) return null;
                return "PawnIO did not start after installation. Windows security features or antivirus may have blocked it; " +
                       "restart the PC and run Auto-setup again, or pick another driver below.";
            }
            if (d.OlsLoaded) { usePawn = false; return null; }
            return "No usable driver could be started. Pick a driver manually below.";
        }

        // ---------- connection ----------

        void Startup()
        {
            RefreshDetection(null);
            DriverProfile p = Profiles.Find(cfg.Backend);
            if (p.Simulation) { Connect(false); return; }
            if (!MachineInfo.IsAdmin())
            {
                if (!noElevate && RestartElevated()) return;
                Log("Not running as administrator. Hardware access needs it - click Auto-setup to restart elevated.");
                SetPill("Needs administrator", Theme.Warn);
                Render(null);
                ShowPage(1);
                return;
            }
            AutoSetup();
        }

        void SetPill(string text, Color c)
        {
            pill.Label = text; pill.Tint = c; pill.Pulse = c == Theme.Ok || c == Theme.Accent; pill.Invalidate();
        }

        /// <param name="handBack">Write Auto to the EC first. Skipped for a dead link: the EC falls back to Auto by itself.</param>
        void Disconnect(bool handBack = true)
        {
            timer.Stop();
            if (ctl != null && handBack) ctl.Shutdown();
            if (ec != null) { try { ec.Dispose(); } catch (Exception) { } }
            ctl = null; ec = null; last = null;
        }

        /// <summary>Drop the link and keep trying to re-establish it, restoring the fan mode afterwards.</summary>
        void StartReconnect()
        {
            if (ctl != null) { resumeMode = ctl.Mode; resumeLevel = ctl.ManualLevel; }
            Disconnect(false);
            reconnecting = true;
            reconnectTries = 0;
            reconnectWait = 2;
            SetPill("Reconnecting...", Theme.Warn);
            Render(null);
            timer.Start();
        }

        void ReconnectStep()
        {
            if (--reconnectWait > 0) return;
            reconnectTries++;
            string err;
            try { err = TryConnect(false); }
            catch (Exception ex) { err = ex.Message; }
            if (err == null)
            {
                reconnecting = false;
                errorStreak = 0;
                SetPill("Connected  ·  " + (MachineInfo.Model.Length > 0 ? MachineInfo.Model : ec.Name), Theme.Ok);
                Log("Reconnected after " + reconnectTries + " attempt(s).");
                if (resumeMode != FanMode.Auto)
                {
                    ctl.SetManualLevel(resumeLevel);
                    ctl.SetMode(resumeMode);
                }
                Tick();
                return;
            }
            Log("Reconnect attempt " + reconnectTries + " failed: " + err);
            if (reconnectTries >= MaxReconnectTries)
            {
                reconnecting = false;
                timer.Stop();
                SetPill("Connection lost", Theme.Danger);
                Log("Giving up. Use Auto-setup or Install && connect to try again.");
                return;
            }
            reconnectWait = Math.Min(30, 2 * reconnectTries);
        }

        void OnPowerModeChanged(object sender, Microsoft.Win32.PowerModeChangedEventArgs e)
        {
            if (e.Mode != Microsoft.Win32.PowerModes.Resume || !IsHandleCreated) return;
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    // The driver handle and EC state are not trustworthy after sleep.
                    if (reconnecting || (ec != null && !ec.IsSimulation)) { Log("Resumed from sleep - reconnecting."); StartReconnect(); }
                });
            }
            catch (InvalidOperationException) { }
        }

        void Connect(bool install)
        {
            ReadFields();
            reconnecting = false;
            Disconnect();
            string err = null;
            try { err = TryConnect(install); }
            catch (Exception ex) { err = ex.Message; }
            if (err == "NEEDS_ADMIN")
            {
                if (noElevate) { Log("Administrator rights are required for hardware access."); }
                else if (MessageBox.Show(this, "Hardware access needs administrator rights. Restart ThinkFan elevated now?",
                    "Administrator required", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                    RestartElevated();
                SetPill("Needs administrator", Theme.Warn);
                Render(null);
                return;
            }
            if (err != null)
            {
                Log("Connect failed: " + err);
                SetPill("Not connected", Theme.Warn);
                ShowPage(1);
                Render(null);
                return;
            }
            errorStreak = 0;
            bool sim = ec.IsSimulation;
            SetPill(sim ? "Simulation" : "Connected  ·  " + (MachineInfo.Model.Length > 0 ? MachineInfo.Model : ec.Name),
                sim ? Theme.Accent : Theme.Ok);
            Log("Connected: " + ec.Name);
            ShowPage(0);
            timer.Start();
            Tick();
        }

        string TryConnect(bool install)
        {
            DriverProfile prof = Profiles.Find(cfg.Backend);
            IEc newEc;
            if (prof.Kind == DriverKind.Simulation) newEc = new SimEc();
            else
            {
                if (!MachineInfo.IsAdmin()) return "NEEDS_ADMIN";
                if (prof.Kind == DriverKind.Pawn)
                    newEc = new AcpiEc(new PawnPortIo(Assets.EcModule()), "PawnIO + LpcACPIEC");
                else
                {
                    if (!DriverManager.DevicePresent(cfg.Device))
                    {
                        if (!install) return "Driver is not loaded. Use Install & connect.";
                        Log(DriverManager.InstallAndStart(cfg.Service, cfg.DriverPath));
                    }
                    newEc = new AcpiEc(new OlsPortIo(cfg.Device, cfg.ReadCode, cfg.WriteCode, cfg.WriteSize), prof.Name);
                }
            }

            // Self-test: the CPU sensor must give a plausible, stable reading before we ever write.
            int ok = 0;
            for (int i = 0; i < 3; i++)
            {
                int t = newEc.Read(FanController.RegTemp0);
                if (t > 10 && t < 110) ok++;
            }
            if (ok < 3)
            {
                newEc.Dispose();
                return "The embedded controller did not return a plausible CPU temperature. This model may use a different " +
                       "EC layout, or the driver is not giving access to the EC ports. Nothing was written.";
            }

            ec = newEc;
            ctl = new FanController(ec, cfg);
            ctl.ManualLevel = cfg.ManualLevel;
            if (!ec.IsSimulation && !MachineInfo.IsThinkPad && !cfg.AllowNonThinkPad)
            {
                ctl.WritesAllowed = false;
                ctl.WritesBlockedReason = "Not a ThinkPad - read-only. Enable the override in Settings to allow writes.";
            }
            return null;
        }

        void InstallAndConnect()
        {
            ReadFields();
            DriverProfile p = Profiles.Find(cfg.Backend);
            if (p.Kind != DriverKind.Ols) { AutoSetup(); return; }
            if (cfg.DriverPath.Length == 0 && !DriverManager.DevicePresent(cfg.Device))
            {
                Log("Select the driver .sys file first, or use Auto-setup.");
                return;
            }
            Connect(true);
        }

        void SelfTest()
        {
            ReadFields();
            DriverProfile prof = Profiles.Find(cfg.Backend);
            Log("Machine: " + MachineInfo.Vendor + " " + MachineInfo.Model + "  (ThinkPad: " + MachineInfo.IsThinkPad + ")");
            if (prof.Simulation) { Log("Simulation profile: nothing to test."); return; }
            Log("Administrator: " + MachineInfo.IsAdmin());
            if (prof.Kind == DriverKind.Pawn)
                Log("PawnIO service: " + DriverManager.State("PawnIO") + ", version " + DriverDetector.PawnVersion());
            else
            {
                if (cfg.Service.Length > 0) Log("Service '" + cfg.Service + "': " + DriverManager.State(cfg.Service));
                Log("Device " + cfg.Device + ": " + (DriverManager.DevicePresent(cfg.Device) ? "present" : "not present"));
            }
            if (ec != null && !ec.IsSimulation)
            {
                try
                {
                    string s = "";
                    for (int i = 0; i < 8; i++) s += ec.Read((byte)(0x78 + i)) + " ";
                    Log("EC 0x78-0x7F: " + s);
                    Log("EC fan: HFSP=0x" + ec.Read(0x2F).ToString("X2") + "  tach=" + ((ec.Read(0x85) << 8) | ec.Read(0x84)));
                }
                catch (Exception ex) { Log("EC read failed: " + ex.Message); }
            }
        }

        void RemoveDriver()
        {
            ReadFields();
            DriverProfile prof = Profiles.Find(cfg.Backend);
            Disconnect();
            Render(null);
            SetPill("Not connected", Theme.Warn);
            try
            {
                if (prof.Kind == DriverKind.Pawn)
                    Log(DriverManager.Stop("PawnIO") + " To uninstall PawnIO completely, use Windows Settings > Apps.");
                else Log(DriverManager.StopAndRemove(cfg.Service));
            }
            catch (Exception ex) { Log("Remove failed: " + ex.Message); }
            RefreshDetection(null);
        }

        void UseSimulation()
        {
            cbProfile.SelectedIndex = Profiles.IndexOf(DriverKind.Simulation);
            ApplyProfile(false);
            Connect(false);
        }

        void Browse()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Filter = "Driver files (*.sys)|*.sys|All files|*.*";
                if (tbPath.Text.Length > 0) { try { d.InitialDirectory = Path.GetDirectoryName(tbPath.Text); } catch (Exception) { } }
                if (d.ShowDialog(this) == DialogResult.OK) tbPath.Text = d.FileName;
            }
        }

        /// <summary>Relaunch elevated. Returns true if the new instance started (this one then exits).</summary>
        bool RestartElevated()
        {
            try
            {
                Disconnect();
                ProcessStartInfo psi = new ProcessStartInfo(Application.ExecutablePath);
                psi.UseShellExecute = true; psi.Verb = "runas";
                Process.Start(psi);
                Application.Exit();
                return true;
            }
            catch (Exception ex) { Log("Elevation cancelled: " + ex.Message); return false; }
        }

        // ---------- runtime ----------

        void ApplyMode(FanMode mode)
        {
            if (ctl == null) { Log("Not connected."); ShowPage(1); return; }
            if (mode == FanMode.Off)
            {
                if (last != null && last.MaxTemp >= cfg.OffMaxC)
                {
                    MessageBox.Show(this, "Fan off is only allowed below " + cfg.OffMaxC + "°C. Current: " + last.MaxTemp + "°C.",
                        "Too warm", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                if (!offWarned)
                {
                    if (MessageBox.Show(this, "Turn the fan completely off?\r\n\r\nThe fan returns to Auto automatically when the temperature " +
                        "rises, but a stopped fan with a blocked or failing sensor can overheat the laptop.",
                        "Fan off", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
                    offWarned = true;
                }
            }
            if (mode == FanMode.Manual) ctl.SetManualLevel(levels.Value);
            ctl.SetMode(mode);
            Tick();
        }

        void Tick()
        {
            if (ctl == null) return;
            try
            {
                last = ctl.Tick();
                errorStreak = 0;
                Render(last);
            }
            catch (EcException ex)
            {
                errorStreak++;
                Log("EC error: " + ex.Message);
                if (errorStreak >= MaxErrorStreak)
                {
                    Log("Connection lost - trying to reconnect.");
                    StartReconnect();
                }
            }
        }

        static string Vibe(int t, int limit)
        {
            if (t < 0) return "unknown";
            if (t < 45) return "ice cold";
            if (t < 55) return "chill";
            if (t < 65) return "warm-ish";
            if (t < limit - 5) return "getting spicy";
            return "cooked, cooling now";
        }

        static string ModeCaption(Snapshot s)
        {
            switch (s.Mode)
            {
                case FanMode.Smart: return "SMART  ·  LEVEL " + Math.Max(0, s.Level);
                case FanMode.Manual: return "MANUAL  ·  LEVEL " + s.Level;
                case FanMode.Full: return "FULL SPEED";
                case FanMode.Off: return "FAN OFF";
                default: return "FIRMWARE AUTO";
            }
        }

        void SetGauge(double value, string big, string caption, Color tint)
        {
            bool changed = gauge.Big != big || gauge.Caption != caption || gauge.Tint != tint;
            gauge.Value = value; gauge.Big = big; gauge.Caption = caption; gauge.Tint = tint;
            if (changed) gauge.Invalidate();
        }

        void Render(Snapshot s)
        {
            FanMode m = s != null ? s.Mode : FanMode.Auto;
            btnAuto.Selected = s != null && m == FanMode.Auto;
            btnSmart.Selected = m == FanMode.Smart && s != null;
            btnManual.Selected = m == FanMode.Manual && s != null;
            btnFull.Selected = m == FanMode.Full && s != null;
            btnOff.Selected = m == FanMode.Off && s != null;
            levels.Active = btnManual.Selected;
            // The keys, meters and needle animate toward these values by themselves and only repaint while moving,
            // so nothing is invalidated here unless its text actually changed.
            foreach (Btn b in new Btn[] { btnAuto, btnSmart, btnManual, btnFull, btnOff }) b.Enabled = ctl != null;

            if (s == null)
            {
                SetGauge(0, "--", "NOT CONNECTED", Theme.Muted);
                lblAlert.Text = "Open the Driver tab and run Auto-setup.";
                lblAlert.ForeColor = Theme.Muted;
                lblFoot.Text = "";
                tempBars.Values = new int[] { -1, -1, -1, -1, -1, -1, -1, -1 };
                tempBars.Invalidate();
                Anim.FanRpm = 0;
                ticker.Message = "NO SIGNAL  ::  open the Driver tab and hit Auto-setup  ::  the fan is on firmware auto meanwhile  ::  you're good  ::  ";
                return;
            }

            Anim.FanRpm = Math.Max(0, s.Rpm);
            ticker.Message = "CPU " + s.CpuTemp + "°C  ::  FAN " + (s.Rpm < 0 ? "---" : s.Rpm.ToString()) + " RPM  ::  " +
                ModeCaption(s).Replace("  ·  ", " ") + "  ::  vibe check: " + Vibe(s.MaxTemp, cfg.LimitC) + "  ::  ";
            SetGauge(s.Rpm < 0 ? 0 : s.Rpm / 6000.0, s.Rpm < 0 ? "--" : s.Rpm.ToString(), ModeCaption(s),
                Theme.TempColor(s.MaxTemp, cfg.LimitC));
            tempBars.Values = s.Temps;
            graph.Push(s.CpuTemp, s.Rpm);

            lblAlert.Text = ctl.Alert;
            lblAlert.ForeColor = Theme.WarnText;
            string reg = "EC 0x2F = 0x" + s.Hfsp.ToString("X2");
            lblFoot.Text = "Auto returns at " + cfg.LimitC + "°C, and when you close the app.\r\n\r\n" + reg +
                (ctl.WritesAllowed ? "" : "\r\n\r\n" + ctl.WritesBlockedReason);
            tray.Text = ("ThinkFan  " + (s.CpuTemp >= 0 ? s.CpuTemp + "°C  " : "") + (s.Rpm >= 0 ? s.Rpm + " RPM" : ""));
        }

        void OnClosing(object sender, FormClosingEventArgs e)
        {
            timer.Stop();
            Anim.Active = false;
            reconnecting = false;
            Microsoft.Win32.SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            try { Disconnect(); } catch (Exception) { }
            if (cfg.RemoveOnExit && Profiles.Find(cfg.Backend).Kind == DriverKind.Ols && MachineInfo.IsAdmin())
            {
                try { DriverManager.StopAndRemove(cfg.Service); } catch (Exception) { }
            }
            tray.Visible = false;
            tray.Dispose();
        }

        // ---------- test hook ----------

        public void CaptureScreenshot(string path, int page)
        {
            for (int i = 0; i < 12; i++) { Tick(); Thread.Sleep(150); }
            if (ctl != null) { ctl.SetMode(FanMode.Smart); Tick(); }
            ShowDetection(DriverDetector.Detect(cfg));
            ShowPage(page);
            DoLayout();
            // let the springs, meters and lamps settle (the animation clock needs the message pump)
            for (int i = 0; i < 60; i++) { Application.DoEvents(); Thread.Sleep(25); }
            using (Bitmap bmp = new Bitmap(Width, Height))
            {
                DrawToBitmap(bmp, new Rectangle(0, 0, Width, Height));
                bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            }
        }
    }
}


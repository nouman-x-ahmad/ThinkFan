using System;
using ThinkFan;

/// <summary>Emulates an ACPI embedded controller behind raw port I/O (0x62 data, 0x66 command/status).</summary>
class FakeEcPorts : IPortIo
{
    public byte[] Regs = new byte[256];
    public int Writes;
    int state;            // 0 idle, 1 got read cmd, 2 got write cmd, 3 got write addr
    byte addr;
    bool obf;
    byte outByte;
    int ibfPolls;         // make IBF busy briefly to exercise the wait loop

    public byte In(ushort port)
    {
        if (port == 0x66)
        {
            byte s = 0;
            if (obf) s |= 0x01;
            if (ibfPolls > 0) { ibfPolls--; s |= 0x02; }
            return s;
        }
        if (port == 0x62) { obf = false; return outByte; }
        return 0xFF;
    }

    public void Out(ushort port, byte value)
    {
        ibfPolls = 2;
        if (port == 0x66)
        {
            if (value == 0x80) state = 1;
            else if (value == 0x81) state = 2;
            return;
        }
        if (port == 0x62)
        {
            if (state == 1) { outByte = Regs[value]; obf = true; state = 0; }
            else if (state == 2) { addr = value; state = 3; }
            else if (state == 3) { Regs[addr] = value; Writes++; state = 0; }
        }
    }

    public void Dispose() { }
}

static class Tests
{
    static int failures;

    static void Check(string name, bool ok)
    {
        Console.WriteLine((ok ? "PASS  " : "FAIL  ") + name);
        if (!ok) failures++;
    }

    static void SetTemp(FakeEcPorts p, int cpu)
    {
        p.Regs[0x78] = (byte)cpu;
        p.Regs[0x79] = (byte)(cpu - 5);
        for (int i = 0x7A; i <= 0x7F; i++) p.Regs[i] = 0x80;  // absent sensors
    }

    static int Main()
    {
        FakeEcPorts ports = new FakeEcPorts();
        ports.Regs[0x2F] = 0x80;
        SetTemp(ports, 50);
        ports.Regs[0x84] = 0x34; ports.Regs[0x85] = 0x12;   // 0x1234 = 4660 rpm
        AcpiEc ec = new AcpiEc(new PortWrap(ports), "fake");
        Settings cfg = new Settings();

        Check("EC read through ACPI protocol", ec.Read(0x78) == 50);
        ec.Write(0x2F, 0x03);
        Check("EC write through ACPI protocol", ports.Regs[0x2F] == 0x03);
        ports.Regs[0x2F] = 0x80;

        FanController c = new FanController(ec, cfg);
        Snapshot s = c.Tick();
        Check("snapshot: CPU temp", s.CpuTemp == 50);
        Check("snapshot: absent sensors ignored", s.Temps[2] == -1 && s.MaxTemp == 50);
        Check("snapshot: rpm 0x84/0x85 little-endian", s.Rpm == 4660);
        Check("auto mode writes 0x80", ports.Regs[0x2F] == 0x80);

        c.SetMode(FanMode.Manual); c.SetManualLevel(5); c.Tick();
        Check("manual level 5 writes 0x05", ports.Regs[0x2F] == 0x05);
        c.SetManualLevel(99); c.Tick();
        Check("manual level clamped to 7", ports.Regs[0x2F] == 0x07);
        c.SetMode(FanMode.Full); c.Tick();
        Check("full speed writes 0x40", ports.Regs[0x2F] == 0x40);
        c.SetMode(FanMode.Off); c.Tick();
        Check("fan off writes 0x00", ports.Regs[0x2F] == 0x00 && c.Mode == FanMode.Off);

        SetTemp(ports, cfg.OffMaxC + 9);
        c.Tick();
        Check("fan off released when warm -> auto", c.Mode == FanMode.Auto && ports.Regs[0x2F] == 0x80 && c.Alert.Length > 0);

        c.SetMode(FanMode.Manual); c.SetManualLevel(2); SetTemp(ports, cfg.LimitC + 1); c.Tick();
        Check("safety limit forces auto", c.Mode == FanMode.Auto && ports.Regs[0x2F] == 0x80);

        SetTemp(ports, 50); c.SetMode(FanMode.Manual); c.Tick();
        ports.Regs[0x78] = 0;
        c.Tick();
        Check("unreadable CPU sensor forces auto", c.Mode == FanMode.Auto && ports.Regs[0x2F] == 0x80);

        SetTemp(ports, 40); c.SetMode(FanMode.Smart); c.Tick();
        Check("smart: cool -> level 0 (off)", ports.Regs[0x2F] == 0x00);
        SetTemp(ports, 60); c.Tick();
        Check("smart: 60C -> level 3", ports.Regs[0x2F] == 0x03);
        SetTemp(ports, 56); c.Tick();
        Check("smart: hysteresis holds level at 56C", ports.Regs[0x2F] == 0x03);
        SetTemp(ports, 52); c.Tick();
        Check("smart: steps down at 52C", ports.Regs[0x2F] < 0x03);
        SetTemp(ports, 40); c.Tick();

        c.WritesAllowed = false; c.WritesBlockedReason = "blocked";
        c.SetMode(FanMode.Auto);
        c.SetMode(FanMode.Full);
        Check("writes blocked on non-ThinkPad", c.Mode == FanMode.Auto);

        c.WritesAllowed = true; c.SetMode(FanMode.Full); c.Tick();
        c.Shutdown();
        Check("shutdown restores auto (0x80)", ports.Regs[0x2F] == 0x80);

        Console.WriteLine(failures == 0 ? "\nALL PASSED" : "\n" + failures + " FAILED");
        return failures;
    }

    // IPortIo wrapper so AcpiEc owns a disposable but the fake stays inspectable.
    class PortWrap : IPortIo
    {
        readonly FakeEcPorts inner;
        public PortWrap(FakeEcPorts i) { inner = i; }
        public byte In(ushort p) { return inner.In(p); }
        public void Out(ushort p, byte v) { inner.Out(p, v); }
        public void Dispose() { }
    }
}

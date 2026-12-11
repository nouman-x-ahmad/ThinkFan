using System;
using System.Collections.Generic;

namespace ThinkFan
{
    public enum FanMode { Auto = 0, Smart = 1, Manual = 2, Full = 3, Off = 4 }

    public class Snapshot
    {
        public int[] Temps = new int[8];   // degrees C, -1 = sensor not present
        public int MaxTemp = -1;
        public int CpuTemp = -1;
        public int Rpm = -1;               // -1 = unreadable
        public byte Hfsp;
        public FanMode Mode;
        public int Level;
    }

    /// <summary>
    /// Fan logic for ThinkPad embedded controllers: HFSP register 0x2F (0x80 auto, 0x40 full,
    /// 0-7 manual level), temperatures at 0x78-0x7F, tachometer at 0x84/0x85.
    /// Every path that can leave the fan non-automatic is guarded by temperature checks.
    /// </summary>
    public class FanController
    {
        public const byte RegHfsp = 0x2F;
        public const byte RegTemp0 = 0x78;
        public const byte RegRpmLo = 0x84;
        public const byte RegRpmHi = 0x85;

        // Smart curve: level N turns on at SmartUp[N] degrees (index 0 unused).
        static readonly int[] SmartUp = { 0, 46, 52, 57, 62, 66, 69, 72 };
        const int SmartHysteresis = 3;
        const int OffReleaseMargin = 8;     // Off ends when max temp >= OffMaxC + margin
        const double RefreshSeconds = 3.0;  // EC falls back to auto if not refreshed

        readonly IEc ec;
        readonly Settings cfg;
        byte lastWritten = 0xFF;
        DateTime lastWriteTime = DateTime.MinValue;
        int smartLevel;
        int tickCount;
        readonly bool[] present = new bool[8];
        const int ProbeEvery = 30;

        public FanMode Mode = FanMode.Auto;
        public int ManualLevel = 3;
        public string Alert = "";
        public bool WritesAllowed = true;
        public string WritesBlockedReason = "";

        public FanController(IEc ec, Settings cfg)
        {
            this.ec = ec;
            this.cfg = cfg;
        }

        public IEc Ec { get { return ec; } }

        public void SetMode(FanMode mode)
        {
            if (mode != FanMode.Auto && !WritesAllowed)
            {
                Alert = WritesBlockedReason;
                return;
            }
            Mode = mode;
            Alert = "";
            lastWritten = 0xFF; // force a write on next tick
        }

        public void SetManualLevel(int level)
        {
            ManualLevel = Math.Max(1, Math.Min(7, level));
            lastWritten = 0xFF;
        }

        public Snapshot Tick()
        {
            Snapshot s = new Snapshot();
            int max = -1;
            // Sensors that read invalid are only re-probed occasionally, to keep EC traffic low.
            bool probeAll = tickCount++ % ProbeEvery == 0;
            for (int i = 0; i < 8; i++)
            {
                if (!probeAll && !present[i] && i != 0) { s.Temps[i] = -1; continue; }
                int t = ec.Read((byte)(RegTemp0 + i));
                bool valid = t > 0 && t < 120;
                present[i] = valid;
                s.Temps[i] = valid ? t : -1;
                if (valid && t > max) max = t;
            }
            s.MaxTemp = max;
            s.CpuTemp = s.Temps[0];

            byte lo = ec.Read(RegRpmLo);
            byte hi = ec.Read(RegRpmHi);
            int rpm = (hi << 8) | lo;
            s.Rpm = rpm >= 0xFF00 ? -1 : rpm;

            // Safety checks before deciding what to write.
            if (Mode != FanMode.Auto)
            {
                if (s.CpuTemp < 0)
                    ForceAuto("CPU temperature sensor unreadable - returned to Auto.");
                else if (max >= cfg.LimitC)
                    ForceAuto("Safety limit reached (" + max + "°C >= " + cfg.LimitC + "°C) - returned to Auto.");
                else if (Mode == FanMode.Off && max >= cfg.OffMaxC + OffReleaseMargin)
                    ForceAuto("Fan Off released at " + max + "°C - returned to Auto.");
            }

            byte desired = Desired(max);
            double age = (DateTime.UtcNow - lastWriteTime).TotalSeconds;
            if (desired != lastWritten || age >= RefreshSeconds)
            {
                ec.Write(RegHfsp, desired);
                lastWritten = desired;
                lastWriteTime = DateTime.UtcNow;
            }

            s.Hfsp = ec.Read(RegHfsp);
            s.Mode = Mode;
            s.Level = (desired & 0x80) != 0 ? -1 : ((desired & 0x40) != 0 ? 8 : desired & 7);
            return s;
        }

        byte Desired(int maxTemp)
        {
            switch (Mode)
            {
                case FanMode.Full: return 0x40;
                case FanMode.Off: return 0x00;
                case FanMode.Manual: return (byte)ManualLevel;
                case FanMode.Smart:
                    while (smartLevel < 7 && maxTemp >= SmartUp[smartLevel + 1]) smartLevel++;
                    while (smartLevel > 0 && maxTemp < SmartUp[smartLevel] - SmartHysteresis) smartLevel--;
                    return (byte)smartLevel;
                default: return 0x80;
            }
        }

        void ForceAuto(string reason)
        {
            Mode = FanMode.Auto;
            Alert = reason;
            smartLevel = 0;
            try { ec.Write(RegHfsp, 0x80); } catch (EcException) { }
            lastWritten = 0x80;
            lastWriteTime = DateTime.UtcNow;
        }

        /// <summary>Hand fan control back to the firmware. Retried because it must not fail silently.</summary>
        public void Shutdown()
        {
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try { ec.Write(RegHfsp, 0x80); return; }
                catch (Exception) { System.Threading.Thread.Sleep(50); }
            }
        }

        public static string[] SensorNames()
        {
            string[] n = new string[8];
            n[0] = "CPU";
            for (int i = 1; i < 8; i++) n[i] = "Sensor " + (i + 1);
            return n;
        }
    }
}

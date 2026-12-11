using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace ThinkFan
{
    public class EcException : Exception
    {
        public EcException(string message) : base(message) { }
    }

    /// <summary>Access to the embedded controller register space.</summary>
    public interface IEc : IDisposable
    {
        string Name { get; }
        bool IsSimulation { get; }
        byte Read(byte reg);
        void Write(byte reg, byte value);
    }

    /// <summary>Raw x86 I/O port access, provided by a kernel driver.</summary>
    public interface IPortIo : IDisposable
    {
        byte In(ushort port);
        void Out(ushort port, byte value);
    }

    static class Native
    {
        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        public static extern SafeFileHandle CreateFile(string name, uint access, uint share,
            IntPtr security, uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool DeviceIoControl(SafeFileHandle handle, uint code,
            byte[] inBuf, int inSize, byte[] outBuf, int outSize, out int returned, IntPtr overlapped);
    }

    /// <summary>
    /// Port I/O through an OpenLibSys/WinRing0-style driver. The IOCTL codes and the
    /// write-structure size are configurable so other compatible drivers can be used.
    /// </summary>
    public class OlsPortIo : IPortIo
    {
        readonly SafeFileHandle handle;
        readonly uint readCode, writeCode;
        readonly int writeSize;

        public OlsPortIo(string device, uint readCode, uint writeCode, int writeSize)
        {
            this.readCode = readCode;
            this.writeCode = writeCode;
            this.writeSize = Math.Max(5, writeSize);
            handle = Native.CreateFile(device, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            if (handle.IsInvalid)
                throw new EcException("Cannot open driver device " + device + ": " +
                    new Win32Exception(Marshal.GetLastWin32Error()).Message);
        }

        public byte In(ushort port)
        {
            byte[] input = BitConverter.GetBytes((uint)port);
            byte[] output = new byte[4];
            int returned;
            if (!Native.DeviceIoControl(handle, readCode, input, input.Length, output, output.Length,
                out returned, IntPtr.Zero))
                throw new EcException("Port read failed: " + new Win32Exception(Marshal.GetLastWin32Error()).Message);
            return output[0];
        }

        public void Out(ushort port, byte value)
        {
            byte[] input = new byte[writeSize];
            BitConverter.GetBytes((uint)port).CopyTo(input, 0);
            input[4] = value;
            int returned;
            if (!Native.DeviceIoControl(handle, writeCode, input, input.Length, null, 0,
                out returned, IntPtr.Zero))
                throw new EcException("Port write failed: " + new Win32Exception(Marshal.GetLastWin32Error()).Message);
        }

        public void Dispose() { handle.Dispose(); }
    }

    /// <summary>
    /// Port I/O through the PawnIO driver and its LpcACPIEC module, which only permits ports 0x62 and 0x66.
    /// Protocol: open \Device\PawnIO, load the module blob, then call its ioctl_pio_read / ioctl_pio_write
    /// functions via an execute IOCTL (32-byte ASCII function name followed by 64-bit input cells).
    /// </summary>
    public class PawnPortIo : IPortIo
    {
        const uint DeviceType = 41394u << 16;
        const uint IoctlLoadBinary = DeviceType | (0x821u << 2);
        const uint IoctlExecute = DeviceType | (0x841u << 2);
        const int FnNameLength = 32;
        public const string DevicePath = @"\\?\GLOBALROOT\Device\PawnIO";

        readonly SafeFileHandle handle;

        public PawnPortIo(byte[] module)
        {
            handle = Native.CreateFile(DevicePath, 0xC0000000, 3, IntPtr.Zero, 3, 0x80, IntPtr.Zero);
            if (handle.IsInvalid)
                throw new EcException("Cannot open the PawnIO driver: " +
                    new Win32Exception(Marshal.GetLastWin32Error()).Message +
                    " (is PawnIO installed and ThinkFan running as administrator?)");
            int returned;
            if (!Native.DeviceIoControl(handle, IoctlLoadBinary, module, module.Length, null, 0, out returned, IntPtr.Zero))
            {
                string why = new Win32Exception(Marshal.GetLastWin32Error()).Message;
                handle.Dispose();
                throw new EcException("PawnIO rejected the EC module: " + why);
            }
        }

        long[] Execute(string function, long[] input, int outCells)
        {
            byte[] inBuf = new byte[FnNameLength + input.Length * 8];
            byte[] name = System.Text.Encoding.ASCII.GetBytes(function);
            Buffer.BlockCopy(name, 0, inBuf, 0, Math.Min(FnNameLength - 1, name.Length));
            Buffer.BlockCopy(input, 0, inBuf, FnNameLength, input.Length * 8);
            byte[] outBuf = outCells > 0 ? new byte[outCells * 8] : null;
            int returned;
            if (!Native.DeviceIoControl(handle, IoctlExecute, inBuf, inBuf.Length, outBuf, outBuf == null ? 0 : outBuf.Length,
                out returned, IntPtr.Zero))
                throw new EcException(function + " failed: " + new Win32Exception(Marshal.GetLastWin32Error()).Message);
            long[] result = new long[outCells];
            if (outBuf != null) Buffer.BlockCopy(outBuf, 0, result, 0, Math.Min(outBuf.Length, returned));
            return result;
        }

        public byte In(ushort port) { return (byte)(Execute("ioctl_pio_read", new long[] { port }, 1)[0] & 0xFF); }
        public void Out(ushort port, byte value) { Execute("ioctl_pio_write", new long[] { port, value }, 0); }
        public void Dispose() { handle.Dispose(); }
    }

    /// <summary>ACPI embedded-controller protocol (data port 0x62, command/status port 0x66).</summary>
    public class AcpiEc : IEc
    {
        const ushort DataPort = 0x62, CmdPort = 0x66;
        const byte Obf = 0x01, Ibf = 0x02, CmdRead = 0x80, CmdWrite = 0x81;

        readonly IPortIo io;
        readonly Mutex ecMutex;
        readonly object gate = new object();
        readonly string name;

        public AcpiEc(IPortIo io, string name)
        {
            this.io = io;
            this.name = name;
            // Same named mutex Lenovo's own utilities use to serialize EC access.
            try { ecMutex = new Mutex(false, "Global\\Access_EC"); } catch (Exception) { ecMutex = null; }
        }

        public string Name { get { return name; } }
        public bool IsSimulation { get { return false; } }

        void Wait(byte mask, bool wantSet)
        {
            Stopwatch sw = Stopwatch.StartNew();
            int spins = 0;
            while (true)
            {
                bool isSet = (io.In(CmdPort) & mask) != 0;
                if (isSet == wantSet) return;
                if (sw.ElapsedMilliseconds > 250)
                    throw new EcException("Embedded controller timed out (status flag " + mask + ").");
                if (++spins > 200) Thread.Sleep(1); else Thread.SpinWait(40);
            }
        }

        bool Lock()
        {
            if (ecMutex == null) return false;
            try { return ecMutex.WaitOne(1000); }
            catch (AbandonedMutexException) { return true; }
        }

        const int Attempts = 3;

        /// <summary>
        /// After a failed transaction the EC may be waiting for the rest of a command; drain any
        /// pending output byte and give the firmware time to finish so the retry starts in sync.
        /// </summary>
        void Recover()
        {
            try
            {
                for (int i = 0; i < 20; i++)
                {
                    byte status = io.In(CmdPort);
                    if ((status & Obf) != 0) { io.In(DataPort); continue; }
                    if ((status & Ibf) == 0) return;
                    Thread.Sleep(10);
                }
            }
            catch (EcException) { }
        }

        T Transact<T>(Func<T> body)
        {
            lock (gate)
            {
                bool locked = Lock();
                try
                {
                    for (int attempt = 1; ; attempt++)
                    {
                        try { return body(); }
                        catch (EcException)
                        {
                            if (attempt >= Attempts) throw;
                            Recover();
                        }
                    }
                }
                finally { if (locked) ecMutex.ReleaseMutex(); }
            }
        }

        public byte Read(byte reg)
        {
            return Transact<byte>(delegate
            {
                Wait(Ibf, false);
                if ((io.In(CmdPort) & Obf) != 0) io.In(DataPort); // drop a stale byte
                io.Out(CmdPort, CmdRead);
                Wait(Ibf, false);
                io.Out(DataPort, reg);
                Wait(Obf, true);
                return io.In(DataPort);
            });
        }

        public void Write(byte reg, byte value)
        {
            Transact<bool>(delegate
            {
                Wait(Ibf, false);
                io.Out(CmdPort, CmdWrite);
                Wait(Ibf, false);
                io.Out(DataPort, reg);
                Wait(Ibf, false);
                io.Out(DataPort, value);
                Wait(Ibf, false);
                return true;
            });
        }

        public void Dispose() { io.Dispose(); if (ecMutex != null) ecMutex.Dispose(); }
    }

    /// <summary>Software-only EC with a toy thermal model, for demos and UI testing.</summary>
    public class SimEc : IEc
    {
        byte hfsp = 0x80;
        double cpu = 47, dummy = 0;
        int rpm;
        DateTime last = DateTime.UtcNow;
        readonly DateTime start = DateTime.UtcNow;

        public string Name { get { return "Simulation"; } }
        public bool IsSimulation { get { return true; } }

        int EffectiveLevel()
        {
            if ((hfsp & 0x80) != 0)
                return cpu < 50 ? 0 : Math.Min(7, (int)((cpu - 46) / 4));
            if ((hfsp & 0x40) != 0) return 8;
            return Math.Min(7, hfsp & 0x3F);
        }

        void Step()
        {
            DateTime now = DateTime.UtcNow;
            double dt = (now - last).TotalSeconds;
            last = now;
            double t = (now - start).TotalSeconds;
            double load = 0.5 + 0.5 * Math.Sin(t / 25.0);
            int level = EffectiveLevel();
            double target = 38 + load * 42 - level * 5.5;
            cpu += (target - cpu) * Math.Min(1.0, dt / 18.0);
            rpm = level == 0 ? 0 : (level == 8 ? 5800 : 1900 + level * 520);
        }

        public byte Read(byte reg)
        {
            if (reg == 0x78) Step();
            if (reg == 0x2F) return hfsp;
            if (reg >= 0x78 && reg <= 0x7B) return (byte)Math.Round(cpu - (reg - 0x78) * 4.5 + (reg == 0x7B ? 6 : 0));
            if (reg >= 0x7C && reg <= 0x7F) return 0x80;
            if (reg == 0x84) return (byte)(rpm & 0xFF);
            if (reg == 0x85) return (byte)((rpm >> 8) & 0xFF);
            return (byte)dummy;
        }

        public void Write(byte reg, byte value) { if (reg == 0x2F) hfsp = value; }
        public void Dispose() { }
    }
}

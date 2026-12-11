using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Management;
using System.Security.Principal;

namespace ThinkFan
{
    public enum DriverKind { Pawn, Ols, Simulation }

    public class DriverProfile
    {
        public string Name;
        public DriverKind Kind;
        public string Device;
        public string Service;
        public uint ReadCode;
        public uint WriteCode;
        public int WriteSize;
        public string Notes;
        public bool Simulation { get { return Kind == DriverKind.Simulation; } }
    }

    public static class Profiles
    {
        public static readonly DriverProfile[] All = new DriverProfile[]
        {
            new DriverProfile {
                Name = "PawnIO (recommended, bundled)", Kind = DriverKind.Pawn,
                Device = "", Service = "PawnIO", ReadCode = 0, WriteCode = 0, WriteSize = 8,
                Notes = "Signed, open-source driver restricted to the EC ports. Installer is built in." },
            new DriverProfile {
                Name = "WinRing0 / OpenLibSys (port I/O)", Kind = DriverKind.Ols,
                Device = "\\\\.\\WinRing0_1_2_0", Service = "WinRing0_1_2_0",
                ReadCode = 0x9C4060CC, WriteCode = 0x9C40A0D8, WriteSize = 8,
                Notes = "Select WinRing0x64.sys. Defender may flag it; see Driver notes." },
            new DriverProfile {
                Name = "Custom OLS-compatible driver", Kind = DriverKind.Ols,
                Device = "\\\\.\\MyDriver", Service = "MyDriver",
                ReadCode = 0x9C4060CC, WriteCode = 0x9C40A0D8, WriteSize = 8,
                Notes = "Any driver speaking the OpenLibSys IOCTL protocol. Edit fields below." },
            new DriverProfile {
                Name = "Simulation (no hardware)", Kind = DriverKind.Simulation,
                Device = "", Service = "", ReadCode = 0, WriteCode = 0, WriteSize = 8,
                Notes = "Demo mode. Nothing touches your laptop." }
        };

        public static DriverProfile Find(string name)
        {
            foreach (DriverProfile p in All) if (p.Name == name) return p;
            return All[0];
        }

        public static int IndexOf(DriverKind kind)
        {
            for (int i = 0; i < All.Length; i++) if (All[i].Kind == kind) return i;
            return 0;
        }
    }

    public class Settings
    {
        public string Backend = Profiles.All[0].Name;
        public string DriverPath = "";
        public string Service = "WinRing0_1_2_0";
        public string Device = "\\\\.\\WinRing0_1_2_0";
        public uint ReadCode = 0x9C4060CC;
        public uint WriteCode = 0x9C40A0D8;
        public int WriteSize = 8;
        public int LimitC = 75;
        public int OffMaxC = 50;
        public bool RemoveOnExit = false;
        public bool AllowNonThinkPad = false;
        public bool Calm = false;           // no idle animation
        public int Mode = 0;
        public int ManualLevel = 3;

        static string FilePath()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ThinkFan");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "settings.ini");
        }

        static int Int(string v, int fallback)
        {
            int r; return int.TryParse(v, out r) ? r : fallback;
        }

        static uint Hex(string v, uint fallback)
        {
            uint r;
            v = v.Trim();
            if (v.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) v = v.Substring(2);
            return uint.TryParse(v, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out r) ? r : fallback;
        }

        public static Settings Load()
        {
            Settings s = new Settings();
            try
            {
                string path = FilePath();
                if (!File.Exists(path)) return s;
                foreach (string line in File.ReadAllLines(path))
                {
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim(), v = line.Substring(eq + 1).Trim();
                    switch (k)
                    {
                        case "Backend": s.Backend = v; break;
                        case "DriverPath": s.DriverPath = v; break;
                        case "Service": s.Service = v; break;
                        case "Device": s.Device = v; break;
                        case "ReadCode": s.ReadCode = Hex(v, s.ReadCode); break;
                        case "WriteCode": s.WriteCode = Hex(v, s.WriteCode); break;
                        case "WriteSize": s.WriteSize = Int(v, s.WriteSize); break;
                        case "LimitC": s.LimitC = Math.Max(55, Math.Min(95, Int(v, s.LimitC))); break;
                        case "OffMaxC": s.OffMaxC = Math.Max(30, Math.Min(65, Int(v, s.OffMaxC))); break;
                        case "RemoveOnExit": s.RemoveOnExit = v == "1"; break;
                        case "AllowNonThinkPad": s.AllowNonThinkPad = v == "1"; break;
                        case "Calm": s.Calm = v == "1"; break;
                        case "ManualLevel": s.ManualLevel = Math.Max(1, Math.Min(7, Int(v, 3))); break;
                    }
                }
            }
            catch (Exception) { }
            return s;
        }

        public void Save()
        {
            try
            {
                List<string> l = new List<string>();
                l.Add("Backend=" + Backend);
                l.Add("DriverPath=" + DriverPath);
                l.Add("Service=" + Service);
                l.Add("Device=" + Device);
                l.Add("ReadCode=0x" + ReadCode.ToString("X8"));
                l.Add("WriteCode=0x" + WriteCode.ToString("X8"));
                l.Add("WriteSize=" + WriteSize);
                l.Add("LimitC=" + LimitC);
                l.Add("OffMaxC=" + OffMaxC);
                l.Add("RemoveOnExit=" + (RemoveOnExit ? "1" : "0"));
                l.Add("AllowNonThinkPad=" + (AllowNonThinkPad ? "1" : "0"));
                l.Add("Calm=" + (Calm ? "1" : "0"));
                l.Add("ManualLevel=" + ManualLevel);
                File.WriteAllLines(FilePath(), l.ToArray());
            }
            catch (Exception) { }
        }
    }

    public static class MachineInfo
    {
        public static string Vendor = "", Model = "";

        public static void Load()
        {
            try
            {
                ManagementObjectSearcher q = new ManagementObjectSearcher(
                    "SELECT Vendor, Version FROM Win32_ComputerSystemProduct");
                foreach (ManagementObject o in q.Get())
                {
                    Vendor = Convert.ToString(o["Vendor"]);
                    Model = Convert.ToString(o["Version"]);
                }
            }
            catch (Exception) { }
        }

        public static bool IsThinkPad
        {
            get
            {
                return Vendor.IndexOf("LENOVO", StringComparison.OrdinalIgnoreCase) >= 0 &&
                       Model.IndexOf("ThinkPad", StringComparison.OrdinalIgnoreCase) >= 0;
            }
        }

        public static bool IsAdmin()
        {
            using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }
}

using System;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace ThinkFan
{
    /// <summary>Installs, starts, stops and removes the kernel driver service through sc.exe.</summary>
    public static class DriverManager
    {
        static string Sc(string args, out int exitCode)
        {
            ProcessStartInfo psi = new ProcessStartInfo("sc.exe", args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            using (Process p = Process.Start(psi))
            {
                string o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                p.WaitForExit();
                exitCode = p.ExitCode;
                return o.Trim();
            }
        }

        /// <summary>RUNNING, STOPPED, ... or NOT_INSTALLED.</summary>
        public static string State(string service)
        {
            int code;
            string o = Sc("query \"" + service + "\"", out code);
            if (code == 1060) return "NOT_INSTALLED";
            foreach (string line in o.Split('\n'))
            {
                if (line.Contains("STATE"))
                {
                    string[] parts = line.Trim().Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 4) return parts[3];
                }
            }
            return "UNKNOWN";
        }

        public static bool DevicePresent(string device)
        {
            if (string.IsNullOrEmpty(device)) return false;
            var h = Native.CreateFile(device, 0xC0000000, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
            bool ok = !h.IsInvalid;
            h.Dispose();
            return ok;
        }

        /// <summary>Create (or re-point) the service and start it. Returns a human-readable log.</summary>
        public static string InstallAndStart(string service, string sysPath)
        {
            StringBuilder log = new StringBuilder();
            if (!File.Exists(sysPath)) throw new EcException("Driver file not found: " + sysPath);
            int code;
            string state = State(service);
            if (state == "NOT_INSTALLED")
            {
                log.AppendLine(Sc("create \"" + service + "\" type= kernel start= demand binPath= \"" + sysPath +
                    "\" DisplayName= \"ThinkFan port I/O driver\"", out code));
                if (code != 0) throw new EcException("Service creation failed:\r\n" + log);
            }
            else
            {
                if (state == "RUNNING") Sc("stop \"" + service + "\"", out code);
                log.AppendLine(Sc("config \"" + service + "\" binPath= \"" + sysPath + "\"", out code));
            }
            log.AppendLine(Sc("start \"" + service + "\"", out code));
            if (code != 0 && code != 1056) // 1056 = already running
                throw new EcException("Driver failed to start (sc exit " + code + "):\r\n" + log +
                    "\r\nIf Windows or Defender blocked it, see the notes in the Driver tab.");
            return log.ToString().Trim();
        }

        public static string Start(string service)
        {
            int code;
            string o = Sc("start \"" + service + "\"", out code);
            return code == 0 || code == 1056 ? "Started service '" + service + "'." : "Could not start '" + service + "': " + o;
        }

        public static string Stop(string service)
        {
            int code;
            string o = Sc("stop \"" + service + "\"", out code);
            return code == 0 ? "Stopped service '" + service + "'." : o;
        }

        public static string StopAndRemove(string service)
        {
            StringBuilder log = new StringBuilder();
            int code;
            if (State(service) == "NOT_INSTALLED") return "Service '" + service + "' is not installed.";
            log.AppendLine(Sc("stop \"" + service + "\"", out code));
            log.AppendLine(Sc("delete \"" + service + "\"", out code));
            return log.ToString().Trim();
        }
    }
}

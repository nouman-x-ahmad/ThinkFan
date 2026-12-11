using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace ThinkFan
{
    public enum PawnState { NotInstalled, Stopped, Running }

    public class Detection
    {
        public PawnState Pawn;
        public string PawnVersion = "";
        public string OlsService = "";       // service state of the configured OLS driver, "" if absent
        public List<string> OlsFiles = new List<string>();   // WinRing0-style .sys files found on disk

        public bool OlsLoaded { get { return OlsService == "RUNNING"; } }
    }

    /// <summary>Finds usable EC drivers already present on this machine.</summary>
    public static class DriverDetector
    {
        const string PawnService = "PawnIO";

        static readonly string[] KnownNames = { "WinRing0x64.sys", "WinRing0.sys", "WinRing0_1_2_0.sys" };

        public static Detection Detect(Settings cfg)
        {
            Detection d = new Detection();

            string state = DriverManager.State(PawnService);
            d.PawnVersion = PawnVersion();
            if (state == "RUNNING") d.Pawn = PawnState.Running;
            else if (state != "NOT_INSTALLED" || d.PawnVersion.Length > 0) d.Pawn = PawnState.Stopped;
            else d.Pawn = PawnState.NotInstalled;

            string olsSvc = cfg.Service.Length > 0 && cfg.Service != PawnService ? cfg.Service : "WinRing0_1_2_0";
            string olsState = DriverManager.State(olsSvc);
            d.OlsService = olsState == "NOT_INSTALLED" ? "" : olsState;

            string configured = cfg.DriverPath;
            if (configured.Length > 0 && File.Exists(configured)) d.OlsFiles.Add(configured);
            string pf = Environment.GetEnvironmentVariable("ProgramFiles");
            string pf86 = Environment.GetEnvironmentVariable("ProgramFiles(x86)");
            string pd = Environment.GetEnvironmentVariable("ProgramData");
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            foreach (string root in new string[] { pf, pf86, pd, local, Path.Combine(home, "Downloads"), Path.Combine(home, "Desktop") })
            {
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
                Scan(root, 0, d.OlsFiles);
            }
            return d;
        }

        public static string PawnVersion()
        {
            foreach (RegistryView view in new RegistryView[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using (RegistryKey hk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                    using (RegistryKey k = hk.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO"))
                    {
                        if (k == null) continue;
                        object v = k.GetValue("DisplayVersion");
                        return v == null ? "installed" : v.ToString();
                    }
                }
                catch (Exception) { }
            }
            return "";
        }

        static void Scan(string dir, int depth, List<string> found)
        {
            if (depth > 4 || found.Count >= 6) return;
            try
            {
                foreach (string name in KnownNames)
                {
                    string p = Path.Combine(dir, name);
                    if (File.Exists(p) && !found.Contains(p)) found.Add(p);
                }
                foreach (string sub in Directory.GetDirectories(dir))
                {
                    string leaf = Path.GetFileName(sub).ToLowerInvariant();
                    if (leaf == "windows" || leaf == "microsoft" || leaf == "windowsapps" || leaf == "packages" || leaf == "temp") continue;
                    Scan(sub, depth + 1, found);
                }
            }
            catch (Exception) { }
        }
    }

    /// <summary>Runs the embedded, hash-verified PawnIO installer.</summary>
    public static class PawnInstaller
    {
        static int Run(string exe, string args, int timeoutMs)
        {
            ProcessStartInfo psi = new ProcessStartInfo(exe, args);
            psi.UseShellExecute = true;   // the setup carries its own elevation manifest
            using (Process p = Process.Start(psi))
            {
                if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch (Exception) { } return -1; }
                return p.ExitCode;
            }
        }

        /// <summary>Install quietly; if that did not produce a working driver, fall back to the visible installer.</summary>
        public static string Install(Settings cfg)
        {
            string path = Assets.ExtractInstaller();
            try
            {
                int code = Run(path, "/quiet /norestart", 180000);
                string log = "Installer (quiet) exit code " + code + ".";
                if (DriverDetector.Detect(cfg).Pawn != PawnState.NotInstalled) return log;
                code = Run(path, "", 600000);
                return log + "\r\nInstaller (interactive) exit code " + code + ".";
            }
            finally
            {
                try { Directory.Delete(Path.GetDirectoryName(path), true); } catch (Exception) { }
            }
        }

        public static string StartService()
        {
            return DriverManager.Start("PawnIO");
        }
    }
}

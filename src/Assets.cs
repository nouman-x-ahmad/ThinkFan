using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;

namespace ThinkFan
{
    /// <summary>
    /// Files embedded in ThinkFan.exe: the PawnIO EC module (LGPL-2.1) and the official signed
    /// PawnIO installer. Both are pinned by SHA-256 and verified before use.
    /// </summary>
    public static class Assets
    {
        // PawnIO.Modules 0.2.11 LpcACPIEC.bin and PawnIO.Setup 2.2.0 PawnIO_setup.exe (author-signed).
        const string ModuleSha256 = "C38FD116E7AFF4D1FDB0A494E296BE0A6708E5A22FC72F14587442FB7F8F7906";
        const string InstallerSha256 = "1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032";

        static byte[] Resource(string name)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            {
                if (s == null) throw new EcException("Embedded file missing: " + name);
                using (MemoryStream ms = new MemoryStream())
                {
                    s.CopyTo(ms);
                    return ms.ToArray();
                }
            }
        }

        static string Sha256(byte[] data)
        {
            using (SHA256 h = SHA256.Create())
                return BitConverter.ToString(h.ComputeHash(data)).Replace("-", "");
        }

        public static byte[] EcModule()
        {
            byte[] b = Resource("LpcACPIEC.bin");
            if (Sha256(b) != ModuleSha256) throw new EcException("Embedded PawnIO module failed its integrity check.");
            return b;
        }

        /// <summary>Extracts the installer into a fresh private folder after verifying its hash.</summary>
        public static string ExtractInstaller()
        {
            byte[] b = Resource("PawnIO_setup.exe");
            if (Sha256(b) != InstallerSha256) throw new EcException("Embedded PawnIO installer failed its integrity check.");
            string dir = Path.Combine(Path.GetTempPath(), "ThinkFan-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "PawnIO_setup.exe");
            File.WriteAllBytes(path, b);
            return path;
        }

        public static string Notice()
        {
            return
"ThinkFan - third-party components\r\n" +
"=================================\r\n\r\n" +
"PawnIO driver and installer (embedded, unmodified)\r\n" +
"  Author:  namazso   https://pawnio.eu   https://github.com/namazso/PawnIO\r\n" +
"  License: GPL-2.0-or-later with an exception permitting use by independent programs\r\n" +
"           that communicate only through the device IO control interface (as ThinkFan does).\r\n" +
"  Source:  https://github.com/namazso/PawnIO  and  https://github.com/namazso/PawnIO.Setup\r\n" +
"  Version: installer 2.2.0, SHA-256 " + InstallerSha256 + "\r\n\r\n" +
"LpcACPIEC module (embedded, unmodified)\r\n" +
"  From:    https://github.com/namazso/PawnIO.Modules  release 0.2.11\r\n" +
"  License: LGPL-2.1-or-later (full text: COPYING.LGPL-2.1.txt in the ThinkFan folder)\r\n" +
"  Source:  https://github.com/namazso/PawnIO.Modules/blob/main/LpcACPIEC.p\r\n" +
"  SHA-256: " + ModuleSha256 + "\r\n\r\n" +
"The module only allows I/O ports 0x62 and 0x66 (the ACPI embedded controller).\r\n";
        }
    }
}

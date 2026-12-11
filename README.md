<p align="center">
  <img src=".github/banner.svg" width="860" alt="ThinkFan — ThinkPad fan control for Windows">
</p>

<p align="center">
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D6?logo=windows&logoColor=white" alt="Windows 10 | 11">
  <img src="https://img.shields.io/badge/.NET%20Framework-4.x-512BD4?logo=dotnet&logoColor=white" alt=".NET Framework 4.x">
  <img src="https://img.shields.io/badge/C%23-5.0-239120?logo=csharp&logoColor=white" alt="C# 5.0">
  <img src="https://img.shields.io/badge/driver-PawnIO%20(signed)-35e0c8" alt="PawnIO driver">
  <img src="https://img.shields.io/badge/single%20exe-~3.5%20MB-1f6feb" alt="Single exe ~3.5 MB">
  <img src="https://img.shields.io/badge/installer-none-success" alt="No installer">
</p>

<p align="center">
  <a href="https://github.com/nouman-x-ahmad/ThinkFan/releases/latest/download/ThinkFan.exe">
    <img src="https://img.shields.io/badge/Download-ThinkFan.exe-1f6feb?style=for-the-badge&logo=windows&logoColor=white" alt="Download ThinkFan.exe">
  </a>
  &nbsp;
  <a href="https://github.com/nouman-x-ahmad/ThinkFan/releases/latest">
    <img src="https://img.shields.io/badge/All%20releases-latest-30363d?style=for-the-badge&logo=github&logoColor=white" alt="All releases">
  </a>
</p>

<p align="center"><sub>One file, no installer — download and run. Asks for admin (UAC) because hardware access needs it.</sub></p>

<p align="center">
  Fan control for Lenovo ThinkPads on Windows — <b>Auto</b>, <b>Smart curve</b>, <b>Manual levels 1–7</b>,
  <b>Full speed</b> and <b>Fan off</b>, with live temperatures, RPM, a history graph, and automatic driver
  detection and setup.
</p>

---

## ✨ Highlights

- 🌀 **Five modes** — Auto, Smart curve, Manual 1–7, Full speed, Fan off, with live temps, RPM and a history scope.
- 📦 **One file, no installer** — a single `ThinkFan.exe` (~3.5 MB) on the .NET Framework already in Windows 10/11.
- 🔌 **Automatic driver setup** — detects a usable driver or installs the bundled, author-signed **PawnIO** in one click. Nothing is downloaded.
- 🛡️ **Safety first** — temperature limits, self-test before any write, and automatic fall-back to Auto.
- 🎛️ **Retro-hardware UI** — a 2001-style brushed-metal panel with a dial, seven-segment RPM, LED meters and a phosphor scope.

> Rebuild any time with `powershell -File build.ps1`.

## 📸 The app

<p align="center">
  <img src=".github/demo.svg" width="860" alt="ThinkFan Control, Driver and Settings pages">
</p>

<p align="center"><i>Cycling through the Control, Driver and Settings pages (captured in simulation mode).</i></p>

## 🎛️ Look and feel

A 2001-style hardware panel with a modern twist: brushed-metal chassis, bevelled keys that sink when pressed, an
analogue dial with a springy needle and a seven-segment RPM readout, LED-bar temperature meters, a phosphor
oscilloscope for history, a scrolling LCD ticker, and tap ripples. The chrome fan badge in the header spins with the
real fan speed. The app icon is drawn by `src/AppIcon.cs`; `build.ps1` renders `assets/ThinkFan.ico` from it.

Idle decoration (spinning logo, ticker, pulsing lamps) only runs while the window is in front. **Settings > Calm
mode** turns it off entirely.

## 🚀 First run (one click)

1. Run `ThinkFan.exe`. It asks for administrator rights (UAC) because hardware access needs them.
2. It scans the PC for a usable driver. If none is found it offers to install **PawnIO** from the installer built
   into the exe. Click Yes. Nothing is downloaded.
3. It connects, runs a self-test (the CPU sensor must give a plausible, stable reading before anything is
   written), and shows the Control page.

The **Driver** tab shows what was detected and has an **Auto-setup** button to repeat the process.

## 🔌 Why PawnIO

ThinkPad fan control lives in the embedded controller (EC). Windows needs a kernel driver to reach it. ThinkFan
embeds the official, author-signed PawnIO installer and its `LpcACPIEC` module, which only allows I/O ports
`0x62` and `0x66` (the ACPI EC). It cannot read memory, MSRs or other ports, unlike WinRing0-style drivers that
Defender flags as vulnerable. Lenovo's own `ibmpmdrv.sys` was checked and has no EC or port access, so it cannot
be used.

Embedded files are pinned by SHA-256 and verified before use (module `C38FD116...F7906`, installer
`1F519A22...A3032`, PawnIO.Setup 2.2.0 / PawnIO.Modules 0.2.11). Licenses: PawnIO is GPL-2.0-or-later with an exception
for programs that talk to it only through IOCTLs (as ThinkFan does); the module is LGPL-2.1 (`COPYING.LGPL-2.1.txt`).
Settings > "View third-party licenses" lists sources.

## 🔧 Swapping drivers (other laptops, other drivers)

On the **Driver** tab, pick a profile under Manual / Advanced:

- **PawnIO (recommended, bundled)** — the default; fully automatic.
- **WinRing0 / OpenLibSys** and **Custom OLS-compatible driver** — Browse to a `.sys`, edit the service name, device
  path and IOCTL codes if needed, then **Install & connect**. The existing service is re-pointed automatically.
  **Remove driver** stops and deletes the service. Auto-detect also lists WinRing0-style files it finds on disk.
- **Simulation** — demo mode, nothing touches the laptop.

Settings live in `%APPDATA%\ThinkFan\settings.ini`.

## ⚙️ How it controls the fan

Same register map as Linux `thinkpad_acpi` and TPFanControl:

| Register | Meaning |
|---|---|
| `0x2F` (HFSP) | `0x80` auto, `0x40` full speed, `0x00` off, `0x01`-`0x07` manual level |
| `0x78`-`0x7F` | temperature sensors (`0x78` = CPU) |
| `0x84`/`0x85` | fan tachometer, little-endian RPM |

## 🛡️ Safety

- Every non-Auto mode returns to **Auto** automatically if: temperature reaches the limit (default 75 C, adjustable),
  the CPU sensor becomes unreadable, or Fan off is active and the machine warms past the Off threshold + 8 C.
- Fan off is only allowed below a threshold (default 50 C) and asks for confirmation once per session.
- Auto is restored on close; the setting is refreshed every 3 s (the EC reverts stale manual settings itself).
- Writes are blocked on machines not identified as ThinkPads unless you enable the override.
- The firmware's own emergency thermal shutdown is never touched.
- Uses the `Global\Access_EC` mutex that Lenovo utilities use, to avoid colliding with them.

## 📐 Compatibility and limits

Targets the common ThinkPad EC layout (T4xx/T5xx/X2xx/X1 Carbon and many later models). Newer models and some
dual-fan machines differ: the self-test refuses to connect if sensor values are implausible. Only the primary fan is
controlled. Logic is verified by tests against a fake EC (`tests/Tests.cs`); real hardware behaviour depends on your
EC firmware, so start with Smart or Manual at normal temperatures and watch.

## 🖥️ Command line

```
--sim                              simulation (no hardware)
--no-elevate                       skip the UAC elevation prompt
--shot file.png [--page 0|1|2] [--hw]   render a screenshot
```

## 🏗️ Building

```powershell
powershell -File build.ps1
```

Compiles with the .NET Framework `csc.exe` shipped in Windows (no SDK required) and produces `ThinkFan.exe`.
The exe icon is generated from `src/AppIcon.cs` so it always matches the in-app art.

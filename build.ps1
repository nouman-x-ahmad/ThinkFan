$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc  = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$out  = Join-Path $root 'ThinkFan.exe'
$manifest = Join-Path $root 'app.manifest'
$assets = Join-Path $root 'assets'
$srcs = @(Get-ChildItem (Join-Path $root 'src') -Filter *.cs | ForEach-Object { $_.FullName })

# The exe icon is drawn by the same code the app uses at runtime (src\AppIcon.cs), so they always match.
$ico = Join-Path $assets 'ThinkFan.ico'
$gen = Join-Path $env:TEMP 'thinkfan_makeicon.exe'
& $csc /nologo /target:exe ('/out:' + $gen) /r:System.dll /r:System.Drawing.dll (Join-Path $root 'tools\MakeIcon.cs') (Join-Path $root 'src\AppIcon.cs')
if ($LASTEXITCODE -ne 0) { throw "Icon generator build failed" }
& $gen $ico
if ($LASTEXITCODE -ne 0) { throw "Icon generation failed" }

# PawnIO installer and EC module are embedded; Assets.cs verifies their SHA-256 before use.
$cscArgs = @(
    '/nologo', '/target:winexe', '/optimize+', '/platform:anycpu',
    ('/out:' + $out),
    ('/win32manifest:' + $manifest),
    ('/win32icon:' + $ico),
    ('/resource:' + (Join-Path $assets 'LpcACPIEC.bin') + ',LpcACPIEC.bin'),
    ('/resource:' + (Join-Path $assets 'PawnIO_setup.exe') + ',PawnIO_setup.exe'),
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll', '/r:System.Management.dll'
) + $srcs

& $csc $cscArgs
if ($LASTEXITCODE -ne 0) { throw "Build failed" }
Copy-Item (Join-Path $assets 'COPYING.LGPL-2.1.txt') $root -Force
"Built $out"

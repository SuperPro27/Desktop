param([switch]$VCToolsReady)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$out = Join-Path $root 'bin\x64'
New-Item -ItemType Directory -Force -Path $out | Out-Null

if (-not $VCToolsReady -and -not (Get-Command cl.exe -ErrorAction SilentlyContinue)) {
    $vswhere = 'C:\Program Files (x86)\Microsoft Visual Studio\Installer\vswhere.exe'
    $installPath = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    $vcvars = Join-Path $installPath 'VC\Auxiliary\Build\vcvars64.bat'
    $script = $MyInvocation.MyCommand.Path
    cmd.exe /d /c "call `"$vcvars`" >nul && powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$script`" -VCToolsReady"
    exit $LASTEXITCODE
}

$dllSource = Join-Path $root 'DesktopFenceTap.cpp'
$dllOutput = Join-Path $out 'DesktopFenceTap.dll'
$defFile = Join-Path $root 'DesktopFenceTap.def'
$hostSource = Join-Path $root 'DesktopFenceTapHost.cpp'
$hostOutput = Join-Path $out 'DesktopFenceTapHost.exe'

cl.exe /nologo /utf-8 /std:c++20 /EHsc /DUNICODE /D_UNICODE /LD $dllSource /Fe:$dllOutput /link /DEF:$defFile user32.lib ole32.lib oleaut32.lib shell32.lib shlwapi.lib comctl32.lib
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

cl.exe /nologo /utf-8 /std:c++20 /EHsc /DUNICODE /D_UNICODE $hostSource /Fe:$hostOutput /link user32.lib
exit $LASTEXITCODE

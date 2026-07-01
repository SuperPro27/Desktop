param(
    [switch]$VCToolsReady
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$out = Join-Path $root 'bin\x64'
$generated = Join-Path $root 'generated\x64'
New-Item -ItemType Directory -Force -Path $out | Out-Null
New-Item -ItemType Directory -Force -Path $generated | Out-Null

if (-not $VCToolsReady -and -not (Get-Command cl.exe -ErrorAction SilentlyContinue)) {
    $vcvars = 'C:\BuildTools\VC\Auxiliary\Build\vcvars64.bat'
    if (-not (Test-Path -LiteralPath $vcvars)) {
        $vswhere = 'C:\Program Files (x86)\Microsoft Visual Studio\Installer\vswhere.exe'
        if (Test-Path -LiteralPath $vswhere) {
            $installPath = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
            if ($installPath) {
                $candidate = Join-Path $installPath 'VC\Auxiliary\Build\vcvars64.bat'
                if (Test-Path -LiteralPath $candidate) {
                    $vcvars = $candidate
                }
            }
        }
    }

    if (-not (Test-Path -LiteralPath $vcvars)) {
        throw 'Visual C++ x64 build environment was not found.'
    }

    $script = $MyInvocation.MyCommand.Path
    $command = "call `"$vcvars`" >nul && powershell.exe -NoProfile -ExecutionPolicy Bypass -File `"$script`" -VCToolsReady"
    cmd.exe /d /c $command
    exit $LASTEXITCODE
}

$dllSource = Join-Path $root 'TaskbarTap.cpp'
$hostSource = Join-Path $root 'TaskbarTapHost.cpp'
$defFile = Join-Path $root 'TaskbarTap.def'
$idlSource = Join-Path $root 'TaskbarTap.idl'
$iidSource = Join-Path $generated 'TaskbarTap_i.c'
$typeLibrary = Join-Path $out 'TaskbarTap.tlb'
$resourceSource = Join-Path $root 'TaskbarTap.rc'
$resourceFile = Join-Path $out 'TaskbarTap.res'

Push-Location $root
try {
    midl.exe /nologo /env x64 /h (Join-Path $generated 'TaskbarTap_h.h') /iid $iidSource /tlb $typeLibrary $idlSource
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    rc.exe /nologo /fo $resourceFile $resourceSource
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}
finally {
    Pop-Location
}

cl.exe /nologo /std:c++20 /EHsc /DUNICODE /D_UNICODE /LD $dllSource $iidSource $resourceFile /Fe:(Join-Path $out 'TaskbarTap.dll') /link /DEF:$defFile windowsapp.lib runtimeobject.lib ole32.lib oleaut32.lib user32.lib
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

cl.exe /nologo /std:c++20 /EHsc /DUNICODE /D_UNICODE $hostSource /Fe:(Join-Path $out 'TaskbarTapHost.exe') /link user32.lib ole32.lib
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

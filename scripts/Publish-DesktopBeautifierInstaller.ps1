param(
    [string]$Configuration = "Release",
    [string]$Version = "",
    [switch]$SkipTests,
    [switch]$OpenOutputFolder
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest

$repoRoot = Split-Path -Parent $PSScriptRoot
$solutionPath = Join-Path $repoRoot "DesktopBeautifier.sln"
$projectPath = Join-Path $repoRoot "src\DesktopBeautifier.App\DesktopBeautifier.App.csproj"
$publishDir = Join-Path $repoRoot "publish\DesktopBeautifier-win-x64"
$installerScript = Join-Path $repoRoot "installer\DesktopBeautifier.iss"
$installerOutputDir = Join-Path $repoRoot "publish\installer"

function Resolve-InnoCompiler {
    $command = Get-Command "iscc.exe" -ErrorAction SilentlyContinue
    if ($null -ne $command) {
        return $command.Source
    }

    $candidatePaths = @(
        (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe"),
        "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
        "C:\Program Files\Inno Setup 6\ISCC.exe"
    )

    foreach ($candidatePath in $candidatePaths) {
        if (Test-Path -LiteralPath $candidatePath) {
            return $candidatePath
        }
    }

    throw "未找到 iscc.exe。请先安装 Inno Setup 6，并确认 ISCC.exe 位于 PATH 或默认安装目录。"
}

function Resolve-PackageVersion {
    if (-not [string]::IsNullOrWhiteSpace($Version)) {
        return $Version.Trim()
    }

    [xml]$project = Get-Content -LiteralPath $projectPath
    foreach ($propertyName in @("Version", "VersionPrefix", "FileVersion", "AssemblyVersion")) {
        $node = $project.SelectSingleNode("//PropertyGroup/$propertyName")
        if ($null -ne $node -and -not [string]::IsNullOrWhiteSpace($node.InnerText)) {
            return $node.InnerText.Trim()
        }
    }

    return "1.0.0"
}

function ConvertTo-SafeFileNamePart {
    param([string]$Value)

    $invalidChars = [System.IO.Path]::GetInvalidFileNameChars()
    $safeValue = $Value
    foreach ($invalidChar in $invalidChars) {
        $safeValue = $safeValue.Replace($invalidChar, "-")
    }

    return $safeValue.Trim()
}

Push-Location $repoRoot
try {
    $packageVersion = Resolve-PackageVersion
    $safePackageVersion = ConvertTo-SafeFileNamePart $packageVersion
    if ([string]::IsNullOrWhiteSpace($safePackageVersion)) {
        throw "版本号为空，无法生成带版本号的安装包。"
    }

    $installerOutput = Join-Path $installerOutputDir "DesktopBeautifierSetup-$safePackageVersion-x64.exe"
    Write-Host "本次出包版本：$packageVersion"

    if ($SkipTests) {
        Write-Host "已跳过测试。"
    }
    else {
        Write-Host "运行 Release 测试..."
        dotnet test $solutionPath --configuration $Configuration --no-restore
        if ($LASTEXITCODE -ne 0) {
            throw "测试失败，已停止出包。退出码：$LASTEXITCODE"
        }
    }

    Write-Host "发布 win-x64 自包含单文件程序..."
    dotnet publish $projectPath `
        --configuration $Configuration `
        --runtime win-x64 `
        --self-contained true `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:EnableCompressionInSingleFile=true `
        -p:DebugType=None `
        -p:DebugSymbols=false `
        -p:Version=$packageVersion `
        --output $publishDir

    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish 失败，退出码：$LASTEXITCODE"
    }

    $publishedExe = Join-Path $publishDir "DesktopBeautifier.exe"
    if (-not (Test-Path -LiteralPath $publishedExe)) {
        throw "发布完成后没有找到 $publishedExe"
    }

    $innoCompiler = Resolve-InnoCompiler

    Write-Host "生成 Inno Setup 安装包..."
    & $innoCompiler "/DAppVersion=""$packageVersion""" $installerScript
    if ($LASTEXITCODE -ne 0) {
        throw "Inno Setup 打包失败，退出码：$LASTEXITCODE"
    }

    if (-not (Test-Path -LiteralPath $installerOutput)) {
        throw "打包完成后没有找到 $installerOutput"
    }

    Write-Host "安装包已生成：$installerOutput"

    if ($OpenOutputFolder) {
        Write-Host "打开安装包输出目录..."
        Start-Process -FilePath $installerOutputDir
    }
}
finally {
    Pop-Location
}

param(
    [string]$Configuration = "Release",
    [string]$Version = "",
    [int]$RestoreRetryCount = 2,
    [switch]$SkipTests,
    [switch]$OpenOutputFolder,
    [switch]$SkipCertificateImport,
    [switch]$NoAutoRecovery
)

$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest

$repoRoot = Split-Path -Parent $PSScriptRoot
$solutionPath = Join-Path $repoRoot "DesktopBeautifier.sln"
$projectPath = Join-Path $repoRoot "src\DesktopBeautifier.App\DesktopBeautifier.App.csproj"
$propsPath = Join-Path $repoRoot "Directory.Build.props"
$localDevCertificatePath = Join-Path $repoRoot "DesktopBeautifier-LocalDev.cer"
$publishDir = Join-Path $repoRoot "publish\DesktopBeautifier-win-x64"
$singlePublishDir = Join-Path $repoRoot "publish\DesktopBeautifier-single"
$installerScript = Join-Path $repoRoot "installer\DesktopBeautifier.iss"
$installerOutputDir = Join-Path $repoRoot "publish\installer"

function Show-PrerequisiteInstallPrompt {
    param(
        [string]$Title,
        [string]$Message
    )

    try {
        Add-Type -AssemblyName System.Windows.Forms
        $result = [System.Windows.Forms.MessageBox]::Show(
            $Message,
            $Title,
            [System.Windows.Forms.MessageBoxButtons]::YesNo,
            [System.Windows.Forms.MessageBoxIcon]::Warning)
        return $result -eq [System.Windows.Forms.DialogResult]::Yes
    }
    catch {
        Write-Host $Title
        Write-Host $Message
        $answer = Read-Host "是否现在安装？请输入 Y 或 N"
        return $answer -match '^(Y|y|Yes|yes)$'
    }
}

function Invoke-WingetInstall {
    param(
        [string]$PackageId,
        [string]$PackageName,
        [string[]]$ExtraArguments = @()
    )

    $winget = Get-Command "winget.exe" -ErrorAction SilentlyContinue
    if ($null -eq $winget) {
        throw "未找到 winget.exe，无法自动安装 $PackageName。请手动安装后重新运行出包。"
    }

    $arguments = @(
        "install",
        "--id", $PackageId,
        "--exact",
        "--source", "winget",
        "--accept-package-agreements",
        "--accept-source-agreements"
    ) + $ExtraArguments

    Write-Host "正在安装 $PackageName，这可能需要联网和管理员权限..."
    & $winget.Source @arguments 2>&1 | ForEach-Object {
        Write-Host $_
    }
    if ($LASTEXITCODE -ne 0) {
        throw "$PackageName 安装失败，退出码：$LASTEXITCODE。请手动安装后重新运行出包。"
    }
}

function Resolve-VisualCppX64BuildEnvironment {
    $cl = Get-Command "cl.exe" -ErrorAction SilentlyContinue
    if ($null -ne $cl) {
        return $cl.Source
    }

    $candidatePaths = @(
        "C:\BuildTools\VC\Auxiliary\Build\vcvars64.bat"
    )

    $vswhere = "C:\Program Files (x86)\Microsoft Visual Studio\Installer\vswhere.exe"
    if (Test-Path -LiteralPath $vswhere) {
        $installPaths = @(& $vswhere -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath)
        foreach ($installPath in $installPaths) {
            if (-not [string]::IsNullOrWhiteSpace($installPath)) {
                $candidatePaths += Join-Path $installPath "VC\Auxiliary\Build\vcvars64.bat"
            }
        }
    }

    foreach ($candidatePath in $candidatePaths) {
        if (Test-Path -LiteralPath $candidatePath) {
            return $candidatePath
        }
    }

    return $null
}

function Ensure-VisualCppX64BuildEnvironment {
    $vcEnvironment = Resolve-VisualCppX64BuildEnvironment
    if (-not [string]::IsNullOrWhiteSpace($vcEnvironment)) {
        Write-Host "已找到 Visual C++ x64 构建环境：$vcEnvironment"
        return
    }

    $message = @"
打包需要先编译 native\TaskbarTap，但当前没有找到 Visual C++ x64 构建环境。

是否现在安装 Visual Studio 2022 Build Tools 的 C++ 桌面开发组件？

将通过 winget 安装：
Microsoft.VisualStudio.2022.BuildTools

安装可能需要联网、管理员权限，并且耗时较久。
"@

    if (-not (Show-PrerequisiteInstallPrompt -Title "缺少 Visual C++ x64 构建环境" -Message $message)) {
        throw "缺少 Visual C++ x64 构建环境，已停止出包。请安装 Visual Studio Build Tools，并勾选使用 C++ 的桌面开发后重试。"
    }

    Invoke-WingetInstall `
        -PackageId "Microsoft.VisualStudio.2022.BuildTools" `
        -PackageName "Visual Studio 2022 Build Tools" `
        -ExtraArguments @(
            "--override",
            "--quiet --wait --norestart --add Microsoft.VisualStudio.Workload.VCTools --includeRecommended"
        )

    $vcEnvironment = Resolve-VisualCppX64BuildEnvironment
    if ([string]::IsNullOrWhiteSpace($vcEnvironment)) {
        throw "Visual Studio Build Tools 已执行安装命令，但仍未找到 Visual C++ x64 构建环境。请重新打开终端或重启电脑后再出包。"
    }

    Write-Host "Visual C++ x64 构建环境已就绪：$vcEnvironment"
}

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

    $message = @"
打包安装包需要 Inno Setup 6，但当前没有找到 iscc.exe。

是否现在安装 Inno Setup？

将通过 winget 安装：
JRSoftware.InnoSetup

安装可能需要联网和管理员权限。
"@

    if (-not (Show-PrerequisiteInstallPrompt -Title "缺少 Inno Setup 6" -Message $message)) {
        throw "未找到 iscc.exe，已停止出包。请先安装 Inno Setup 6，并确认 ISCC.exe 位于 PATH 或默认安装目录。"
    }

    Invoke-WingetInstall -PackageId "JRSoftware.InnoSetup" -PackageName "Inno Setup 6"

    foreach ($candidatePath in $candidatePaths) {
        if (Test-Path -LiteralPath $candidatePath) {
            return $candidatePath
        }
    }

    $command = Get-Command "iscc.exe" -ErrorAction SilentlyContinue
    if ($null -ne $command) {
        return $command.Source
    }

    throw "Inno Setup 已执行安装命令，但仍未找到 iscc.exe。请重新打开终端或重启电脑后再出包。"
}

function Resolve-PackageVersion {
    if (-not [string]::IsNullOrWhiteSpace($Version)) {
        return $Version.Trim()
    }

    if (Test-Path -LiteralPath $propsPath) {
        [xml]$props = Get-Content -LiteralPath $propsPath
        $properties = @{}
        $propertyGroups = $props.SelectNodes("//PropertyGroup")

        foreach ($propertyGroup in $propertyGroups) {
            foreach ($property in $propertyGroup.ChildNodes) {
                if ($property.NodeType -eq [System.Xml.XmlNodeType]::Element) {
                    $properties[$property.Name] = $property.InnerText.Trim()
                }
            }
        }

        foreach ($propertyName in @("ProductVersion", "Version", "VersionPrefix")) {
            if ($properties.ContainsKey($propertyName) -and -not [string]::IsNullOrWhiteSpace($properties[$propertyName])) {
                return Expand-VersionProperty -Properties $properties -Value $properties[$propertyName]
            }
        }
    }

    return "1.1.2.21"
}

function Expand-VersionProperty {
    param(
        [hashtable]$Properties,
        [string]$Value
    )

    $expandedValue = $Value
    for ($attempt = 0; $attempt -lt 10; $attempt++) {
        $matches = [regex]::Matches($expandedValue, '\$\((?<Name>[A-Za-z0-9_.-]+)\)')
        if ($matches.Count -eq 0) {
            return $expandedValue.Trim()
        }

        foreach ($match in $matches) {
            $referencedPropertyName = $match.Groups["Name"].Value
            if ($Properties.ContainsKey($referencedPropertyName)) {
                $expandedValue = $expandedValue.Replace($match.Value, $Properties[$referencedPropertyName])
            }
        }
    }

    return $expandedValue.Trim()
}

function Assert-FourPartVersion {
    param([string]$Value)

    if ($Value -notmatch '^\d+\.\d+\.\d+\.\d+$') {
        throw "版本号必须是四段数字格式，例如 1.1.1.9。当前值：$Value"
    }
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

function Test-CertificateStoreContains {
    param(
        [string]$StoreName,
        [string]$Thumbprint
    )

    $store = [System.Security.Cryptography.X509Certificates.X509Store]::new(
        $StoreName,
        [System.Security.Cryptography.X509Certificates.StoreLocation]::CurrentUser)

    try {
        $store.Open([System.Security.Cryptography.X509Certificates.OpenFlags]::ReadOnly)
        return @($store.Certificates | Where-Object { $_.Thumbprint -eq $Thumbprint }).Count -gt 0
    }
    finally {
        $store.Close()
    }
}

function Add-CertificateToCurrentUserStore {
    param(
        [System.Security.Cryptography.X509Certificates.X509Certificate2]$Certificate,
        [string]$StoreName
    )

    if (Test-CertificateStoreContains -StoreName $StoreName -Thumbprint $Certificate.Thumbprint) {
        Write-Host "证书已存在于 CurrentUser\$StoreName：$($Certificate.Thumbprint)"
        return
    }

    Write-Host "导入证书到 CurrentUser\$StoreName：$($Certificate.Thumbprint)"
    $store = [System.Security.Cryptography.X509Certificates.X509Store]::new(
        $StoreName,
        [System.Security.Cryptography.X509Certificates.StoreLocation]::CurrentUser)

    try {
        $store.Open([System.Security.Cryptography.X509Certificates.OpenFlags]::ReadWrite)
        $store.Add($Certificate)
    }
    catch {
        throw "无法导入证书到 CurrentUser\$StoreName。请确认当前用户允许写入证书库，或手动双击 DesktopBeautifier-LocalDev.cer 导入后重试。原始错误：$($_.Exception.Message)"
    }
    finally {
        $store.Close()
    }
}

function Ensure-LocalDevelopmentCertificate {
    if ($SkipCertificateImport) {
        Write-Host "已跳过本地开发证书导入。"
        return
    }

    if (-not (Test-Path -LiteralPath $localDevCertificatePath)) {
        throw "未找到本地开发证书：$localDevCertificatePath。请把 DesktopBeautifier-LocalDev.cer 放在仓库根目录，或使用 -SkipCertificateImport 跳过导入。"
    }

    $certificate = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new($localDevCertificatePath)
    Add-CertificateToCurrentUserStore -Certificate $certificate -StoreName "Root"
    Add-CertificateToCurrentUserStore -Certificate $certificate -StoreName "TrustedPublisher"
}

function Invoke-DotNetCommand {
    param([string[]]$Arguments)

    $output = & dotnet @Arguments 2>&1
    $exitCode = $LASTEXITCODE

    foreach ($line in $output) {
        Write-Host $line
    }

    return [pscustomobject]@{
        ExitCode = $exitCode
        Output = ($output -join [Environment]::NewLine)
    }
}

function Test-NuGetSourceFailure {
    param([string]$Output)

    return $Output -match "NU1301" `
        -or $Output -match "api\.nuget\.org" `
        -or $Output -match "无法加载源" `
        -or $Output -match "Unable to load the service index"
}

function Invoke-DotNetRestore {
    $attemptCount = [Math]::Max(1, $RestoreRetryCount)
    $restoreArguments = @("restore", $solutionPath, "--runtime", "win-x64")
    $lastResult = $null

    for ($attempt = 1; $attempt -le $attemptCount; $attempt++) {
        Write-Host "还原 NuGet 包（第 $attempt/$attemptCount 次）..."
        $lastResult = Invoke-DotNetCommand -Arguments $restoreArguments

        if ($lastResult.ExitCode -eq 0) {
            return
        }

        if ($attempt -lt $attemptCount -and (Test-NuGetSourceFailure -Output $lastResult.Output)) {
            Write-Host "NuGet 源暂时不可用，稍后重试..."
            Start-Sleep -Seconds 3
        }
    }

    if ($null -ne $lastResult -and (Test-NuGetSourceFailure -Output $lastResult.Output)) {
        Write-Host "在线 NuGet 源不可用，尝试使用本地缓存忽略失败源..."
        $cacheResult = Invoke-DotNetCommand -Arguments ($restoreArguments + "--ignore-failed-sources")
        if ($cacheResult.ExitCode -eq 0) {
            return
        }

        throw "NuGet 包还原失败，已停止出包。这不是证书问题，而是无法访问 NuGet 源（例如 NU1301 / api.nuget.org）。请检查网络、代理、防火墙或先在联网环境完成 dotnet restore 后重试。退出码：$($cacheResult.ExitCode)"
    }

    throw "NuGet 包还原失败，已停止出包。请先运行 dotnet restore 查看完整错误。退出码：$($lastResult.ExitCode)"
}

function Stop-DesktopBeautifierProcesses {
    $processNames = @("DesktopBeautifier", "TaskbarTapHost")

    foreach ($processName in $processNames) {
        $processes = @(Get-Process -Name $processName -ErrorAction SilentlyContinue)
        if ($processes.Count -eq 0) {
            continue
        }

        Write-Host "关闭正在运行的 $processName 进程..."
        foreach ($process in $processes) {
            try {
                if ($process.MainWindowHandle -ne [IntPtr]::Zero) {
                    [void]$process.CloseMainWindow()
                }
            }
            catch {
                Write-Host "无法向 $processName 发送关闭请求，将强制结束。"
            }
        }

        Start-Sleep -Milliseconds 800

        foreach ($process in $processes) {
            try {
                $process.Refresh()
                if (-not $process.HasExited) {
                    Stop-Process -Id $process.Id -Force -ErrorAction Stop
                }
            }
            catch [System.InvalidOperationException] {
            }
        }
    }
}

function Restart-ExplorerShell {
    Write-Host "重启 Explorer 以释放 TaskbarTap.dll..."
    $explorerProcesses = @(Get-Process -Name "explorer" -ErrorAction SilentlyContinue)
    foreach ($process in $explorerProcesses) {
        Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
    }

    Start-Sleep -Seconds 2
    Start-Process -FilePath "explorer.exe" | Out-Null
    Start-Sleep -Seconds 3
}

function Test-TaskbarTapLockFailure {
    param(
        [string]$Path,
        [System.Management.Automation.ErrorRecord]$ErrorRecord
    )

    $taskbarTapPath = Join-Path $Path "native\TaskbarTap.dll"
    if (-not (Test-Path -LiteralPath $taskbarTapPath)) {
        return $false
    }

    $message = $ErrorRecord.Exception.Message
    return $message -like "*TaskbarTap.dll*" -or $message -like "*访问被拒绝*" -or $message -like "*Access*denied*"
}

function Clear-SinglePublishDirectory {
    param([string]$Path)

    if (-not (Test-Path -LiteralPath $Path)) {
        return
    }

    $maxAttempts = if ($NoAutoRecovery) { 1 } else { 2 }

    for ($attempt = 1; $attempt -le $maxAttempts; $attempt++) {
        try {
            Remove-Item -LiteralPath $Path -Recurse -Force
            return
        }
        catch {
            if ($attempt -lt $maxAttempts -and (Test-TaskbarTapLockFailure -Path $Path -ErrorRecord $_)) {
                Write-Host "single 发布目录被占用，准备自动恢复后重试..."
                Stop-DesktopBeautifierProcesses
                Restart-ExplorerShell
                continue
            }

            $taskbarTapPath = Join-Path $Path "native\TaskbarTap.dll"
            if (Test-Path -LiteralPath $taskbarTapPath) {
                throw "无法清理 single 发布目录。TaskbarTap.dll 可能仍被 Explorer 加载；请先退出 Desktop Beautifier，必要时重启 Explorer 后重试。原始错误：$($_.Exception.Message)"
            }

            throw
        }
    }
}

Push-Location $repoRoot
try {
    Ensure-LocalDevelopmentCertificate

    if (-not $NoAutoRecovery) {
        Stop-DesktopBeautifierProcesses
    }

    $packageVersion = Resolve-PackageVersion
    Assert-FourPartVersion $packageVersion
    $safePackageVersion = ConvertTo-SafeFileNamePart $packageVersion
    if ([string]::IsNullOrWhiteSpace($safePackageVersion)) {
        throw "版本号为空，无法生成带版本号的安装包。"
    }

    $installerOutput = Join-Path $installerOutputDir "DesktopBeautifierSetup-$safePackageVersion-x64.exe"
    Write-Host "本次出包版本：$packageVersion"

    Ensure-VisualCppX64BuildEnvironment

    Invoke-DotNetRestore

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
        --no-restore `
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

    Write-Host "同步 single 发布目录..."
    Clear-SinglePublishDirectory $singlePublishDir
    New-Item -ItemType Directory -Force -Path $singlePublishDir | Out-Null
    Copy-Item -LiteralPath (Join-Path $publishDir "DesktopBeautifier.exe") -Destination $singlePublishDir -Force
    $publishedNativeDir = Join-Path $publishDir "native"
    if (Test-Path -LiteralPath $publishedNativeDir) {
        Copy-Item -LiteralPath $publishedNativeDir -Destination $singlePublishDir -Recurse -Force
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



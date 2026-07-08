# GitHub Release 自动出包说明

本文说明 DesktopBeautifier 的 GitHub Release 自动打包流程，以及它和本地打包脚本、预装软件、证书的关系。

## 当前目标

- 本地仍然使用 `Build-DesktopBeautifierInstaller.cmd` 双击出包。
- GitHub Actions 使用同一个核心脚本 `scripts/Publish-DesktopBeautifierInstaller.ps1` 出包。
- GitHub Release 附件提供 `DesktopBeautifierSetup-<版本号>-x64.exe`，方便其他设备下载。
- GitHub tag 默认附带的 `Source code.zip` 和 `Source code.tar.gz` 可以忽略，它们不是安装包。

## GitHub Actions 流程

workflow 文件位于 `.github/workflows/release.yml`。

触发方式：

- 手动触发：在 GitHub 仓库的 Actions 页面运行 `Desktop Beautifier Release`。
- tag 触发：推送 `v<四段版本号>` 格式的 tag，例如 `v1.1.2.16`。

tag 触发时，tag 必须和 `Directory.Build.props` 中的产品版本一致。例如产品版本是 `1.1.2.16` 时，只接受 `v1.1.2.16`。

流水线步骤：

1. 拉取仓库代码。
2. 使用 `actions/setup-dotnet@v4` 准备 `.NET 8`。
3. 使用 `choco install innosetup --no-progress -y` 安装 Inno Setup。
4. 从 `Directory.Build.props` 读取四段产品版本号。
5. 调用 `scripts/Publish-DesktopBeautifierInstaller.ps1` 生成安装包。
6. 上传 workflow artifact。
7. 使用 `softprops/action-gh-release@v2` 创建或更新 GitHub Release，并上传安装包附件。

## 和本地脚本的关系

CI 不重新实现打包逻辑，只调用本地已经验证过的脚本：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass `
  -File .\scripts\Publish-DesktopBeautifierInstaller.ps1 `
  -Version "<版本号>" `
  -RestoreRetryCount 3 `
  -SkipCertificateImport `
  -NoAutoRecovery
```

其中：

- `-Version` 保证 Release 附件、安装包文件名和程序集版本一致。
- `-SkipCertificateImport` 表示 CI 阶段暂不导入本地开发证书。
- `-NoAutoRecovery` 表示 CI 阶段不需要关闭本机进程或重启 Explorer。

## 预装软件

本地出包需要准备：

- `.NET 8 SDK`
- Visual Studio Build Tools / Windows SDK
- Inno Setup 6

GitHub Actions 会自动准备：

- `.NET 8`：通过 `actions/setup-dotnet@v4`。
- Inno Setup：通过 Chocolatey 安装。
- Visual Studio / Windows SDK：使用 `windows-latest` runner 自带环境。

如果后续 GitHub runner 的 Windows SDK 版本变化导致 native 编译失败，应优先在 workflow 中补充明确的 Visual Studio Build Tools 组件安装步骤，而不是改应用代码。

## 证书策略

当前 workflow 是未签名自动出包流程。

`DesktopBeautifier-LocalDev.cer` 只能用于本地开发信任，它没有私钥，不能给 `DesktopBeautifier.exe` 或安装包做正式代码签名。

正式代码签名需要后续准备 `.pfx` 或云签名服务，并把敏感信息放入 GitHub Secrets，例如：

- `SIGNING_CERT_BASE64`
- `SIGNING_CERT_PASSWORD`

接入正式签名时，应在 workflow 中临时还原证书，使用 `signtool.exe` 依次签名：

1. `publish\DesktopBeautifier-win-x64\DesktopBeautifier.exe`
2. `publish\installer\DesktopBeautifierSetup-<版本号>-x64.exe`

证书私钥不得提交到仓库。

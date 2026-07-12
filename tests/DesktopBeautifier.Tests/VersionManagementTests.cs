using System.Xml.Linq;
using DesktopBeautifier.Models;

namespace DesktopBeautifier.Tests;

public sealed class VersionManagementTests
{
    [Fact]
    public void DirectoryBuildProps_DefinesSingleProductVersionSource()
    {
        var repoRoot = FindRepoRoot();
        var propsPath = Path.Combine(repoRoot, "Directory.Build.props");

        Assert.True(File.Exists(propsPath), "根目录必须存在 Directory.Build.props 作为产品版本单一来源。");

        var properties = LoadFirstPropertyGroup(propsPath);
        Assert.Equal("1.1.2", properties["VersionPrefix"]);
        Assert.Equal("39", properties["VersionRevision"]);
        Assert.Equal("$(VersionPrefix).$(VersionRevision)", properties["ProductVersion"]);
        Assert.Equal("$(ProductVersion)", properties["Version"]);
        Assert.Equal("$(ProductVersion)", properties["AssemblyVersion"]);
        Assert.Equal("$(ProductVersion)", properties["FileVersion"]);
        Assert.Equal("$(ProductVersion)", properties["InformationalVersion"]);
        Assert.Equal("false", properties["IncludeSourceRevisionInInformationalVersion"]);
    }

    [Fact]
    public void PublishScript_ReadsVersionFromDirectoryBuildPropsBeforeFallback()
    {
        var repoRoot = FindRepoRoot();
        var scriptPath = Path.Combine(repoRoot, "scripts", "Publish-DesktopBeautifierInstaller.ps1");
        var script = File.ReadAllText(scriptPath);

        Assert.Contains("Directory.Build.props", script);
        Assert.Contains("$propsPath", script);
        Assert.Contains("\"ProductVersion\", \"Version\", \"VersionPrefix\"", script);
        Assert.Contains("Expand-VersionProperty", script);
        Assert.Contains("Assert-FourPartVersion", script);
        Assert.Contains("return \"1.1.2.23\"", script);
    }

    [Fact]
    public void PublishScript_ReportsLockedTaskbarTapFilesWhenSingleDirectoryCannotBeCleaned()
    {
        var repoRoot = FindRepoRoot();
        var scriptPath = Path.Combine(repoRoot, "scripts", "Publish-DesktopBeautifierInstaller.ps1");
        var script = File.ReadAllText(scriptPath);

        Assert.Contains("Clear-SinglePublishDirectory", script);
        Assert.Contains("TaskbarTap.dll 可能仍被 Explorer 加载", script);
    }

    [Fact]
    public void PublishScript_ImportsLocalDevelopmentCertificateForPackaging()
    {
        var repoRoot = FindRepoRoot();
        var scriptPath = Path.Combine(repoRoot, "scripts", "Publish-DesktopBeautifierInstaller.ps1");
        var script = File.ReadAllText(scriptPath);

        Assert.Contains("DesktopBeautifier-LocalDev.cer", script);
        Assert.Contains("Ensure-LocalDevelopmentCertificate", script);
        Assert.Contains("SkipCertificateImport", script);
        Assert.Contains("Root", script);
        Assert.Contains("TrustedPublisher", script);
    }

    [Fact]
    public void PublishScript_RestoresNuGetPackagesBeforeTestsAndReportsSourceFailures()
    {
        var repoRoot = FindRepoRoot();
        var scriptPath = Path.Combine(repoRoot, "scripts", "Publish-DesktopBeautifierInstaller.ps1");
        var script = File.ReadAllText(scriptPath);

        Assert.Contains("RestoreRetryCount", script);
        Assert.Contains("Invoke-DotNetRestore", script);
        Assert.Contains("--ignore-failed-sources", script);
        Assert.Contains("NU1301", script);
        Assert.Contains("NuGet 包还原失败", script);
        Assert.Contains("dotnet test $solutionPath --configuration $Configuration --no-restore", script);
        Assert.Contains("dotnet publish $projectPath", script);
        Assert.Contains("--no-restore", script);
    }

    [Fact]
    public void GitHubReleaseWorkflow_ReusesInstallerScriptAndPublishesReleaseAsset()
    {
        var repoRoot = FindRepoRoot();
        var workflowPath = Path.Combine(repoRoot, ".github", "workflows", "release.yml");

        Assert.True(File.Exists(workflowPath), "必须存在 GitHub Release 自动出包 workflow。");

        var workflow = File.ReadAllText(workflowPath);

        Assert.Contains("workflow_dispatch", workflow);
        Assert.Contains("push:", workflow);
        Assert.Contains("tags:", workflow);
        Assert.Contains("v*", workflow);
        Assert.Contains("contents: write", workflow);
        Assert.Contains("windows-latest", workflow);
        Assert.Contains("actions/checkout@v7", workflow);
        Assert.Contains("actions/setup-dotnet@v5", workflow);
        Assert.Contains("dotnet-version: '8.x'", workflow);
        Assert.Contains("choco install innosetup", workflow);
        Assert.Contains("Publish-DesktopBeautifierInstaller.ps1", workflow);
        Assert.Contains("-SkipCertificateImport", workflow);
        Assert.Contains("-NoAutoRecovery", workflow);
        Assert.Contains("DesktopBeautifierSetup-*-x64.exe", workflow);
        Assert.Contains("$($installer.FullName)", workflow);
        Assert.DoesNotContain("$relativePath", workflow);
        Assert.Contains("actions/upload-artifact@v7", workflow);
        Assert.Contains("if: always()", workflow);
        Assert.Contains("publish/ci/*.log", workflow);
        Assert.Contains("gh release view", workflow);
        Assert.Contains("gh release upload", workflow);
        Assert.Contains("gh release create", workflow);
        Assert.Contains("--clobber", workflow);
        Assert.DoesNotContain("softprops/action-gh-release@v2", workflow);
        Assert.Contains("自动构建的 Desktop Beautifier x64 安装包。", workflow);
        Assert.Contains("- 版本：$version", workflow);
        Assert.Contains("- 运行环境：Windows x64", workflow);
        Assert.Contains("- .NET：自包含，目标设备无需预装 .NET", workflow);
        Assert.Contains("- 签名：当前流程未启用正式代码签名", workflow);
        Assert.DoesNotContain("Automated Desktop Beautifier x64 installer build.", workflow);
        Assert.DoesNotContain("- Version: $version", workflow);
        Assert.DoesNotContain("- Runtime: Windows x64", workflow);
        Assert.DoesNotContain("- Signing: formal code signing is not enabled yet", workflow);
    }

    [Fact]
    public void AppConfigVersion_RemainsConfigurationSchemaVersion()
    {
        var config = AppConfig.CreateDefault();

        Assert.Equal(8, config.Version);
    }

    private static Dictionary<string, string> LoadFirstPropertyGroup(string propsPath)
    {
        var document = XDocument.Load(propsPath);
        var propertyGroup = document.Root?.Element("PropertyGroup");

        Assert.NotNull(propertyGroup);

        return propertyGroup
            .Elements()
            .ToDictionary(element => element.Name.LocalName, element => element.Value);
    }

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "DesktopBeautifier.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("未找到包含 DesktopBeautifier.sln 的仓库根目录。");
    }
}

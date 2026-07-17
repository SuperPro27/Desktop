using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopFenceEnhancementHostTests
{
    [Fact]
    public void OffMode_DoesNotActivateOrReportFailure()
    {
        using var host = new FailSoftDesktopFenceEnhancementHost();

        Assert.False(host.Start("off"));
        Assert.False(host.IsActive);
        Assert.Null(host.LastError);
    }

    [Fact]
    public void ExperimentalModeWithoutValidatedNativeHost_FailsSoft()
    {
        using var host = new FailSoftDesktopFenceEnhancementHost();

        Assert.False(host.Start("experimental"));
        Assert.False(host.IsActive);
        Assert.NotNull(host.LastError);
        host.RestoreAllIcons();
        Assert.False(host.IsActive);
    }

    [Fact]
    public void ActiveHost_WritesStableIdentitiesAndRestores()
    {
        var commands = new List<IReadOnlyList<string>>();
        var statePath = Path.Combine(Path.GetTempPath(), $"fence-members-{Guid.NewGuid():N}.txt");
        try
        {
            using var host = new DesktopFenceEnhancementHost(
                "fake-host.exe",
                statePath,
                arguments =>
                {
                    commands.Add(arguments.ToList());
                    return true;
                });

            Assert.True(host.Start("on"));
            Assert.True(host.ApplyHiddenMembers([@"C:\Desktop\b.txt", @"C:\Desktop\a.txt"]));
            Assert.Equal(
                [@"C:\Desktop\a.txt", @"C:\Desktop\b.txt"],
                File.ReadAllLines(statePath),
                StringComparer.OrdinalIgnoreCase);

            host.RestoreAllIcons();
            Assert.Contains(commands, command => command.SequenceEqual(["restore"]));
        }
        finally
        {
            File.Delete(statePath);
            File.Delete(statePath + ".tmp");
        }
    }

    [Fact]
    public void NativeLayout_RejectsDuplicateAndOlderGeneration()
    {
        var statePath = Path.Combine(Path.GetTempPath(), $"fence-layout-{Guid.NewGuid():N}.txt");
        try
        {
            using var host = new DesktopFenceEnhancementHost(
                "fake-host.exe",
                statePath,
                _ => true);
            Assert.True(host.Start("native-layout"));

            var current = new NativeFenceLayoutState(8, [], []);
            Assert.True(host.ApplyMemberLayout(current).Succeeded);
            Assert.False(host.ApplyMemberLayout(current).Succeeded);
            Assert.False(host.ApplyMemberLayout(new NativeFenceLayoutState(7, [], [])).Succeeded);
            Assert.Contains("generation", host.LastError, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            File.Delete(statePath + ".layout");
            File.Delete(statePath + ".layout.tmp");
        }
    }

    [Fact]
    public void ShellProxy_WritesVersionedIdentitySetAndRejectsOldGeneration()
    {
        var statePath = Path.Combine(Path.GetTempPath(), $"fence-member-view-{Guid.NewGuid():N}.txt");
        try
        {
            using var host = new DesktopFenceEnhancementHost("fake-host.exe", statePath, _ => true);
            Assert.True(host.Start("shell-proxy"));

            var state = new DesktopFenceMemberViewState(
                12,
                [@"C:\Desktop\b.txt", @"C:\Desktop\a.txt", @"C:\Desktop\A.txt"]);
            var result = host.ApplyMembers(state);

            Assert.True(result.Succeeded);
            var lines = File.ReadAllLines(statePath + ".members");
            Assert.Equal("V\t4\t12", lines[0]);
            Assert.Equal(3, lines.Length);
            Assert.False(host.ApplyMembers(state).Succeeded);
            Assert.True(host.ApplyMembers(new DesktopFenceMemberViewState(
                13,
                [@"C:\Desktop\a.txt", @"C:\Desktop\b.txt"])).Succeeded);
        }
        finally
        {
            File.Delete(statePath + ".members");
            File.Delete(statePath + ".members.tmp");
        }
    }

    [Fact]
    public void ShellProxy_SameMembersWithNewGenerationStillSendsNativeTransaction()
    {
        var commands = new List<IReadOnlyList<string>>();
        var statePath = Path.Combine(Path.GetTempPath(), $"fence-member-view-{Guid.NewGuid():N}.txt");
        try
        {
            using var host = new DesktopFenceEnhancementHost(
                "fake-host.exe",
                statePath,
                arguments =>
                {
                    commands.Add(arguments.ToList());
                    return true;
                });
            Assert.True(host.Start("shell-proxy"));

            Assert.True(host.ApplyMembers(new DesktopFenceMemberViewState(1, [@"C:\Desktop\a.txt"])).Succeeded);
            Assert.True(host.ApplyMembers(new DesktopFenceMemberViewState(2, [@"C:\Desktop\a.txt"])).Succeeded);

            Assert.Equal(2, commands.Count(command => command[0] == "members"));
        }
        finally
        {
            File.Delete(statePath + ".members");
            File.Delete(statePath + ".members.tmp");
        }
    }
}

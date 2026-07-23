namespace DesktopBeautifier.Tests;

public sealed class NativeFenceTapSafetyTests
{
    [Fact]
    public void Tap_DoesNotBlockExplorerPositionOrRefreshMessages()
    {
        var source = ReadTapSource();

        Assert.DoesNotContain("message == LVM_SETITEMPOSITION", source);
        Assert.DoesNotContain("g_viewMutationRedrawSuspended", source);
        Assert.DoesNotContain("CompactLooseItemsAfterProtectedSort", source);
        Assert.DoesNotContain("CDRF_SKIPDEFAULT", source);
        Assert.DoesNotContain("g_hiddenIndexes", source);
        Assert.Contains("ListView_DeleteItem", source);
        Assert.Contains("BeginMemberViewRefreshBarrier", source);
        Assert.Contains("kMemberViewQuietPeriodMilliseconds = 60", source);
        Assert.Contains("kShellViewRefreshCommand = 0x7103", source);
        Assert.Contains("message == WM_KEYDOWN && wParam == VK_F5", source);
        Assert.Contains("message == WM_COMMAND", source);
        Assert.Contains("status ", source);
        Assert.Contains("error busy members", source);
        Assert.Contains("kMemberViewProtocolBuild = 60", source);
        Assert.Contains("g_memberViewLeaseValid.store(false)", source);
        Assert.Contains("NotifyIdentitiesAvailable(identitiesToRestore)", source);
        Assert.DoesNotContain("requiresRefresh = RefreshDesktopView()", source);
    }

    private static string ReadTapSource()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var path = Path.Combine(directory.FullName, "native", "DesktopFenceTap", "DesktopFenceTap.cpp");
            if (File.Exists(path))
            {
                return File.ReadAllText(path);
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("未找到 DesktopFenceTap.cpp。");
    }
}

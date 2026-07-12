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

using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopFenceMemberViewIntegrationTests
{
    [Fact]
    public void IncrementalApplyAndRefresh_ParkMembersOutsideVisibleDesktop()
    {
        if (Environment.GetEnvironmentVariable("DESKTOP_BEAUTIFIER_MEMBER_VIEW_INTEGRATION") != "1")
        {
            return;
        }

        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var firstPath = Path.Combine(desktop, $"DesktopBeautifier-member-a-{Guid.NewGuid():N}.txt");
        var secondPath = Path.Combine(desktop, $"DesktopBeautifier-member-b-{Guid.NewGuid():N}.txt");
        var statePath = Path.Combine(Path.GetTempPath(), $"desktop-fence-members-{Guid.NewGuid():N}.txt");
        var hostPath = Path.Combine(AppContext.BaseDirectory, "native", "DesktopFenceTapHost.exe");
        var gateway = new NativeDesktopGateway();

        File.WriteAllText(firstPath, "member-a");
        File.WriteAllText(secondPath, "member-b");
        try
        {
            Assert.True(WaitUntil(() => ContainsIdentity(gateway, firstPath) && ContainsIdentity(gateway, secondPath)));
            Assert.True(TryGetPosition(gateway, firstPath, out var initialFirstPosition));
            Assert.True(TryGetPosition(gateway, secondPath, out var initialSecondPosition));
            var initialViewCount = GetDesktopListViewItemCount();
            Assert.True(initialViewCount > 1);
            using var host = new DesktopFenceEnhancementHost(hostPath, statePath, null);
            Assert.True(host.Start("shell-proxy"), host.LastError);

            var first = host.ApplyMembers(new DesktopFenceMemberViewState(1, [firstPath]));
            Assert.True(first.Succeeded, first.Error);
            Assert.True(WaitUntil(() => IsParked(gateway, firstPath, initialFirstPosition)));
            Assert.Equal(initialViewCount, GetDesktopListViewItemCount());
            Assert.True(File.Exists(firstPath));

            var incremental = host.ApplyMembers(new DesktopFenceMemberViewState(2, [firstPath, secondPath]));
            Assert.True(incremental.Succeeded, incremental.Error);
            Assert.True(
                WaitUntil(() =>
                    IsParked(gateway, firstPath, initialFirstPosition) &&
                    IsParked(gateway, secondPath, initialSecondPosition)),
                "增量加入后成员未停放到可见桌面之外。");
            Assert.Equal(initialViewCount, GetDesktopListViewItemCount());
            Assert.True(File.Exists(firstPath));
            Assert.True(File.Exists(secondPath));

            Assert.True(DesktopViewRefreshService.TryRefresh());
            Thread.Sleep(300);
            var reconciled = host.Reconcile();
            Assert.True(reconciled.Succeeded, reconciled.Error);
            Assert.True(
                WaitUntil(() =>
                    IsParked(gateway, firstPath, initialFirstPosition) &&
                    IsParked(gateway, secondPath, initialSecondPosition)),
                "刷新后成员未回到不可见停放区。");
            Assert.Equal(initialViewCount, GetDesktopListViewItemCount());

            host.RestoreAll();
            Assert.True(WaitUntil(() =>
                TryGetPosition(gateway, firstPath, out var firstPosition) &&
                TryGetPosition(gateway, secondPath, out var secondPosition) &&
                !IsFarFrom(firstPosition, initialFirstPosition) &&
                !IsFarFrom(secondPosition, initialSecondPosition)));
            Assert.True(ContainsIdentity(gateway, firstPath));
            Assert.True(ContainsIdentity(gateway, secondPath));
        }
        finally
        {
            File.Delete(firstPath);
            File.Delete(secondPath);
            File.Delete(statePath + ".members");
            File.Delete(statePath + ".members.tmp");
            DesktopViewRefreshService.TryRefresh();
        }
    }

    private static bool ContainsIdentity(NativeDesktopGateway gateway, string identity) =>
        gateway.TryGetSnapshot(out var snapshot) &&
        snapshot.Items.Any(item => string.Equals(
            NativeDesktopIdentity.Normalize(item.ShellIdentity),
            NativeDesktopIdentity.Normalize(identity),
            StringComparison.OrdinalIgnoreCase));

    private static bool TryGetPosition(
        NativeDesktopGateway gateway,
        string identity,
        out NativeDesktopPoint position)
    {
        position = default;
        if (!gateway.TryGetSnapshot(out var snapshot)) return false;
        var item = snapshot.Items.FirstOrDefault(candidate => string.Equals(
            NativeDesktopIdentity.Normalize(candidate.ShellIdentity),
            NativeDesktopIdentity.Normalize(identity),
            StringComparison.OrdinalIgnoreCase));
        if (item is null) return false;
        position = item.Position;
        return true;
    }

    private static bool IsParked(
        NativeDesktopGateway gateway,
        string identity,
        NativeDesktopPoint initialPosition) =>
        TryGetPosition(gateway, identity, out var position) &&
        IsFarFrom(position, initialPosition);

    private static bool IsFarFrom(
        NativeDesktopPoint position,
        NativeDesktopPoint initialPosition) =>
        Math.Abs(position.X - initialPosition.X) > 4000 ||
        Math.Abs(position.Y - initialPosition.Y) > 4000;

    private static int GetDesktopListViewItemCount()
    {
        var defView = FindDesktopDefView();
        var listView = FindWindowEx(defView, IntPtr.Zero, "SysListView32", null);
        return listView == IntPtr.Zero ? -1 : (int)SendMessage(listView, 0x1004, IntPtr.Zero, IntPtr.Zero);
    }

    private static IntPtr FindDesktopDefView()
    {
        var progman = FindWindow("Progman", null);
        var defView = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
        if (defView != IntPtr.Zero) return defView;

        IntPtr found = IntPtr.Zero;
        EnumWindows((window, _) =>
        {
            var candidate = FindWindowEx(window, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (candidate == IntPtr.Zero) return true;
            found = candidate;
            return false;
        }, IntPtr.Zero);
        return found;
    }

    private static bool WaitUntil(Func<bool> predicate, int timeoutMilliseconds = 5000)
    {
        var deadline = Environment.TickCount64 + timeoutMilliseconds;
        do
        {
            if (predicate()) return true;
            Thread.Sleep(50);
        }
        while (Environment.TickCount64 < deadline);
        return false;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr FindWindow(string className, string? windowName);

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr childAfter, string className, string? windowName);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr parameter);

    private delegate bool EnumWindowsCallback(IntPtr window, IntPtr parameter);
}

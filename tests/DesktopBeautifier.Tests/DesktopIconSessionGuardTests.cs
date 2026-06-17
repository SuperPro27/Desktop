using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class DesktopIconSessionGuardTests
{
    [Fact]
    public void MarkHidden_CreatesOpenSession()
    {
        var path = CreateTempStatePath();
        var guard = new DesktopIconSessionGuard(path);

        guard.MarkHidden();

        Assert.True(guard.HasOpenSession);
        File.Delete(path);
    }

    [Fact]
    public void RecoverIfNeeded_RestoresAndClearsOpenSession()
    {
        var path = CreateTempStatePath();
        var guard = new DesktopIconSessionGuard(path);
        guard.MarkHidden();
        var restored = false;

        var recovered = guard.RecoverIfNeeded(() => restored = true);

        Assert.True(recovered);
        Assert.True(restored);
        Assert.False(guard.HasOpenSession);
    }

    [Fact]
    public void RecoverIfNeeded_DoesNotRestoreWithoutOpenSession()
    {
        var guard = new DesktopIconSessionGuard(CreateTempStatePath());
        var restored = false;

        var recovered = guard.RecoverIfNeeded(() => restored = true);

        Assert.False(recovered);
        Assert.False(restored);
    }

    private static string CreateTempStatePath()
    {
        return Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.state");
    }
}

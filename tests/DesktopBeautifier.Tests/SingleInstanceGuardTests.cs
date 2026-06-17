using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class SingleInstanceGuardTests
{
    [Fact]
    public void TryAcquire_AllowsOnlyOneOwnerForSameName()
    {
        var name = $"DesktopBeautifier.Tests.{Guid.NewGuid():N}";
        using var first = SingleInstanceGuard.TryAcquire(name);
        var secondHasOwnership = false;
        var thread = new Thread(() =>
        {
            using var second = SingleInstanceGuard.TryAcquire(name);
            secondHasOwnership = second.HasOwnership;
        });

        thread.Start();
        thread.Join();
        Assert.True(first.HasOwnership);
        Assert.False(secondHasOwnership);
    }

    [Fact]
    public void Dispose_ReleasesOwnership()
    {
        var name = $"DesktopBeautifier.Tests.{Guid.NewGuid():N}";
        using (var first = SingleInstanceGuard.TryAcquire(name))
        {
            Assert.True(first.HasOwnership);
        }

        using var second = SingleInstanceGuard.TryAcquire(name);

        Assert.True(second.HasOwnership);
    }
}

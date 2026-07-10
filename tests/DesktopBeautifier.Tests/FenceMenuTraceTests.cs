using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class FenceMenuTraceTests
{
    [Fact]
    public void Write_WhenDiagnosticsDisabled_DoesNotCreateLogFile()
    {
        var directory = CreateTempDirectory();
        try
        {
            FenceMenuTrace.Configure(enabled: false, directory);

            FenceMenuTrace.Write("right click");

            Assert.False(File.Exists(Path.Combine(directory, "fence-menu-current.log")));
        }
        finally
        {
            FenceMenuTrace.Configure(enabled: false);
            DeleteDirectory(directory);
        }
    }

    [Fact]
    public async Task Write_WhenDiagnosticsEnabled_AppendsLogFile()
    {
        var directory = CreateTempDirectory();
        try
        {
            FenceMenuTrace.Configure(enabled: true, directory);

            FenceMenuTrace.Write("right click");
            await FenceMenuTrace.FlushAsync();

            var log = File.ReadAllText(Path.Combine(directory, "fence-menu-current.log"));
            Assert.Contains("right click", log);
        }
        finally
        {
            FenceMenuTrace.Configure(enabled: false);
            DeleteDirectory(directory);
        }
    }

    private static string CreateTempDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static void DeleteDirectory(string directory)
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}

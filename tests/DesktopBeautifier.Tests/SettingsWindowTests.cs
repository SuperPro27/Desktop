using System.Threading;
using DesktopBeautifier.Models;
using DesktopBeautifier.Views;

namespace DesktopBeautifier.Tests;

public sealed class SettingsWindowTests
{
    [Fact]
    public void Constructor_DoesNotSaveThemeWhileControlsInitialize()
    {
        var saveCount = 0;

        RunOnStaThread(() =>
        {
            var window = new SettingsWindow(AppConfig.CreateDefault(), () => saveCount++);
            window.Close();
        });

        Assert.Equal(0, saveCount);
    }

    private static void RunOnStaThread(Action action)
    {
        Exception? exception = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception caught)
            {
                exception = caught;
            }
        });

        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (exception is not null)
        {
            throw exception;
        }
    }
}

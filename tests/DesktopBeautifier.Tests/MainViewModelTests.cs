using DesktopBeautifier.Models;
using DesktopBeautifier.ViewModels;

namespace DesktopBeautifier.Tests;

public sealed class MainViewModelTests
{
    [Fact]
    public void AddFence_AddsViewModelAndBackingConfig()
    {
        var config = new AppConfig();
        var vm = new MainViewModel(config);

        var fence = vm.AddFence();

        Assert.Single(vm.Fences);
        Assert.Single(config.Fences);
        Assert.Equal(config.Fences[0].Id, fence.Id);
    }

    [Fact]
    public void RemoveFence_RemovesFenceButKeepsOriginalFile()
    {
        var file = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.txt");
        File.WriteAllText(file, "desktop item");

        try
        {
            var config = new AppConfig
            {
                Fences =
                [
                    new FenceConfig
                    {
                        Items =
                        [
                            new FenceItemConfig
                            {
                                Path = file,
                                DisplayName = Path.GetFileName(file),
                                Kind = "file"
                            }
                        ]
                    }
                ]
            };
            var vm = new MainViewModel(config);

            vm.RemoveFence(vm.Fences[0]);

            Assert.Empty(vm.Fences);
            Assert.Empty(config.Fences);
            Assert.True(File.Exists(file));
        }
        finally
        {
            File.Delete(file);
        }
    }
}

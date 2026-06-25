using DesktopBeautifier.Models;

namespace DesktopBeautifier.Tests;

public sealed class FenceItemConfigTests
{
    [Fact]
    public void DisplayName_RaisesPropertyChanged()
    {
        var item = new FenceItemConfig { DisplayName = "old" };
        var changedProperties = new List<string?>();
        item.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

        item.DisplayName = "new";

        Assert.Contains(nameof(FenceItemConfig.DisplayName), changedProperties);
    }

    [Fact]
    public void Path_RaisesPropertyChanged()
    {
        var item = new FenceItemConfig { Path = "C:/old.url" };
        var changedProperties = new List<string?>();
        item.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

        item.Path = "C:/new.url";

        Assert.Contains(nameof(FenceItemConfig.Path), changedProperties);
    }
}

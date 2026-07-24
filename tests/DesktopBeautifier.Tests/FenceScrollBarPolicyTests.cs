using System.Xml.Linq;
using DesktopBeautifier.Services;

namespace DesktopBeautifier.Tests;

public sealed class FenceScrollBarPolicyTests
{
    [Theory]
    [InlineData(10, 500, 234)]
    [InlineData(10, 500, 230)]
    [InlineData(0, 500, 100)]
    public void ShouldShowVerticalScrollBar_WhenCompleteRowsFit_ReturnsFalse(
        int itemCount,
        double contentWidth,
        double contentHeight)
    {
        Assert.False(FenceScrollBarPolicy.ShouldShowVerticalScrollBar(
            itemCount,
            contentWidth,
            contentHeight,
            itemWidth: 86,
            itemMinHeight: 100,
            iconPixels: 48,
            showLabels: true,
            viewMode: "grid"));
    }

    [Fact]
    public void ShouldShowVerticalScrollBar_WhenAdditionalItemCreatesRowThatDoesNotFit_ReturnsTrue()
    {
        Assert.True(FenceScrollBarPolicy.ShouldShowVerticalScrollBar(
            itemCount: 11,
            contentWidth: 500,
            contentHeight: 250,
            itemWidth: 86,
            itemMinHeight: 100,
            iconPixels: 48,
            showLabels: true,
            viewMode: "grid"));
    }

    [Theory]
    [InlineData(8, 900, 135)]
    [InlineData(10, 600, 420)]
    public void ShouldShowVerticalScrollBar_WhenOnlyTrailingMinimumHeightOverflows_ReturnsFalse(
        int itemCount,
        double contentWidth,
        double contentHeight)
    {
        Assert.False(FenceScrollBarPolicy.ShouldShowVerticalScrollBar(
            itemCount,
            contentWidth,
            contentHeight,
            itemWidth: 94,
            itemMinHeight: 142,
            iconPixels: 64,
            showLabels: true,
            viewMode: "grid"));
    }

    [Fact]
    public void ShouldShowVerticalScrollBar_WhenLastRowIsRemoved_ReturnsFalse()
    {
        var beforeRemoval = FenceScrollBarPolicy.ShouldShowVerticalScrollBar(
            11,
            500,
            250,
            86,
            100,
            48,
            true,
            "grid");
        var afterRemoval = FenceScrollBarPolicy.ShouldShowVerticalScrollBar(
            10,
            500,
            250,
            86,
            100,
            48,
            true,
            "grid");

        Assert.True(beforeRemoval);
        Assert.False(afterRemoval);
    }

    [Fact]
    public void FenceControlXaml_MeasuresWithoutAnInitialVerticalScrollBar()
    {
        var document = XDocument.Load(Path.Combine(
            FindRepoRoot(),
            "src",
            "DesktopBeautifier.App",
            "Views",
            "FenceControl.xaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var scrollViewer = Assert.Single(document
            .Descendants()
            .Where(element => (string?)element.Attribute(x + "Name") == "ContentScrollViewer"));

        Assert.Equal("Hidden", (string?)scrollViewer.Attribute("VerticalScrollBarVisibility"));
        Assert.Equal("OnContentScrollViewerSizeChanged", (string?)scrollViewer.Attribute("SizeChanged"));
        Assert.Equal("Disabled", (string?)scrollViewer.Attribute("HorizontalScrollBarVisibility"));
    }

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "DesktopBeautifier.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("未找到包含 DesktopBeautifier.sln 的仓库根目录。");
    }
}

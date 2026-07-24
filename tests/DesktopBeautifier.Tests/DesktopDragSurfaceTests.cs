using DesktopBeautifier.Services;
using System.Xml.Linq;

namespace DesktopBeautifier.Tests;

public sealed class DesktopDragSurfaceTests
{
    [Fact]
    public void MainWindowXaml_InitializesDesktopBlankAreaWithHitTestableBrush()
    {
        var document = XDocument.Load(Path.Combine(
            FindRepoRoot(),
            "src",
            "DesktopBeautifier.App",
            "MainWindow.xaml"));
        var window = Assert.IsType<XElement>(document.Root);
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var desktopSurface = Assert.Single(window
            .Descendants()
            .Where(element => (string?)element.Attribute(x + "Name") == "DesktopSurface"));

        Assert.Equal("#01000000", (string?)window.Attribute("Background"));
        Assert.Equal("#01000000", (string?)desktopSurface.Attribute("Background"));
    }

    [Fact]
    public void MainWindowXaml_StretchesFenceLayerAcrossDesktopSurface()
    {
        var document = XDocument.Load(Path.Combine(
            FindRepoRoot(),
            "src",
            "DesktopBeautifier.App",
            "MainWindow.xaml"));
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var fenceLayer = Assert.Single(document
            .Descendants()
            .Where(element => (string?)element.Attribute(x + "Name") == "DesktopFences"));

        Assert.Equal("0", (string?)fenceLayer.Attribute("Canvas.Left"));
        Assert.Equal("0", (string?)fenceLayer.Attribute("Canvas.Top"));
        Assert.Equal("{Binding ActualWidth, ElementName=DesktopSurface}", (string?)fenceLayer.Attribute("Width"));
        Assert.Equal("{Binding ActualHeight, ElementName=DesktopSurface}", (string?)fenceLayer.Attribute("Height"));
    }

    [Fact]
    public void GetBrush_ReturnsHitTestableBrushWhenHitTestingIsDisabled()
    {
        var brush = Assert.IsType<System.Windows.Media.SolidColorBrush>(
            DesktopDragSurface.GetBrush(isHitTestingEnabled: false));

        Assert.Equal(1, brush.Color.A);
        Assert.Equal(0, brush.Color.R);
        Assert.Equal(0, brush.Color.G);
        Assert.Equal(0, brush.Color.B);
    }

    [Fact]
    public void GetBrush_ReturnsHitTestableBrushWhenHitTestingIsEnabled()
    {
        var brush = Assert.IsType<System.Windows.Media.SolidColorBrush>(
            DesktopDragSurface.GetBrush(isHitTestingEnabled: true));

        Assert.Equal(1, brush.Color.A);
        Assert.Equal(0, brush.Color.R);
        Assert.Equal(0, brush.Color.G);
        Assert.Equal(0, brush.Color.B);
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

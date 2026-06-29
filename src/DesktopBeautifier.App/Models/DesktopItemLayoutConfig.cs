namespace DesktopBeautifier.Models;

public sealed class DesktopItemLayoutConfig
{
    public string Path { get; set; } = string.Empty;
    public string MonitorId { get; set; } = "primary";
    public double X { get; set; } = 28;
    public double Y { get; set; } = 28;
    public double Width { get; set; } = 86;
    public double Height { get; set; } = 78;
}

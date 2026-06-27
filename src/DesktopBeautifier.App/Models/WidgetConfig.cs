namespace DesktopBeautifier.Models;

public sealed class WidgetConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Type { get; set; } = "clock";
    public double X { get; set; } = 80;
    public double Y { get; set; } = 80;
    public double Width { get; set; } = 220;
    public double Height { get; set; } = 96;
    public int RefreshIntervalSeconds { get; set; } = 10;
    public Dictionary<string, string> Settings { get; set; } = [];
}

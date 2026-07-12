namespace DesktopBeautifier.Models;

public sealed class FenceConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "默认分区";
    public string MonitorId { get; set; } = "primary";
    public double X { get; set; } = 80;
    public double Y { get; set; } = 80;
    public double Width { get; set; } = 360;
    public double Height { get; set; } = 240;
    public bool Collapsed { get; set; }
    public string ViewMode { get; set; } = "grid";
    public string IconSize { get; set; } = "medium";
    public bool ShowLabels { get; set; } = true;
    public string SortMode { get; set; } = "manual";
    public int ScrollOffsetRows { get; set; }
    public List<FenceItemConfig> Items { get; set; } = [];
}

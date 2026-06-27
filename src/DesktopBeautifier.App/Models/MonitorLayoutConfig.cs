namespace DesktopBeautifier.Models;

public sealed class MonitorLayoutConfig
{
    public string PrimaryMonitorId { get; set; } = "primary";
    public List<MonitorWorkAreaConfig> WorkAreas { get; set; } = [];
}

public sealed class MonitorWorkAreaConfig
{
    public string MonitorId { get; set; } = "primary";
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public double DpiScale { get; set; } = 1;
}

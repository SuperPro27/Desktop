namespace DesktopBeautifier.Models;

public sealed class FenceItemConfig
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Kind { get; set; } = "file";
    public string Path { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string? CoverImagePath { get; set; }
}

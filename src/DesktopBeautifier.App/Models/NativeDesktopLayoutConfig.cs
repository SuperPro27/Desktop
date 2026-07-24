namespace DesktopBeautifier.Models;

public sealed class NativeDesktopLayoutConfig
{
    public bool Enabled { get; set; } = true;
    public bool AutoArrangeLooseDesktopIcons { get; set; } = true;
    public bool InitialImportCompleted { get; set; }
    public int IconPixels { get; set; } = 48;
    public int CellWidthPixels { get; set; } = 94;
    public int CellHeightPixels { get; set; } = 112;
    public long VirtualLayoutRevision { get; set; }
    public long LastExportedVirtualLayoutRevision { get; set; }
    public string LastSyncStatus { get; set; } = "not-synchronized";
}

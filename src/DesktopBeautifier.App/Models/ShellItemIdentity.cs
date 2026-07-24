namespace DesktopBeautifier.Models;

public sealed class ShellItemIdentity
{
    public string ParsingName { get; set; } = string.Empty;
    public string? FileSystemPath { get; set; }

    public static ShellItemIdentity FromFileSystemPath(string path)
    {
        return new ShellItemIdentity
        {
            ParsingName = path,
            FileSystemPath = path
        };
    }

    public ShellItemIdentity Clone()
    {
        return new ShellItemIdentity
        {
            ParsingName = ParsingName,
            FileSystemPath = FileSystemPath
        };
    }
}

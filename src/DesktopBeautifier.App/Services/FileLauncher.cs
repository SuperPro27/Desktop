namespace DesktopBeautifier.Services;

public sealed class FileLauncher
{
    private readonly IShellItemInteractionService _shellItems = new ShellItemInteractionService();

    public void Open(string path)
    {
        _ = _shellItems.InvokeDefault(path);
    }
}

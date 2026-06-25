namespace DesktopBeautifier.Services;

public sealed record FenceDeleteConfirmationText(string Message, string Title);

public static class FenceChromeButtonLabels
{
    public const string CloseButtonContent = "×";

    public static FenceDeleteConfirmationText CreateDeleteFenceConfirmation()
    {
        return new FenceDeleteConfirmationText(
            "只会移除这个分区，不会删除里面的桌面图标或文件。确定删除吗？",
            "删除分区");
    }
}

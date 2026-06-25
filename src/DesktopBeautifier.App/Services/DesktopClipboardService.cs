using System.Collections.Specialized;
using System.IO;
using System.Windows;

namespace DesktopBeautifier.Services;

public sealed record DesktopClipboardFiles(IReadOnlyList<string> Paths, bool Move);

public sealed class DesktopClipboardService
{
    private const string PreferredDropEffectFormat = "Preferred DropEffect";

    public void SetFiles(IEnumerable<string> paths, bool move)
    {
        var fileDropList = new StringCollection();
        foreach (var path in paths)
        {
            fileDropList.Add(path);
        }

        if (fileDropList.Count == 0)
        {
            return;
        }

        var data = new System.Windows.DataObject();
        data.SetFileDropList(fileDropList);
        data.SetData(
            PreferredDropEffectFormat,
            CreateDropEffectStream(move ? System.Windows.DragDropEffects.Move : System.Windows.DragDropEffects.Copy));
        System.Windows.Clipboard.SetDataObject(data, copy: true);
    }

    public DesktopClipboardFiles? GetFiles()
    {
        if (!System.Windows.Clipboard.ContainsFileDropList())
        {
            return null;
        }

        var paths = System.Windows.Clipboard.GetFileDropList().Cast<string>().ToList();
        if (paths.Count == 0)
        {
            return null;
        }

        return new DesktopClipboardFiles(paths, IsMoveDropEffect(System.Windows.Clipboard.GetData(PreferredDropEffectFormat)));
    }

    private static MemoryStream CreateDropEffectStream(System.Windows.DragDropEffects effect)
    {
        return new MemoryStream(BitConverter.GetBytes((int)effect));
    }

    private static bool IsMoveDropEffect(object? data)
    {
        if (data is MemoryStream stream)
        {
            var streamBytes = stream.ToArray();
            return streamBytes.Length >= 4 &&
                BitConverter.ToInt32(streamBytes, 0) == (int)System.Windows.DragDropEffects.Move;
        }

        return data is byte[] effectBytes &&
            effectBytes.Length >= 4 &&
            BitConverter.ToInt32(effectBytes, 0) == (int)System.Windows.DragDropEffects.Move;
    }
}

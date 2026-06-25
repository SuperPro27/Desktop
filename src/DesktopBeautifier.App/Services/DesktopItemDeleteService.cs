using System.IO;
using Microsoft.VisualBasic.FileIO;

namespace DesktopBeautifier.Services;

public static class DesktopItemDeleteService
{
    public static void MoveToRecycleBin(string path)
    {
        if (File.Exists(path))
        {
            FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
            return;
        }

        if (Directory.Exists(path))
        {
            FileSystem.DeleteDirectory(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
        }
    }
}

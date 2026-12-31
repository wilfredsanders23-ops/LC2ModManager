using Microsoft.VisualBasic.FileIO;

namespace LC2ModManager.Services;

public static class RecycleBinService
{
    public static void SendToRecycleBin(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        var fullPath = Path.GetFullPath(path);

        if (Directory.Exists(fullPath))
        {
            FileSystem.DeleteDirectory(
                fullPath,
                UIOption.OnlyErrorDialogs,
                RecycleOption.SendToRecycleBin);
        }
        else if (File.Exists(fullPath))
        {
            FileSystem.DeleteFile(
                fullPath,
                UIOption.OnlyErrorDialogs,
                RecycleOption.SendToRecycleBin);
        }
    }
}

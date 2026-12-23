using Gamer.Ui.Services;

namespace Gamer.Maui;

public class DeviceFileSaver : IFileSaver
{
    public async Task SaveAsync(string fileName, byte[] content)
    {
#if WINDOWS
        string downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        Directory.CreateDirectory(downloads);
        await File.WriteAllBytesAsync(Path.Combine(downloads, fileName), content);
#else
        string path = Path.Combine(FileSystem.CacheDirectory, fileName);
        await File.WriteAllBytesAsync(path, content);
        await Share.Default.RequestAsync(new ShareFileRequest(fileName, new ShareFile(path)));
#endif
    }
}

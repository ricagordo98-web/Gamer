namespace Gamer.Ui.Services;

public class PlayPreferences(IKeyValueStore store)
{
    public const int DefaultMaxPlaying = 2;
    public const int MaxAllowed = 20;

    private bool _loaded;

    public int MaxPlaying { get; private set; } = DefaultMaxPlaying;

    public async Task EnsureLoadedAsync()
    {
        if (_loaded)
        {
            return;
        }

        string? saved = await store.GetAsync(StorageKeys.MaxPlaying);
        MaxPlaying = int.TryParse(saved, out int value) ? Math.Clamp(value, 0, MaxAllowed) : DefaultMaxPlaying;
        _loaded = true;
    }

    public async Task SetMaxPlayingAsync(int value)
    {
        MaxPlaying = Math.Clamp(value, 0, MaxAllowed);
        _loaded = true;
        await store.SetAsync(StorageKeys.MaxPlaying, MaxPlaying.ToString());
    }
}

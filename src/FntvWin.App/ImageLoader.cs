using System.Collections.Concurrent;
using System.IO;
using System.Windows.Media.Imaging;
using FntvWin.Core;

namespace FntvWin.App;

public static class ImageLoader
{
    private static readonly ConcurrentDictionary<string, BitmapImage?> Cache = new();

    public static async Task<BitmapImage?> LoadAsync(FnApiClient api, string? path, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        if (Cache.TryGetValue(path, out var cached)) return cached;
        byte[]? bytes = await api.GetImageAsync(path, ct).ConfigureAwait(true);
        if (bytes is null || bytes.Length == 0) return null;
        try
        {
            var bmp = new BitmapImage();
            using (var ms = new MemoryStream(bytes))
            {
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                bmp.StreamSource = ms;
                bmp.EndInit();
                bmp.Freeze();
            }
            Cache[path] = bmp;
            return bmp;
        }
        catch
        {
            return null;
        }
    }
}

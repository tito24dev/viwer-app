using System.IO;
using System.Collections.Concurrent;
using System.Windows.Media.Imaging;
using ViWer.Core.Services;

namespace ViWer.App.Infrastructure;

/// <summary>Frozen WPF icons cached by executable path, extracted off the UI thread.</summary>
public sealed class IconCache
{
    private readonly IIconSource _source;
    private readonly ConcurrentDictionary<string, BitmapSource?> _cache = new(StringComparer.OrdinalIgnoreCase);

    public IconCache(IIconSource source)
    {
        _source = source;
    }

    public Task<BitmapSource?> GetAsync(string executablePath) =>
        string.IsNullOrWhiteSpace(executablePath)
            ? Task.FromResult<BitmapSource?>(null)
            : Task.Run(() => Get(executablePath));

    private BitmapSource? Get(string executablePath)
    {
        if (_cache.TryGetValue(executablePath, out var cached))
        {
            return cached;
        }

        BitmapSource? image = null;
        var png = _source.TryGetPng(executablePath);
        if (png is { Length: > 0 })
        {
            try
            {
                using var stream = new MemoryStream(png);
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.StreamSource = stream;
                bitmap.EndInit();
                bitmap.Freeze();
                image = bitmap;
            }
            catch (Exception)
            {
                image = null;
            }
        }

        _cache[executablePath] = image;
        return image;
    }
}

using Microsoft.Extensions.Logging;
using ViWer.Core.Abstractions;
using ViWer.Core.Models;

namespace ViWer.Core.Services;

/// <summary>Named layouts per executable path. Titles change with every browser tab, so they are never the key.</summary>
public sealed class LayoutStore : ILayoutStore
{
    private readonly object _gate = new();
    private readonly string _path;
    private readonly ILogger<LayoutStore> _logger;
    private LayoutDocument _document;

    public LayoutStore(AppPaths paths, ILogger<LayoutStore> logger)
    {
        _path = paths.LayoutsFile;
        _logger = logger;
        _document = JsonFileStore.Read<LayoutDocument>(_path, logger) ?? new LayoutDocument();
        Normalize(_document);
        _logger.LogInformation("Layouts loaded from {Path} ({Count} apps).", _path, _document.Apps.Count);
    }

    public AppLayouts GetAppLayouts(string executablePath)
    {
        var key = NormalizeKey(executablePath);
        lock (_gate)
        {
            if (key.Length == 0)
            {
                return new AppLayouts();
            }

            return _document.Apps.TryGetValue(key, out var entry) ? Clone(entry) : new AppLayouts();
        }
    }

    public IReadOnlyList<SavedLayout> GetLayouts(string executablePath) =>
        GetAppLayouts(executablePath).Layouts;

    public SavedLayout? GetLastUsed(string executablePath)
    {
        var app = GetAppLayouts(executablePath);
        if (app.LastUsedLayoutId is null)
        {
            return null;
        }

        return app.Layouts.FirstOrDefault(l => l.Id == app.LastUsedLayoutId);
    }

    public SavedLayout? FindById(string executablePath, string layoutId) =>
        GetAppLayouts(executablePath).Layouts.FirstOrDefault(l => l.Id == layoutId);

    public void SaveLayout(string executablePath, SavedLayout layout)
    {
        var key = NormalizeKey(executablePath);
        if (key.Length == 0 || layout is null)
        {
            return;
        }

        layout.UpdatedUtc = DateTimeOffset.UtcNow;
        if (string.IsNullOrWhiteSpace(layout.Id))
        {
            layout.Id = Guid.NewGuid().ToString("N");
        }

        lock (_gate)
        {
            if (!_document.Apps.TryGetValue(key, out var app))
            {
                app = new AppLayouts();
                _document.Apps[key] = app;
            }

            var existing = app.Layouts.FindIndex(l => l.Id == layout.Id);
            if (existing >= 0)
            {
                app.Layouts[existing] = layout;
            }
            else
            {
                app.Layouts.Add(layout);
            }

            app.LastUsedLayoutId = layout.Id;
            Persist();
        }
    }

    public void DeleteLayout(string executablePath, string layoutId)
    {
        var key = NormalizeKey(executablePath);
        lock (_gate)
        {
            if (!_document.Apps.TryGetValue(key, out var app))
            {
                return;
            }

            app.Layouts.RemoveAll(l => l.Id == layoutId);
            if (app.LastUsedLayoutId == layoutId)
            {
                app.LastUsedLayoutId = app.Layouts.OrderByDescending(l => l.UpdatedUtc).FirstOrDefault()?.Id;
            }

            Persist();
        }
    }

    public void SetLastUsed(string executablePath, string layoutId)
    {
        var key = NormalizeKey(executablePath);
        lock (_gate)
        {
            if (!_document.Apps.TryGetValue(key, out var app) || app.Layouts.All(l => l.Id != layoutId))
            {
                return;
            }

            app.LastUsedLayoutId = layoutId;
            Persist();
        }
    }

    public ViewerMode? GetLastMode(string executablePath)
    {
        var app = GetAppLayouts(executablePath);
        return app.LastMode;
    }

    public void SetLastMode(string executablePath, ViewerMode mode)
    {
        var key = NormalizeKey(executablePath);
        if (key.Length == 0)
        {
            return;
        }

        lock (_gate)
        {
            if (!_document.Apps.TryGetValue(key, out var app))
            {
                app = new AppLayouts();
                _document.Apps[key] = app;
            }

            app.LastMode = mode;
            Persist();
        }
    }

    /// <summary>Writes the document. Called after every mutation, while the lock is held.</summary>
    private void Persist()
    {
        _document.Version = LayoutDocument.CurrentVersion;
        if (!JsonFileStore.TryWrite(_path, _document, _logger))
        {
            _logger.LogWarning("Layouts are kept in memory only for this run.");
        }
    }

    private static string NormalizeKey(string executablePath) =>
        string.IsNullOrWhiteSpace(executablePath) ? string.Empty : executablePath.Trim().ToUpperInvariant();

    private static void Normalize(LayoutDocument document)
    {
        document.Apps ??= new Dictionary<string, AppLayouts>(StringComparer.OrdinalIgnoreCase);
        if (document.Version > LayoutDocument.CurrentVersion)
        {
            // Read a newer file with the fields this version knows.
            document.Version = LayoutDocument.CurrentVersion;
        }

        foreach (var app in document.Apps.Values)
        {
            app.Layouts ??= new List<SavedLayout>();
            foreach (var layout in app.Layouts)
            {
                layout.Name = string.IsNullOrWhiteSpace(layout.Name) ? "Layout" : layout.Name.Trim();
                if (string.IsNullOrWhiteSpace(layout.Id))
                {
                    layout.Id = Guid.NewGuid().ToString("N");
                }

                layout.Crop = layout.Crop?.Normalized();
                layout.Opacity = System.Math.Clamp(layout.Opacity, 0.1, 1.0);
            }
        }
    }

    private static AppLayouts Clone(AppLayouts source) => new()
    {
        LastMode = source.LastMode,
        LastUsedLayoutId = source.LastUsedLayoutId,
        Layouts = source.Layouts.Select(CloneLayout).ToList(),
    };

    private static SavedLayout CloneLayout(SavedLayout source) => new()
    {
        Id = source.Id,
        Name = source.Name,
        Mode = source.Mode,
        Chromeless = source.Chromeless,
        Topmost = source.Topmost,
        Left = source.Left,
        Top = source.Top,
        Width = source.Width,
        Height = source.Height,
        MonitorDeviceName = source.MonitorDeviceName,
        DpiScale = source.DpiScale,
        Crop = source.Crop,
        SourceWidth = source.SourceWidth,
        SourceHeight = source.SourceHeight,
        Opacity = source.Opacity,
        AspectLock = source.AspectLock,
        UpdatedUtc = source.UpdatedUtc,
    };
}

/// <summary>Settings file, with the same tolerant and atomic write policy as layouts.</summary>
public sealed class SettingsStore : ISettingsStore
{
    private readonly string _path;
    private readonly ILogger<SettingsStore> _logger;

    public SettingsStore(AppPaths paths, ILogger<SettingsStore> logger)
    {
        _path = paths.SettingsFile;
        _logger = logger;
        Current = JsonFileStore.Read<AppSettings>(_path, logger) ?? new AppSettings();
        Current.Version = 1;
    }

    public AppSettings Current { get; }

    public void Save()
    {
        Current.Version = 1;
        JsonFileStore.TryWrite(_path, Current, _logger);
    }
}

using Microsoft.Extensions.Logging;
using ViWer.Core.Abstractions;
using ViWer.Core.Models;

namespace ViWer.Core.Services;

/// <summary>Crash-safe restore records. An entry is written before the first change and removed after the restore.</summary>
public sealed class RestoreJournal : IRestoreJournal
{
    private readonly object _gate = new();
    private readonly string _path;
    private readonly ILogger<RestoreJournal> _logger;
    private readonly List<JournalEntry> _entries = new();

    public RestoreJournal(AppPaths paths, ILogger<RestoreJournal> logger)
    {
        _path = paths.JournalFile;
        _logger = logger;
        Load();
    }

    public IReadOnlyList<JournalEntry> Entries
    {
        get
        {
            lock (_gate)
            {
                return _entries.Select(Clone).ToList();
            }
        }
    }

    public void Add(JournalEntry entry)
    {
        lock (_gate)
        {
            var index = _entries.FindIndex(e => e.Id == entry.Id);
            if (index >= 0)
            {
                _entries[index] = entry;
            }
            else
            {
                _entries.Add(entry);
            }

            Persist();
        }
    }

    public void Update(JournalEntry entry) => Add(entry);

    public void Remove(Guid id)
    {
        lock (_gate)
        {
            _entries.RemoveAll(e => e.Id == id);
            Persist();
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _entries.Clear();
            Persist();
        }
    }

    public void Reload()
    {
        lock (_gate)
        {
            Load();
        }
    }

    private void Load()
    {
        _entries.Clear();
        var document = JsonFileStore.Read<JournalDocument>(_path, _logger);
        if (document?.Entries is null)
        {
            return;
        }

        if (document.Version > 1)
        {
            _logger.LogWarning("Journal version {Version} is newer than this build; entries are read best-effort.", document.Version);
        }

        foreach (var entry in document.Entries)
        {
            if (entry.WindowHandle != 0 && entry.ProcessId > 0)
            {
                _entries.Add(entry);
            }
        }

        if (_entries.Count > 0)
        {
            _logger.LogInformation("{Count} window state(s) found in the restore journal.", _entries.Count);
        }
    }

    private void Persist()
    {
        var document = new JournalDocument { Entries = _entries.Select(Clone).ToList() };
        if (!JsonFileStore.TryWrite(_path, document, _logger))
        {
            _logger.LogError("Could not write the restore journal. A crash would lose the restore data for this session.");
        }
    }

    private static JournalEntry Clone(JournalEntry source) => new()
    {
        Id = source.Id,
        ProcessId = source.ProcessId,
        ExecutablePath = source.ExecutablePath,
        AppName = source.AppName,
        WindowHandle = source.WindowHandle,
        Style = source.Style,
        ExStyle = source.ExStyle,
        WindowRect = source.WindowRect,
        ExtendedFrameBounds = source.ExtendedFrameBounds,
        Placement = source.Placement.Clone(),
        IsTopmost = source.IsTopmost,
        IsLayered = source.IsLayered,
        LayeredAlpha = source.LayeredAlpha,
        LayeredFlags = source.LayeredFlags,
        ChromelessApplied = source.ChromelessApplied,
        TopmostApplied = source.TopmostApplied,
        OpacityApplied = source.OpacityApplied,
        CreatedUtc = source.CreatedUtc,
    };
}

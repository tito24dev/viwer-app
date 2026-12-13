using Microsoft.Extensions.Logging;
using ViWer.Core.Abstractions;
using ViWer.Core.Interop;
using ViWer.Core.Models;

namespace ViWer.App.Infrastructure;

/// <summary>Offers to restore windows left modified by a run that did not exit cleanly. Stale handles are never used.</summary>
public sealed class RecoveryService
{
    private readonly IRestoreJournal _journal;
    private readonly IWindowController _controller;
    private readonly IDialogService _dialogs;
    private readonly ILogger<RecoveryService> _logger;

    public RecoveryService(
        IRestoreJournal journal,
        IWindowController controller,
        IDialogService dialogs,
        ILogger<RecoveryService> logger)
    {
        _journal = journal;
        _controller = controller;
        _dialogs = dialogs;
        _logger = logger;
    }

    public async Task OfferRestoreAsync()
    {
        var pending = _journal.Entries;
        if (pending.Count == 0)
        {
            return;
        }

        var verified = new List<JournalEntry>();
        foreach (var entry in pending)
        {
            var handle = (nint)entry.WindowHandle;
            if (!WindowInterop.IsWindow(handle))
            {
                _logger.LogInformation("Journal entry {Id} skipped: the window no longer exists.", entry.Id);
                continue;
            }

            if (WindowInterop.GetProcessId(handle) != entry.ProcessId)
            {
                _logger.LogInformation("Journal entry {Id} skipped: the handle now belongs to another process.", entry.Id);
                continue;
            }

            if (!ProcessInterop.TryGetExecutablePath(entry.ProcessId, out var currentPath, out _) ||
                !string.Equals(currentPath, entry.ExecutablePath, StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogInformation("Journal entry {Id} skipped: the executable does not match.", entry.Id);
                continue;
            }

            verified.Add(entry);
        }

        if (verified.Count == 0)
        {
            _journal.Clear();
            _logger.LogInformation("No journal entry passed verification; the journal was cleared.");
            return;
        }

        if (!_dialogs.OfferJournalRestore(verified))
        {
            _journal.Clear();
            _logger.LogInformation("The user dismissed the restore offer; the journal was cleared.");
            return;
        }

        foreach (var entry in verified)
        {
            try
            {
                await _controller.RestoreAsync(entry.ToSnapshot());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Could not restore window 0x{Handle:X} from the journal.", entry.WindowHandle);
            }
        }

        _journal.Clear();
        _logger.LogInformation("Restored {Count} window(s) from the previous run.", verified.Count);
    }
}

using ViWer.Core.Models;

namespace ViWer.App.Infrastructure;

public enum WarningDecision
{
    Continue = 0,
    SwitchMode = 1,
    RestartElevated = 2,
    Cancel = 3,
}

/// <summary>All modal UI the view models and sessions need, behind one seam.</summary>
public interface IDialogService
{
    WarningDecision ShowWarnings(
        WindowDescriptor target,
        IReadOnlyList<CompatibilityWarning> warnings,
        ViewerMode mode);

    bool Confirm(string title, string message, string primaryText, string? secondaryText = null);

    void ShowError(string title, string message);

    void ShowChromiumHelp();

    string? PromptForName(string title, string label, string initialValue);

    bool OfferJournalRestore(IReadOnlyList<JournalEntry> entries);
}

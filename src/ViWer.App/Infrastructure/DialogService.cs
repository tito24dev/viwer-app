using System.IO;
using System.Windows;
using Microsoft.Extensions.Logging;
using ViWer.App.Views;
using ViWer.Core.Models;

namespace ViWer.App.Infrastructure;

/// <summary>Creates the modal windows. One owner rule: the active visible window, else the main window.</summary>
public sealed class DialogService : IDialogService
{
    private readonly ILogger<DialogService> _logger;

    public DialogService(ILogger<DialogService> logger)
    {
        _logger = logger;
    }

    public WarningDecision ShowWarnings(
        WindowDescriptor target,
        IReadOnlyList<CompatibilityWarning> warnings,
        ViewerMode mode)
    {
        try
        {
            var dialog = new WarningDialog(target, warnings, mode, ShowChromiumHelp)
            {
                Owner = CurrentOwner(),
            };

            return dialog.ShowDialog() == true ? dialog.Decision : WarningDecision.Cancel;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "The warning dialog could not be shown.");
            return WarningDecision.Cancel;
        }
    }

    public bool Confirm(string title, string message, string primaryText, string? secondaryText = null)
    {
        var dialog = new MessageDialog(title, title, message, primaryText, secondaryText)
        {
            Owner = CurrentOwner(),
        };
        return dialog.ShowDialog() == true;
    }

    public void ShowError(string title, string message)
    {
        try
        {
            var dialog = new MessageDialog(title, title, message, "Close")
            {
                Owner = CurrentOwner(),
            };
            dialog.ShowDialog();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "The error dialog could not be shown: {Title} {Message}", title, message);
            MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public void ShowChromiumHelp()
    {
        var dialog = new HelpDialog { Owner = CurrentOwner() };
        dialog.ShowDialog();
    }

    public string? PromptForName(string title, string label, string initialValue)
    {
        var dialog = new MessageDialog(title, label, string.Empty, "Save", "Cancel")
        {
            Owner = CurrentOwner(),
        };
        dialog.ShowInput(initialValue);
        return dialog.ShowDialog() == true ? dialog.InputText.Trim() : null;
    }

    public bool OfferJournalRestore(IReadOnlyList<JournalEntry> entries)
    {
        var lines = entries
            .Select(e => $"{(string.IsNullOrWhiteSpace(e.AppName) ? "An app" : e.AppName)}  -  {Path.GetFileName(e.ExecutablePath)}")
            .ToList();

        var dialog = new MessageDialog(
            "Restore previous windows",
            "ViWer did not close normally",
            "These windows still have changes from the previous ViWer run. ViWer checked that each handle still belongs to the same app before offering this. Restore them exactly as they were?",
            "Restore windows",
            "Not now")
        {
            Owner = CurrentOwner(),
        };

        dialog.WithDetails(lines);
        return dialog.ShowDialog() == true;
    }

    private static Window? CurrentOwner()
    {
        var active = Application.Current.Windows
            .OfType<Window>()
            .FirstOrDefault(w => w.IsVisible && w.IsActive);

        if (active is not null)
        {
            return active;
        }

        var main = Application.Current.MainWindow;
        return main is { IsVisible: true } ? main : null;
    }
}

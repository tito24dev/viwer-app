namespace ViWer.Core.Models;

/// <summary>How strongly a compatibility finding affects the planned session.</summary>
public enum WarningSeverity
{
    Info = 0,
    Warning = 1,
    Blocking = 2,
}

/// <summary>An action offered in the pre-session warning dialog.</summary>
public enum WarningActionKind
{
    Continue = 0,
    SwitchToMirror = 1,
    RestartElevated = 2,
    Cancel = 3,
    OpenChromiumHelp = 4,
    SwitchToRealWindow = 5,
}

public sealed record WarningAction(string Label, WarningActionKind Kind);

/// <summary>A compatibility finding with plain-language text and the actions that resolve it.</summary>
public sealed record CompatibilityWarning(
    string Id,
    WarningSeverity Severity,
    string Title,
    string Message,
    IReadOnlyList<WarningAction> Actions)
{
    public bool OffersContinue => Actions.Any(a => a.Kind == WarningActionKind.Continue);

    /// <summary>Blocking findings that offer no way forward except cancelling.</summary>
    public bool IsHardBlock => Severity == WarningSeverity.Blocking && !OffersContinue;
}

/// <summary>Inputs of the analyzer that do not belong to the target window.</summary>
public sealed record AnalysisOptions(bool ViewerIsElevated);

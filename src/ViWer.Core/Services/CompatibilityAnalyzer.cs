using ViWer.Core.Abstractions;
using ViWer.Core.Models;

namespace ViWer.Core.Services;

/// <summary>One small function per compatibility rule. Uncertain behaviour says "may".</summary>
public sealed class CompatibilityAnalyzer : ICompatibilityAnalyzer
{
    private static readonly WarningAction Continue = new("Continue anyway", WarningActionKind.Continue);
    private static readonly WarningAction UseMirror = new("Use Mirror mode", WarningActionKind.SwitchToMirror);
    private static readonly WarningAction Cancel = new("Cancel", WarningActionKind.Cancel);
    private static readonly WarningAction RestartElevated = new("Restart ViWer as administrator", WarningActionKind.RestartElevated);

    private static readonly IReadOnlyList<Func<WindowDescriptor, ViewerMode, AnalysisOptions, CompatibilityWarning?>> Rules =
        new Func<WindowDescriptor, ViewerMode, AnalysisOptions, CompatibilityWarning?>[]
        {
            ElevatedRealMode,
            ExclusiveFullscreen,
            UwpFrame,
            ChromiumRealMode,
            ChromiumMirrorMode,
            ElectronFrame,
            MinimizedOrMaximized,
            MinimumSize,
            AlreadyTopmost,
            QueryFailed,
            MultipleWindows,
        };

    public IReadOnlyList<CompatibilityWarning> Analyze(
        WindowDescriptor target,
        ViewerMode mode,
        AnalysisOptions options)
    {
        var result = new List<CompatibilityWarning>();
        foreach (var rule in Rules)
        {
            var warning = rule(target, mode, options);
            if (warning is not null)
            {
                result.Add(warning);
            }
        }

        return result
            .OrderByDescending(w => w.Severity)
            .ThenBy(w => w.Id, StringComparer.Ordinal)
            .ToList();
    }

    private static CompatibilityWarning? ElevatedRealMode(WindowDescriptor target, ViewerMode mode, AnalysisOptions options)
    {
        if (mode != ViewerMode.RealWindow || !target.IsElevated || options.ViewerIsElevated)
        {
            return null;
        }

        return new CompatibilityWarning(
            "elevated-real-window",
            WarningSeverity.Blocking,
            "This app runs as administrator",
            $"Windows blocks a normal app from moving, styling or drawing over {DisplayName(target)}. " +
            "Mirror mode only reads the window, so it still works. Real Window mode needs ViWer itself to run as administrator.",
            new[] { UseMirror, RestartElevated, Cancel });
    }

    private static CompatibilityWarning? ExclusiveFullscreen(WindowDescriptor target, ViewerMode mode, AnalysisOptions options)
    {
        if (!target.IsLikelyExclusiveFullscreen)
        {
            return null;
        }

        return new CompatibilityWarning(
            "exclusive-fullscreen",
            WarningSeverity.Blocking,
            "This looks like an exclusive-fullscreen game",
            $"{DisplayName(target)} covers a whole monitor as an unmanaged fullscreen window. " +
            "Windows does not let another app move or mirror that kind of window, so it may not display at all. " +
            "Switch the game to windowed or borderless-windowed mode first.",
            new[] { Cancel });
    }

    private static CompatibilityWarning? UwpFrame(WindowDescriptor target, ViewerMode mode, AnalysisOptions options)
    {
        if (!target.IsUwp)
        {
            return null;
        }

        return new CompatibilityWarning(
            "uwp-frame",
            WarningSeverity.Warning,
            "UWP app detected",
            $"Windows manages the outer frame of {DisplayName(target)}. Style changes and chromeless may be ignored or may look wrong. " +
            "Mirror mode avoids changing the app.",
            new[] { UseMirror, Continue });
    }

    private static CompatibilityWarning? ChromiumRealMode(WindowDescriptor target, ViewerMode mode, AnalysisOptions options)
    {
        if (mode != ViewerMode.RealWindow || !target.IsChromiumBrowser)
        {
            return null;
        }

        return new CompatibilityWarning(
            "chromium-real-window",
            WarningSeverity.Warning,
            "This browser draws its own frame",
            "Chromeless removes only the outer Windows frame. The tab strip, address bar and toolbar stay, because the browser draws them. " +
            "For video only, choose Mirror mode and crop to the player.",
            new[] { UseMirror, Continue });
    }

    private static CompatibilityWarning? ChromiumMirrorMode(WindowDescriptor target, ViewerMode mode, AnalysisOptions options)
    {
        if (mode != ViewerMode.Mirror || !target.IsChromiumBrowser)
        {
            return null;
        }

        return new CompatibilityWarning(
            "chromium-mirror",
            WarningSeverity.Warning,
            "Browser mirror limits",
            "Two things can affect a browser mirror. First, Chromium-based browsers may pause drawing while their window is fully covered by another window; " +
            "keep at least part of the browser visible. Chromium has a feature flag for this occlusion behaviour that you can change yourself in its advanced settings. " +
            "Second, protected video (for example some streaming services) may appear black in a mirror. ViWer does not bypass content protection; use Real Window mode for that video.",
            new[]
            {
                Continue,
                new WarningAction("Use Real Window mode", WarningActionKind.SwitchToRealWindow),
                new WarningAction("How to fix a frozen mirror", WarningActionKind.OpenChromiumHelp),
                Cancel,
            });
    }

    private static CompatibilityWarning? ElectronFrame(WindowDescriptor target, ViewerMode mode, AnalysisOptions options)
    {
        if (!target.IsElectronLike)
        {
            return null;
        }

        return new CompatibilityWarning(
            "electron-frame",
            WarningSeverity.Warning,
            "This app draws its own title bar",
            $"{DisplayName(target)} is an Electron-style app and draws its own frame, so chromeless may do nothing visible. " +
            "Mirror mode is the more predictable choice.",
            new[] { UseMirror, Continue });
    }

    private static CompatibilityWarning? MinimizedOrMaximized(WindowDescriptor target, ViewerMode mode, AnalysisOptions options)
    {
        if (!target.IsMinimized && !target.IsMaximized)
        {
            return null;
        }

        var state = target.IsMinimized ? "minimized" : "maximized";
        return new CompatibilityWarning(
            "window-state",
            WarningSeverity.Info,
            $"Window is {state}",
            $"ViWer restores the window first, without taking focus from your current app.",
            new[] { Continue });
    }

    private static CompatibilityWarning? MinimumSize(WindowDescriptor target, ViewerMode mode, AnalysisOptions options)
    {
        if (!target.HasMinimumSize)
        {
            return null;
        }

        return new CompatibilityWarning(
            "minimum-size",
            WarningSeverity.Info,
            "This app has a minimum size",
            $"The app reports a minimum of about {target.MinimumWidth} x {target.MinimumHeight} pixels. The box may not shrink smaller than that. " +
            "Using its own frame keeps that limit; ViWer's own drag handles stop at the same size.",
            new[] { Continue });
    }

    private static CompatibilityWarning? AlreadyTopmost(WindowDescriptor target, ViewerMode mode, AnalysisOptions options)
    {
        if (!target.IsTopmost)
        {
            return null;
        }

        return new CompatibilityWarning(
            "already-topmost",
            WarningSeverity.Info,
            "Window is already always on top",
            "ViWer leaves it that way and puts it back into this state when you stop viewing.",
            new[] { Continue });
    }

    private static CompatibilityWarning? QueryFailed(WindowDescriptor target, ViewerMode mode, AnalysisOptions options)
    {
        if (!target.ProcessQueryFailed || target.IsElevated)
        {
            return null;
        }

        return new CompatibilityWarning(
            "query-failed",
            WarningSeverity.Warning,
            "Some details are unavailable",
            "Windows did not let ViWer read the executable or its details for this window. The session may be limited, and a saved layout cannot be used. " +
            "Mirror mode is usually the safer choice.",
            new[] { Continue, UseMirror });
    }

    private static CompatibilityWarning? MultipleWindows(WindowDescriptor target, ViewerMode mode, AnalysisOptions options)
    {
        if (target.SiblingWindowCount <= 1)
        {
            return null;
        }

        return new CompatibilityWarning(
            "sibling-windows",
            WarningSeverity.Info,
            "The app has more than one window",
            $"This process owns {target.SiblingWindowCount} windows. ViWer controls only the window you selected.",
            new[] { Continue });
    }

    private static string DisplayName(WindowDescriptor target) =>
        string.IsNullOrWhiteSpace(target.AppName) ? "this app" : target.AppName;
}

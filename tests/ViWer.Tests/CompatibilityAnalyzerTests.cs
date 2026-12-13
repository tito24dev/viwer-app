using ViWer.Core.Models;
using ViWer.Core.Services;
using Xunit;

namespace ViWer.Tests;

public sealed class CompatibilityAnalyzerTests
{
    private readonly CompatibilityAnalyzer _analyzer = new();
    private static readonly AnalysisOptions NotElevated = new(false);
    private static readonly AnalysisOptions Elevated = new(true);

    [Fact]
    public void ElevatedTarget_BlocksRealMode()
    {
        var warnings = _analyzer.Analyze(
            Fakes.Window(elevated: true),
            ViewerMode.RealWindow,
            NotElevated);

        var blocking = Assert.Single(warnings, w => w.Severity == WarningSeverity.Blocking);
        Assert.Contains(blocking.Actions, a => a.Kind == WarningActionKind.SwitchToMirror);
        Assert.Contains(blocking.Actions, a => a.Kind == WarningActionKind.RestartElevated);
        Assert.DoesNotContain(blocking.Actions, a => a.Kind == WarningActionKind.Continue);
    }

    [Fact]
    public void ElevatedTarget_DoesNotBlockMirror()
    {
        var warnings = _analyzer.Analyze(
            Fakes.Window(elevated: true),
            ViewerMode.Mirror,
            NotElevated);

        Assert.DoesNotContain(warnings, w => w.Id == "elevated-real-window");
    }

    [Fact]
    public void ElevatedViewer_SkipsElevationRule()
    {
        var warnings = _analyzer.Analyze(
            Fakes.Window(elevated: true),
            ViewerMode.RealWindow,
            Elevated);

        Assert.DoesNotContain(warnings, w => w.Severity == WarningSeverity.Blocking);
    }

    [Fact]
    public void Uwp_IsWarnedBeforeStarting()
    {
        var warnings = _analyzer.Analyze(
            Fakes.Window(uwp: true, appName: "Calculator", className: "ApplicationFrameWindow"),
            ViewerMode.RealWindow,
            NotElevated);

        var uwp = Assert.Single(warnings, w => w.Id == "uwp-frame");
        Assert.Equal(WarningSeverity.Warning, uwp.Severity);
        Assert.Contains(uwp.Actions, a => a.Kind == WarningActionKind.SwitchToMirror);
    }

    [Fact]
    public void ChromiumRealMode_ExplainsChromelessLimit()
    {
        var warnings = _analyzer.Analyze(Fakes.ChromiumMirrorTarget(), ViewerMode.RealWindow, NotElevated);

        var warning = Assert.Single(warnings, w => w.Id == "chromium-real-window");
        Assert.Contains("tab strip", warning.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ChromiumMirrorMode_HasOcclusionDrmAndHelp()
    {
        var warnings = _analyzer.Analyze(Fakes.ChromiumMirrorTarget(), ViewerMode.Mirror, NotElevated);

        var warning = Assert.Single(warnings, w => w.Id == "chromium-mirror");
        Assert.Contains(warning.Actions, a => a.Kind == WarningActionKind.OpenChromiumHelp);
        Assert.Contains("content protection", warning.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("occlusion", warning.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ExclusiveFullscreen_IsHardBlocked()
    {
        var warnings = _analyzer.Analyze(
            Fakes.Window(exclusiveFullscreen: true, appName: "Game"),
            ViewerMode.RealWindow,
            NotElevated);

        var blocking = Assert.Single(warnings, w => w.Severity == WarningSeverity.Blocking);
        Assert.True(blocking.IsHardBlock);
    }

    [Fact]
    public void Electron_IsWarned()
    {
        var warnings = _analyzer.Analyze(
            Fakes.Window(electron: true, appName: "Slack"),
            ViewerMode.Mirror,
            NotElevated);

        Assert.Contains(warnings, w => w.Id == "electron-frame");
    }

    [Fact]
    public void MinimizedMaximizedMinimumAndTopmost_AreInfo()
    {
        var warnings = _analyzer.Analyze(
            Fakes.Window(minimized: true, maximized: true, topmost: true, minWidth: 800, minHeight: 600),
            ViewerMode.RealWindow,
            NotElevated);

        Assert.All(warnings, w => Assert.Equal(WarningSeverity.Info, w.Severity));
        Assert.Contains(warnings, w => w.Id == "window-state");
        Assert.Contains(warnings, w => w.Id == "minimum-size");
        Assert.Contains(warnings, w => w.Id == "already-topmost");
    }

    [Fact]
    public void MultipleWindows_IsInfo()
    {
        var warnings = _analyzer.Analyze(Fakes.Window(siblings: 3), ViewerMode.RealWindow, NotElevated);

        Assert.Contains(warnings, w => w.Id == "sibling-windows");
    }

    [Fact]
    public void UnreadableProcess_IsWarned()
    {
        var warnings = _analyzer.Analyze(
            Fakes.Window(queryFailed: true, path: "Unavailable"),
            ViewerMode.RealWindow,
            NotElevated);

        Assert.Contains(warnings, w => w.Id == "query-failed");
    }

    [Fact]
    public void PlainNotepad_HasNoWarnings()
    {
        var warnings = _analyzer.Analyze(Fakes.Window(), ViewerMode.RealWindow, NotElevated);

        Assert.Empty(warnings);
    }

    [Fact]
    public void Warnings_AreSortedBySeverity()
    {
        var warnings = _analyzer.Analyze(
            Fakes.Window(elevated: true, minimized: true, appName: "Admin app"),
            ViewerMode.RealWindow,
            NotElevated);

        Assert.Equal(WarningSeverity.Blocking, warnings[0].Severity);
        Assert.Equal(WarningSeverity.Info, warnings[^1].Severity);
    }
}

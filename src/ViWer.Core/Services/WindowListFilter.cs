using ViWer.Core.Models;

namespace ViWer.Core.Services;

/// <summary>Selects pickable windows: visible, titled, not ViWer itself, not a shell surface.</summary>
public static class WindowListFilter
{
    private static readonly HashSet<string> ShellClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "DV2ControlHost",
        "MsgrIMEWindowClass",
        "SysShadow",
        "ForegroundStaging",
        "XamlExplorerHostIslandWindow",
    };

    public static bool Accept(WindowDescriptor window, int ownProcessId)
    {
        if (window.Handle == nint.Zero)
        {
            return false;
        }

        if (window.ProcessId <= 0 || window.ProcessId == ownProcessId)
        {
            return false;
        }

        if (!window.IsVisible)
        {
            return false;
        }

        if (window.IsCloaked)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(window.Title))
        {
            return false;
        }

        if (window.IsToolWindow && !window.HasAppWindowStyle)
        {
            return false;
        }

        if (ShellClasses.Contains(window.ClassName))
        {
            return false;
        }

        return true;
    }
}

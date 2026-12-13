using System.Runtime.InteropServices;
using ViWer.Core.Models;
using static ViWer.Core.Interop.NativeMethods;

namespace ViWer.Core.Interop;

/// <summary>DWM thumbnail helpers. The compositor draws the thumbnail above the host's WPF content.</summary>
public static class DwmInterop
{
    /// <summary>Registers a live thumbnail of <paramref name="source"/> in <paramref name="destination"/>. Unregister the id, or it lives as long as the host.</summary>
    public static int RegisterThumbnail(nint destination, nint source, out nint thumbnailId) =>
        NativeMethods.DwmRegisterThumbnail(destination, source, out thumbnailId);

    public static int UnregisterThumbnail(nint thumbnailId) =>
        NativeMethods.DwmUnregisterThumbnail(thumbnailId);

    /// <summary>Sets rectangles, opacity and visibility in one call. Pixels; the source size comes from <see cref="TryQuerySourceSize"/>.</summary>
    public static int UpdateThumbnail(
        nint thumbnailId,
        ScreenRect destination,
        ScreenRect source,
        byte opacity,
        bool visible)
    {
        var properties = new DWM_THUMBNAIL_PROPERTIES
        {
            dwFlags = DWM_TNP_RECTDESTINATION | DWM_TNP_RECTSOURCE | DWM_TNP_OPACITY | DWM_TNP_VISIBLE,
            rcDestination = ToRect(destination),
            rcSource = ToRect(source),
            opacity = opacity,
            fVisible = visible ? 1 : 0,
            fSourceClientAreaOnly = 0,
        };

        return NativeMethods.DwmUpdateThumbnailProperties(thumbnailId, ref properties);
    }

    public static int SetThumbnailVisibility(nint thumbnailId, bool visible)
    {
        var properties = new DWM_THUMBNAIL_PROPERTIES
        {
            dwFlags = DWM_TNP_VISIBLE,
            fVisible = visible ? 1 : 0,
        };
        return NativeMethods.DwmUpdateThumbnailProperties(thumbnailId, ref properties);
    }

    /// <summary>Whole source window, non-client frame included. This is the space a source rectangle uses.</summary>
    public static bool TryQuerySourceSize(nint thumbnailId, out SourceSizeInfo size)
    {
        size = default;
        if (NativeMethods.DwmQueryThumbnailSourceSize(thumbnailId, out SIZE native) != 0)
        {
            return false;
        }

        if (native.cx <= 0 || native.cy <= 0)
        {
            return false;
        }

        size = new SourceSizeInfo(native.cx, native.cy);
        return true;
    }

    private static RECT ToRect(ScreenRect rect) => new()
    {
        Left = rect.Left,
        Top = rect.Top,
        Right = rect.Left + rect.Width,
        Bottom = rect.Top + rect.Height,
    };
}

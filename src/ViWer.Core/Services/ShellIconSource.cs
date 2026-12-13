using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using ViWer.Core.Interop;

namespace ViWer.Core.Services;

/// <summary>Provides a PNG icon for an executable, or null when none can be read.</summary>
public interface IIconSource
{
    byte[]? TryGetPng(string executablePath);
}

/// <summary>Reads an executable's icon as PNG: the file icon first, the shell icon as fallback.</summary>
public sealed class ShellIconSource : IIconSource
{
    private const int PngLargeIcon = 32;

    private readonly ILogger<ShellIconSource> _logger;

    public ShellIconSource(ILogger<ShellIconSource> logger)
    {
        _logger = logger;
    }

    public byte[]? TryGetPng(string executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            return null;
        }

        try
        {
            using var icon = LoadIcon(executablePath);
            if (icon is null)
            {
                _logger.LogWarning("No icon could be read for {Path}.", executablePath);
                return null;
            }

            using var bitmap = icon.ToBitmap();
            using var resized = Resize(bitmap, PngLargeIcon);
            using var stream = new MemoryStream();
            resized.Save(stream, ImageFormat.Png);
            return stream.ToArray();
        }
        catch (Exception ex) when (ex is ArgumentException or ExternalException or OutOfMemoryException or Win32Exception or IOException)
        {
            _logger.LogDebug(ex, "Icon extraction failed for {Path}.", executablePath);
            return null;
        }
    }

    private Icon? LoadIcon(string executablePath)
    {
        try
        {
            var icon = Icon.ExtractAssociatedIcon(executablePath);
            if (icon is not null)
            {
                return icon;
            }
        }
        catch (Exception ex) when (ex is ArgumentException or FileNotFoundException or Win32Exception)
        {
            _logger.LogDebug(ex, "ExtractAssociatedIcon failed for {Path}; trying the shell.", executablePath);
        }

        return LoadShellIcon(executablePath);
    }

    private Icon? LoadShellIcon(string executablePath)
    {
        nint iconHandle = nint.Zero;
        try
        {
            var info = new NativeMethods.SHFILEINFO();
            var result = NativeMethods.SHGetFileInfoW(
                executablePath,
                0,
                ref info,
                (uint)Marshal.SizeOf<NativeMethods.SHFILEINFO>(),
                NativeMethods.SHGFI_ICON | NativeMethods.SHGFI_LARGEICON);

            if (result == nint.Zero || info.hIcon == nint.Zero)
            {
                _logger.LogDebug(
                    "The shell returned no icon for {Path} (error {Error}).",
                    executablePath,
                    Marshal.GetLastWin32Error());
                return null;
            }

            iconHandle = info.hIcon;
            using var borrowed = Icon.FromHandle(iconHandle);
            return (Icon)borrowed.Clone();
        }
        catch (Exception ex) when (ex is ArgumentException or ExternalException)
        {
            _logger.LogDebug(ex, "Shell icon extraction failed for {Path}.", executablePath);
            return null;
        }
        finally
        {
            if (iconHandle != nint.Zero)
            {
                NativeMethods.DestroyIcon(iconHandle);
            }
        }
    }

    private static Bitmap Resize(Bitmap source, int size)
    {
        var target = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(target);
        graphics.Clear(Color.Transparent);
        graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        graphics.DrawImage(source, 0, 0, size, size);
        return target;
    }
}

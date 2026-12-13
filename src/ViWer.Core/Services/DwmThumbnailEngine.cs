using Microsoft.Extensions.Logging;
using ViWer.Core.Abstractions;
using ViWer.Core.Interop;
using ViWer.Core.Calculations;
using ViWer.Core.Models;

namespace ViWer.Core.Services;

/// <summary>DWM thumbnail mirror. The crop is recomputed on every update, so resizes and DPI changes keep it valid.</summary>
public sealed class DwmThumbnailEngine : IMirrorEngine
{
    private readonly ILogger<DwmThumbnailEngine> _logger;
    private nint _thumbnail;
    private nint _host;
    private nint _source;
    private CropFraction? _crop;
    private double _opacity = 1.0;
    private bool _visible = true;

    public DwmThumbnailEngine(ILogger<DwmThumbnailEngine> logger)
    {
        _logger = logger;
    }

    public bool IsAttached => _thumbnail != nint.Zero;

    public string? Attach(nint host, nint source, CropFraction? crop, double opacity)
    {
        Detach();
        _crop = crop?.Normalized();
        _opacity = System.Math.Clamp(opacity, 0.05, 1.0);

        var result = DwmInterop.RegisterThumbnail(host, source, out var thumbnail);
        if (result < 0 || thumbnail == nint.Zero)
        {
            _logger.LogError("DwmRegisterThumbnail failed with HRESULT 0x{Result:X8}.", result);
            return "The desktop compositor refused to mirror this window. Try Real Window mode.";
        }

        _thumbnail = thumbnail;
        _host = host;
        _source = source;

        if (GetSourceSize() is null)
        {
            Detach();
            return "ViWer could not read the source window size. Try Real Window mode.";
        }

        Update(_crop, _opacity);
        _logger.LogInformation("Mirror attached to 0x{Source:X} in host 0x{Host:X}.", source, host);
        return null;
    }

    public void Update(CropFraction? crop, double opacity)
    {
        _crop = crop?.Normalized();
        _opacity = System.Math.Clamp(opacity, 0.05, 1.0);

        if (_thumbnail == nint.Zero)
        {
            return;
        }

        var size = GetSourceSize();
        if (size is null)
        {
            return;
        }

        if (!WindowInterop.TryGetClientRectOnScreen(_host, out var client))
        {
            return;
        }

        var sourceRect = _crop.HasValue
            ? CropMath.ToPixels(_crop.Value, size.Value.Width, size.Value.Height)
            : new ScreenRect(0, 0, size.Value.Width, size.Value.Height);
        var destination = new ScreenRect(0, 0, System.Math.Max(1, client.Width), System.Math.Max(1, client.Height));
        var alpha = (byte)System.Math.Clamp(System.Math.Round(_opacity * 255), 0, 255);

        var hr = DwmInterop.UpdateThumbnail(_thumbnail, destination, sourceRect, alpha, _visible);
        if (hr < 0)
        {
            _logger.LogWarning("DwmUpdateThumbnailProperties failed with HRESULT 0x{Hr:X8}.", hr);
        }
    }

    public void SetVisible(bool visible)
    {
        _visible = visible;
        if (_thumbnail == nint.Zero)
        {
            return;
        }

        DwmInterop.SetThumbnailVisibility(_thumbnail, visible);
    }

    public SourceSizeInfo? GetSourceSize()
    {
        if (_thumbnail == nint.Zero)
        {
            return null;
        }

        return DwmInterop.TryQuerySourceSize(_thumbnail, out var size) ? size : null;
    }

    public void Detach()
    {
        if (_thumbnail != nint.Zero)
        {
            DwmInterop.UnregisterThumbnail(_thumbnail);
            _thumbnail = nint.Zero;
        }

        _host = nint.Zero;
        _source = nint.Zero;
    }

    public void Dispose() => Detach();
}

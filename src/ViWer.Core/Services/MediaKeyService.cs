using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using ViWer.Core.Abstractions;
using ViWer.Core.Interop;
using static ViWer.Core.Interop.NativeMethods;

namespace ViWer.Core.Services;

/// <summary>Sends the system media keys with SendInput. They reach whichever app owns media controls.</summary>
public sealed class MediaKeyService : IMediaKeyService
{
    private readonly ILogger<MediaKeyService> _logger;

    public MediaKeyService(ILogger<MediaKeyService> logger)
    {
        _logger = logger;
    }

    public bool Send(MediaKeyCommand command)
    {
        var key = command switch
        {
            MediaKeyCommand.PlayPause => VK_MEDIA_PLAY_PAUSE,
            MediaKeyCommand.NextTrack => VK_MEDIA_NEXT_TRACK,
            MediaKeyCommand.PreviousTrack => VK_MEDIA_PREV_TRACK,
            _ => VK_MEDIA_PLAY_PAUSE,
        };

        var sent = InputInterop.SendMediaKey(key);
        if (!sent)
        {
            _logger.LogWarning(
                "SendInput could not send media key 0x{Key:X} (error {Error}).",
                key,
                Marshal.GetLastWin32Error());
        }

        return sent;
    }
}

using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using ViWer.Core.Abstractions;
using ViWer.Core.Interop;
using static ViWer.Core.Interop.NativeMethods;

namespace ViWer.Core.Services;

public sealed record HotkeyDefinition(int Id, string Name, string Gesture, int Modifiers, uint VirtualKey);

/// <summary>Failures are reported, not thrown.</summary>
public sealed record HotkeyRegistration(string Name, string Gesture, bool Registered, int ErrorCode);

/// <summary>A message-only window on its own thread. RegisterHotKey is thread-affine.</summary>
public sealed class HotkeyWindow : IDisposable
{
    private const uint WmQuit = 0x0012;

    private readonly IReadOnlyList<HotkeyDefinition> _definitions;
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _ready = new(false);
    private readonly WndProcDelegate _wndProc;
    private readonly List<HotkeyRegistration> _registrations = new();
    private nint _handle;
    private uint _threadId;
    private volatile bool _disposed;

    public HotkeyWindow(IReadOnlyList<HotkeyDefinition> definitions)
    {
        _definitions = definitions;
        _wndProc = WndProc;

        _thread = new Thread(ThreadMain)
        {
            IsBackground = true,
            Name = "ViWer.Hotkeys",
        };
        _thread.Start();

        if (!_ready.Wait(TimeSpan.FromSeconds(3)))
        {
            throw new ViwerException("The hotkey listener did not start in time. Global hotkeys are not available.");
        }

        if (_handle == nint.Zero)
        {
            throw new ViwerException("Windows did not create the hotkey listener. Global hotkeys are not available.");
        }
    }

    public event EventHandler<int>? HotkeyPressed;

    public IReadOnlyList<HotkeyRegistration> Registrations => _registrations;

    private void ThreadMain()
    {
        _threadId = NativeMethods.GetCurrentThreadId();
        _handle = NativeMethods.CreateWindowExW(
            0,
            "STATIC",
            "ViWer.HotkeyWindow",
            0,
            0,
            0,
            0,
            0,
            HWND_MESSAGE,
            nint.Zero,
            nint.Zero,
            nint.Zero);

        if (_handle != nint.Zero)
        {
            foreach (var definition in _definitions)
            {
                var ok = NativeMethods.RegisterHotKey(
                    _handle,
                    definition.Id,
                    definition.Modifiers | MOD_NOREPEAT,
                    definition.VirtualKey);
                var error = ok ? 0 : Marshal.GetLastWin32Error();
                _registrations.Add(new HotkeyRegistration(definition.Name, definition.Gesture, ok, error));
            }
        }

        _ready.Set();

        if (_handle == nint.Zero)
        {
            return;
        }

        try
        {
            while (NativeMethods.GetMessageW(out var message, nint.Zero, 0, 0) > 0)
            {
                NativeMethods.TranslateMessage(ref message);
                NativeMethods.DispatchMessageW(ref message);
            }
        }
        catch (Exception)
        {
            // A hotkey thread must never take the app down.
        }
    }

    private nint WndProc(nint hwnd, uint message, nint wParam, nint lParam)
    {
        if (message == WM_HOTKEY)
        {
            HotkeyPressed?.Invoke(this, (int)wParam);
            return nint.Zero;
        }

        if (message == WM_DESTROY)
        {
            NativeMethods.PostThreadMessageW(_threadId, WmQuit, nint.Zero, nint.Zero);
            return nint.Zero;
        }

        return NativeMethods.DefWindowProcW(hwnd, message, wParam, lParam);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_handle != nint.Zero)
        {
            // WM_CLOSE destroys the window on its own thread; WM_DESTROY then ends the message loop.
            foreach (var registration in _registrations.Where(r => r.Registered))
            {
                var definition = _definitions.FirstOrDefault(d => d.Name == registration.Name);
                if (definition is not null)
                {
                    NativeMethods.UnregisterHotKey(_handle, definition.Id);
                }
            }

            NativeMethods.PostMessageW(_handle, WM_CLOSE, nint.Zero, nint.Zero);
            NativeMethods.PostThreadMessageW(_threadId, WmQuit, nint.Zero, nint.Zero);
        }

        _thread.Join(TimeSpan.FromSeconds(2));
        _ready.Dispose();
    }
}

/// <summary>Registers the default hotkeys and reports conflicts in plain language.</summary>
public sealed class HotkeyService : IHotkeyService
{
    public const string PlayPauseGesture = "Ctrl+Alt+Space";
    public const string NextGesture = "Ctrl+Alt+Right";
    public const string PreviousGesture = "Ctrl+Alt+Left";
    public const string EmergencyGesture = "Ctrl+Alt+Shift+R";

    private HotkeyWindow? _window;
    private bool _disposed;

    public event EventHandler<MediaKeyCommand>? MediaKeyPressed;

    public event EventHandler? EmergencyRestorePressed;

    public IReadOnlyList<string> RegisterDefaults()
    {
        var definitions = new[]
        {
            new HotkeyDefinition(1, "Play/Pause", PlayPauseGesture, MOD_CONTROL | MOD_ALT, 0x20),
            new HotkeyDefinition(2, "Next track", NextGesture, MOD_CONTROL | MOD_ALT, 0x27),
            new HotkeyDefinition(3, "Previous track", PreviousGesture, MOD_CONTROL | MOD_ALT, 0x25),
            new HotkeyDefinition(4, "Restore everything", EmergencyGesture, MOD_CONTROL | MOD_ALT | MOD_SHIFT, 0x52),
        };

        try
        {
            _window = new HotkeyWindow(definitions);
        }
        catch (ViwerException)
        {
            return new[] { "Global hotkeys could not start." };
        }

        _window.HotkeyPressed += OnHotkeyPressed;

        var conflicts = new List<string>();
        foreach (var registration in _window.Registrations)
        {
            if (registration.Registered)
            {
                continue;
            }

            var reason = registration.ErrorCode == 1409
                ? "is already used by another app"
                : $"could not be registered (error {registration.ErrorCode})";
            conflicts.Add($"{registration.Gesture} for {registration.Name} {reason}.");
        }

        return conflicts;
    }

    private void OnHotkeyPressed(object? sender, int id)
    {
        switch (id)
        {
            case 1:
                MediaKeyPressed?.Invoke(this, MediaKeyCommand.PlayPause);
                break;
            case 2:
                MediaKeyPressed?.Invoke(this, MediaKeyCommand.NextTrack);
                break;
            case 3:
                MediaKeyPressed?.Invoke(this, MediaKeyCommand.PreviousTrack);
                break;
            case 4:
                EmergencyRestorePressed?.Invoke(this, EventArgs.Empty);
                break;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_window is not null)
        {
            _window.HotkeyPressed -= OnHotkeyPressed;
            _window.Dispose();
        }
    }
}

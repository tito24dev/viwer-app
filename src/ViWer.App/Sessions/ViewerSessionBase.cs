using ViWer.Core.Abstractions;
using ViWer.Core.Models;

namespace ViWer.App.Sessions;

/// <summary>Common identity and events for the two session kinds.</summary>
internal abstract class ViewerSessionBase
{
    protected ViewerSessionBase(Guid id, WindowDescriptor target, ViewerOptions options, ViewerSessionInfo info)
    {
        Id = id;
        Target = target;
        Options = options;
        Info = info;
    }

    public Guid Id { get; }

    public WindowDescriptor Target { get; }

    public ViewerOptions Options { get; }

    public ViewerSessionInfo Info { get; }

    /// <summary>Raised when the user closes the box or presses Stop.</summary>
    public event EventHandler? StopRequested;

    /// <summary>Raised when the user asks to switch between Real Window and Mirror.</summary>
    public event EventHandler? ModeSwitchRequested;

    /// <summary>Raised when the source window disappears on its own.</summary>
    public event EventHandler<SessionEndedEventArgs>? Ended;

    public abstract Task StartAsync();

    public abstract Task StopAsync(bool restore);

    public abstract void RestoreSynchronously();

    public abstract void Focus();

    protected void RequestStop() => StopRequested?.Invoke(this, EventArgs.Empty);

    protected void RequestModeSwitch() => ModeSwitchRequested?.Invoke(this, EventArgs.Empty);

    protected void RaiseEnded(string reason) => Ended?.Invoke(this, new SessionEndedEventArgs(Info, reason));
}

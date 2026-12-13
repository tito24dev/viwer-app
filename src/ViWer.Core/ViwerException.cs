namespace ViWer.Core;

/// <summary>An error whose message is already fit to show the user.</summary>
public sealed class ViwerException : Exception
{
    public ViwerException(string message)
        : base(message)
    {
    }

    public ViwerException(string message, Exception? inner)
        : base(message, inner)
    {
    }
}

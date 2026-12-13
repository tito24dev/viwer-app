namespace ViWer.Core;

/// <summary>Every file ViWer writes to. The root defaults to %AppData%\ViWer.</summary>
public sealed class AppPaths
{
    public AppPaths(string? root = null)
    {
        Root = string.IsNullOrWhiteSpace(root)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ViWer")
            : Path.GetFullPath(root);
    }

    public string Root { get; }

    public string LayoutsFile => Path.Combine(Root, "layouts.json");

    public string SettingsFile => Path.Combine(Root, "settings.json");

    public string JournalFile => Path.Combine(Root, "journal.json");

    public string LogsDirectory => Path.Combine(Root, "logs");

    public void EnsureCreated()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(LogsDirectory);
    }
}

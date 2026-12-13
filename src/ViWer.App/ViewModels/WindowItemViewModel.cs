using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using ViWer.Core.Models;

namespace ViWer.App.ViewModels;

/// <summary>One pickable window. Descriptor values are refreshed in place so the list keeps its scroll
/// position and selection during the silent two-second refresh.</summary>
public partial class WindowItemViewModel : ObservableObject
{
    [ObservableProperty]
    private string _appName;

    [ObservableProperty]
    private string _title;

    [ObservableProperty]
    private string _pathText;

    [ObservableProperty]
    private ImageSource? _icon;

    [ObservableProperty]
    private bool _showTitleSubline;

    public WindowItemViewModel(WindowDescriptor descriptor)
    {
        _appName = descriptor.AppName;
        _title = descriptor.Title;
        _pathText = descriptor.ExecutablePath;
        Descriptor = descriptor;
    }

    public WindowDescriptor Descriptor { get; private set; }

    public nint Handle => Descriptor.Handle;

    public bool IconRequested { get; set; }

    public string AccessibleName => $"{AppName}. {Title}";

    public void Update(WindowDescriptor descriptor)
    {
        Descriptor = descriptor;
        if (!string.Equals(AppName, descriptor.AppName, StringComparison.Ordinal))
        {
            AppName = descriptor.AppName;
        }

        if (!string.Equals(Title, descriptor.Title, StringComparison.Ordinal))
        {
            Title = descriptor.Title;
        }

        if (!string.Equals(PathText, descriptor.ExecutablePath, StringComparison.Ordinal))
        {
            PathText = descriptor.ExecutablePath;
        }
    }
}

using System.Windows;
using Wpf.Ui.Controls;
using TextBlock = System.Windows.Controls.TextBlock;

namespace ViWer.App.Views;

/// <summary>A small Fluent modal used for confirmations, errors, prompts and the recovery offer.</summary>
public partial class MessageDialog : FluentWindow
{
    public MessageDialog(
        string title,
        string heading,
        string body,
        string primaryText,
        string? secondaryText = null)
    {
        InitializeComponent();
        Bar.Title = title;
        HeadingText.Text = heading;
        BodyText.Text = body;
        BodyText.Visibility = string.IsNullOrWhiteSpace(body) ? Visibility.Collapsed : Visibility.Visible;
        PrimaryButton.Content = primaryText;
        SecondaryButton.Content = secondaryText;
        SecondaryButton.Visibility = secondaryText is null ? Visibility.Collapsed : Visibility.Visible;
        Loaded += (_, _) => FocusInput();
    }

    public bool? Result { get; private set; }

    public string InputText => InputBox.Text;

    public MessageDialog ShowInput(string initialValue)
    {
        InputBox.Text = initialValue;
        InputBox.Visibility = Visibility.Visible;
        return this;
    }

    public MessageDialog WithDetails(IEnumerable<string> lines)
    {
        foreach (var line in lines)
        {
            DetailPanel.Children.Add(new TextBlock
            {
                Text = line,
                FontSize = 12.5,
                Margin = new Thickness(0, 2, 0, 2),
                TextWrapping = TextWrapping.Wrap,
                Foreground = (System.Windows.Media.Brush)FindResource("ViwerTextBrush"),
            });
        }

        return this;
    }

    private void FocusInput()
    {
        if (InputBox.Visibility == Visibility.Visible)
        {
            InputBox.Focus();
            InputBox.SelectAll();
        }
        else
        {
            PrimaryButton.Focus();
        }
    }

    private void OnPrimary(object sender, RoutedEventArgs e)
    {
        Result = true;
        DialogResult = true;
    }

    private void OnSecondary(object sender, RoutedEventArgs e)
    {
        Result = false;
        DialogResult = false;
    }
}

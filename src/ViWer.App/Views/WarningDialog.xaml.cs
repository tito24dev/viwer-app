using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ViWer.App.Infrastructure;
using ViWer.Core.Models;
using Wpf.Ui.Controls;
using Button = System.Windows.Controls.Button;
using TextBlock = System.Windows.Controls.TextBlock;

namespace ViWer.App.Views;

/// <summary>Pre-session compatibility report. Continue is disabled when a blocking finding has no workaround.</summary>
public partial class WarningDialog : FluentWindow
{
    private readonly IReadOnlyList<CompatibilityWarning> _warnings;
    private readonly Action _showHelp;

    public WarningDialog(
        WindowDescriptor target,
        IReadOnlyList<CompatibilityWarning> warnings,
        ViewerMode mode,
        Action showHelp)
    {
        InitializeComponent();
        _warnings = warnings;
        _showHelp = showHelp;

        TargetText.Text = $"{target.AppName}  -  {(mode == ViewerMode.RealWindow ? "Real Window mode" : "Mirror mode")}";
        BuildWarnings();

        var canContinue = warnings.All(w => w.Severity != WarningSeverity.Blocking);
        ContinueButton.IsEnabled = canContinue;
        if (!canContinue)
        {
            BlockedNote.Text = "This combination cannot work. Choose one of the available alternatives.";
            BlockedNote.Visibility = Visibility.Visible;
            ContinueButton.Visibility = Visibility.Collapsed;
        }

        var offersMirror = warnings.SelectMany(w => w.Actions).Any(a => a.Kind == WarningActionKind.SwitchToMirror);
        var offersReal = warnings.SelectMany(w => w.Actions).Any(a => a.Kind == WarningActionKind.SwitchToRealWindow);
        if (offersMirror || canContinue == false)
        {
            ModeButton.Content = "Use Mirror mode";
            ModeButton.Visibility = Visibility.Visible;
        }
        else if (offersReal)
        {
            ModeButton.Content = "Use Real Window mode";
            ModeButton.Visibility = Visibility.Visible;
        }

        var restart = warnings.SelectMany(w => w.Actions).Any(a => a.Kind == WarningActionKind.RestartElevated);
        RestartButton.Visibility = restart ? Visibility.Visible : Visibility.Collapsed;

        if (canContinue)
        {
            ContinueButton.IsDefault = true;
        }
        else
        {
            ModeButton.IsDefault = true;
            ModeButton.Focus();
        }
    }

    public WarningDecision Decision { get; private set; } = WarningDecision.Cancel;

    private void BuildWarnings()
    {
        foreach (var warning in _warnings)
        {
            var card = new Border
            {
                Background = (Brush)FindResource("ViwerCardBrush"),
                BorderBrush = (Brush)FindResource("ViwerCardStrokeBrush"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(9),
                Padding = new Thickness(14, 12, 14, 12),
                Margin = new Thickness(0, 0, 0, 8),
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var (glyph, color) = warning.Severity switch
            {
                WarningSeverity.Blocking => ("\uEA39", "#E86A6A"),
                WarningSeverity.Warning => ("\uE7BA", "#E8B34A"),
                _ => ("\uE946", "#6CB8F6"),
            };

            var icon = new TextBlock
            {
                Text = glyph,
                FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                FontSize = 17,
                Foreground = (Brush)new BrushConverter().ConvertFromString(color)!,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 1, 0, 0),
            };
            Grid.SetColumn(icon, 0);
            grid.Children.Add(icon);

            var text = new StackPanel();
            text.Children.Add(new TextBlock
            {
                Text = warning.Title,
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)FindResource("ViwerTextBrush"),
                TextWrapping = TextWrapping.Wrap,
            });
            text.Children.Add(new TextBlock
            {
                Text = warning.Message,
                FontSize = 12.5,
                Margin = new Thickness(0, 4, 0, 0),
                Foreground = (Brush)FindResource("ViwerTextSecondaryBrush"),
                TextWrapping = TextWrapping.Wrap,
            });

            if (warning.Actions.Any(a => a.Kind == WarningActionKind.OpenChromiumHelp))
            {
                var link = new Button
                {
                    Content = "How to fix a frozen browser mirror",
                    HorizontalAlignment = HorizontalAlignment.Left,
                    Margin = new Thickness(0, 6, 0, 0),
                    Padding = new Thickness(0),
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    Foreground = (Brush)FindResource("ViwerAccentBrush"),
                    Cursor = System.Windows.Input.Cursors.Hand,
                    FontSize = 12,
                };
                link.Click += (_, _) => _showHelp();
                text.Children.Add(link);
            }

            Grid.SetColumn(text, 1);
            grid.Children.Add(text);
            card.Child = grid;
            WarningPanel.Children.Add(card);
        }
    }

    private void OnContinue(object sender, RoutedEventArgs e)
    {
        Decision = WarningDecision.Continue;
        DialogResult = true;
    }

    private void OnSwitchMode(object sender, RoutedEventArgs e)
    {
        Decision = WarningDecision.SwitchMode;
        DialogResult = true;
    }

    private void OnRestart(object sender, RoutedEventArgs e)
    {
        Decision = WarningDecision.RestartElevated;
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        Decision = WarningDecision.Cancel;
        DialogResult = false;
    }
}

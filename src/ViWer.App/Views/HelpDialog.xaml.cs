using System.Windows;
using Wpf.Ui.Controls;

namespace ViWer.App.Views;

public partial class HelpDialog : FluentWindow
{
    public HelpDialog()
    {
        InitializeComponent();
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}

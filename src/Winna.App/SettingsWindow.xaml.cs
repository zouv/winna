using Microsoft.UI.Xaml;
using Winna.App.ViewModels;

namespace Winna.App;

public sealed partial class SettingsWindow : Window
{
    public SettingsWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        Root.RequestedTheme = ElementTheme.Dark;
        Root.DataContext = viewModel;
        Title = "Winna Settings";
        AppWindow.Resize(new Windows.Graphics.SizeInt32(560, 620));
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}

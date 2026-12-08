using Microsoft.UI.Xaml;
using Winna.App.ViewModels;

namespace Winna.App;

public sealed partial class SubtitleSearchWindow : Window
{
    private readonly SubtitleSearchViewModel viewModel;

    internal SubtitleSearchWindow(MainViewModel mainViewModel)
    {
        InitializeComponent();
        Root.RequestedTheme = ElementTheme.Dark;
        viewModel = new SubtitleSearchViewModel(mainViewModel);
        Root.DataContext = viewModel;
        Title = "Winna — Online subtitles";
        AppWindow.Resize(new Windows.Graphics.SizeInt32(700, 580));
    }

    private async void Search_Click(object sender, RoutedEventArgs e)
    {
        var language = LanguageBox.SelectedItem as string ?? "en";
        await viewModel.SearchAsync(QueryBox.Text, language);
    }

    private async void Download_Click(object sender, RoutedEventArgs e) =>
        await viewModel.DownloadSelectedAsync();
}

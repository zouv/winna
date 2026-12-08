using System.Collections.ObjectModel;
using Winna.Core.Subtitles;

namespace Winna.App.ViewModels;

public sealed class SubtitleSearchViewModel : ObservableObject
{
    private readonly MainViewModel mainViewModel;
    private string status;
    private bool isBusy;
    private OnlineSubtitle? selectedResult;

    internal SubtitleSearchViewModel(MainViewModel mainViewModel)
    {
        this.mainViewModel = mainViewModel;
        status = mainViewModel.OnlineSubtitlesAvailable
            ? "Enter a title and search OpenSubtitles."
            : "Online subtitles are disabled. Set WINNA_OPENSUBTITLES_API_KEY and restart Winna.";
    }

    public ObservableCollection<OnlineSubtitle> Results { get; } = new();

    public IReadOnlyList<string> Languages { get; } =
        ["en", "zh-cn", "zh-tw", "ja", "ko", "fr", "de", "es", "ru"];

    public bool CanSearch => mainViewModel.OnlineSubtitlesAvailable;

    public string Status
    {
        get => status;
        private set => SetProperty(ref status, value);
    }

    public bool IsBusy
    {
        get => isBusy;
        private set => SetProperty(ref isBusy, value);
    }

    public OnlineSubtitle? SelectedResult
    {
        get => selectedResult;
        set => SetProperty(ref selectedResult, value);
    }

    internal async Task SearchAsync(string query, string language)
    {
        if (!CanSearch)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(query))
        {
            Status = "Enter a movie or episode title.";
            return;
        }

        IsBusy = true;
        Status = "Searching OpenSubtitles…";
        try
        {
            var results = await mainViewModel.SearchOnlineSubtitlesAsync(query.Trim(), language);
            Results.Clear();
            foreach (var result in results)
            {
                Results.Add(result);
            }

            Status = results.Count == 0 ? "No subtitles found." : $"Found {results.Count} subtitle(s).";
        }
        catch (Exception exception)
        {
            Status = exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }

    internal async Task DownloadSelectedAsync()
    {
        if (SelectedResult is null)
        {
            Status = "Select a subtitle first.";
            return;
        }

        IsBusy = true;
        Status = "Downloading subtitle…";
        try
        {
            await mainViewModel.DownloadOnlineSubtitleAsync(SelectedResult);
            Status = $"Loaded {SelectedResult.DisplayName}.";
        }
        catch (Exception exception)
        {
            Status = exception.Message;
        }
        finally
        {
            IsBusy = false;
        }
    }
}

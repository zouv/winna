namespace Winna.Core.Playback;

public sealed record MediaItem(string Source)
{
    public string Title
    {
        get
        {
            if (Uri.TryCreate(Source, UriKind.Absolute, out var uri))
            {
                return uri.IsFile ? Path.GetFileName(uri.LocalPath) : uri.Host + uri.AbsolutePath;
            }

            return Path.GetFileName(Source);
        }
    }
}

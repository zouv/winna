namespace Winna.Core.Activation;

public static class MediaSourceResolver
{
    private const string SchemePrefix = "winna://";

    public static string Resolve(string source)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        if (!source.StartsWith(SchemePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return source;
        }

        var remainder = source[SchemePrefix.Length..];
        var queryIndex = remainder.IndexOf('?');
        if (queryIndex >= 0)
        {
            var query = remainder[(queryIndex + 1)..];
            foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var separator = pair.IndexOf('=');
                if (separator <= 0)
                {
                    continue;
                }

                var key = Uri.UnescapeDataString(pair[..separator]);
                if (string.Equals(key, "url", StringComparison.OrdinalIgnoreCase))
                {
                    var value = Uri.UnescapeDataString(pair[(separator + 1)..]);
                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        return value;
                    }
                }
            }
        }

        var path = Uri.UnescapeDataString(remainder);
        if (Uri.TryCreate(path, UriKind.Absolute, out var uri) && uri.Scheme == "file")
        {
            return uri.LocalPath;
        }

        return path;
    }
}

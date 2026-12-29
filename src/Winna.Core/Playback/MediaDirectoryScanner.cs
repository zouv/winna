namespace Winna.Core.Playback;

/// <summary>同目录发现的播放列表（自然排序）与当前文件下标。</summary>
public sealed record DirectoryPlaylist(IReadOnlyList<string> Sources, int CurrentIndex);

/// <summary>识别本地视频并按自然顺序列出同一目录下的视频文件。</summary>
public static class MediaDirectoryScanner
{
    private static readonly HashSet<string> VideoExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".m4v", ".mkv", ".avi", ".mov", ".wmv", ".flv", ".webm",
        ".mpg", ".mpeg", ".m2v", ".ts", ".m2ts", ".mts", ".3gp", ".3g2",
        ".ogv", ".rm", ".rmvb", ".vob", ".asf", ".divx", ".f4v",
        ".tp", ".trp", ".mxf", ".wtv", ".dvr-ms",
    };

    public static IReadOnlyCollection<string> SupportedVideoExtensions => VideoExtensions;

    public static bool IsVideoFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        return VideoExtensions.Contains(Path.GetExtension(path));
    }

    /// <summary>把本地路径或 file:// URL 解析为完整本地路径；http/https 等远程源返回 false。</summary>
    public static bool TryResolveLocalPath(string source, out string path)
    {
        path = string.Empty;
        if (string.IsNullOrWhiteSpace(source))
        {
            return false;
        }

        if (Uri.TryCreate(source, UriKind.Absolute, out var uri))
        {
            if (uri.IsFile)
            {
                path = uri.LocalPath;
                return !string.IsNullOrWhiteSpace(path);
            }

            if (!string.IsNullOrEmpty(uri.Scheme)
                && !string.Equals(uri.Scheme, Uri.UriSchemeFile, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        try
        {
            path = Path.GetFullPath(source);
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    /// <summary>
    /// 若 <paramref name="filePath"/> 是本地视频文件，返回同目录所有视频（含当前文件）按自然顺序排列的列表。
    /// 目录不存在、当前文件不是视频或无法访问时返回 null，由调用方回退到原始打开列表。
    /// </summary>
    public static DirectoryPlaylist? TryDiscover(string filePath)
    {
        if (!TryResolveLocalPath(filePath, out var fullPath) || !IsVideoFile(fullPath))
        {
            return null;
        }

        var directory = Path.GetDirectoryName(fullPath);
        if (string.IsNullOrEmpty(directory)
            || !Directory.Exists(directory)
            || !File.Exists(fullPath))
        {
            return null;
        }

        var files = new List<string>();
        try
        {
            foreach (var candidate in Directory.EnumerateFiles(directory))
            {
                if (IsVideoFile(candidate))
                {
                    files.Add(Path.GetFullPath(candidate));
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DirectoryNotFoundException)
        {
            return null;
        }

        if (!files.Contains(fullPath, StringComparer.OrdinalIgnoreCase))
        {
            files.Add(fullPath);
        }

        files.Sort((left, right) =>
        {
            var byName = NaturalStringComparer.Instance.Compare(Path.GetFileName(left), Path.GetFileName(right));
            return byName != 0 ? byName : StringComparer.OrdinalIgnoreCase.Compare(left, right);
        });

        var index = files.FindIndex(file => string.Equals(file, fullPath, StringComparison.OrdinalIgnoreCase));
        return new DirectoryPlaylist(files, index < 0 ? 0 : index);
    }
}

/// <summary>文件名自然排序：数字段按数值比较（"Ep 2" 排在 "Ep 10" 前）。</summary>
public sealed class NaturalStringComparer : IComparer<string>
{
    public static NaturalStringComparer Instance { get; } = new();

    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y))
        {
            return 0;
        }

        if (x is null)
        {
            return -1;
        }

        if (y is null)
        {
            return 1;
        }

        var i = 0;
        var j = 0;
        while (i < x.Length && j < y.Length)
        {
            if (char.IsAsciiDigit(x[i]) && char.IsAsciiDigit(y[j]))
            {
                var startX = i;
                while (i < x.Length && char.IsAsciiDigit(x[i]))
                {
                    i++;
                }

                var startY = j;
                while (j < y.Length && char.IsAsciiDigit(y[j]))
                {
                    j++;
                }

                var digitsX = x.AsSpan(startX, i - startX).TrimStart('0');
                var digitsY = y.AsSpan(startY, j - startY).TrimStart('0');
                var lengthCompare = digitsX.Length.CompareTo(digitsY.Length);
                if (lengthCompare != 0)
                {
                    return lengthCompare;
                }

                var numericCompare = digitsX.SequenceCompareTo(digitsY);
                if (numericCompare != 0)
                {
                    return numericCompare;
                }

                continue;
            }

            var charCompare = char.ToUpperInvariant(x[i]).CompareTo(char.ToUpperInvariant(y[j]));
            if (charCompare != 0)
            {
                return charCompare;
            }

            i++;
            j++;
        }

        return (x.Length - i).CompareTo(y.Length - j);
    }
}

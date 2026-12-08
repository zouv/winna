using Winna.Core.Activation;
using Xunit;

namespace Winna.Core.Tests;

public sealed class MediaSourceResolverTests
{
    [Fact]
    public void Resolve_DirectPath_ReturnsUnchanged()
    {
        Assert.Equal(@"C:\media\example.mkv", MediaSourceResolver.Resolve(@"C:\media\example.mkv"));
    }

    [Fact]
    public void Resolve_UrlQuery_DecodesTarget()
    {
        Assert.Equal(
            "https://example.com/watch?v=1&x=2",
            MediaSourceResolver.Resolve("winna://open?url=https%3A%2F%2Fexample.com%2Fwatch%3Fv%3D1%26x%3D2"));
    }

    [Fact]
    public void Resolve_EncodedFilePath_Decodes()
    {
        Assert.Equal(@"C:\media\my video.mkv", MediaSourceResolver.Resolve("winna://C%3A%5Cmedia%5Cmy%20video.mkv"));
    }

    [Fact]
    public void Resolve_Empty_Throws()
    {
        Assert.Throws<ArgumentException>(() => MediaSourceResolver.Resolve(" "));
    }
}

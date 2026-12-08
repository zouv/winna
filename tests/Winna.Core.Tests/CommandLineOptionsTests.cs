using Winna.Core.CommandLine;
using Xunit;

namespace Winna.Core.Tests;

public sealed class CommandLineOptionsTests
{
    [Fact]
    public void Parse_SeparatesSourcesAndOptions()
    {
        var options = CommandLineOptions.Parse(["one.mkv", "--keep-running", "two.mp4"]);
        Assert.Equal(["one.mkv", "two.mp4"], options.Sources);
        Assert.True(options.KeepRunning);
        Assert.Empty(options.SafeErrors);
    }

    [Fact]
    public void Parse_UnknownOption_RecordsError()
    {
        var options = CommandLineOptions.Parse(["--unknown"]);
        Assert.Single(options.SafeErrors);
        Assert.Empty(options.Sources);
    }
}

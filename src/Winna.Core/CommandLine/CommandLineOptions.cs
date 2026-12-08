namespace Winna.Core.CommandLine;

public sealed record CommandLineOptions(
    IReadOnlyList<string> Sources,
    bool ShowHelp = false,
    bool ShowVersion = false,
    bool KeepRunning = false,
    IReadOnlyList<string> Errors = null!)
{
    public IReadOnlyList<string> SafeErrors => Errors ?? [];

    public static CommandLineOptions Parse(IEnumerable<string> arguments)
    {
        var sources = new List<string>();
        var errors = new List<string>();
        var showHelp = false;
        var showVersion = false;
        var keepRunning = false;
        foreach (var argument in arguments)
        {
            switch (argument)
            {
                case "--help" or "-h":
                    showHelp = true;
                    break;
                case "--version":
                    showVersion = true;
                    break;
                case "--keep-running":
                    keepRunning = true;
                    break;
                default:
                    if (argument.StartsWith("--", StringComparison.Ordinal))
                    {
                        errors.Add($"Unsupported option: {argument}");
                    }
                    else
                    {
                        sources.Add(argument);
                    }

                    break;
            }
        }

        return new CommandLineOptions(
            sources,
            showHelp,
            showVersion,
            keepRunning,
            errors);
    }
}

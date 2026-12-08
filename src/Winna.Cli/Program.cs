using System.Diagnostics;
using Winna.Core.CommandLine;

var options = CommandLineOptions.Parse(args);
if (options.ShowHelp || args.Length == 0)
{
    PrintHelp();
    return options.SafeErrors.Count == 0 ? 0 : 2;
}

if (options.ShowVersion)
{
    Console.WriteLine("Winna 0.1.0");
    return 0;
}

if (options.SafeErrors.Count > 0)
{
    foreach (var error in options.SafeErrors)
    {
        Console.Error.WriteLine(error);
    }

    return 2;
}

var application = FindApplicationPath();
if (application is null)
{
    Console.Error.WriteLine("Cannot find Winna.exe. Set WINNA_APP to the application path.");
    return 1;
}

var startInfo = new ProcessStartInfo(application)
{
    UseShellExecute = false,
    WorkingDirectory = Path.GetDirectoryName(application)!,
};
foreach (var source in options.Sources)
{
    startInfo.ArgumentList.Add(source);
}

var existingProcess = Process.GetProcessesByName("Winna")
    .Where(candidate => candidate.MainWindowHandle != IntPtr.Zero)
    .OrderBy(candidate => candidate.Id)
    .FirstOrDefault();
using var process = Process.Start(startInfo);
if (process is null)
{
    Console.Error.WriteLine("Failed to start Winna.");
    return 1;
}

if (options.KeepRunning)
{
    if (existingProcess is not null)
    {
        await existingProcess.WaitForExitAsync();
    }
    else
    {
        await process.WaitForExitAsync();
    }
}

return 0;

static string? FindApplicationPath()
{
    var configured = Environment.GetEnvironmentVariable("WINNA_APP");
    if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured))
    {
        return Path.GetFullPath(configured);
    }

    var local = Path.Combine(AppContext.BaseDirectory, "Winna.exe");
    if (File.Exists(local))
    {
        return local;
    }

    var directory = new DirectoryInfo(AppContext.BaseDirectory);
    for (var depth = 0; depth < 7 && directory is not null; depth++, directory = directory.Parent)
    {
        var binDirectory = Path.Combine(directory.FullName, "src", "Winna.App", "bin");
        if (!Directory.Exists(binDirectory))
        {
            continue;
        }

        var candidate = Directory.EnumerateFiles(binDirectory, "Winna.exe", SearchOption.AllDirectories)
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
        if (candidate is not null)
        {
            return candidate;
        }
    }

    return null;
}

static void PrintHelp()
{
    Console.WriteLine(
        """
        Winna command line launcher

        Usage: winna-cli [options] [files or URLs]

        Options:
          --keep-running        Wait until the Winna process exits
          --version             Print the version
          --help, -h            Show this help

        The launcher forwards media sources to Winna.exe. Use WINNA_APP to point
        to a specific application binary.
        """);
}

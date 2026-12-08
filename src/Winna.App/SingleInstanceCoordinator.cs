using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Text.Json;

namespace Winna.App;

internal sealed class SingleInstanceCoordinator : IDisposable
{
    private const int MaxMessageLength = 64 * 1024;
    private static readonly string SessionSuffix = Process.GetCurrentProcess().SessionId
        .ToString(CultureInfo.InvariantCulture);
    private static readonly string InstanceSuffix = NormalizeSuffix(
        Environment.GetEnvironmentVariable("WINNA_INSTANCE_SUFFIX"));
    private static readonly string MutexName = "Local\\Winna.SingleInstance." + SessionSuffix + InstanceSuffix;
    private static readonly string PipeName = "Winna.Activation." + SessionSuffix + InstanceSuffix;
    private readonly Mutex mutex;
    private readonly CancellationTokenSource cancellation = new();
    private readonly Task listenerTask;

    private SingleInstanceCoordinator(Mutex mutex)
    {
        this.mutex = mutex;
        listenerTask = ListenAsync(cancellation.Token);
    }

    internal event Action<string[]>? Activated;

    internal static SingleInstanceCoordinator? TryAcquire()
    {
        var mutex = new Mutex(initiallyOwned: false, MutexName, out _);
        try
        {
            if (!mutex.WaitOne(0))
            {
                mutex.Dispose();
                return null;
            }
        }
        catch (AbandonedMutexException)
        {
            // The previous owner exited without releasing the mutex; ownership is transferred.
        }

        return new SingleInstanceCoordinator(mutex);
    }

    internal static bool TrySend(IEnumerable<string> sources, int timeoutMilliseconds = 5000)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            client.Connect(timeoutMilliseconds);
            using var writer = new StreamWriter(client);
            writer.WriteLine(JsonSerializer.Serialize(sources.ToArray()));
            writer.Flush();
            return true;
        }
        catch (Exception exception) when (exception is IOException or TimeoutException or UnauthorizedAccessException)
        {
            AppLog.Error("SingleInstance.Send", exception);
            return false;
        }
    }

    public void Dispose()
    {
        cancellation.Cancel();
        try
        {
            listenerTask.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
        }

        cancellation.Dispose();
        try
        {
            mutex.ReleaseMutex();
        }
        catch (ApplicationException)
        {
        }

        mutex.Dispose();
    }

    private static string NormalizeSuffix(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var sanitized = new string(value
            .ToLowerInvariant()
            .Where(character => char.IsAsciiLetterOrDigit(character) || character is '-')
            .ToArray());
        return sanitized.Length == 0 ? string.Empty : "." + sanitized;
    }

    private async Task ListenAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(
                    PipeName,
                    PipeDirection.In,
                    maxNumberOfServerInstances: 1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous);
                await server.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);
                using var reader = new StreamReader(server);
                var message = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);
                if (message is null || message.Length > MaxMessageLength)
                {
                    continue;
                }

                var sources = JsonSerializer.Deserialize<string[]>(message);
                if (sources is { Length: > 0 })
                {
                    Activated?.Invoke(sources);
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
            {
                AppLog.Error("SingleInstance.Listen", exception);
            }
        }
    }
}

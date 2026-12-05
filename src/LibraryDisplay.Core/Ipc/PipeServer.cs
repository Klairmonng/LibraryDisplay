using System.IO.Pipes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace LibraryDisplay.Core.Ipc;

/// <summary>
/// The Display's end of the pipe (spec §2.4, §8): current user only (<see cref="PipeOptions.CurrentUserOnly"/>),
/// one client at a time, messages size-limited and schema-checked by <see cref="IpcFraming"/>.
/// <paramref name="onMessage"/> runs on a pool thread: hand the message to the main thread, do no work in it.
/// </summary>
public sealed partial class PipeServer(string pipeName, Action<IpcMessage> onMessage, ILogger? logger = null) : IAsyncDisposable
{
    private readonly ILogger _logger = logger ?? NullLogger.Instance;
    private readonly CancellationTokenSource _stop = new();
    private Task? _loop;

    /// <summary>Completes when the server is listening for its first client (tests wait for it).</summary>
    public Task Listening => _listening.Task;

    private readonly TaskCompletionSource _listening = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Start()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pipeName);
        ArgumentNullException.ThrowIfNull(onMessage);
        _loop ??= Task.Run(() => RunAsync(_stop.Token));
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        if (_loop is not null)
        {
            try
            {
                await _loop.ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
            }
        }

        _stop.Dispose();
    }

    private async Task RunAsync(CancellationToken stop)
    {
        var failures = 0;
        while (!stop.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(
                    pipeName,
                    PipeDirection.In,
                    maxNumberOfServerInstances: 1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly,
                    inBufferSize: IpcMessage.MaxBytes,
                    outBufferSize: 0);
                _listening.TrySetResult();
                await server.WaitForConnectionAsync(stop).ConfigureAwait(false);
                await foreach (var message in IpcFraming.ReadMessagesAsync(server, stop).ConfigureAwait(false))
                {
                    LogReceived(_logger, message.Type);
                    onMessage(message);
                }

                failures = 0;
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                return;
            }
            catch (IOException ex)
            {
                // A client that vanished mid-message, or another Display already owns the pipe.
                failures++;
                LogPipeError(_logger, ex.Message, failures);
                if (failures >= 5)
                {
                    _listening.TrySetResult();
                    return;
                }

                await Task.Delay(TimeSpan.FromMilliseconds(200 * failures), stop).ConfigureAwait(false);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Pipe message received: {Type}")]
    private static partial void LogReceived(ILogger logger, string type);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Pipe error ({Failures} in a row): {Error}")]
    private static partial void LogPipeError(ILogger logger, string error, int failures);
}

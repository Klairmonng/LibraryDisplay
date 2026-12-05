using System.IO.Pipes;

namespace LibraryDisplay.Core.Ipc;

/// <summary>
/// Sends one message to the Display's pipe (spec §2.4). If the Display is not running, the send fails quietly:
/// the data is already in the database and the Display reads it on its next start.
/// </summary>
public static class PipeClient
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMilliseconds(500);

    /// <summary>True when the message was delivered to a listening Display.</summary>
    public static async Task<bool> TrySendAsync(string pipeName, IpcMessage message, TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pipeName);
        ArgumentNullException.ThrowIfNull(message);
        var bytes = IpcCodec.Encode(message);
        try
        {
            await using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.Out, PipeOptions.Asynchronous);
            using var timer = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timer.CancelAfter(timeout ?? DefaultTimeout);
            await pipe.ConnectAsync(timer.Token).ConfigureAwait(false);
            await pipe.WriteAsync(bytes, timer.Token).ConfigureAwait(false);
            await pipe.FlushAsync(timer.Token).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return false; // no Display listening, or it stopped reading
        }
        catch (TimeoutException)
        {
            return false;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }
}

using System.Diagnostics;
using System.IO.Pipes;

namespace Aitasks.Core;

/// <summary>
/// How the command asks the running tray app for its figures. Only the tray app has them:
/// unused time needs continuous collection. Windows refuses other users at both ends.
/// </summary>
/// <remarks>An answer is its length in four bytes, then the text. No text means no figures.</remarks>
public static class AgentPipe
{
    private const PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    /// <summary>Held by the tray app while it runs, once per Windows session.</summary>
    public const string InstanceName = @"Local\aitasks-panel";

    /// <summary>Pipes are shared between Windows sessions, unlike <see cref="InstanceName"/>.</summary>
    public static string Name { get; } = $"aitasks-{Process.GetCurrentProcess().SessionId}";

    /// <summary>Answers one request at a time until stopped.</summary>
    /// <param name="answer">Null when there are no figures to give.</param>
    /// <exception cref="IOException">Another program already uses the name.</exception>
    public static async Task ServeAsync(string name, Func<Task<byte[]?>> answer, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            await using var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, Options);
            try
            {
                await pipe.WaitForConnectionAsync(stop);
                var text = await answer() ?? [];
                // A client that stops reading must not keep others waiting.
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop);
                limit.CancelAfter(Patience);
                await pipe.WriteAsync(BitConverter.GetBytes(text.Length), limit.Token);
                await pipe.WriteAsync(text, limit.Token);
                // Closing now could discard what has not been read. The client closes first.
                await pipe.ReadAtLeastAsync(new byte[1], 1, throwOnEndOfStream: false, limit.Token);
            }
            catch (Exception e) when (e is IOException or OperationCanceledException)
            {
                // The client left or was too slow, or the app is closing.
            }
        }
    }

    /// <returns>Null when the tray app has no figures to give.</returns>
    /// <exception cref="TimeoutException">Nothing answered in time.</exception>
    /// <exception cref="UnauthorizedAccessException">The tray app runs as another user or with other rights.</exception>
    public static async Task<byte[]?> ReadAsync(string name, TimeSpan? patience = null)
    {
        using var limit = new CancellationTokenSource(patience ?? Patience);
        try
        {
            await using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, Options);
            await pipe.ConnectAsync(limit.Token);
            var length = new byte[sizeof(int)];
            await pipe.ReadExactlyAsync(length, limit.Token);
            var text = new byte[BitConverter.ToInt32(length)];
            await pipe.ReadExactlyAsync(text, limit.Token);
            return text.Length > 0 ? text : null;
        }
        catch (OperationCanceledException)
        {
            throw new TimeoutException("The aitasks tray app did not answer.");
        }
    }
}

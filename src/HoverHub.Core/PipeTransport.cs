using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;

namespace HoverHub.Core;

public static class LocalEndpoint
{
    // Both clients and host run in the same interactive account/session.
    public static string PipeName => ForIdentity(Environment.UserDomainName + "\\" + Environment.UserName,
        System.Diagnostics.Process.GetCurrentProcess().SessionId);
    public static string ForIdentity(string identity, int sessionId) =>
        "HoverHub.v1." + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity)))[..24] + "." + sessionId;

    public static async Task<CommandResult> SendAsync(CommandRequest request, CancellationToken cancellationToken)
    {
        using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await pipe.ConnectAsync(cancellationToken);
        await Wire.WriteAsync(pipe, request, cancellationToken);
        return await Wire.ReadAsync<CommandResult>(pipe, cancellationToken);
    }
}

public sealed class PipeServer(CommandRouter router, string? pipeName = null) : IAsyncDisposable
{
    private readonly CancellationTokenSource stopped = new();
    private Task? loop;
    public void Start() => loop = RunAsync();
    public event Action<string>? TransportError;

    private async Task RunAsync()
    {
        while (!stopped.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(pipeName ?? LocalEndpoint.PipeName, PipeDirection.InOut, 1,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync(stopped.Token);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stopped.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(12));
                var request = await Wire.ReadAsync<CommandRequest>(pipe, timeout.Token);
                var result = await router.ExecuteAsync(request, timeout.Token);
                await Wire.WriteAsync(pipe, result, timeout.Token);
            }
            catch (OperationCanceledException) when (stopped.IsCancellationRequested) { break; }
            catch (Exception ex) when (ex is IOException or InvalidDataException or OperationCanceledException or System.Text.Json.JsonException or UnauthorizedAccessException)
            {
                TransportError?.Invoke(ex.Message);
                try { await Task.Delay(50, stopped.Token); } catch (OperationCanceledException) { break; }
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await stopped.CancelAsync();
        if (loop != null) await loop;
        stopped.Dispose();
    }
}

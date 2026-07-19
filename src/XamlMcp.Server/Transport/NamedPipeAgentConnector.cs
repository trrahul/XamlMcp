using System.IO.Pipes;
using ModelContextProtocol;
namespace XamlMcp.Server.Transport;

/// <summary>Connects to one current-user desktop discovery instance over its named pipe.</summary>
internal sealed class NamedPipeAgentConnector(string pipeName, int processId) : IAgentConnector
{
    private static readonly TimeSpan s_connectDeadline = TimeSpan.FromSeconds(5);
    private readonly string _pipeName = !string.IsNullOrWhiteSpace(pipeName)
        ? pipeName
        : throw new ArgumentException("Pipe name is required.", nameof(pipeName));
    private readonly int _processId = processId > 0
        ? processId
        : throw new ArgumentOutOfRangeException(nameof(processId));

    public string Kind => "named-pipe";

    public bool IsLocalWindowsProcess => OperatingSystem.IsWindows();

    public async ValueTask<Stream> ConnectAsync(CancellationToken cancellationToken)
    {
        var pipe = new NamedPipeClientStream(
            ".",
            _pipeName,
            PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(s_connectDeadline);
            try
            {
                await pipe.ConnectAsync(Timeout.Infinite, deadline.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new McpException(
                    $"Timed out connecting to the agent (pid {_processId}).");
            }

            return pipe;
        }
        catch
        {
            await pipe.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }
}

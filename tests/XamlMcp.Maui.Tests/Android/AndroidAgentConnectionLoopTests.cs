using System.Net.Sockets;
using XamlMcp.Maui.Platforms.Android;
using Xunit;

namespace XamlMcp.Maui.Tests.Android;

public sealed class AndroidAgentConnectionLoopTests
{
    [Fact]
    public async Task Unexpected_Accept_Fault_Should_Fault_The_Loop()
    {
        var expected = new InvalidOperationException("listener failed");

        var failure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            AndroidAgentConnectionLoop.RunAsync<FakeClient>(
                _ => ValueTask.FromException<FakeClient>(expected),
                (_, _) => Task.CompletedTask,
                _ => true,
                _ => { },
                CancellationToken.None));

        Assert.Same(expected, failure);
    }

    [Theory]
    [InlineData("socket")]
    [InlineData("io")]
    [InlineData("disposed")]
    public async Task Accepted_Client_Fault_Should_Be_Cleared_And_Continue_Accepting(
        string failureKind)
    {
        using var stopping = new CancellationTokenSource();
        var clients = new Queue<FakeClient>([new(), new()]);
        var accepted = 0;
        var cleared = 0;
        var served = 0;

        await AndroidAgentConnectionLoop.RunAsync<FakeClient>(
            cancellationToken =>
            {
                if (clients.Count == 0)
                {
                    stopping.Cancel();
                    return ValueTask.FromCanceled<FakeClient>(cancellationToken);
                }
                accepted++;
                return ValueTask.FromResult(clients.Dequeue());
            },
            (_, _) => ++served == 1
                ? Task.FromException(ClientFailure(failureKind))
                : Task.CompletedTask,
            _ => true,
            _ => cleared++,
            stopping.Token);

        Assert.Equal(2, accepted);
        Assert.Equal(2, served);
        Assert.Equal(2, cleared);
    }

    [Fact]
    public async Task Canceled_Accept_Should_Complete_As_Normal_Shutdown()
    {
        using var stopping = new CancellationTokenSource();
        stopping.Cancel();
        var served = 0;

        await AndroidAgentConnectionLoop.RunAsync<FakeClient>(
            cancellationToken => ValueTask.FromCanceled<FakeClient>(cancellationToken),
            (_, _) => { served++; return Task.CompletedTask; },
            _ => true,
            _ => { },
            stopping.Token);

        Assert.Equal(0, served);
    }

    private static Exception ClientFailure(string kind)
        => kind switch
        {
            "socket" => new SocketException(),
            "io" => new IOException("client failed"),
            "disposed" => new ObjectDisposedException("client"),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

    private sealed class FakeClient : IDisposable
    {
        public void Dispose() { }
    }
}

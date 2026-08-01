using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using Xunit;

namespace XamlMcp.Tests.Observation;

public sealed class WaitForCoordinatorTests
{
    [Fact]
    public async Task RunAsync_Should_Return_An_Immediate_Satisfied_Observation_Without_Delaying()
    {
        var clock = new FakeClock();
        var coordinator = new WaitForCoordinator(clock, clock.DelayAsync);
        var observed = State(exists: true, reference: new NodeRef(7, 3));
        var polls = 0;

        var result = await coordinator.RunAsync(
            Request(WaitCondition.Exists),
            _ =>
            {
                polls++;
                return Task.FromResult(observed);
            },
            CancellationToken.None);

        Assert.True(result.Satisfied);
        Assert.Equal(observed.Reference, result.Reference);
        Assert.Same(observed, result.Observed);
        Assert.Equal(1, polls);
        Assert.Empty(clock.Delays);
    }

    [Fact]
    public async Task RunAsync_Should_Delay_Only_Between_Separately_Awaited_Probes()
    {
        var clock = new FakeClock();
        var timeline = new List<string>();
        var coordinator = new WaitForCoordinator(clock, Delay);
        var observations = new Queue<WaitObservedStateDto>(
        [
            State(exists: false),
            State(exists: false),
            State(exists: true, reference: new NodeRef(8, 2)),
        ]);

        var result = await coordinator.RunAsync(
            Request(WaitCondition.Exists, timeoutMs: 500, pollIntervalMs: 40),
            async _ =>
            {
                timeline.Add($"probe:{clock.Elapsed.TotalMilliseconds}");
                await Task.Yield();
                return observations.Dequeue();
            },
            CancellationToken.None);

        Assert.True(result.Satisfied);
        Assert.Equal(new NodeRef(8, 2), result.Reference);
        Assert.Equal(["probe:0", "delay:40", "probe:40", "delay:40", "probe:80"], timeline);

        Task Delay(TimeSpan duration, CancellationToken token)
        {
            timeline.Add($"delay:{duration.TotalMilliseconds}");
            return clock.DelayAsync(duration, token);
        }
    }

    [Fact]
    public async Task RunAsync_Should_Report_Deterministic_Timeout_Details_From_The_Final_Probe()
    {
        var clock = new FakeClock();
        var coordinator = new WaitForCoordinator(clock, clock.DelayAsync);
        var final = State(exists: false);

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() => coordinator.RunAsync(
            Request(WaitCondition.Exists, timeoutMs: 100, pollIntervalMs: 50),
            _ => Task.FromResult(final),
            CancellationToken.None));

        Assert.Equal(InspectorErrorCode.OutcomeIndeterminate, exception.Code);
        var details = Assert.IsType<WaitTimeoutDetailsDto>(exception.Details);
        Assert.Equal(100, details.TimeoutMs);
        Assert.Equal(3, details.PollCount);
        Assert.Same(final, details.FinalObserved);
        Assert.Equal([TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(50)], clock.Delays);
    }

    [Fact]
    public async Task RunAsync_Should_Propagate_Cancellation_From_The_InterProbe_Delay()
    {
        using var cancellation = new CancellationTokenSource();
        var clock = new FakeClock();
        Task CancelingDelay(TimeSpan duration, CancellationToken token)
        {
            clock.Advance(duration);
            cancellation.Cancel();
            return Task.FromCanceled(token);
        }
        var coordinator = new WaitForCoordinator(clock, CancelingDelay);
        var polls = 0;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => coordinator.RunAsync(
            Request(WaitCondition.Exists),
            _ =>
            {
                polls++;
                return Task.FromResult(State(exists: false));
            },
            cancellation.Token));

        Assert.Equal(1, polls);
    }

    [Theory]
    [InlineData(WaitCondition.Exists, true)]
    [InlineData(WaitCondition.Property, false)]
    public async Task RunAsync_Should_Reject_Malformed_Property_Usage_Before_Probing(
        WaitCondition condition,
        bool includeProperty)
    {
        var clock = new FakeClock();
        var coordinator = new WaitForCoordinator(clock, clock.DelayAsync);
        var request = Request(condition) with
        {
            Property = includeProperty
                ? new WaitPropertyPredicateDto(
                    "Control",
                    "Text",
                    WaitPropertyOperator.Equals,
                    new ValueDto(ValueKind.String, "done", null, null, false))
                : null,
        };
        var polls = 0;

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() => coordinator.RunAsync(
            request,
            _ =>
            {
                polls++;
                return Task.FromResult(State(exists: true, reference: new NodeRef(1, 1)));
            },
            CancellationToken.None));

        Assert.Equal(InspectorErrorCode.InvalidQuery, exception.Code);
        Assert.Equal(0, polls);
    }

    private static WaitForRequest Request(
        WaitCondition condition,
        int timeoutMs = 500,
        int pollIntervalMs = 50)
        => new()
        {
            Target = new TargetDto { Name = "save" },
            Condition = condition,
            TimeoutMs = timeoutMs,
            PollIntervalMs = pollIntervalMs,
        };

    private static WaitObservedStateDto State(bool exists, NodeRef? reference = null)
        => new(exists, reference, null, null, null, null, exists ? 1 : 0, []);

    private sealed class FakeClock : TimeProvider
    {
        private long _timestamp;

        public override long TimestampFrequency => 1_000;
        public override long GetTimestamp() => _timestamp;

        public TimeSpan Elapsed => TimeSpan.FromMilliseconds(_timestamp);
        public List<TimeSpan> Delays { get; } = [];

        public Task DelayAsync(TimeSpan duration, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Delays.Add(duration);
            Advance(duration);
            return Task.CompletedTask;
        }

        public void Advance(TimeSpan duration)
            => _timestamp += (long)duration.TotalMilliseconds;
    }
}

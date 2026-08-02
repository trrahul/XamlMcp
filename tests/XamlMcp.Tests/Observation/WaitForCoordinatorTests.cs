using XamlMcp.Agent.Hosting;
using XamlMcp.Protocol;
using XamlMcp.Protocol.JsonRpc;
using Xunit;

namespace XamlMcp.Tests.Observation;

public sealed class WaitForCoordinatorTests
{
    [Theory]
    [InlineData(WaitCondition.NotExists, false, false, false, 0)]
    [InlineData(WaitCondition.Enabled, true, true, false, 1)]
    [InlineData(WaitCondition.Focused, true, false, true, 1)]
    public void IsSatisfied_Should_Cover_Negative_Existence_Enabled_And_Focus(
        WaitCondition condition,
        bool exists,
        bool enabled,
        bool focused,
        int totalMatches)
    {
        var observed = State(exists) with
        {
            Enabled = enabled,
            Focused = focused,
            TotalMatches = totalMatches,
        };

        Assert.True(WaitConditions.IsSatisfied(Request(condition), observed));
    }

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
    public async Task RunAsync_Should_Not_Accept_A_Probe_That_Completes_After_The_Deadline()
    {
        var clock = new FakeClock();
        var coordinator = new WaitForCoordinator(clock, clock.DelayAsync);
        var late = State(exists: true, reference: new NodeRef(7, 3));

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() => coordinator.RunAsync(
            Request(WaitCondition.Exists, timeoutMs: 100, pollIntervalMs: 50),
            _ =>
            {
                clock.Advance(TimeSpan.FromMilliseconds(101));
                return Task.FromResult(late);
            },
            CancellationToken.None));

        Assert.Equal(InspectorErrorCode.OutcomeIndeterminate, exception.Code);
        var details = Assert.IsType<WaitTimeoutDetailsDto>(exception.Details);
        Assert.Equal(1, details.PollCount);
        Assert.Same(late, details.FinalObserved);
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
        Assert.Equal(2, details.PollCount);
        Assert.Equal(final, details.FinalObserved);
        Assert.Equal([TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(50)], clock.Delays);
    }

    [Fact]
    public async Task RunAsync_Should_Materialize_Only_The_Returned_Timeout_Observation()
    {
        var clock = new FakeClock();
        var coordinator = new WaitForCoordinator(clock, clock.DelayAsync);
        var polls = 0;
        var final = State(exists: false) with
        {
            TotalMatches = 2,
            Candidates = [new TargetCandidateDto(new NodeRef(9, 1), "Button", null, null, null, [], null)],
        };

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() => coordinator.RunAsync(
            Request(WaitCondition.Exists, timeoutMs: 100, pollIntervalMs: 50),
            _ =>
            {
                polls++;
                return Task.FromResult(State(exists: false) with { TotalMatches = 2 });
            },
            CancellationToken.None,
            _ => Task.FromResult(final)));

        var details = Assert.IsType<WaitTimeoutDetailsDto>(exception.Details);
        Assert.Equal(1, polls);
        Assert.Equal(2, details.PollCount);
        Assert.Equal(final, details.FinalObserved);
        Assert.Single(details.FinalObserved.Candidates);
    }

    [Fact]
    public async Task RunAsync_Should_Not_Start_An_Extra_Probe_After_The_Deadline()
    {
        var clock = new FakeClock();
        var coordinator = new WaitForCoordinator(clock, clock.DelayAsync);
        var finalProbeTimes = new List<TimeSpan>();

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() => coordinator.RunAsync(
            Request(WaitCondition.Exists, timeoutMs: 100, pollIntervalMs: 50),
            _ =>
            {
                return Task.FromResult(State(exists: false));
            },
            CancellationToken.None,
            _ =>
            {
                finalProbeTimes.Add(clock.Elapsed);
                return Task.FromResult(State(exists: false));
            }));

        Assert.Equal(InspectorErrorCode.OutcomeIndeterminate, exception.Code);
        Assert.All(finalProbeTimes, time => Assert.True(time < TimeSpan.FromMilliseconds(100)));
        Assert.NotEmpty(finalProbeTimes);
    }

    [Fact]
    public async Task RunAsync_Should_Reject_A_Null_Target_Before_Probing()
    {
        var clock = new FakeClock();
        var coordinator = new WaitForCoordinator(clock, clock.DelayAsync);
        var polls = 0;
        var request = Request(WaitCondition.Exists) with { Target = null! };

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() => coordinator.RunAsync(
            request,
            _ =>
            {
                polls++;
                return Task.FromResult(State(exists: true));
            },
            CancellationToken.None));

        Assert.Equal(InspectorErrorCode.InvalidQuery, exception.Code);
        Assert.Equal(0, polls);
    }

    [Fact]
    public void WaitConditions_Should_Reject_Contains_For_A_Non_String_Observed_Value()
    {
        var request = PropertyRequest(
            WaitPropertyOperator.Contains,
            new ValueDto(ValueKind.String, "2", null, null, false));
        var observed = State(exists: true) with
        {
            PropertyValue = new ValueDto(ValueKind.Number, "42", null, null, false),
        };

        var exception = Assert.Throws<InspectorRpcException>(() =>
            WaitConditions.IsSatisfied(request, observed));

        Assert.Equal(InspectorErrorCode.InvalidQuery, exception.Code);
        Assert.Contains("string-like", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(WaitPropertyOperator.Equals)]
    [InlineData(WaitPropertyOperator.Contains)]
    public async Task RunAsync_Should_Reject_A_Truncated_Observed_Property(WaitPropertyOperator comparison)
    {
        var clock = new FakeClock();
        var coordinator = new WaitForCoordinator(clock, clock.DelayAsync);
        var request = PropertyRequest(
            comparison,
            new ValueDto(ValueKind.String, "expected", null, null, false));
        var observed = State(exists: true) with
        {
            PropertyValue = new ValueDto(ValueKind.String, "expected", null, null, true),
        };

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() => coordinator.RunAsync(
            request,
            _ => Task.FromResult(observed),
            CancellationToken.None));

        Assert.Equal(InspectorErrorCode.InvalidQuery, exception.Code);
        Assert.Contains("truncated", exception.Message, StringComparison.OrdinalIgnoreCase);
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

    [Theory]
    [InlineData(-1, 50)]
    [InlineData(0, 50)]
    [InlineData(30_001, 50)]
    [InlineData(500, 9)]
    [InlineData(500, 1_001)]
    [InlineData(20, 30)]
    public async Task RunAsync_Should_Reject_Invalid_Timing_Bounds_Before_Probing(
        int timeoutMs,
        int pollIntervalMs)
    {
        var clock = new FakeClock();
        var coordinator = new WaitForCoordinator(clock, clock.DelayAsync);
        var polls = 0;

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() => coordinator.RunAsync(
            Request(WaitCondition.Exists, timeoutMs, pollIntervalMs),
            _ =>
            {
                polls++;
                return Task.FromResult(State(exists: true, reference: new NodeRef(1, 1)));
            },
            CancellationToken.None));

        Assert.Equal(InspectorErrorCode.InvalidQuery, exception.Code);
        Assert.Equal(0, polls);
        Assert.Empty(clock.Delays);
    }

    [Theory]
    [InlineData(WaitPropertyOperator.Equals, true)]
    [InlineData(WaitPropertyOperator.NotEquals, false)]
    public void WaitConditions_Should_Compare_Property_Values_Without_Incidental_Metadata(
        WaitPropertyOperator comparison,
        bool expected)
    {
        var request = PropertyRequest(
            comparison,
            new ValueDto(ValueKind.String, "done", "ClientAlias", "client metadata", false));
        var observed = State(
            exists: true,
            reference: new NodeRef(2, 1),
            propertyValue: new ValueDto(
                ValueKind.String,
                "done",
                "System.String",
                "framework metadata",
                false));

        Assert.Equal(expected, WaitConditions.IsSatisfied(request, observed));
    }

    [Theory]
    [MemberData(nameof(InvalidPredicates))]
    public async Task RunAsync_Should_Reject_Invalid_Predicates_Before_Probing(
        string _,
        WaitPropertyPredicateDto predicate)
    {
        var clock = new FakeClock();
        var coordinator = new WaitForCoordinator(clock, clock.DelayAsync);
        var request = Request(WaitCondition.Property) with { Property = predicate };
        var polls = 0;

        var exception = await Assert.ThrowsAsync<InspectorRpcException>(() => coordinator.RunAsync(
            request,
            _ =>
            {
                polls++;
                return Task.FromResult(State(exists: false));
            },
            CancellationToken.None));

        Assert.Equal(InspectorErrorCode.InvalidQuery, exception.Code);
        Assert.Equal(0, polls);
        Assert.Empty(clock.Delays);
    }

    public static TheoryData<string, WaitPropertyPredicateDto> InvalidPredicates => new()
    {
        {
            "empty name",
            new WaitPropertyPredicateDto(
                null, "", WaitPropertyOperator.Equals,
                new ValueDto(ValueKind.String, "done", null, null, false))
        },
        {
            "whitespace name",
            new WaitPropertyPredicateDto(
                null, "  ", WaitPropertyOperator.Equals,
                new ValueDto(ValueKind.String, "done", null, null, false))
        },
        {
            "unknown operator",
            new WaitPropertyPredicateDto(
                null, "Text", (WaitPropertyOperator)999,
                new ValueDto(ValueKind.String, "done", null, null, false))
        },
        {
            "null value",
            new WaitPropertyPredicateDto(null, "Text", WaitPropertyOperator.Equals, null!)
        },
        {
            "unknown value kind",
            new WaitPropertyPredicateDto(
                null, "Text", WaitPropertyOperator.Equals,
                new ValueDto((ValueKind)999, "done", null, null, false))
        },
        {
            "missing scalar text",
            new WaitPropertyPredicateDto(
                null, "Text", WaitPropertyOperator.Equals,
                new ValueDto(ValueKind.Number, null, null, null, false))
        },
        {
            "truncated value",
            new WaitPropertyPredicateDto(
                null, "Text", WaitPropertyOperator.Equals,
                new ValueDto(ValueKind.String, "partial", null, null, true))
        },
        {
            "binding value",
            new WaitPropertyPredicateDto(
                null, "Text", WaitPropertyOperator.Equals,
                new ValueDto(ValueKind.Binding, null, "Binding", "binding metadata", false))
        },
        {
            "template value",
            new WaitPropertyPredicateDto(
                null, "Text", WaitPropertyOperator.Equals,
                new ValueDto(ValueKind.Template, null, "Template", "template metadata", false))
        },
        {
            "control reference value",
            new WaitPropertyPredicateDto(
                null, "Text", WaitPropertyOperator.Equals,
                new ValueDto(ValueKind.ControlRef, null, "Button", "button", false))
        },
        {
            "collection value",
            new WaitPropertyPredicateDto(
                null, "Text", WaitPropertyOperator.Equals,
                new ValueDto(ValueKind.Collection, null, "List", "Count = 1", false))
        },
        {
            "complex value",
            new WaitPropertyPredicateDto(
                null, "Text", WaitPropertyOperator.Equals,
                new ValueDto(ValueKind.Complex, null, "Object", "object metadata", false))
        },
        {
            "unset value",
            new WaitPropertyPredicateDto(
                null, "Text", WaitPropertyOperator.Equals,
                new ValueDto(ValueKind.Unset, null, null, null, false))
        },
        {
            "contains number",
            new WaitPropertyPredicateDto(
                null, "Text", WaitPropertyOperator.Contains,
                new ValueDto(ValueKind.Number, "1", null, null, false))
        },
    };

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

    private static WaitForRequest PropertyRequest(
        WaitPropertyOperator comparison,
        ValueDto expected)
        => Request(WaitCondition.Property) with
        {
            Property = new WaitPropertyPredicateDto(null, "Text", comparison, expected),
        };

    private static WaitObservedStateDto State(
        bool exists,
        NodeRef? reference = null,
        ValueDto? propertyValue = null)
        => new(exists, reference, null, null, null, propertyValue, exists ? 1 : 0, []);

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

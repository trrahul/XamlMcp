using System.Collections;
using XamlMcp.Avalonia.Values;
using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.Tests.Values;

public sealed class BindingExceptionProjectorTests
{
    [Fact]
    public void Projection_Should_Preserve_All_Aggregate_Branches()
    {
        var exception = new AggregateException("Several failures",
            new InvalidOperationException("first", new ArgumentException("cause")),
            new FormatException("second"));

        var result = new BindingExceptionProjector().Project(exception)!;

        Assert.Equal(typeof(AggregateException).FullName, result.Type);
        Assert.Equal("Inner exceptions: 2", result.Message);
        Assert.Equal(2, result.InnerExceptions.Count);
        Assert.Equal("first", result.InnerExceptions[0].Message);
        Assert.Equal("cause", Assert.Single(result.InnerExceptions[0].InnerExceptions).Message);
        Assert.Equal("second", result.InnerExceptions[1].Message);
        Assert.False(result.Truncated);
        Assert.Empty(result.Data!.Entries);
        Assert.False(result.Data.Unavailable);
        Assert.False(result.Data.Truncated);
    }

    [Fact]
    public void Projection_Should_Bound_Deep_And_Wide_Exception_Graphs()
    {
        Exception deep = new Exception("leaf");
        for (var i = 0; i < BindingDiagnosticRules.MaxExceptionDepth; i++)
        {
            deep = new Exception("parent", deep);
        }
        var wide = new AggregateException("many", Enumerable.Range(0, BindingDiagnosticRules.MaxExceptionNodes * 2)
            .Select(_ => new Exception("e")));

        var deepResult = new BindingExceptionProjector().Project(deep)!;
        var wideResult = new BindingExceptionProjector().Project(wide)!;

        Assert.Equal(BindingDiagnosticRules.MaxExceptionDepth, Flatten(deepResult).Count());
        Assert.Equal(BindingDiagnosticRules.MaxExceptionNodes, Flatten(wideResult).Count());
        Assert.True(deepResult.Truncated);
        Assert.True(wideResult.Truncated);
    }

    [Fact]
    public void Aggregate_Messages_Should_Not_Read_Children_Outside_The_Projection_Budget()
    {
        var first = new CountingException();
        var last = new CountingException();
        var branches = Enumerable.Repeat(new Exception("branch"), BindingDiagnosticRules.MaxExceptionNodes - 2);
        var wide = new AggregateException(branches.Prepend(first).Append(last));

        var result = new BindingExceptionProjector().Project(wide)!;

        Assert.True(result.Truncated);
        Assert.Equal("counted", result.InnerExceptions[0].Message);
        Assert.Equal(1, first.Reads);
        Assert.Equal(0, last.Reads);

        Exception deep = last;
        for (var i = 0; i < BindingDiagnosticRules.MaxExceptionDepth; i++)
        {
            deep = new AggregateException(deep);
        }
        Assert.True(new BindingExceptionProjector().Project(deep)!.Truncated);
        Assert.Equal(0, last.Reads);
    }

    [Fact]
    public void Projection_Should_Bound_Text_Without_Splitting_Surrogate_Pairs()
    {
        var exception = new TextException(
            new string('a', BindingDiagnosticRules.MaxExceptionMessageLength - 2) + "🙂tail",
            new string('b', BindingDiagnosticRules.MaxExceptionStackTraceLength - 2) + "🙂tail");

        var result = new BindingExceptionProjector().Project(exception)!;

        Assert.Equal(new string('a', BindingDiagnosticRules.MaxExceptionMessageLength - 2) + "…", result.Message);
        Assert.Equal(new string('b', BindingDiagnosticRules.MaxExceptionStackTraceLength - 2) + "…", result.StackTrace);
        Assert.True(result.Truncated);
    }

    [Fact]
    public void Projection_Should_Share_Node_And_Text_Budgets_Across_A_Response()
    {
        var projector = new BindingExceptionProjector();
        var results = new List<BindingExceptionDto>();
        var exception = new TextException(new string('m', 1024), new string('s', 4096));
        for (var i = 0; i < BindingDiagnosticRules.MaxExceptionNodes * 2; i++)
        {
            if (projector.Project(exception) is { } result)
            {
                results.Add(result);
            }
        }

        Assert.InRange(results.Count, 1, BindingDiagnosticRules.MaxExceptionNodes);
        Assert.Contains(results, result => result.Truncated);
        Assert.InRange(results.Sum(result => result.Type.Length
            + (result.Message?.Length ?? 0) + (result.StackTrace?.Length ?? 0)),
            1, BindingDiagnosticRules.MaxExceptionTotalTextLength);
        Assert.Null(projector.Project(new Exception("past the budget")));

        projector = new BindingExceptionProjector();
        for (var i = 0; i < BindingDiagnosticRules.MaxExceptionNodes; i++)
        {
            Assert.NotNull(projector.Project(new Exception("short")));
        }
        Assert.Null(projector.Project(new Exception("past the node budget")));
    }

    [Fact]
    public void Projection_Should_Survive_Throwing_Fields_And_Data()
    {
        var result = new BindingExceptionProjector().Project(new UnreadableException())!;

        Assert.Equal(typeof(UnreadableException).FullName, result.Type);
        Assert.Null(result.Message);
        Assert.Null(result.StackTrace);
        Assert.True(result.Truncated);
        Assert.True(result.Data!.Unavailable);
        Assert.Empty(result.Data.Entries);
    }

    private static IEnumerable<BindingExceptionDto> Flatten(BindingExceptionDto value)
        => new[] { value }.Concat(value.InnerExceptions.SelectMany(Flatten));

    private sealed class TextException(string message, string stackTrace) : Exception(message)
    {
        public override string StackTrace => stackTrace;

    }

    private sealed class CountingException : Exception
    {
        public int Reads { get; private set; }
        public override string Message { get { Reads++; return "counted"; } }
    }

    private sealed class UnreadableException : Exception
    {
        public override string Message => throw new InvalidOperationException("unreadable message");

        public override string StackTrace => throw new InvalidOperationException("unreadable stack trace");

        public override IDictionary Data => throw new InvalidOperationException("unreadable data");
    }
}

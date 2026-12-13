using System.Collections;
using System.Globalization;
using XamlMcp.Avalonia.Values;
using XamlMcp.Protocol;
using Xunit;

namespace XamlMcp.Tests.Values;

public sealed class BindingExceptionDataTests
{
    [Fact]
    public void Data_Should_Preserve_Typed_Scalars_And_Non_String_Keys_Invariantly()
    {
        var samples = new (object? Value, string? Text)[]
        {
            (null, null), ("input", "input"), ('x', "x"), (true, "true"),
            ((byte)1, "1"), ((sbyte)-2, "-2"), ((short)-3, "-3"), ((ushort)4, "4"),
            (-5, "-5"), (6u, "6"), (-7L, "-7"), (ulong.MaxValue, "18446744073709551615"),
            ((nint)(-8), "-8"), ((nuint)9, "9"), ((Int128)10, "10"), ((UInt128)11, "11"),
            ((Half)1.5, "1.5"), (2.5f, "2.5"), (double.NaN, "NaN"), (3.75m, "3.75"),
            (DayOfWeek.Monday, "Monday"),
            (new Guid("aabbccdd-1122-3344-5566-778899aabbcc"), "aabbccdd-1122-3344-5566-778899aabbcc"),
            (new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc), "2026-12-13T10:00:00.0000000Z"),
            (new DateTimeOffset(2026, 12, 13, 11, 0, 0, TimeSpan.FromHours(1)), "2026-12-13T11:00:00.0000000+01:00"),
            (new DateOnly(2026, 12, 13), "2026-12-13"),
            (new TimeOnly(11, 12, 13), "11:12:13.0000000"),
            (TimeSpan.FromSeconds(90), "00:01:30"),
        };
        var exception = new Exception("details");
        for (var i = 0; i < samples.Length; i++)
        {
            exception.Data[i] = samples[i].Value;
        }

        var previousCulture = CultureInfo.CurrentCulture;
        BindingExceptionDto result;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("pl-PL");
            result = new BindingExceptionProjector().Project(exception)!;
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }

        var data = result.Data!;
        Assert.Equal(samples.Length, data.Entries.Count);
        for (var i = 0; i < samples.Length; i++)
        {
            var entry = Assert.Single(data.Entries, item => item.Key.Value == i.ToString(CultureInfo.InvariantCulture));
            Assert.Equal(typeof(int).FullName, entry.Key.Type);
            Assert.Equal(samples[i].Value?.GetType().FullName, entry.Value.Type);
            Assert.Equal(samples[i].Text, entry.Value.Value);
            Assert.False(entry.Key.Omitted);
            Assert.False(entry.Value.Omitted);
        }
        Assert.False(data.Unavailable);
        Assert.False(data.Truncated);
        Assert.False(result.Truncated);

        exception.Data[1] = "changed after inspection";
        Assert.Equal("input", Assert.Single(data.Entries, entry => entry.Key.Value == "1").Value.Value);
    }

    [Fact]
    public void Complex_Data_Should_Report_Only_Types_Without_Formatting_Or_Enumeration()
    {
        var value = new UninspectableValue();
        var exception = new Exception("complex data");
        exception.Data[value] = value;
        exception.Data["list"] = new[] { value };
        exception.Data["self"] = exception;

        var result = new BindingExceptionProjector().Project(exception)!;

        var entries = result.Data!.Entries;
        Assert.Equal(3, entries.Count);
        Assert.Contains(entries, entry => entry.Key.Type == typeof(UninspectableValue).FullName && entry.Key.Omitted);
        Assert.All(entries, entry =>
        {
            Assert.NotNull(entry.Value.Type);
            Assert.Null(entry.Value.Value);
            Assert.True(entry.Value.Omitted);
        });
        Assert.False(result.Data.Unavailable);
        Assert.True(result.Data.Truncated);
        Assert.True(result.Truncated);
        Assert.Equal(0, value.Reads);
    }

    [Fact]
    public void Data_Should_Bound_Entries_Per_Exception_And_Across_The_Response()
    {
        var projector = new BindingExceptionProjector();
        var full = WithEntries(BindingDiagnosticRules.MaxExceptionDataEntries);
        var total = 0;
        for (var i = 0; i < BindingDiagnosticRules.MaxExceptionTotalDataEntries / BindingDiagnosticRules.MaxExceptionDataEntries; i++)
        {
            var result = projector.Project(full)!;
            total += result.Data!.Entries.Count;
            Assert.False(result.Data.Truncated);
        }
        Assert.Equal(BindingDiagnosticRules.MaxExceptionTotalDataEntries, total);
        var exhausted = projector.Project(full)!;
        Assert.Empty(exhausted.Data!.Entries);
        Assert.True(exhausted.Data.Truncated);
        Assert.True(exhausted.Truncated);

        var empty = projector.Project(new Exception("empty data"))!;
        Assert.Empty(empty.Data!.Entries);
        Assert.False(empty.Data.Truncated);
        Assert.False(empty.Data.Unavailable);

        var overflow = new BindingExceptionProjector().Project(
            WithEntries(BindingDiagnosticRules.MaxExceptionDataEntries + 1))!;
        Assert.Equal(BindingDiagnosticRules.MaxExceptionDataEntries, overflow.Data!.Entries.Count);
        Assert.True(overflow.Data.Truncated);
    }

    [Fact]
    public void Data_Text_Should_Share_The_Response_Budget_With_Inner_Exception_Details()
    {
        var cause = new Exception("useful cause");
        var exception = new Exception("outer", cause);
        for (var i = 0; i < BindingDiagnosticRules.MaxExceptionDataEntries; i++)
        {
            exception.Data[i] = new string('d', BindingDiagnosticRules.MaxExceptionDataValueLength);
        }
        var result = new BindingExceptionProjector().Project(exception)!;

        Assert.Equal("useful cause", Assert.Single(result.InnerExceptions).Message);
        Assert.True(result.Data!.Truncated);
        Assert.True(result.Truncated);
        Assert.InRange(TextLength(result), 1, BindingDiagnosticRules.MaxExceptionTotalTextLength);

        var aggregate = new AggregateException("branches", Enumerable.Range(0, 16)
            .Select(_ => new Exception("branch", exception)));
        var aggregateResult = new BindingExceptionProjector().Project(aggregate)!;
        Assert.Equal(16, aggregateResult.InnerExceptions.Count);
        Assert.All(aggregateResult.InnerExceptions, branch =>
            Assert.Equal("useful cause", Assert.Single(Assert.Single(branch.InnerExceptions).InnerExceptions).Message));
        Assert.InRange(TextLength(aggregateResult), 1, BindingDiagnosticRules.MaxExceptionTotalTextLength);
        Assert.True(aggregateResult.Truncated);
        Assert.InRange(Flatten(aggregateResult).Sum(item => item.Data!.Entries.Count),
            1, BindingDiagnosticRules.MaxExceptionTotalDataEntries);
    }

    [Fact]
    public void Data_Should_Truncate_Keys_And_Values_Without_Splitting_Surrogate_Pairs()
    {
        var longText = new string('a', BindingDiagnosticRules.MaxExceptionDataValueLength - 2) + "🙂tail";
        var exception = new Exception("long data");
        exception.Data[longText] = longText;

        var result = new BindingExceptionProjector().Project(exception)!;
        var entry = Assert.Single(result.Data!.Entries);
        var expected = new string('a', BindingDiagnosticRules.MaxExceptionDataValueLength - 2) + "…";

        Assert.Equal(expected, entry.Key.Value);
        Assert.Equal(expected, entry.Value.Value);
        Assert.True(entry.Key.Omitted);
        Assert.True(entry.Value.Omitted);
        Assert.True(result.Data.Truncated);
    }

    [Theory]
    [InlineData("get-enumerator", 0)]
    [InlineData("move-next", 1)]
    [InlineData("entry", 0)]
    [InlineData("dispose", 1)]
    public void Failed_Data_Enumeration_Should_Preserve_Captured_Entries_And_Other_Details(string failure, int count)
    {
        var exception = new DictionaryException(new FailingDictionary(failure));

        var result = new BindingExceptionProjector().Project(exception)!;

        Assert.Equal("original error", result.Message);
        Assert.Equal("original cause", Assert.Single(result.InnerExceptions).Message);
        Assert.Equal(count, result.Data!.Entries.Count);
        Assert.True(result.Data.Unavailable);
        Assert.False(result.Data.Truncated);
        Assert.True(result.Truncated);
    }

    [Fact]
    public void Failed_Data_Getter_Should_Keep_The_Message_And_Inner_Exception()
    {
        var result = new BindingExceptionProjector().Project(new UnreadableDataException())!;

        Assert.Equal("original error", result.Message);
        Assert.Equal("original cause", Assert.Single(result.InnerExceptions).Message);
        Assert.Empty(result.Data!.Entries);
        Assert.True(result.Data.Unavailable);
        Assert.False(result.Data.Truncated);
        Assert.True(result.Truncated);
    }

    [Fact]
    public void Data_Projection_Should_Stop_An_Unbounded_Enumerator_And_Dispose_It()
    {
        var dictionary = new UnboundedDictionary();

        var result = new BindingExceptionProjector().Project(new DictionaryException(dictionary))!;

        Assert.Equal(BindingDiagnosticRules.MaxExceptionDataEntries, result.Data!.Entries.Count);
        Assert.Equal(BindingDiagnosticRules.MaxExceptionDataEntries + 1, dictionary.Enumerator.Moves);
        Assert.True(dictionary.Enumerator.Disposed);
        Assert.True(result.Data.Truncated);
    }

    private static Exception WithEntries(int count)
    {
        var exception = new Exception("entries");
        for (var i = 0; i < count; i++)
        {
            exception.Data[i] = i;
        }
        return exception;
    }

    private static IEnumerable<BindingExceptionDto> Flatten(BindingExceptionDto value)
        => new[] { value }.Concat(value.InnerExceptions.SelectMany(Flatten));

    private static int TextLength(BindingExceptionDto value)
        => Flatten(value).Sum(item => item.Type.Length + (item.Message?.Length ?? 0)
            + (item.StackTrace?.Length ?? 0) + item.Data!.Entries.Sum(entry =>
                (entry.Key.Type?.Length ?? 0) + (entry.Key.Value?.Length ?? 0)
                + (entry.Value.Type?.Length ?? 0) + (entry.Value.Value?.Length ?? 0)));

    private sealed class UninspectableValue : IEnumerable, IFormattable
    {
        public int Reads { get; private set; }

        public IEnumerator GetEnumerator()
        {
            Reads++;
            throw new InvalidOperationException("Do not enumerate data values.");
        }

        public override string ToString()
        {
            Reads++;
            throw new InvalidOperationException("Do not format data values.");
        }

        public string ToString(string? format, IFormatProvider? formatProvider)
        {
            Reads++;
            throw new InvalidOperationException("Do not format custom IFormattable values.");
        }
    }

    private sealed class DictionaryException(IDictionary data) : Exception("original error", new Exception("original cause"))
    {
        public override IDictionary Data => data;
    }

    private sealed class UnreadableDataException : Exception
    {
        public UnreadableDataException() : base("original error", new Exception("original cause"))
        {
        }

        public override IDictionary Data => throw new InvalidOperationException("unreadable data");
    }

    private sealed class FailingDictionary(string failure) : Hashtable
    {
        public override IDictionaryEnumerator GetEnumerator()
            => failure == "get-enumerator"
                ? throw new InvalidOperationException("unreadable enumerator") : new FailingEnumerator(failure);
    }

    private sealed class FailingEnumerator(string failure) : IDictionaryEnumerator, IDisposable
    {
        private int _index = -1;

        public DictionaryEntry Entry => failure == "entry"
            ? throw new InvalidOperationException("unreadable entry") : new("key", 42);
        public object Key => Entry.Key;
        public object? Value => Entry.Value;
        public object Current => Entry;

        public bool MoveNext()
        {
            if (failure == "move-next" && _index == 0)
            {
                throw new InvalidOperationException("unreadable next entry");
            }
            return ++_index < 1;
        }

        public void Reset() => throw new NotSupportedException();

        public void Dispose()
        {
            if (failure == "dispose")
            {
                throw new InvalidOperationException("unreadable disposal");
            }
        }
    }

    private sealed class UnboundedDictionary : Hashtable
    {
        public UnboundedEnumerator Enumerator { get; } = new();

        public override IDictionaryEnumerator GetEnumerator() => Enumerator;
    }

    private sealed class UnboundedEnumerator : IDictionaryEnumerator, IDisposable
    {
        public int Moves { get; private set; }
        public bool Disposed { get; private set; }
        public DictionaryEntry Entry => new(Moves, Moves);
        public object Key => Entry.Key;
        public object? Value => Entry.Value;
        public object Current => Entry;

        public bool MoveNext()
        {
            Moves++;
            return true;
        }

        public void Reset() => throw new NotSupportedException();

        public void Dispose() => Disposed = true;
    }
}

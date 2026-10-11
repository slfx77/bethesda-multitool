using System.Numerics;
using System.Text;
using System.Text.Json;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Capture;

/// <summary>
///     The structural parity check must be able to fail: <see cref="ClassicCaptureReceiptChecks" /> records a mismatch for
///     every kind of difference (value, kind, absence, presence, length) and none for matching values, and compares a float
///     in the type it was written in.
/// </summary>
public sealed class ClassicCaptureReceiptChecksTests
{
    private const string Json = """{"a":{"b":[1,2.5,"x",true,null],"v":[0,1,0]},"f":0.37139067}""";

    [Fact]
    public void MatchingValuesRecordNothing()
    {
        using var document = JsonDocument.Parse(Json);
        var checks = new ClassicCaptureReceiptChecks(document.RootElement);

        checks.ExpectInteger("a.b[0]", 1);
        checks.ExpectDouble("a.b[1]", 2.5);
        checks.ExpectString("a.b[2]", "x");
        checks.ExpectBoolean("a.b[3]", true);
        checks.ExpectString("a.b[4]", null);
        checks.ExpectCount("a.b", 5);
        checks.ExpectVector("a.v", Vector3.UnitY);
        checks.ExpectSingle("f", 0.37139067f);
        checks.ExpectAbsent("a.c");
        checks.ExpectAbsent("a.b[5]");

        Assert.Empty(checks.Mismatches);
    }

    [Fact]
    public void EveryKindOfMismatchIsRecordedByItsPath()
    {
        using var document = JsonDocument.Parse(Json);
        var checks = new ClassicCaptureReceiptChecks(document.RootElement);

        checks.ExpectInteger("a.b[0]", 2);
        checks.ExpectInteger("a.b[2]", 1);
        checks.ExpectString("a.b[2]", "y");
        checks.ExpectString("a.b[0]", null);
        checks.ExpectBoolean("a.b[3]", false);
        checks.ExpectCount("a.b", 4);
        checks.ExpectAbsent("a.b");
        checks.ExpectString("a.missing", "x");
        checks.ExpectVector("a.v", Vector3.UnitZ);

        string[] paths =
            ["a.b[0]", "a.b[2]", "a.b[2]", "a.b[0]", "a.b[3]", "a.b", "a.b", "a.missing", "a.v[1]", "a.v[2]"];
        Assert.Equal(paths, checks.Mismatches.Select(static mismatch => mismatch[..mismatch.IndexOf(':')]));
    }

    /// <summary>
    ///     A float written as a float reads back exactly as that float; read as a double the same text is another number
    ///     (0.37139067 is not 0.37139067053794861), so each value is checked in the type the receipt wrote it in.
    /// </summary>
    [Fact]
    public void AFloatIsComparedInTheTypeItWasWrittenIn()
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteNumber("light", 0.37139067f);
            writer.WriteEndObject();
        }

        using var document = JsonDocument.Parse(buffer.ToArray());
        var checks = new ClassicCaptureReceiptChecks(document.RootElement);
        checks.ExpectSingle("light", 0.37139067f);
        Assert.Empty(checks.Mismatches);
        checks.ExpectDouble("light", 0.37139067f);
        Assert.Single(checks.Mismatches);
        Assert.Equal("""{"light":0.37139067}""", Encoding.UTF8.GetString(buffer.ToArray()));
    }
}

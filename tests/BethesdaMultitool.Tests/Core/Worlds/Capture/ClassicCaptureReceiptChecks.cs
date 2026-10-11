using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace BethesdaMultitool.Tests.Core.Worlds.Capture;

/// <summary>
///     Collects every mismatch between a capture receipt and the values a test computed, by receipt path
///     (<c>composition.models[0].layerSets.decisions[5].id</c>), so one assertion reports them all.
/// </summary>
/// <remarks>
///     Numbers compare exactly in their written type: the receipt writes a float with its shortest round-trip text and
///     <see cref="JsonElement.GetSingle" /> reads back the same float, likewise for a double, so no tolerance is involved.
/// </remarks>
/// <param name="root">The receipt's root object.</param>
internal sealed class ClassicCaptureReceiptChecks(JsonElement root)
{
    private readonly List<string> _mismatches = [];

    /// <summary>The mismatches, in the order they were found.</summary>
    internal IReadOnlyList<string> Mismatches => _mismatches;

    /// <summary>Finds the value at a receipt path.</summary>
    /// <param name="element">The root.</param>
    /// <param name="path">Dotted member names, each optionally followed by [index] elements.</param>
    /// <returns>The value, or null when a member or element is absent.</returns>
    internal static JsonElement? Find(JsonElement element, string path)
    {
        var current = element;
        foreach (var segment in path.Split('.'))
        {
            var bracket = segment.IndexOf('[', StringComparison.Ordinal);
            var name = bracket < 0 ? segment : segment[..bracket];
            if (name.Length > 0)
            {
                if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(name, out var member))
                    return null;
                current = member;
            }

            while (bracket >= 0)
            {
                var close = segment.IndexOf(']', bracket);
                var index = int.Parse(segment[(bracket + 1)..close], CultureInfo.InvariantCulture);
                if (current.ValueKind != JsonValueKind.Array || index >= current.GetArrayLength()) return null;
                current = current[index];
                bracket = segment.IndexOf('[', close);
            }
        }

        return current;
    }

    /// <summary>Expects a string, or JSON null for a null expectation.</summary>
    /// <param name="path">The receipt path.</param>
    /// <param name="expected">The value.</param>
    internal void ExpectString(string path, string? expected)
    {
        var actual = Find(root, path);
        bool matches;
        if (actual is not { } value)
            matches = false;
        else if (expected is null)
            matches = value.ValueKind == JsonValueKind.Null;
        else
            matches = value.ValueKind == JsonValueKind.String &&
                      string.Equals(value.GetString(), expected, StringComparison.Ordinal);
        if (!matches) Mismatch(path, expected ?? "null", actual);
    }

    /// <summary>Expects an integer.</summary>
    /// <param name="path">The receipt path.</param>
    /// <param name="expected">The value.</param>
    internal void ExpectInteger(string path, long expected)
    {
        var actual = Find(root, path);
        if (actual is not { ValueKind: JsonValueKind.Number } number || !number.TryGetInt64(out var value) ||
            value != expected)
            Mismatch(path, expected.ToString(CultureInfo.InvariantCulture), actual);
    }

    /// <summary>Expects a boolean.</summary>
    /// <param name="path">The receipt path.</param>
    /// <param name="expected">The value.</param>
    internal void ExpectBoolean(string path, bool expected)
    {
        var actual = Find(root, path);
        var kind = expected ? JsonValueKind.True : JsonValueKind.False;
        if (actual?.ValueKind != kind) Mismatch(path, expected ? "true" : "false", actual);
    }

    /// <summary>Expects a double written from a double.</summary>
    /// <param name="path">The receipt path.</param>
    /// <param name="expected">The value.</param>
    internal void ExpectDouble(string path, double expected)
    {
        var actual = Find(root, path);
        if (actual is not { ValueKind: JsonValueKind.Number } number || BitConverter.DoubleToInt64Bits(number.GetDouble()) != BitConverter.DoubleToInt64Bits(expected))
            Mismatch(path, expected.ToString("R", CultureInfo.InvariantCulture), actual);
    }

    /// <summary>Expects a float written from a float.</summary>
    /// <param name="path">The receipt path.</param>
    /// <param name="expected">The value.</param>
    internal void ExpectSingle(string path, float expected)
    {
        var actual = Find(root, path);
        if (actual is not { ValueKind: JsonValueKind.Number } number || BitConverter.SingleToInt32Bits(number.GetSingle()) != BitConverter.SingleToInt32Bits(expected))
            Mismatch(path, expected.ToString("R", CultureInfo.InvariantCulture), actual);
    }

    /// <summary>Expects a three-float array.</summary>
    /// <param name="path">The receipt path.</param>
    /// <param name="expected">The vector.</param>
    internal void ExpectVector(string path, Vector3 expected)
    {
        ExpectCount(path, 3);
        ExpectSingle(path + "[0]", expected.X);
        ExpectSingle(path + "[1]", expected.Y);
        ExpectSingle(path + "[2]", expected.Z);
    }

    /// <summary>Expects an array of a given length.</summary>
    /// <param name="path">The receipt path.</param>
    /// <param name="expected">The length.</param>
    internal void ExpectCount(string path, int expected)
    {
        var actual = Find(root, path);
        if (actual is not { ValueKind: JsonValueKind.Array } array || array.GetArrayLength() != expected)
            Mismatch(path, string.Create(CultureInfo.InvariantCulture, $"an array of {expected}"), actual);
    }

    /// <summary>Expects no value at a path.</summary>
    /// <param name="path">The receipt path.</param>
    internal void ExpectAbsent(string path)
    {
        if (Find(root, path) is { } actual) Mismatch(path, "absent", actual);
    }

    /// <summary>Records one mismatch.</summary>
    /// <param name="path">The receipt path.</param>
    /// <param name="expected">The expected value's text.</param>
    /// <param name="actual">What the receipt holds, or null when absent.</param>
    private void Mismatch(string path, string expected, JsonElement? actual)
    {
        _mismatches.Add(path + ": the Explore route has " + expected + ", the receipt " +
                        (actual is { } value ? value.GetRawText() : "has nothing"));
    }
}

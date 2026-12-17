using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Fallout;

/// <summary>
///     The names of the combat packets of <c>DATA\AI.TXT</c>: a section a packet (<c>[Berserker]</c>), its
///     <c>packet_num</c> the number critter prototypes and scripts give.
/// </summary>
internal static class FalloutAiPackets
{
    /// <summary>The file, as <c>FalloutRecordSource</c> asks the mount.</summary>
    public const string Path = "DATA/AI.TXT";

    private const string NumberKey = "packet_num";

    /// <summary>The packets' names by number; a section without a number is left out.</summary>
    /// <param name="text">The file's text.</param>
    /// <returns>The names.</returns>
    public static IReadOnlyDictionary<int, string> Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var names = new Dictionary<int, string>();
        string? section = null;
        foreach (var raw in text.AsSpan().EnumerateLines())
        {
            var line = raw.Trim();
            if (line.Length > 2 && line[0] == '[' && line.IndexOf(']') is > 1 and var end)
            {
                section = line[1..end].Trim().ToString();
            }
            else if (section is not null && line.IndexOf('=') is > 0 and var equals &&
                     line[..equals].TrimEnd().Equals(NumberKey, StringComparison.OrdinalIgnoreCase) &&
                     int.TryParse(Value(line[(equals + 1)..]), NumberStyles.Integer, CultureInfo.InvariantCulture,
                         out var number))
            {
                names.TryAdd(number, section);
            }
        }

        return names;
    }

    private static ReadOnlySpan<char> Value(ReadOnlySpan<char> text)
    {
        var comment = text.IndexOf(';');
        return (comment < 0 ? text : text[..comment]).Trim();
    }
}

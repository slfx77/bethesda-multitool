using System.Collections.Concurrent;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Nif.Decoding;

/// <summary>
///     The text of field paths (see <see cref="NifFieldSpan" />), one string for each path. Every field of every block
///     records its path, and there are only as many as nif.xml's structs allow: a path through an array element is
///     never recorded. Built afresh, they were a tenth of what decoding a city's models allocates.
/// </summary>
internal static class NifFieldPathText
{
    private static readonly ConcurrentDictionary<(string Parent, string Name, int Ordinal), string> Known = new();

    /// <summary>The path of a field inside <paramref name="parent" />.</summary>
    /// <param name="parent">The enclosing struct's path, empty at the block root.</param>
    /// <param name="name">The field name.</param>
    /// <param name="ordinal">How many fields of that name the struct decoded before it.</param>
    internal static string Append(string parent, string name, int ordinal)
    {
        return Known.GetOrAdd((parent, name, ordinal), static key =>
        {
            var separator = key.Parent.Length > 0 ? "." : string.Empty;
            var repeat = key.Ordinal > 0 ? "#" + key.Ordinal.ToString(CultureInfo.InvariantCulture) : string.Empty;
            return string.Concat(key.Parent, separator, key.Name, repeat);
        });
    }
}

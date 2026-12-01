using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>One FACTION.TXT declaration ("#id" and the lines under it), in file order.</summary>
/// <param name="Id">The id after '#'.</param>
/// <param name="Name">Its first <c>name:</c> line, trimmed, or null when it has none.</param>
/// <param name="Type">Its first <c>type:</c> line's number, or null when it has none.</param>
internal sealed record DaggerfallFactionDeclaration(int Id, string? Name, int? Type);

/// <summary>
///     The faction types of ARENA2's FACTION.TXT: each declaration's <c>type:</c>, which FALL.EXE keeps in the faction
///     record's byte +0 (the keyword table at 0x179D9C sends hash 0x06C9 to 0x1BD1A, which stores its atoi at 0x1BD46),
///     and the names the file's own header comment gives the types, one <c>; facNAME n</c> line each (facDAEDRA 0 to
///     facTEMPLE 9, then facGENERICG 12 to facPEOPLE 15, alike in the four retail copies). FALL.EXE names no type.
///     <para>
///         An NPC of kind -2 becomes a member of a random faction whose type is its value (<c>sub_1961A</c>: the
///         faction records whose byte +0 equals it, counted, then one picked by <c>rand</c>), except type 10, which
///         FALL.EXE takes from its own list of knightly orders
///         (<see cref="DaggerfallQuestValueTables.KnightlyOrders" />). The 1.0 CD's FACTION.TXT differs from Steam's,
///         so the types are read from the install's own copy.
///     </para>
///     <para>
///         The lines are read as <see cref="DaggerfallSaveVars.ParseFactionText" /> reads them (Latin-1, split at line
///         feeds, trimmed, "#" and its leading digits opening a declaration); a number is read as atoi reads it (an
///         optional sign, then digits).
///     </para>
/// </summary>
internal sealed class DaggerfallFactionTypes
{
    private DaggerfallFactionTypes(IReadOnlyDictionary<int, string> typeNames,
        IReadOnlyList<DaggerfallFactionDeclaration> declarations)
    {
        TypeNames = typeNames;
        Declarations = declarations;
    }

    /// <summary>The header comment's type names by number: <c>; facTEMPLE 9</c> gives 9 = "facTEMPLE".</summary>
    public IReadOnlyDictionary<int, string> TypeNames { get; }

    /// <summary>
    ///     Every declaration, in file order (an id declared twice, as retail declares 77, is listed twice).
    /// </summary>
    public IReadOnlyList<DaggerfallFactionDeclaration> Declarations { get; }

    /// <summary>The declarations whose type is <paramref name="type" />, in file order.</summary>
    public IReadOnlyList<DaggerfallFactionDeclaration> OfType(int type)
    {
        return [.. Declarations.Where(declaration => declaration.Type == type)];
    }

    /// <summary>Reads FACTION.TXT's bytes.</summary>
    public static DaggerfallFactionTypes Parse(ReadOnlySpan<byte> bytes)
    {
        var text = Encoding.Latin1.GetString(bytes);
        var names = new Dictionary<int, string>();
        var declarations = new List<DaggerfallFactionDeclaration>();
        var open = false;
        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.StartsWith(';'))
            {
                AddTypeName(names, line[1..]);
            }
            else if (line.StartsWith('#'))
            {
                open = TryParseId(line[1..], out var id);
                if (open)
                {
                    declarations.Add(new DaggerfallFactionDeclaration(id, null, null));
                }
            }
            else if (open && line.StartsWith("name:", StringComparison.Ordinal) && declarations[^1].Name is null)
            {
                declarations[^1] = declarations[^1] with { Name = line[5..].Trim() };
            }
            else if (open && line.StartsWith("type:", StringComparison.Ordinal) && declarations[^1].Type is null &&
                     LeadingInteger(line[5..]) is { } type)
            {
                declarations[^1] = declarations[^1] with { Type = type };
            }
        }

        return new DaggerfallFactionTypes(names, declarations);
    }

    /// <summary>A comment's <c>facNAME n</c>: a name starting "fac" and a number, nothing else.</summary>
    private static void AddTypeName(Dictionary<int, string> names, string comment)
    {
        var parts = comment.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts is [var name, var number] && name.StartsWith("fac", StringComparison.Ordinal) &&
            int.TryParse(number, NumberStyles.Integer, CultureInfo.InvariantCulture, out var type))
        {
            names.TryAdd(type, name);
        }
    }

    /// <summary>The digits after '#', as <see cref="DaggerfallSaveVars.ParseFactionText" /> reads them.</summary>
    private static bool TryParseId(string digits, out int id)
    {
        var end = 0;
        while (end < digits.Length && char.IsAsciiDigit(digits[end]))
        {
            end++;
        }

        id = 0;
        return end > 0 && int.TryParse(digits.AsSpan(0, end), NumberStyles.None, CultureInfo.InvariantCulture, out id);
    }

    /// <summary>An optional sign, then digits, after leading white space; null when no digit follows.</summary>
    private static int? LeadingInteger(string value)
    {
        var text = value.TrimStart();
        var start = text.StartsWith('-') || text.StartsWith('+') ? 1 : 0;
        var end = start;
        while (end < text.Length && char.IsAsciiDigit(text[end]))
        {
            end++;
        }

        if (end == start || !int.TryParse(text.AsSpan(start, end - start), NumberStyles.None,
                CultureInfo.InvariantCulture, out var number))
        {
            return null;
        }

        return text.StartsWith('-') ? -number : number;
    }
}

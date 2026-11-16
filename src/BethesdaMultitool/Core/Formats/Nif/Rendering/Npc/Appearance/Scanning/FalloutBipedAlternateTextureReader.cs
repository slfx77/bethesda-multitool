using BethesdaMultitool.Core.Formats.Esm.Conversion.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Subrecords;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;

/// <summary>
///     Reads one Fallout 3 / New Vegas biped-model alternate-texture list (MODS or MO3S) of an ARMO or ARMA: the
///     count in the record's byte order, every entry field little-endian (<see cref="AlternateTextureParser" />), so
///     the PC, Xbox 360 and PS3 masters go through the same code. A duplicate or malformed list is an issue and an
///     empty list, never a decoded prefix.
/// </summary>
internal static class FalloutBipedAlternateTextureReader
{
    internal static (IReadOnlyList<AlternateTextureEntry> Entries, IReadOnlyList<string> Issues) Read(
        IReadOnlyList<AnalyzerSubrecordInfo> subrecords, string signature, bool bigEndian)
    {
        var fields = subrecords.Where(field => field.Signature == signature).ToArray();
        if (fields.Length == 0)
        {
            return ([], []);
        }

        if (fields.Length != 1)
        {
            return ([], [$"Duplicate {signature} alternate texture declarations."]);
        }

        return AlternateTextureParser.TryParseComplete(fields[0].Data, bigEndian, out var entries)
            ? (entries, [])
            : ([], [$"Incomplete or malformed {signature} alternate texture declarations."]);
    }
}

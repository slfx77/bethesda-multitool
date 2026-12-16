using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Formats.SaveGame.Reading;

namespace BethesdaMultitool.Core.Formats.SaveGame.Decoding;

/// <summary>
///     Decodes how much of a cell's local map the player has uncovered: one bit for each of 256 squares. An exterior cell
///     has one block (SeenData), an interior a list of blocks, each with its place on the map (IntSeenData).
/// </summary>
internal static class CellExplorationDecoder
{
    private const int BlockSize = 32;
    private const int Squares = BlockSize * 8;
    private const uint ExteriorShort = 0x10000000;
    private const uint ExteriorChar = 0x20000000;
    private const uint DetachTime = 0x40000000;

    internal static void Decode(ref FormDataReader r, uint flags, DecodedFormData result)
    {
        // A cell that has not been unloaded yet states no coordinates; only an exterior's block is this short.
        var exterior = FormFieldWriter.HasFlag(flags, ExteriorShort | ExteriorChar)
            || (!FormFieldWriter.HasFlag(flags, DetachTime) && r.Remaining == BlockSize + 1);
        if (exterior)
        {
            if (r.HasData(BlockSize))
            {
                result.Fields.Add(ReadBlock(ref r, "CELL_SEENDATA", r.Position));
            }

            return;
        }

        if (!r.HasData(1))
        {
            return;
        }

        var start = r.Position;
        var count = r.ReadVsval();
        r.TrySkipPipe();
        var sections = new List<DecodedField>();
        for (uint i = 0; i < count && r.HasData(BlockSize + 4); i++)
        {
            var sectionStart = r.Position;
            var x = (sbyte)r.ReadByte();
            r.TrySkipPipe();
            var y = (sbyte)r.ReadByte();
            r.TrySkipPipe();
            sections.Add(ReadBlock(ref r, string.Create(CultureInfo.InvariantCulture, $"Section ({x}, {y})"),
                sectionStart));
        }

        result.Fields.Add(new DecodedField
        {
            Name = "CELL_SEENDATA",
            DisplayValue = $"{count} section(s)",
            DataOffset = start,
            DataLength = r.Position - start,
            Children = sections
        });
    }

    private static DecodedField ReadBlock(ref FormDataReader r, string name, int start)
    {
        var bits = r.ReadBytes(BlockSize);
        r.TrySkipPipe();
        return new DecodedField
        {
            Name = name,
            Value = bits,
            DisplayValue = $"{bits.Sum(part => BitOperations.PopCount(part))} of {Squares} squares seen",
            DataOffset = start,
            DataLength = r.Position - start
        };
    }
}

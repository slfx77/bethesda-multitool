// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Esm.Conversion.Models;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;

/// <summary>Reads the material swaps that a Fallout 4 armor's object template puts on the worn piece.</summary>
/// <remarks>
///     Read in Fallout4.exe 1.10.155. <c>BGSMod::Template::Items::CreateInstanceDataForObjectAndExtra</c> picks one set
///     at random among those not marked as default, else among the defaults. <c>BGSMaterialSwap::ModMaterialSwaps</c>
///     replaces, removes or adds a swap. This reader takes the first candidate and leaves out what its mods add.
/// </remarks>
internal static class Fallout4ArmorSetReader
{
    private const int HeaderSize = 18;
    private const int ModSize = 7;
    private const int PropertySize = 24;
    private const ushort MaterialSwapProperty = 13;

    /// <summary>The swaps of the set a worn piece gets, in the order the game applies them.</summary>
    /// <param name="fields">The subrecords of the ARMO, in stored order.</param>
    /// <param name="bigEndian">Whether the plugin stores numbers with the high byte first.</param>
    /// <returns>MSWP form ids; none for an armor without sets or with an unreadable one.</returns>
    internal static IReadOnlyList<uint> ReadMaterialSwaps(IReadOnlyList<AnalyzerSubrecordInfo> fields, bool bigEndian)
    {
        var sets = fields.Where(static field => field.Signature == "OBTS" && field.Data.Length >= HeaderSize)
            .Select(static field => field.Data).ToArray();
        var set = Array.Find(sets, static data => data[14] == 0) ?? sets.FirstOrDefault();
        // Another armature than the first one wears a set with an index of its own; only the first is drawn.
        if (set is null || BinaryUtils.ReadUInt16(set, 12, bigEndian) is not (0 or ushort.MaxValue))
        {
            return [];
        }

        var start = HeaderSize + 4L * set[15] + (long)ModSize * BinaryUtils.ReadUInt32(set, 0, bigEndian);
        var count = BinaryUtils.ReadUInt32(set, 4, bigEndian);
        if (start + (long)PropertySize * count != set.Length)
        {
            return [];
        }

        var swaps = new List<uint>();
        for (var offset = (int)start; offset < set.Length; offset += PropertySize)
        {
            if (BinaryUtils.ReadUInt16(set, offset + 8, bigEndian) != MaterialSwapProperty)
            {
                continue;
            }

            var swap = BinaryUtils.ReadUInt32(set, offset + 12, bigEndian);
            switch (set[offset + 4])
            {
                case 0:
                    swaps.Clear();
                    swaps.Add(swap);
                    break;
                case 1:
                    swaps.RemoveAll(value => value == swap);
                    break;
                case 2:
                    swaps.Add(swap);
                    break;
            }
        }

        swaps.RemoveAll(static value => value == 0);
        return swaps;
    }
}

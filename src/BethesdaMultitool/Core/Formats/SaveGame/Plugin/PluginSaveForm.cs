using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.SaveGame.Plugin;

/// <summary>A record the save changed or created: where its data stands and which parts of it are stored.</summary>
/// <param name="Id">The record.</param>
/// <param name="Flags">The stored parts; what a bit means depends on the type.</param>
/// <param name="Type">The save's own type number (<see cref="TypeName" />).</param>
/// <param name="Version">The record version the data was written with.</param>
/// <param name="Start">Where the data begins in the save's body.</param>
/// <param name="StoredLength">How many bytes the data takes there.</param>
/// <param name="Length">How many bytes it has decompressed; 0 when it is not compressed.</param>
internal readonly record struct PluginSaveForm(SaveRefId Id, uint Flags, byte Type, byte Version, int Start,
    int StoredLength, int Length)
{
    public const byte Reference = 0;
    public const byte Actor = 1;
    public const byte Quest = 8;
    public const byte Person = 9;

    /// <summary>
    ///     The record type behind each type number, from the table <c>cSaveGameFormTypes</c> in the games' programs
    ///     (TESV.exe and the Fallout 4 beta of the symbol files).
    /// </summary>
    private static readonly string[] SkyrimTypes =
    [
        "REFR", "ACHR", "PMIS", "PGRE", "PBEA", "PFLA", "CELL", "INFO", "QUST", "NPC_", "ACTI", "TACT", "ARMO", "BOOK",
        "CONT", "DOOR", "INGR", "LIGH", "MISC", "APPA", "STAT", "MSTT", "FURN", "WEAP", "AMMO", "KEYM", "ALCH", "IDLM",
        "NOTE", "ECZN", "CLAS", "FACT", "PACK", "NAVM", "WOOP", "MGEF", "SMQN", "SCEN", "LCTN", "RELA", "PHZD", "PBAR",
        "PCON", "FLST", "LVLN", "LVLI", "LVSP", "PARW", "ENCH"
    ];

    private static readonly string[] Fallout4Types =
    [
        "REFR", "ACHR", "PMIS", "PGRE", "PBEA", "PFLA", "CELL", "INFO", "QUST", "NPC_", "ACTI", "TACT", "ARMO", "BOOK",
        "CONT", "DOOR", "INGR", "LIGH", "MISC", "STAT", "MSTT", "FURN", "WEAP", "AMMO", "KEYM", "ALCH", "IDLM", "NOTE",
        "ECZN", "CLAS", "FACT", "PACK", "NAVM", "WOOP", "MGEF", "SMQN", "SCEN", "LCTN", "RELA", "PHZD", "PBAR", "PCON",
        "FLST", "LVLN", "LVLI", "LVSP", "PARW", "ENCH", "TERM", "INNR"
    ];

    public bool IsCompressed => Length != 0;

    /// <summary>Whether the record is something placed in the world: its data is that of a reference then.</summary>
    public bool IsPlaced(BethesdaGame game) =>
        TypeName(game, Type) is "REFR" or "ACHR" or "PMIS" or "PGRE" or "PBEA" or "PFLA" or "PHZD" or "PBAR" or "PCON";

    public static string TypeName(BethesdaGame game, byte type)
    {
        var names = game == BethesdaGame.Skyrim ? SkyrimTypes : Fallout4Types;
        return type < names.Length ? names[type] : FormattableString.Invariant($"Type {type}");
    }

    internal static PluginSaveForm Read(PluginSaveReader reader)
    {
        var (id, flags, kind, version) = (reader.Record(), reader.UInt32(), reader.Byte(), reader.Byte());
        var (stored, length) = (kind >> 6) switch
        {
            0 => (reader.Byte(), reader.Byte()),
            1 => (reader.UInt16(), reader.UInt16()),
            _ => (reader.Int32(), reader.Int32())
        };
        var form = new PluginSaveForm(id, flags, (byte)(kind & 0x3F), version, reader.Position, stored, length);
        reader.Take(stored);
        return form;
    }
}

using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;

namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>
///     Morrowind's cell water as Morrowind.exe loads and places it (morrowind-engine.md, "Morrowind exterior sea"; the
///     reads are in Multitool.Shared/TestOutput/foundation-tools/morrowind-land-re/water/, section 4). A cell's level
///     starts at 0.0 (0x4db500). The record loader 0x4bd670 ORs the has-water flag 0x02 into an exterior's and a
///     behave-like-exterior cell's flags (0x4becfb). Load 0x4dcbb0 reads INTV (an int32 made a float, 0x4dd553) and
///     WHGT (a float, 0x4dd4f9) in file order, the later winning, only for an interior without 0x80; a later record
///     without either keeps the earlier level. The sea is placed at the interior's level, or 0.0 for a behave-like-
///     exterior cell (0x4e28b0), only while the cell has the has-water flag (0x51ba20); an exterior's sea is the
///     worldspace's -1 (<see cref="Tes3RecordParser.MorrowindExteriorSeaHeight" />).
/// </summary>
internal static class Tes3CellWater
{
    private const int InteriorFlag = 0x01;
    private const int HasWaterFlag = 0x02;
    private const int BehavesLikeExteriorFlag = 0x80;

    /// <summary>
    ///     The flags BMT keeps: the stored ones, with has-water added to a behave-like-exterior interior as the loader
    ///     adds it (flags that fit a byte; the loader treats wider flags as corrupt, not modelled). The loader adds it
    ///     to every exterior too, but there it decides nothing in BMT (the sea is the worldspace's), so an exterior
    ///     keeps its stored flags for the record views and reports.
    /// </summary>
    internal static int LoadedFlags(int stored) =>
        (uint)stored <= 0xFF && (stored & InteriorFlag) != 0 && (stored & BehavesLikeExteriorFlag) != 0
            ? stored | HasWaterFlag
            : stored;

    /// <summary>
    ///     The level a record contributes: its INTV or WHGT for an interior without 0x80, 0.0 for a behave-like-
    ///     exterior interior (which the engine always places at 0.0, so a later such record overrides an earlier
    ///     level), and none for an exterior. Null when the record stores none, so a merge keeps the earlier level.
    /// </summary>
    internal static float? StoredLevel(int flags, float? recordLevel)
    {
        if ((flags & InteriorFlag) == 0)
        {
            return null;
        }

        return (flags & BehavesLikeExteriorFlag) != 0 ? 0f : recordLevel;
    }

    /// <summary>
    ///     The Z the engine places a loaded interior's water at, or null for none: none without the has-water flag,
    ///     0.0 for a behave-like-exterior cell, else the merged level or the engine's 0.0 when no file stored one.
    /// </summary>
    internal static float? InteriorLevel(CellRecord interior)
    {
        if (!interior.IsInterior || !interior.HasWater)
        {
            return null;
        }

        return (interior.Flags & BehavesLikeExteriorFlag) != 0 ? 0f : interior.WaterHeight ?? 0f;
    }
}

using Slfx77.Multitool.Core.Models.Catalog;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The static description of the Daggerfall whole-dungeon scene reader, <c>bmt.daggerfall.dungeon</c> (cut-2 SCENE-3D
///     plan, slice S3): its format id, its source bound and its format metadata. A dungeon is a MAPDITEM record of MAPS.BSA,
///     served by <see cref="DaggerfallDungeonSource" />; its blocks are BLOCKS.BSA companions placed on the record's grid.
/// </summary>
internal static class DaggerfallDungeonSceneFormat
{
    /// <summary>The reader's format id.</summary>
    public const string FormatId = "bmt.daggerfall.dungeon";

    /// <summary>The reader's display name.</summary>
    public const string DisplayName = "Daggerfall dungeon (scene)";

    /// <summary>The largest dungeon record the reader loads: 64 KiB (the retail maximum is 423 bytes).</summary>
    public const int MaximumSourceBytes = 64 * 1024;

    /// <summary>The supported-variant description.</summary>
    public const string Variant =
        "one dungeon record of a MAPDITEM.nnn entry of MAPS.BSA, as the MAPS.BSA dungeon container serves it: a u32 door " +
        "count, six bytes per door, a 112-byte location header (name at +71), a 17-byte dungeon header (block count at " +
        "+10) and a fixed 32-slot block table (i8 X, i8 Z, u16 number, start flag and family index)";

    /// <summary>The grid rule.</summary>
    public static ModelStaticAdmissionRule GridRule { get; } = new("bmt.daggerfall.dungeon.grid",
        "a used slot whose block name (the letter NWLSBM[family index], the number in seven digits, .RDB) resolves as a " +
        "BLOCKS.BSA companion and parses as an RDB record",
        "every object of the block placed by the RDB rules, offset by +2048 X and +2048 Z natively, which the scene " +
        "frame turns into (2048 X, 0, -2048 Z) (Z negated, X not); each slot is placed, so a block used at two cells is " +
        "placed twice; an unresolved block stays a native row");

    /// <summary>The record-state rule.</summary>
    public static ModelStaticAdmissionRule RecordStateRule { get; } = new("bmt.daggerfall.dungeon.record-state",
        "the doors, the location and dungeon headers and the block table",
        "kept in the bmt.daggerfall.dungeon.record native row (raw bytes with full native detail); doors are undecoded");

    /// <summary>The serial rule: the object serials FALL.EXE gives a dungeon's objects (B5).</summary>
    public static ModelStaticAdmissionRule SerialRule { get; } = new(DaggerfallDungeonSerials.RuleId,
        "a dungeon whose used slots all resolve to blocks of at least 2 x 2 object lists",
        "every marker row carries the serial FALL.EXE gives the object: the root serial (the record's u32 at +31) plus " +
        "counter A from 2, or counter B from 0xFA00 for TEXTURE.199 records 11 and 18, slot by slot: four cells, the " +
        "loaded lists' objects (j outer, i inner, chain order), then the RDI object; otherwise no serial is given and " +
        "the rows say why");

    /// <summary>The format metadata the catalog and <c>scene info</c> read.</summary>
    public static ModelSourceFormatMetadata Metadata { get; } = new(DisplayName, [Variant], DaggerfallSceneUnits.Units,
        DaggerfallRdbSceneFormat.UnitPolicy,
        [
            SceneDimension.ThreeDRule,
            GridRule,
            DaggerfallRdbSceneFormat.PlacementRule,
            DaggerfallRdbSceneFormat.FrameRule,
            DaggerfallRdbSceneFormat.LoadedListsRule,
            DaggerfallRdbSceneFormat.GridDeletionRule,
            DaggerfallRdbSceneFormat.TextureVariantRule,
            DaggerfallRdbSceneFormat.FlatRule,
            DaggerfallRdbSceneFormat.PersonRule,
            DaggerfallRdbSceneFormat.MarkerRule,
            SerialRule,
            DaggerfallRdbSceneFormat.LightRule,
            DaggerfallRdbSceneFormat.ActionRule,
            RecordStateRule
        ]);
}

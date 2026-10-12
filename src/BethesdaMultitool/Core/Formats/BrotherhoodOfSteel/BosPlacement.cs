namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     One entry of a level's placement list (DDF slot 1, docs/formats/bos-level-worlds.md section 14.1), every field as
///     stored, with what its name resolves to in the level <c>.DDF</c> (section 14.3).
/// </summary>
internal sealed class BosPlacement
{
    /// <summary>Position in the list.</summary>
    public required int Index { get; init; }

    /// <summary>Byte offset of the entry in the section.</summary>
    public required int Offset { get; init; }

    /// <summary><c>+0x00</c>: the s32 name offset into the string pool, negative for none.</summary>
    public required int NameOffset { get; init; }

    /// <summary>The name the offset lands on, or null for a negative offset.</summary>
    public required string? Name { get; init; }

    /// <summary><c>+0x04</c>: the s16 entry size, 20 + 4 x (properties + 1) on every retail entry (enforced).</summary>
    public required short EntrySize { get; init; }

    /// <summary>
    ///     <c>+0x06</c>: the s16 angle, a 16-bit binary angle (65,536 per turn; spec 14.2). How it orients a placed mesh
    ///     (axis, sign, forward direction) is not established [U]; kept raw.
    /// </summary>
    public required short Angle { get; init; }

    /// <summary><c>+0x08</c>: x, f32 WORLD units (spec 14.1: not quarter units).</summary>
    public required float X { get; init; }

    /// <summary><c>+0x0C</c>: y, f32 world units.</summary>
    public required float Y { get; init; }

    /// <summary><c>+0x10</c>: z, f32 world units (spec 14.4: authored, not snapped to the ground except the player start).</summary>
    public required float Z { get; init; }

    /// <summary>The <c>key=value</c> property strings, in stored order (a bare <c>}</c> occurs).</summary>
    public required IReadOnlyList<string> Properties { get; init; }

    /// <summary>What the name resolves to.</summary>
    public required BosPlacementKind Kind { get; init; }

    /// <summary>For <see cref="BosPlacementKind.Record" />: the first level <c>.DDF</c> record (directory order) its name keys.</summary>
    public BosDataRecord? Record { get; init; }

    /// <summary>For <see cref="BosPlacementKind.Record" />: how many level <c>.DDF</c> records the key names (1 on every retail entry).</summary>
    public int RecordHomes { get; init; }

    /// <summary>
    ///     True when the engine places something at the entry's position: a special name other than the three light names,
    ///     or a name that keys a level record. Light names (a color or a direction), unresolved and unnamed entries are
    ///     not positions.
    /// </summary>
    public bool IsPosition => Kind is BosPlacementKind.Special or BosPlacementKind.Record;
}

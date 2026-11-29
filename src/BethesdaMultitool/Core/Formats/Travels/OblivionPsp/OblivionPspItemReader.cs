using System.Buffers.Binary;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     Reads the payload of an Oblivion PSP <c>rwID_ITEMS</c> resource (type word 0x1101; every number LITTLE-endian, as on
///     the PSP, unlike the big-endian J2ME titles of the same family) into its item records, strictly: a table is read
///     whole or refused with its reason, never in part.
/// </summary>
/// <remarks>
///     <para>
///         The family is chosen from the stored pairs alone, never by a build or a date (Measured by the item layout study
///         of 2026-11-17; docs/formats/reference/oblivion-psp.md, "Oblivion PSP: items, rules and icons"): a pair at block
///         offset 0xCC (record 0's rule1 in a 212-byte array) and none at 0xA8 names <see cref="OblivionPspItemFamily.R212" />;
///         a pair at 0xA8 (record 0's rule1 in a 176-byte array) and none at 0xCC names
///         <see cref="OblivionPspItemFamily.R176" />; both or neither is refused.
///     </para>
///     <para>
///         Refused, in this order: every refusal of <see cref="OblivionPspBlockResource" />; a type word other than 0x1101;
///         the type header (no pair at block offset 4, an array pointer that does not name block offset 8, a pair at block
///         offset 0, a count of 0); the family; 8 + count x size larger than B (before any record list is allocated); a
///         pointer field without a pair; a string that cannot be claimed; the claims not closing (an overlap, an unclaimed
///         byte, a pointer field without a pair, a pair that names no pointer field of the layout). The values read with a
///         finding are those of <see cref="OblivionPspNamedTextTable" />; the reader follows the pairs and never the stored
///         words (a set pair whose stored word is 0 is the container's note, and its string is still read). Bounds: the
///         count is a u16, so a table holds at most 65,535 records; every loop runs over the count.
///     </para>
/// </remarks>
internal static class OblivionPspItemReader
{
    private const string Kind = "item";

    /// <summary>Reads an item table, its family chosen from its pairs.</summary>
    /// <param name="payload">Exactly the wrapper's payload (<see cref="OblivionPspBlockPayload.Payload" />).</param>
    /// <param name="error">Why the table is refused, or null.</param>
    /// <returns>The table, or null.</returns>
    public static OblivionPspItemResource? TryRead(ReadOnlyMemory<byte> payload, out string? error)
    {
        return Read(payload, null, out error);
    }

    /// <summary>
    ///     Reads an item table with the given family, without the marker rule; every other step is the same (tests: another
    ///     family's layout must refuse the table). No production caller.
    /// </summary>
    /// <param name="payload">Exactly the wrapper's payload.</param>
    /// <param name="family">The family to read with.</param>
    /// <param name="error">Why the table is refused, or null.</param>
    /// <returns>The table, or null.</returns>
    internal static OblivionPspItemResource? TryRead(ReadOnlyMemory<byte> payload, OblivionPspItemFamily family,
        out string? error)
    {
        return Read(payload, family, out error);
    }

    /// <summary>The family a container's pairs name (see the type remarks), or null with the reason.</summary>
    /// <param name="container">The container.</param>
    /// <param name="error">Why no family fits, or null.</param>
    /// <returns>The family, or null.</returns>
    internal static OblivionPspItemFamily? ChooseFamily(OblivionPspBlockResource container, out string? error)
    {
        ArgumentNullException.ThrowIfNull(container);
        var r212 = container.TryGetFixup(OblivionPspItemLayout.R212MarkerField, out _);
        var r176 = container.TryGetFixup(OblivionPspItemLayout.R176MarkerField, out _);
        if (r212 != r176)
        {
            error = null;
            return r212 ? OblivionPspItemFamily.R212 : OblivionPspItemFamily.R176;
        }

        error = string.Create(CultureInfo.InvariantCulture,
            $"The item table names no layout: a pair at 0x{OblivionPspItemLayout.R212MarkerField:X} is {Presence(r212)} and at 0x{OblivionPspItemLayout.R176MarkerField:X} {Presence(r176)}.");
        return null;
    }

    private static OblivionPspItemResource? Read(ReadOnlyMemory<byte> payload, OblivionPspItemFamily? given,
        out string? error)
    {
        var container = OblivionPspNamedTextTable.TryReadContainer(payload, OblivionPspItemLayout.TypeWord, Kind,
            out error);
        if (container is null)
        {
            return null;
        }

        var walk = new OblivionPspNamedTextTable.Walk(container, Kind);
        if (!walk.TryTypeHeader(true, out var count, out var headerFill, out error))
        {
            return null;
        }

        var family = given ?? ChooseFamily(container, out error);
        if (family is not { } chosen)
        {
            return null;
        }

        if (!walk.TryArray(count, OblivionPspItemLayout.RecordSize(chosen), out error))
        {
            return null;
        }

        var items = new List<OblivionPspItem>(count);
        for (var index = 0; index < count; index++)
        {
            var item = TryItem(walk, chosen, index, out error);
            if (item is null)
            {
                return null;
            }

            items.Add(item);
        }

        walk.CheckRepeatedNames(items.Select(static item => (item.Index, item.BlockOffset, item.Name)).ToList(), false);
        if (!walk.Claims.TryClose(out error))
        {
            return null;
        }

        return new OblivionPspItemResource(chosen, container, items.AsReadOnly(), walk.Findings, headerFill);
    }

    private static OblivionPspItem? TryItem(OblivionPspNamedTextTable.Walk walk, OblivionPspItemFamily family, int index,
        out string? error)
    {
        var offset = OblivionPspItemLayout.ArrayStart + index * OblivionPspItemLayout.RecordSize(family);
        foreach (var field in OblivionPspItemLayout.PointerFields(family))
        {
            walk.Claims.DeclarePointerField(offset + field);
        }

        var name = walk.HashedName(index, offset, OblivionPspItemLayout.NameOffset, "name");
        var itemClass = walk.HashedName(index, offset, OblivionPspItemLayout.ClassOffset, "class");
        var category = walk.HashedName(index, offset, OblivionPspItemLayout.CategoryOffset, "category");
        var icon = walk.HashedName(index, offset, OblivionPspItemLayout.IconOffset, "icon");
        OblivionPspHashedName? element = null;
        if (OblivionPspItemLayout.ElementOffset(family) is { } elementOffset)
        {
            element = walk.HashedName(index, offset, elementOffset, "element");
        }

        if (!walk.TryString(index, name.Name, offset, OblivionPspItemLayout.AssetOffset, "asset", out var asset,
                out error)
            || !walk.TryString(index, name.Name, offset, OblivionPspItemLayout.RuleOffset(family, 1), "rule1",
                out var onEnter, out error)
            || !walk.TryString(index, name.Name, offset, OblivionPspItemLayout.RuleOffset(family, 2), "rule2",
                out var onLeave, out error)
            || !walk.TryString(index, name.Name, offset, OblivionPspItemLayout.RuleOffset(family, 3), "rule3",
                out var onUse, out error))
        {
            return null;
        }

        var span = walk.Block.Span;
        var numbers = offset + OblivionPspItemLayout.NumbersOffset(family);
        var weight = BinaryPrimitives.ReadUInt16LittleEndian(span[numbers..]);
        var price = BinaryPrimitives.ReadUInt16LittleEndian(span[(numbers + 2)..]);
        var damage = BinaryPrimitives.ReadUInt16LittleEndian(span[(numbers + 4)..]);
        var armourRating = BinaryPrimitives.ReadUInt16LittleEndian(span[(numbers + 6)..]);
        var levelNeeded = BinaryPrimitives.ReadUInt16LittleEndian(span[(numbers + 8)..]);
        var fillAt = offset + OblivionPspItemLayout.FillOffset(family);
        var fill = walk.Block.Slice(fillAt, OblivionPspItemLayout.FillLength);
        walk.CheckFill(fillAt, fill.Span);
        var tail = BinaryPrimitives.ReadUInt32LittleEndian(span[(offset + OblivionPspItemLayout.TailOffset(family))..]);
        return new OblivionPspItem(index, offset, name, itemClass, category, asset, icon, element, weight, price, damage,
            armourRating, levelNeeded, fill, onEnter, onLeave, onUse, tail);
    }

    private static string Presence(bool present)
    {
        return present ? "present" : "absent";
    }
}

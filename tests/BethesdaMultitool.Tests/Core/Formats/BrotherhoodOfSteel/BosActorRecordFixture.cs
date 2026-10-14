using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Builds synthetic class-0 (actor) records of a level <c>.DDF</c> in the FILE layout TestOutput/bos-anm-re-20261013
///     section 3.1 and its verification section 4 read off the loaders 0x0012F288 and 0x00130160: the class at +0, the key
///     at +4, the flags at +0x08, the scale and jitter at +0x24 and +0x28, the mesh and texture tags at +0x30 and +0x34,
///     the set count at +0x160, the three weapon hashes at +0x164, the three table counts at +0x1FC, +0x204 and +0x20C,
///     then from +0x218 each set (u32 stance, 68 u32 slot tags, u32 count c, c x 16 bytes) and the tables (8 bytes per
///     entry). Every byte is written here from the reports, never read back from the code under test.
/// </summary>
internal static class BosActorRecordFixture
{
    /// <summary>One animation set: its stance, its non-zero slot tags by slot, and its extra entries' count.</summary>
    /// <param name="Stance">The u32 stance id.</param>
    /// <param name="Slots">Slot index to tag.</param>
    /// <param name="Extras">The count c of 16-byte entries, each filled with 0xEE.</param>
    internal sealed record Set(uint Stance, IReadOnlyDictionary<int, uint> Slots, int Extras = 0);

    /// <summary>The flags every actor record here carries (0x206: the skeleton flag 0x200 among them).</summary>
    public const ulong ActorFlags = 0x206;

    /// <summary>The record's length for <paramref name="sets" /> and <paramref name="tables" />.</summary>
    public static int Length(IReadOnlyList<Set> sets, IReadOnlyList<int> tables)
    {
        return 0x218 + sets.Sum(static set => 0x118 + 16 * set.Extras) + 8 * tables.Sum();
    }

    /// <summary>A class-0 record (see the type summary).</summary>
    /// <param name="key">The record's key (its name hash).</param>
    /// <param name="sets">The animation sets.</param>
    /// <param name="mesh">The mesh tag at +0x30.</param>
    /// <param name="texture">The texture tag at +0x34.</param>
    /// <param name="weapons">Up to three weapon hashes at +0x164.</param>
    /// <param name="tables">The three table counts (default none).</param>
    /// <param name="scale">The f32 scale at +0x24.</param>
    /// <returns>The payload.</returns>
    public static byte[] Build(uint key, IReadOnlyList<Set> sets, uint mesh = 0, uint texture = 0,
        IReadOnlyList<uint>? weapons = null, IReadOnlyList<int>? tables = null, float scale = 0f)
    {
        var counts = tables ?? [0, 0, 0];
        var payload = new byte[Length(sets, counts)];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(4), key);
        BinaryPrimitives.WriteUInt64LittleEndian(payload.AsSpan(0x08), ActorFlags);
        BinaryPrimitives.WriteSingleLittleEndian(payload.AsSpan(0x24), scale);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(0x30), mesh);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(0x34), texture);
        BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(0x160), sets.Count);
        var hashes = weapons ?? [];
        for (var i = 0; i < hashes.Count; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(0x164 + 4 * i), hashes[i]);
        }

        int[] tableOffsets = [0x1FC, 0x204, 0x20C];
        for (var t = 0; t < 3; t++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(tableOffsets[t]), counts[t]);
        }

        var at = 0x218;
        foreach (var set in sets)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(at), set.Stance);
            foreach (var (slot, tag) in set.Slots)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(at + 4 + 4 * slot), tag);
            }

            BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(at + 0x114), set.Extras);
            payload.AsSpan(at + 0x118, 16 * set.Extras).Fill(0xEE);
            at += 0x118 + 16 * set.Extras;
        }

        return payload;
    }

    /// <summary>A class-2 (weapon) record of 412 bytes (the retail weapon size) with its mesh, texture and stance.</summary>
    /// <param name="key">The record's key.</param>
    /// <param name="mesh">The mesh tag at +0x30.</param>
    /// <param name="texture">The texture tag at +0x34.</param>
    /// <param name="stance">The signed stance byte at +0x100.</param>
    /// <returns>The payload.</returns>
    public static byte[] Weapon(uint key, uint mesh, uint texture, sbyte stance)
    {
        var payload = BosLevelFixture.Plain(2, key, 412);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(0x30), mesh);
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(0x34), texture);
        payload[0x100] = unchecked((byte)stance);
        return payload;
    }

    /// <summary>The name hash a <c>weapon=</c> value or a record name keys.</summary>
    public static uint Key(string name)
    {
        return BosNameHash.Compute(name);
    }
}

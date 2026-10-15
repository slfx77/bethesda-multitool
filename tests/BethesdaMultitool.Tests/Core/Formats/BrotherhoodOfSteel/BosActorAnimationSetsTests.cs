using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Synthetic checks of an actor record's animation sets and the rest-animation choice (BoS level plan, slice S9c) on
///     <see cref="BosActorRecordFixture" />: the file-layout walk with extras and trailing tables against the memory-stride
///     rival, slot 0 at <c>+0x21C</c>, the stance map (last set wins, -1 for none), the spawned weapons (every slot, the
///     first the stance weapon), and the idle and slot helpers. Expected offsets are worked out in the comments from the
///     layout, never read back from the code under test.
/// </summary>
public sealed class BosActorAnimationSetsTests
{
    private static readonly uint RifleKey = BosActorRecordFixture.Key("test_rifle");

    private static readonly uint PistolKey = BosActorRecordFixture.Key("test_pistol");

    private static readonly uint ClawKey = BosActorRecordFixture.Key("test_claw");

    /// <summary>
    ///     Three sets (stances 1, 0, 1; set 0 with two 0xEE-filled extras) and tables of 1, 0 and 2 entries: set 0 at
    ///     0x218 (536), set 1 at 536 + 0x118 + 32 = 848, set 2 at 848 + 0x118 = 1128, the tables to 1128 + 0x118 + 24 = 1432,
    ///     the record's length.
    /// </summary>
    private static readonly BosActorRecordFixture.Set[] ThreeSets =
    [
        new(1, new Dictionary<int, uint> { [0] = 0xA0000000, [2] = 0xA0000002, [55] = 0xA0000055 }, 2),
        new(0, new Dictionary<int, uint> { [0] = 0xB0000000 }),
        new(1, new Dictionary<int, uint> { [0] = 0xC0000000 })
    ];

    /// <summary>
    ///     ⚑ The walk ends exactly at 1,432: sets at 536, 848 and 1,128, slot 0 of set 0 read at FILE <c>+0x21C</c>
    ///     (0xA0000000), slot 55 0xA0000055, set 1's slot 0 at 852 (0xB0000000); extras 2, 0, 0; tables 1, 0, 2. ⛔ Rivals:
    ///     the memory stride read off the file (set k at <c>+0x214 + 0x11C k</c>) ends at 0x214 + 3 x 0x11C + 24 = 1,408,
    ///     short of the record, and reads set 1's slot 0 at 0x218 + 0x11C = 820, inside set 0's extras (0xEEEEEEEE); S9b's
    ///     exploratory <c>+0x218</c> reads the stance word (1), not a tag.
    /// </summary>
    [Fact]
    public void TryRead_WalksTheFileLayoutToTheRecordsEnd()
    {
        var record = BosActorRecordFixture.Build(7, ThreeSets, tables: [1, 0, 2]);
        Assert.Equal(1432, record.Length);

        Assert.True(BosActorAnimationSets.TryRead(record, out var sets, out var error), error);
        Assert.Equal(1432, sets.End);
        Assert.Equal([536, 848, 1128], sets.Sets.Select(static set => set.Offset));
        Assert.Equal([1u, 0u, 1u], sets.Sets.Select(static set => set.Stance));
        Assert.Equal([2, 0, 0], sets.Sets.Select(static set => set.ExtraCount));
        Assert.Equal([1, 0, 2], sets.TableCounts);
        Assert.Equal(0xA0000000u, sets.Sets[0].Slots[0]);
        Assert.Equal(0xA0000000u, BinaryPrimitives.ReadUInt32LittleEndian(record.AsSpan(0x21C)));
        Assert.Equal(0xA0000055u, sets.Sets[0].Slots[55]);
        Assert.Equal(0xB0000000u, sets.Sets[1].Slots[0]);
        Assert.All(sets.Sets, static set => Assert.Equal(BosActorAnimationSets.SlotsPerSet, set.Slots.Count));

        var memoryEnd = 0x214 + 3 * BosActorAnimationSets.MemorySetStride + 24;
        Assert.Equal(1408, memoryEnd);
        Assert.NotEqual(record.Length, memoryEnd);
        Assert.Equal(0xEEEEEEEEu, BinaryPrimitives.ReadUInt32LittleEndian(record.AsSpan(0x218 + 0x11C)));
        Assert.Equal(1u, BinaryPrimitives.ReadUInt32LittleEndian(record.AsSpan(0x218)));
    }

    /// <summary>
    ///     ⚑ The stance map (0x00180240): stance 0 -> set 1, stance 1 -> set 2 (the LAST set answering it wins, not set 0),
    ///     every other stance -1; <see cref="BosActorAnimationSets.SetFor" /> reads -1 for an unanswered stance and for one
    ///     outside the eight entries (negative or 8 and up). A stance id of 8 or more is left out of the map and listed.
    /// </summary>
    [Fact]
    public void StanceMap_LastSetWinsAndAnUnansweredStanceIsMinusOne()
    {
        Assert.True(BosActorAnimationSets.TryRead(BosActorRecordFixture.Build(7, ThreeSets, tables: [1, 0, 2]),
            out var sets, out _));
        Assert.Equal([1, 2, -1, -1, -1, -1, -1, -1], sets.StanceMap());
        Assert.Equal((1, 2, -1, -1, -1), (sets.SetFor(0), sets.SetFor(1), sets.SetFor(5), sets.SetFor(-1), sets.SetFor(9)));
        Assert.Empty(sets.FindStancesOutsideMap());

        BosActorRecordFixture.Set[] outside = [new(9, new Dictionary<int, uint> { [0] = 1 })];
        Assert.True(BosActorAnimationSets.TryRead(BosActorRecordFixture.Build(7, outside), out var odd, out _));
        Assert.Equal([0], odd.FindStancesOutsideMap());
        Assert.All(odd.StanceMap(), static set => Assert.Equal(-1, set));
    }

    /// <summary>
    ///     ⛔ Refused: a record 4 bytes longer than the walk (it ends at 1,432 of 1,436), a negative set count, a set that
    ///     runs past the record, negative extras, a negative table count and a record shorter than <c>+0x218</c>.
    /// </summary>
    [Fact]
    public void TryRead_RefusesAWalkThatMissesTheRecordsEnd()
    {
        var record = BosActorRecordFixture.Build(7, ThreeSets, tables: [1, 0, 2]);
        AssertRefused(record.Concat(new byte[4]).ToArray(), "ends at 1432, not at the record's end 1436");
        AssertRefused(WithInt(record, 0x160, -1), "set count -1 at +0x160 is negative");
        AssertRefused(WithInt(record, 0x160, 9), "set 3 of 9 at 1408 runs past the 1432-byte record");
        AssertRefused(WithInt(record, 0x218 + 0x114, -1), "set 0's -1 extra entries do not fit");
        AssertRefused(WithInt(record, 0x204, -3), "table count -3 at +0x204 is negative");
        AssertRefused(new byte[0x217], "ends before the first animation set at +0x218");
    }

    /// <summary>
    ///     ⚑ The first weapon (0x0013BBD8): the i-th <c>weapon=</c> property, else the record's hash at +0x164 + 4i, the
    ///     first whose hash names a record; "weapon=none" names nothing, so slot 1's property answers; with no property the
    ///     record's slot-1 hash answers (slot 0 holds 0, skipped); with nothing resolvable there is none. ⚑ The hash
    ///     sign-extends each byte: the byte 0xE9 hashes as the unit 0xFFE9, unlike the plain name hash; ASCII agrees.
    /// </summary>
    [Fact]
    public void FirstWeapon_TakesTheFirstHashThatNamesARecord()
    {
        var rifle = new BosDataRecord(3, RifleKey, 0, 412, 2, 412);
        BosDataRecord? Lookup(uint hash) => hash == RifleKey ? rifle : null;
        var record = BosActorRecordFixture.Build(7, [], weapons: [0, RifleKey]);

        var fromProperty = BosActorRestAnimation.FirstWeapon(["weapon=none", "idle=1", "weapon=test_rifle"], record, Lookup);
        Assert.Equal(new BosActorWeaponChoice(1, RifleKey, true, rifle), fromProperty);
        var fromRecord = BosActorRestAnimation.FirstWeapon([], record, Lookup);
        Assert.Equal(new BosActorWeaponChoice(1, RifleKey, false, rifle), fromRecord);
        Assert.Null(BosActorRestAnimation.FirstWeapon(["weapon=none"], BosActorRecordFixture.Build(7, []), Lookup));

        Assert.Equal(BosNameHash.Compute("test_rifle"), BosActorRestAnimation.WeaponHash("test_rifle"));
        Assert.Equal(BosNameHash.Compute("\uFFE9"), BosActorRestAnimation.WeaponHash("\u00E9"));
        Assert.NotEqual(BosNameHash.Compute("\u00E9"), BosActorRestAnimation.WeaponHash("\u00E9"));
        Assert.Equal(0u, BosActorRestAnimation.WeaponHash(string.Empty));
    }

    /// <summary>
    ///     ⚑ Every spawned weapon (0x0013BBD8, Xbox 0x00030360; bos-weapons-re-20261014 W1, its verification item 1): slot
    ///     i takes the i-th <c>weapon=</c> property when it is present, else the record's hash at +0x164 + 4i, and spawns
    ///     when that hash is not zero and names a record, in slot order, the first the stance weapon. A record naming the
    ///     rifle, the pistol and the claw spawns all three (slots 0, 1, 2). "weapon=none" in front spawns nothing in slot
    ///     0 while slots 1 and 2 still spawn from the record, so the pistol (slot 1) is the stance weapon. A zero hash in
    ///     slot 1 is skipped and slot 2 still spawns. Properties for slots 0 and 1 replace the record there, slot 2 still
    ///     reads the record; three properties that name nothing (the third empty, hash 0) spawn nothing at all. ⛔ Near
    ///     misses: a present property naming nothing falling back to the record would spawn the rifle in slot 0 and three
    ///     weapons in the last case; stopping at the first slot that spawns nothing would leave none after "weapon=none";
    ///     the first weapon alone would leave one.
    /// </summary>
    [Fact]
    public void SpawnedWeapons_EverySlotWhoseHashNamesARecord_InSlotOrder()
    {
        var records = new Dictionary<uint, BosDataRecord>
        {
            [RifleKey] = new(3, RifleKey, 0, 412, 2, 412),
            [PistolKey] = new(4, PistolKey, 412, 412, 2, 412),
            [ClawKey] = new(5, ClawKey, 824, 412, 2, 412)
        };
        BosDataRecord? Lookup(uint hash) => records.TryGetValue(hash, out var found) ? found : null;
        var record = BosActorRecordFixture.Build(7, [], weapons: [RifleKey, PistolKey, ClawKey]);

        Assert.Equal([(0, RifleKey, false, 3), (1, PistolKey, false, 4), (2, ClawKey, false, 5)],
            Spawned([], record, Lookup));
        Assert.Equal([(1, PistolKey, false, 4), (2, ClawKey, false, 5)], Spawned(["weapon=none"], record, Lookup));
        Assert.Equal(new BosActorWeaponChoice(1, PistolKey, false, records[PistolKey]),
            BosActorRestAnimation.FirstWeapon(["weapon=none"], record, Lookup));

        var gap = BosActorRecordFixture.Build(7, [], weapons: [RifleKey, 0, ClawKey]);
        Assert.Equal([(0, RifleKey, false, 3), (2, ClawKey, false, 5)], Spawned([], gap, Lookup));

        Assert.Equal([(0, ClawKey, true, 5), (1, RifleKey, true, 3), (2, ClawKey, false, 5)],
            Spawned(["weapon=test_claw", "idle=2", "weapon=test_rifle"], record, Lookup));
        Assert.Empty(BosActorRestAnimation.SpawnedWeapons(["weapon=none", "weapon=none", "weapon="], record, Lookup));
        Assert.Empty(BosActorRestAnimation.SpawnedWeapons([], BosActorRecordFixture.Build(7, []), Lookup));
    }

    /// <summary>
    ///     The idle state is C atoi of the first <c>idle=</c> (ordinal key, default 0); states 0, 1, 2 rest on slot 0 and 3
    ///     on slot 55; any other state is not traced (null); the stance is the weapon record's SIGNED byte at +0x100.
    /// </summary>
    [Fact]
    public void IdleAndStance_ReadAsTheCodeReadsThem()
    {
        Assert.Equal(3, BosActorRestAnimation.IdleState(["Idle=1", "idles=2", "idle= 3x", "idle=0"]));
        Assert.Equal(0, BosActorRestAnimation.IdleState([]));
        Assert.Equal((-2, 7, 0, 0, 0), (BosActorRestAnimation.Atoi("-2"), BosActorRestAnimation.Atoi("+7"),
            BosActorRestAnimation.Atoi(string.Empty), BosActorRestAnimation.Atoi("x3"), BosActorRestAnimation.Atoi(null)));
        Assert.Equal<(int?, int?, int?, int?)>((0, 0, 0, 55), (BosActorRestAnimation.StartSlot(0),
            BosActorRestAnimation.StartSlot(1),
            BosActorRestAnimation.StartSlot(2), BosActorRestAnimation.StartSlot(3)));
        Assert.Null(BosActorRestAnimation.StartSlot(4));
        Assert.Null(BosActorRestAnimation.StartSlot(-1));
        Assert.Equal("b", BosActorRestAnimation.Property(["weapon=a", "idle=3", "weapon=b"], "weapon", 1));
        Assert.Null(BosActorRestAnimation.Property(["weapon=a", "weapon=b"], "weapon", 2));

        var weapon = BosActorRecordFixture.Weapon(RifleKey, 1, 2, -5);
        Assert.Equal(-5, BosActorRestAnimation.Stance(weapon));
        Assert.Null(BosActorRestAnimation.Stance(weapon.AsSpan(0, 0x100)));
    }

    /// <summary>Every spawned weapon as (slot, hash, from a property, record index).</summary>
    private static (int Slot, uint Hash, bool FromProperty, int Record)[] Spawned(IReadOnlyList<string> properties,
        byte[] record, Func<uint, BosDataRecord?> lookup)
    {
        return BosActorRestAnimation.SpawnedWeapons(properties, record, lookup)
            .Select(static weapon => (weapon.Slot, weapon.Hash, weapon.FromProperty, weapon.Record.Index)).ToArray();
    }

    private static void AssertRefused(byte[] record, string reason)
    {
        Assert.False(BosActorAnimationSets.TryRead(record, out _, out var error));
        Assert.Contains(reason, error, StringComparison.Ordinal);
    }

    private static byte[] WithInt(byte[] record, int at, int value)
    {
        var copy = record.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(copy.AsSpan(at), value);
        return copy;
    }
}

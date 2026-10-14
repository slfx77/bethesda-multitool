using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>The first weapon an actor spawns, the one that sets its stance.</summary>
/// <param name="Slot">The weapon slot, 0 to 2.</param>
/// <param name="Hash">The weapon's name hash.</param>
/// <param name="FromProperty">True when the hash came from the placement's i-th <c>weapon=</c> property.</param>
/// <param name="Record">The level <c>.DDF</c> record the hash names (first in directory order).</param>
internal sealed record BosActorWeaponChoice(int Slot, uint Hash, bool FromProperty, BosDataRecord Record);

/// <summary>
///     How a placed actor's resting animation is chosen (TestOutput/bos-anm-re-20261013 sections 3.2 and 3.3, the
///     verifier's section 4, binding): the stance from the first weapon it spawns, the set the stance maps to
///     (<see cref="BosActorAnimationSets" />), and the slot its initial AI state plays.
/// </summary>
/// <remarks>
///     <para>
///         Stance [C 0x0013BBD8]: the stance byte starts at 0; for weapon slot i in 0..2 the hash is the i-th
///         <c>weapon=</c> property's value (0x00150F00), each byte sign-extended to a UTF-16 unit and name-hashed
///         (0x0013BE08..0x0013BE70), else the record's u32 at <c>+0x164 + 4i</c>; a zero hash is skipped; the hash is looked
///         up (0x0012FD20) and spawned (0x00150FF0); the FIRST weapon spawned sets the stance to its record's SIGNED byte
///         at <c>+0x100</c> (0x0013BEE4). A spawn needs a record, so the first weapon is the first hash that names one.
///         ⚑ Retail: from the record 2,364 placements, no weapon 204; stances 0 x1,502, 1 x163, 2 x142, 3 x236, 4 x285,
///         5 x199, 6 x18, 7 x23 (PS2).
///     </para>
///     <para>
///         Idle [C]: the AI's initial state is atoi of the first <c>idle=</c> property, default 0 (0x001099C0); the state
///         enters 0x0010B5D8, 0x0010B840 and 0x0010C7E8 (states 0, 1, 2) play slot 0 and 0x0010BFA0 (state 3) slot 0x37 = 55,
///         each through 0x00180628(0.2, 0.2, flags 3). Other states are not read here (no placement uses one). ⚑ Retail:
///         idle 0/1/2/3 on 2,190 / 39 / 316 / 23 PS2 placements, so 2,545 rest on slot 0 and 23 on slot 55.
///     </para>
/// </remarks>
internal static class BosActorRestAnimation
{
    /// <summary>The weapon slots an actor spawns.</summary>
    public const int WeaponSlots = 3;

    /// <summary>Offset of the record's three u32 weapon hashes.</summary>
    public const int WeaponTableOffset = 0x164;

    /// <summary>Offset of the weapon record's signed stance byte.</summary>
    public const int StanceOffset = 0x100;

    /// <summary>The slot states 0, 1 and 2 play.</summary>
    public const int RestSlot = 0;

    /// <summary>The slot state 3 plays (0x37).</summary>
    public const int IdleThreeSlot = 55;

    /// <summary>The AI state that plays <see cref="IdleThreeSlot" />.</summary>
    public const int IdleThreeState = 3;

    /// <summary>The placement property naming a weapon.</summary>
    public const string WeaponProperty = "weapon";

    /// <summary>The placement property naming the AI's initial state.</summary>
    public const string IdleProperty = "idle";

    /// <summary>
    ///     The first weapon that names a record (see the type remarks), or null when none does.
    /// </summary>
    /// <param name="properties">The placement's properties.</param>
    /// <param name="actorRecord">The actor record's payload (its weapon hashes at <c>+0x164</c>).</param>
    /// <param name="lookup">The level <c>.DDF</c> record a hash names (first in directory order), or null.</param>
    /// <returns>The choice, or null.</returns>
    public static BosActorWeaponChoice? FirstWeapon(IReadOnlyList<string> properties, ReadOnlySpan<byte> actorRecord,
        Func<uint, BosDataRecord?> lookup)
    {
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(lookup);
        for (var slot = 0; slot < WeaponSlots; slot++)
        {
            var value = Property(properties, WeaponProperty, slot);
            var at = WeaponTableOffset + 4 * slot;
            uint hash;
            if (value is not null)
            {
                hash = WeaponHash(value);
            }
            else if (actorRecord.Length >= at + 4)
            {
                hash = BinaryPrimitives.ReadUInt32LittleEndian(actorRecord[at..]);
            }
            else
            {
                continue;
            }

            if (hash != 0 && lookup(hash) is { } record)
            {
                return new BosActorWeaponChoice(slot, hash, value is not null, record);
            }
        }

        return null;
    }

    /// <summary>
    ///     A <c>weapon=</c> value's hash as 0x0013BBD8 computes it: each byte (the text's Latin-1 code) sign-extended to a
    ///     UTF-16 unit, then <see cref="BosNameHash" />'s rounds; equal to <see cref="BosNameHash.Compute" /> on ASCII.
    /// </summary>
    /// <param name="value">The property's value.</param>
    /// <returns>The hash (0 for an empty value).</returns>
    public static uint WeaponHash(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var h = 0u;
        foreach (var c in value)
        {
            var unit = unchecked((ushort)(sbyte)(byte)c);
            h = unchecked((h * BosNameHash.Multiplier) ^ (uint)((int)h >> BosNameHash.ShiftBits) ^ unit);
        }

        return h;
    }

    /// <summary>The value of the <paramref name="index" />-th property spelled <c>key=</c> (ordinal), or null.</summary>
    /// <param name="properties">The placement's properties, in stored order.</param>
    /// <param name="key">The key, without the <c>=</c>.</param>
    /// <param name="index">Which occurrence, from 0.</param>
    /// <returns>The text after the <c>=</c>, or null.</returns>
    public static string? Property(IReadOnlyList<string> properties, string key, int index = 0)
    {
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(key);
        var prefix = key + "=";
        foreach (var property in properties)
        {
            if (!property.StartsWith(prefix, StringComparison.Ordinal))
            {
                continue;
            }

            if (index == 0)
            {
                return property[prefix.Length..];
            }

            index--;
        }

        return null;
    }

    /// <summary>The AI's initial state: C atoi of the first <c>idle=</c> value, 0 when there is none.</summary>
    /// <param name="properties">The placement's properties.</param>
    /// <returns>The state.</returns>
    public static int IdleState(IReadOnlyList<string> properties)
    {
        return Atoi(Property(properties, IdleProperty));
    }

    /// <summary>The slot an initial state plays: 0 for states 0, 1 and 2, 55 for state 3, else null (not read).</summary>
    /// <param name="state">The initial state.</param>
    /// <returns>The slot, or null.</returns>
    public static int? StartSlot(int state)
    {
        return state switch
        {
            0 or 1 or 2 => RestSlot,
            IdleThreeState => IdleThreeSlot,
            _ => null
        };
    }

    /// <summary>The weapon record's signed stance byte at <c>+0x100</c>, or null when the record is shorter.</summary>
    /// <param name="weaponRecord">The weapon record's payload.</param>
    /// <returns>The stance, or null.</returns>
    public static int? Stance(ReadOnlySpan<byte> weaponRecord)
    {
        return weaponRecord.Length > StanceOffset ? (int)(sbyte)weaponRecord[StanceOffset] : null;
    }

    /// <summary>C atoi: leading white space, an optional sign, then decimal digits up to the first other character.</summary>
    /// <param name="text">The text, or null.</param>
    /// <returns>The value (0 for null or no digits; wraps like the 32-bit accumulator).</returns>
    public static int Atoi(string? text)
    {
        if (text is null)
        {
            return 0;
        }

        var i = 0;
        while (i < text.Length && text[i] is ' ' or '\t' or '\n' or '\v' or '\f' or '\r')
        {
            i++;
        }

        var negative = false;
        if (i < text.Length && text[i] is '+' or '-')
        {
            negative = text[i] == '-';
            i++;
        }

        var value = 0;
        while (i < text.Length && text[i] is >= '0' and <= '9')
        {
            value = unchecked(value * 10 + (text[i] - '0'));
            i++;
        }

        return negative ? unchecked(-value) : value;
    }
}

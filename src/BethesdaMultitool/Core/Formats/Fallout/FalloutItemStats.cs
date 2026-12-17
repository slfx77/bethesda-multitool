using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.Fallout;

/// <summary>
///     What a Fallout or Fallout 2 item prototype stores behind its material, as both games' item loaders read it
///     (FALLOUTW.EXE 0x48eee4, fallout2.exe 0x4a0aec): size, weight, cost and inventory art at +40 to +52, the sound
///     code as ONE BYTE at +56, then the numbers of the item's kind from +57. Big-endian; both games share the layout.
/// </summary>
/// <param name="Size">The room it takes in a container.</param>
/// <param name="Weight">Its weight.</param>
/// <param name="Cost">Its base price.</param>
/// <param name="InventoryArt">The art of its inventory picture, -1 for none.</param>
/// <param name="SoundCode">The character that stands for it in the names of sound effects.</param>
/// <param name="Details">The numbers of its kind.</param>
internal sealed record FalloutItemStats(
    int Size,
    int Weight,
    int Cost,
    int InventoryArt,
    int SoundCode,
    FalloutItemDetails Details)
{
    private const int SoundOffset = 16;
    private const int DetailsOffset = SoundOffset + 1;

    /// <summary>The statistics of an item prototype, or null for another family.</summary>
    /// <param name="prototype">The prototype; its length already fits its kind (<see cref="FalloutProFile" />).</param>
    /// <returns>The statistics.</returns>
    public static FalloutItemStats? Read(FalloutProFile prototype)
    {
        ArgumentNullException.ThrowIfNull(prototype);
        if (prototype is not { Type: FalloutProType.Item, Subtype: { } kind })
        {
            return null;
        }

        var bytes = prototype.Payload.Span;
        var common = Integers(bytes[..SoundOffset]);
        return new FalloutItemStats(common[0], common[1], common[2], common[3], bytes[SoundOffset],
            ReadDetails(kind, prototype.ExtendedFlags ?? 0, bytes[DetailsOffset..]));
    }

    /// <summary>The big-endian integers a block holds; bytes past the last whole one are left out.</summary>
    internal static int[] Integers(ReadOnlySpan<byte> bytes)
    {
        var values = new int[bytes.Length / sizeof(int)];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = BinaryPrimitives.ReadInt32BigEndian(bytes[(i * sizeof(int))..]);
        }

        return values;
    }

    private static FalloutItemDetails ReadDetails(int kind, uint flags, ReadOnlySpan<byte> bytes)
    {
        var v = Integers(bytes);
        return kind switch
        {
            0 => new FalloutArmorStats(v[0], v[1..8], v[8..15], v[15], v[16], v[17]),
            1 => new FalloutContainerStats(v[0], v[1]),
            2 => new FalloutDrugStats(v[..3],
                [new FalloutDrugStage(0, v[3..6]), new FalloutDrugStage(v[6], v[7..10]),
                    new FalloutDrugStage(v[10], v[11..14])],
                v[14], v[15], v[16]),
            3 => new FalloutWeaponStats
            {
                Animation = v[0],
                MinimumDamage = v[1],
                MaximumDamage = v[2],
                DamageType = v[3],
                Primary = new FalloutAttack((int)(flags & 0xF), v[4], v[8]),
                Secondary = new FalloutAttack((int)((flags >> 4) & 0xF), v[5], v[9]),
                Projectile = v[6],
                MinimumStrength = v[7],
                CriticalFailureTable = v[10],
                Perk = v[11],
                BurstRounds = v[12],
                Caliber = v[13],
                Ammunition = v[14],
                MagazineSize = v[15],
                SoundCode = bytes[^1],
                IsBigGun = (flags & 0x100) != 0,
                IsTwoHanded = (flags & 0x200) != 0
            },
            4 => new FalloutAmmunitionStats(v[0], v[1], v[2], v[3], v[4], v[5]),
            5 => new FalloutChargedItemStats(v[0], v[1], v[2]),
            _ => new FalloutKeyStats(v[0])
        };
    }
}

/// <summary>The numbers of one kind of item.</summary>
internal abstract record FalloutItemDetails;

/// <summary>
///     Armor. The seven resistances stand BEFORE the seven thresholds, each by damage type; wearing the armor adds
///     them to statistics 24 to 30 and 17 to 23 (fallout2.exe 0x4715f8).
/// </summary>
/// <param name="ArmorClass">The armor class it adds.</param>
/// <param name="Resistances">The percent taken off a hit, by damage type.</param>
/// <param name="Thresholds">The damage taken off a hit first, by damage type.</param>
/// <param name="Perk">The perk its wearer has, -1 for none.</param>
/// <param name="MaleArt">The art of a man who wears it.</param>
/// <param name="FemaleArt">The art of a woman who wears it.</param>
internal sealed record FalloutArmorStats(
    int ArmorClass,
    IReadOnlyList<int> Resistances,
    IReadOnlyList<int> Thresholds,
    int Perk,
    int MaleArt,
    int FemaleArt) : FalloutItemDetails;

/// <summary>A container.</summary>
/// <param name="Capacity">The size of what it holds at most.</param>
/// <param name="OpenFlags">Its flags; bit 0 chooses the animation of the one who opens it.</param>
internal sealed record FalloutContainerStats(int Capacity, int OpenFlags) : FalloutItemDetails;

/// <summary>
///     A drug: up to three statistics, changed at once and twice more later (fallout2.exe 0x479b44, 0x479f60).
/// </summary>
/// <param name="Statistics">
///     The statistics it changes, -1 for none. A first one of <see cref="RandomAmount" /> is no statistic: the amounts
///     of places 0 and 1 are then the least and the most of a random change of the SECOND statistic.
/// </param>
/// <param name="Stages">What it does at once and at its two later times.</param>
/// <param name="AddictionChance">The percent chance of an addiction.</param>
/// <param name="AddictionPerk">The addiction, a perk number; -1 for none.</param>
/// <param name="AddictionDelay">The game minutes until the addiction sets in.</param>
internal sealed record FalloutDrugStats(
    IReadOnlyList<int> Statistics,
    IReadOnlyList<FalloutDrugStage> Stages,
    int AddictionChance,
    int AddictionPerk,
    int AddictionDelay) : FalloutItemDetails
{
    /// <summary>The first statistic's value that makes places 0 and 1 one random change.</summary>
    public const int RandomAmount = -2;
}

/// <summary>One change of a drug.</summary>
/// <param name="Minutes">When it happens, in game minutes after the drug is taken.</param>
/// <param name="Amounts">What it adds to each statistic of the drug.</param>
internal sealed record FalloutDrugStage(int Minutes, IReadOnlyList<int> Amounts);

/// <summary>A weapon.</summary>
internal sealed record FalloutWeaponStats : FalloutItemDetails
{
    /// <summary>The code of the animations of the one who holds it.</summary>
    public required int Animation { get; init; }

    /// <summary>The least damage of a hit.</summary>
    public required int MinimumDamage { get; init; }

    /// <summary>The most damage of a hit.</summary>
    public required int MaximumDamage { get; init; }

    /// <summary>The damage type, 0 to 6 (<c>PROTO.MSG</c> 250 to 256).</summary>
    public required int DamageType { get; init; }

    /// <summary>The first attack; its mode is the extended flags' lowest four bits.</summary>
    public required FalloutAttack Primary { get; init; }

    /// <summary>The second attack; its mode is the next four bits, 0 for none.</summary>
    public required FalloutAttack Secondary { get; init; }

    /// <summary>The prototype of what flies, -1 for none.</summary>
    public required int Projectile { get; init; }

    /// <summary>The Strength it needs.</summary>
    public required int MinimumStrength { get; init; }

    /// <summary>Which table of critical failures it uses.</summary>
    public required int CriticalFailureTable { get; init; }

    /// <summary>Its perk, -1 for none.</summary>
    public required int Perk { get; init; }

    /// <summary>The rounds of one burst.</summary>
    public required int BurstRounds { get; init; }

    /// <summary>The caliber (<c>PROTO.MSG</c> 300 and up), 0 for none.</summary>
    public required int Caliber { get; init; }

    /// <summary>The prototype of the ammunition it starts with, -1 for none.</summary>
    public required int Ammunition { get; init; }

    /// <summary>The rounds it holds.</summary>
    public required int MagazineSize { get; init; }

    /// <summary>The character that stands for it in the names of weapon sounds.</summary>
    public required int SoundCode { get; init; }

    /// <summary>Extended flag 0x100: a gun of the Big Guns skill.</summary>
    public required bool IsBigGun { get; init; }

    /// <summary>Extended flag 0x200.</summary>
    public required bool IsTwoHanded { get; init; }

    /// <summary>
    ///     The skill an attack uses, as both games find it (FALLOUTW.EXE 0x46ab30, fallout2.exe 0x478280): punch and
    ///     kick Unarmed (3), swing and thrust Melee Weapons (4), throw Throwing (5); a shot is Energy Weapons (2) for
    ///     laser, plasma or electrical damage, else Big Guns (1) or Small Guns (0) by the flag.
    /// </summary>
    /// <param name="attack">One of its attacks.</param>
    /// <returns>The skill's number, -1 for no attack.</returns>
    public int SkillOf(FalloutAttack attack)
    {
        ArgumentNullException.ThrowIfNull(attack);
        return attack.Mode switch
        {
            1 or 2 => 3,
            3 or 4 => 4,
            5 => 5,
            6 or FalloutAttack.Burst or 8 when DamageType is 1 or 3 or 4 => 2,
            6 or FalloutAttack.Burst or 8 => IsBigGun ? 1 : 0,
            _ => -1
        };
    }
}

/// <summary>One attack of a weapon.</summary>
/// <param name="Mode">
///     How it attacks: 0 not at all, 1 punch, 2 kick, 3 swing, 4 thrust, 5 throw, 6 single shot, 7 burst, 8 a
///     continuous stream.
/// </param>
/// <param name="Range">How far it reaches, in hexes.</param>
/// <param name="ActionPoints">What it costs.</param>
internal sealed record FalloutAttack(int Mode, int Range, int ActionPoints)
{
    /// <summary>The mode that fires several rounds.</summary>
    public const int Burst = 7;
}

/// <summary>
///     A box of ammunition; the damage formula takes all but the rounds from here (fallout2.exe 0x42499c).
/// </summary>
/// <param name="Caliber">The caliber (<c>PROTO.MSG</c> 300 and up).</param>
/// <param name="Rounds">The rounds in a full box.</param>
/// <param name="ArmorClassModifier">What it adds to the target's armor class.</param>
/// <param name="ResistanceModifier">What it adds to the target's damage resistance.</param>
/// <param name="Multiplier">What the damage is multiplied with.</param>
/// <param name="Divisor">What the damage is divided by.</param>
internal sealed record FalloutAmmunitionStats(
    int Caliber,
    int Rounds,
    int ArmorClassModifier,
    int ResistanceModifier,
    int Multiplier,
    int Divisor) : FalloutItemDetails;

/// <summary>A miscellaneous item, which may run on ammunition as the Geiger Counter does.</summary>
/// <param name="Ammunition">The prototype of its ammunition, -1 for none.</param>
/// <param name="Caliber">The ammunition's caliber.</param>
/// <param name="Charges">The charges it holds at most.</param>
internal sealed record FalloutChargedItemStats(int Ammunition, int Caliber, int Charges) : FalloutItemDetails;

/// <summary>A key.</summary>
/// <param name="Code">Its code, -1 on every key both games ship.</param>
internal sealed record FalloutKeyStats(int Code) : FalloutItemDetails;

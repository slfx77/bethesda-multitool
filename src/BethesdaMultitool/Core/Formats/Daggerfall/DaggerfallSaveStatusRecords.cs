using System.Buffers.Binary;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     The 47-byte body of a Condition record (type 0x0B): a disease or poison the character has. FALL.EXE copies a
///     disease's template (0x186A64 + 47 x number) into it and then rolls the days (0x659CA); a poison's number is 128
///     plus its place in the name list at 0x183192 (read at 0x49CF6).
/// </summary>
/// <param name="Id">The number at +0.</param>
/// <param name="MaxDamage">The most one application takes, at +25.</param>
/// <param name="DaysLeft">The applications left, at +27.</param>
internal readonly record struct DaggerfallSaveCondition(byte Id, ushort MaxDamage, ushort DaysLeft)
{
    /// <summary>Bytes in the body.</summary>
    public const int DataLength = 47;

    private const int FirstPoison = 128;
    private const int Chrondiasis = 15;
    private const int WizardFever = 16;

    /// <summary>Wizard Fever's template stores Chrondiasis's number; its most damage, 4 and not 10, tells.</summary>
    private const int WizardFeverMaxDamage = 4;

    /// <summary>The diseases as TEXT.RSC 100 to 116 ("You have contracted ...") name them, by number.</summary>
    private static readonly string[] Diseases =
    [
        "Witches' Pox", "Plague", "Yellow Fever", "Stomach Rot", "Consumption", "Brain Fever", "Swamp Rot",
        "Caliron's Curse", "Cholera", "Leprosy", "Wound Rot", "Red Death", "Blood Rot", "Typhoid Fever", "Dementia",
        "Chrondiasis", "Wizard Fever"
    ];

    private static readonly string[] Poisons =
    [
        "Nux Vomica", "Arsenic", "Moonseed", "Drothweed", "Somnalius", "Pyrrhic Acid", "Magebane", "Thyrwort",
        "Indulcet", "Sursum", "Quaesto Vil", "Aegrotat"
    ];

    public bool IsPoison => Id >= FirstPoison;

    /// <summary>The disease or poison by the game's name, or its number when the game has none for it.</summary>
    public string Name
    {
        get
        {
            var names = IsPoison ? Poisons : Diseases;
            var index = IsPoison ? Id - FirstPoison : Id;
            if (index == Chrondiasis && !IsPoison && MaxDamage == WizardFeverMaxDamage)
            {
                index = WizardFever;
            }

            return index < names.Length
                ? names[index]
                : string.Create(CultureInfo.InvariantCulture, $"condition {Id}");
        }
    }

    /// <summary>The name and, for a disease that ends by itself, the days it has left.</summary>
    public string Describe() => IsPoison || DaysLeft is 0xFF or 0xFE or ushort.MaxValue
        ? Name
        : string.Create(CultureInfo.InvariantCulture, $"{Name} ({DaysLeft} days left)");

    public static DaggerfallSaveCondition Parse(ReadOnlySpan<byte> data)
    {
        if (data.Length < DataLength)
        {
            throw new InvalidDataException($"A Condition record body needs {DataLength} bytes, got {data.Length}.");
        }

        return new DaggerfallSaveCondition(data[0], BinaryPrimitives.ReadUInt16LittleEndian(data[25..]),
            BinaryPrimitives.ReadUInt16LittleEndian(data[27..]));
    }
}

/// <summary>
///     The 13-byte body of a Guild record (type 0x0A): a membership. FALL.EXE fills it on joining (0x6DA18 and 0x70643)
///     with rank 0 at +0, the guild's type at +2, its faction's id at +3 and the game time at +5.
/// </summary>
internal readonly record struct DaggerfallSaveGuild(byte Rank, ushort FactionId)
{
    /// <summary>Bytes in the body.</summary>
    public const int DataLength = 13;

    public static DaggerfallSaveGuild Parse(ReadOnlySpan<byte> data)
    {
        return data.Length < DataLength
            ? throw new InvalidDataException($"A Guild record body needs {DataLength} bytes, got {data.Length}.")
            : new DaggerfallSaveGuild(data[0], BinaryPrimitives.ReadUInt16LittleEndian(data[3..]));
    }
}

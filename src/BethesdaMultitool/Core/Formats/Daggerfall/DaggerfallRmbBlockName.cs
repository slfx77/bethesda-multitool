using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     Names the BLOCKS.BSA <c>*.RMB</c> record an exterior block slot of a MAPS.BSA location uses, by the rule FALL.EXE's
///     <c>rmb_build_name</c> applies (RE-30, 2026-10-08, read from the 1.07 executable at 0x1E614..0x1E7A7 and the 1.0 CD's
///     at 0x1E3D0..0x1E563, emulated on every retail slot in both builds, and confirmed by an independent verifier;
///     <c>docs/formats/daggerfall-fall-exe-rmb-names-20261008.md</c>).
/// </summary>
/// <remarks>
///     <para>
///         Inputs per slot <c>s</c> of a location's exterior data: <c>BlockIndex[s]</c> (exterior +49), <c>BlockNumber[s]</c>
///         (+113), <c>BlockCharacter[s]</c> (+177), and the location's exterior byte +46, the one letter the namer reads
///         from the location (<c>dat_1968BA</c>). The namer patches four characters of a 13-byte template
///         <c>XXXX????.RMB</c> chosen by the block index from a 45-row table (1.07 0x18437F, 1.0 0x17425B; rows 13 and 14
///         are both <c>TEMP</c>, <see cref="Prefixes" />):
///     </para>
///     <list type="bullet">
///         <item>5th: exterior byte +46 when the character's bit 4 (0x10) is set, else <c>A</c> (0x1E633..0x1E65A).</item>
///         <item>6th: <c>"ALMS"[(character &gt;&gt; 5) &amp; 3]</c>, bit 7 dropped by <c>add al,al; shr al,6</c>
///             (0x1E65C..0x1E679; the table at 1.07 0x179E10).</item>
///         <item>7th and 8th, from <c>itoa(number, 10)</c>: for block index 13 or 14 (temples) <c>'A' + (character &amp; 0xF)</c>
///             and the number's first digit; else <c>0</c> and the digit for a number below 10, else the number's first two
///             digits (a number of 100 or more would keep two of its three digits; retail's largest is 56)
///             (0x1E67F..0x1E719).</item>
///     </list>
///     <para>
///         The game then looks the name up by its FIRST 8 CHARACTERS, case-insensitively, first match in directory order
///         (<c>bsa_find(BLOCKS, name, 8)</c>, strnicmp at 0xA0E82; a miss is fatal), which
///         <see cref="DaggerfallRmbBlockDirectory" /> reproduces. Measured: 45,425 of 45,425 retail slots resolve, in all
///         15,251 locations, and the shipped namer emulated on every slot writes the same names in 1.07 and 1.0 (name-list
///         digest <c>cbe2bb81...a070</c>, reproduced by this package's census). The block index is not bounds-checked by
///         the game (retail uses 0 to 44); an index past the table, or a bit-4 letter byte that is not a printable
///         character, names nothing here (<see cref="Refusal" />).
///     </para>
/// </remarks>
internal static class DaggerfallRmbBlockName
{
    /// <summary>The size letters the 6th character takes, indexed by <c>(character &gt;&gt; 5) &amp; 3</c>.</summary>
    public const string SizeLetters = "ALMS";

    /// <summary>The 5th character when the block character's bit 4 is clear.</summary>
    public const char DefaultLetter = 'A';

    /// <summary>The block character bit that selects the location's exterior byte +46 as the 5th character.</summary>
    public const byte LetterBit = 0x10;

    /// <summary>The first of the two temple rows (both <c>TEMP</c>), whose 7th and 8th characters follow the temple rule.</summary>
    public const int FirstTempleIndex = 13;

    /// <summary>The second temple row.</summary>
    public const int SecondTempleIndex = 14;

    /// <summary>The characters the game's lookup compares.</summary>
    public const int SignificantCharacters = 8;

    /// <summary>The extension every name carries.</summary>
    public const string Extension = ".RMB";

    /// <summary>The 45 template prefixes in block-index order (FALL.EXE 1.07 0x18437F, 13 bytes a row).</summary>
    public static IReadOnlyList<string> Prefixes { get; } =
    [
        "TVRN", "GENR", "RESI", "WEAP", "ARMR", "ALCH", "BANK", "BOOK", "CLOT", "FURN", "GEMS", "LIBR", "PAWN", "TEMP",
        "TEMP", "PALA", "FARM", "DUNG", "CAST", "MANR", "SHRI", "RUIN", "SHCK", "GRVE", "FILL", "KRAV", "KDRA", "KOWL",
        "KMOO", "KCAN", "KFLA", "KHOR", "KROS", "KWHE", "KSCA", "KHAW", "MAGE", "THIE", "DARK", "FIGH", "CUST", "WALL",
        "MARK", "SHIP", "WITC"
    ];

    /// <summary>Whether a block index takes the temple rule for its 7th and 8th characters.</summary>
    /// <param name="blockIndex">The block index.</param>
    /// <returns>True for 13 and 14.</returns>
    public static bool IsTemple(byte blockIndex)
    {
        return blockIndex is FirstTempleIndex or SecondTempleIndex;
    }

    /// <summary>The 6th character's index into <see cref="SizeLetters" />: <c>(character &gt;&gt; 5) &amp; 3</c>.</summary>
    /// <param name="blockCharacter">The block character byte.</param>
    /// <returns>0 to 3.</returns>
    public static int SizeIndex(byte blockCharacter)
    {
        return (blockCharacter >> 5) & 3;
    }

    /// <summary>Why a slot names no block, or null when <see cref="Build" /> names one.</summary>
    /// <param name="blockIndex">The slot's block index.</param>
    /// <param name="blockCharacter">The slot's block character.</param>
    /// <param name="letter">The location's exterior byte +46.</param>
    /// <returns>The reason, or null.</returns>
    public static string? Refusal(byte blockIndex, byte blockCharacter, byte letter)
    {
        if (blockIndex >= Prefixes.Count)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"block index {blockIndex} is past FALL.EXE's {Prefixes.Count}-row template table (the game does not bound it; retail uses 0 to 44)");
        }

        return (blockCharacter & LetterBit) != 0 && letter is <= 0x20 or >= 0x7F
            ? string.Create(CultureInfo.InvariantCulture,
                $"the block character 0x{blockCharacter:X2} takes the location's exterior byte +46 as its 5th letter, and that byte (0x{letter:X2}) is not a printable character")
            : null;
    }

    /// <summary>The 12-character name the slot's bytes make (see the type remarks), or null (see <see cref="Refusal" />).</summary>
    /// <param name="blockIndex">The slot's block index (exterior +49).</param>
    /// <param name="blockNumber">The slot's block number (exterior +113).</param>
    /// <param name="blockCharacter">The slot's block character (exterior +177).</param>
    /// <param name="letter">The location's exterior byte +46.</param>
    /// <returns>The name, for example <c>RESIAL07.RMB</c> or <c>TEMPAAH0.RMB</c>, or null.</returns>
    public static string? Build(byte blockIndex, byte blockNumber, byte blockCharacter, byte letter)
    {
        if (Refusal(blockIndex, blockCharacter, letter) is not null)
        {
            return null;
        }

        var fifth = (blockCharacter & LetterBit) != 0 ? (char)letter : DefaultLetter;
        var sixth = SizeLetters[SizeIndex(blockCharacter)];
        var digits = blockNumber.ToString(CultureInfo.InvariantCulture);
        char seventh;
        char eighth;
        if (IsTemple(blockIndex))
        {
            seventh = (char)('A' + (blockCharacter & 0xF));
            eighth = digits[0];
        }
        else if (blockNumber < 10)
        {
            seventh = '0';
            eighth = digits[0];
        }
        else
        {
            seventh = digits[0];
            eighth = digits[1];
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"{Prefixes[blockIndex]}{fifth}{sixth}{seventh}{eighth}{Extension}");
    }
}

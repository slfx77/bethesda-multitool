// Ported from OpenTESArena (MIT License), https://github.com/afritz1/OpenTESArena
//   OpenTESArena/src/Assets/ExeData.cpp ExeDataRaisedPlatforms::init (the 56-word BoxArrays) and
//   data/text/aExeStrings.txt ([RaisedPlatforms] BoxArrays=0x48206, BoxArraysCopy=0x48276). License
//   texts are collected centrally in THIRD_PARTY_LICENSES. How the words are indexed and scaled
//   follows ACD.EXE instead (2026-10-09), where the two differ (see the class remarks).

using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>Which of the game's three world kinds a level is; it selects the platform tables.</summary>
internal enum ArenaMapKind
{
    /// <summary>A .MIF with its own .INF: dungeons, houses, shops, palaces.</summary>
    Interior,

    /// <summary>A city block or whole-city .MIF, textured through a city .INF (TCN.INF and kin).</summary>
    City,

    /// <summary>An .RMD wilderness chunk, textured through a wilderness .INF (TWN.INF and kin).</summary>
    Wilderness
}

/// <summary>
///     The raised-platform height and thickness tables the game keeps in <c>A.EXE</c>: a MAP1
///     platform voxel's high byte is <c>0tttthhh</c>, and those indices pick a base offset and a
///     box size here, in Arena units (128 per voxel).
///     <para>
///         The retail values are pinned as literals and <see cref="TryRead" /> reads them back out
///         of an unpacked executable at the reference's offsets, accepting the read only when the
///         game's own second copy of the array (kept to restore the globals it scales in place)
///         is byte-identical to the first — the content check a bare offset would otherwise lack.
///         Retail (measured 2026-09-08 on the Steam v1.06 A.EXE): words 0..7 heights 0,12,..87 in
///         steps of 12.5; 8..15 0,16,32,48,100,200,300,400; 16..23 0..112 by 16; 24..39 6..100 by 6.25;
///         40..55 0..120 by 8.
///     </para>
///     <para>
///         ⚑ How the game uses them is READ and EMULATED from ACD.EXE (investigator and verifier, 2026-10-09;
///         docs/formats/arena-texture-directions-20261009.md section 3): every level reloads the 56 words, and the
///         wilderness makes each (w x 192) &gt;&gt; 8 (0000:EC22); every <c>*CEILING</c> line's second number n of 32 or more
///         then makes each (w x n) &gt;&gt; 8 in turn, in every world (0000:EFAE; B7b: the handler runs on every line and a
///         later bare <c>*CEILING</c> does not undo it, <see cref="ArenaVoxelCeiling.BoxScales" />), all truncated as the
///         game's <c>mul</c> / <c>shrd</c>. A
///         platform's bottom is word h (interior), 8 + h (city) or 16 + h (wilderness); its thickness word 24 + t in
///         interiors AND cities and 40 + t in the wilderness. ⛔ The reference gave cities words 40 + t, the wilderness a
///         fixed 32 x scale / 256, and scaled only interior thicknesses: city platforms were up to 20 units off, wilderness
///         ones wrong in both height and thickness.
///     </para>
/// </summary>
internal sealed class ArenaRaisedPlatformTable
{
    /// <summary>Offset of the 56-word BoxArrays table in the UNPACKED executable image.</summary>
    public const int BoxArraysOffset = 0x48206;

    /// <summary>Offset of the game's unscaled copy of the same table.</summary>
    public const int BoxArraysCopyOffset = 0x48276;

    /// <summary>Words in the table.</summary>
    public const int WordCount = 56;

    /// <summary>The scale every word takes in the wilderness, applied as (w x 192) &gt;&gt; 8 (ACD.EXE 0000:EC22).</summary>
    public const int WildernessScale = 192;

    /// <summary>The smallest <c>*CEILING</c> second number that scales the words (ACD.EXE 0000:EFAE).</summary>
    public const int MinimumBoxScale = 32;

    private static readonly ushort[] RetailWords =
    [
        0, 12, 25, 37, 50, 62, 75, 87,
        0, 16, 32, 48, 100, 200, 300, 400,
        0, 16, 32, 48, 64, 80, 96, 112,
        6, 13, 19, 25, 31, 38, 44, 50, 56, 63, 69, 75, 81, 88, 94, 100,
        0, 8, 16, 24, 32, 40, 48, 56, 64, 72, 80, 88, 96, 104, 112, 120
    ];

    private readonly ushort[] _words;

    private ArenaRaisedPlatformTable(ushort[] words)
    {
        _words = words;
    }

    /// <summary>The tables as shipped in the retail executable.</summary>
    public static ArenaRaisedPlatformTable Retail { get; } = new(RetailWords);

    /// <summary>The 56 words in file order.</summary>
    public ReadOnlySpan<ushort> Words => _words;

    /// <summary>
    ///     Reads the tables from an unpacked <c>A.EXE</c> image, or returns null when the image is
    ///     too short or its two copies of the table disagree.
    /// </summary>
    public static ArenaRaisedPlatformTable? TryRead(ReadOnlySpan<byte> unpackedExe)
    {
        const int bytes = WordCount * 2;
        if (unpackedExe.Length < BoxArraysCopyOffset + bytes)
        {
            return null;
        }

        var first = unpackedExe.Slice(BoxArraysOffset, bytes);
        var second = unpackedExe.Slice(BoxArraysCopyOffset, bytes);
        if (!first.SequenceEqual(second))
        {
            return null;
        }

        var words = new ushort[WordCount];
        for (var i = 0; i < WordCount; i++)
        {
            words[i] = BinaryPrimitives.ReadUInt16LittleEndian(first[(i * 2)..]);
        }

        return new ArenaRaisedPlatformTable(words);
    }

    /// <summary>
    ///     A platform's bottom (Arena units above the floor) for its 3-bit height index: word h, 8 + h or 16 + h by world, as
    ///     the level loads the words (see the class remarks).
    /// </summary>
    /// <param name="kind">The level's world kind.</param>
    /// <param name="heightIndex">The MAP1 high byte's bits 0..2.</param>
    /// <param name="boxScales">
    ///     The .INF's <c>*CEILING</c> second numbers in file order (<see cref="ArenaVoxelCeiling.BoxScales" />).
    /// </param>
    /// <returns>The bottom.</returns>
    public int Height(ArenaMapKind kind, int heightIndex, IReadOnlyList<int> boxScales)
    {
        var index = heightIndex & 0x7;
        return Loaded(kind switch
        {
            ArenaMapKind.Interior => index,
            ArenaMapKind.City => 8 + index,
            _ => 16 + index
        }, kind, boxScales);
    }

    /// <summary>
    ///     A platform's thickness (Arena units) for its 4-bit thickness index: word 24 + t in an interior or a city, 40 + t in
    ///     the wilderness, as the level loads the words (see the class remarks).
    /// </summary>
    /// <param name="kind">The level's world kind.</param>
    /// <param name="thicknessIndex">The MAP1 high byte's bits 3..6.</param>
    /// <param name="boxScales">
    ///     The .INF's <c>*CEILING</c> second numbers in file order (<see cref="ArenaVoxelCeiling.BoxScales" />).
    /// </param>
    /// <returns>The thickness.</returns>
    public int Thickness(ArenaMapKind kind, int thicknessIndex, IReadOnlyList<int> boxScales)
    {
        var index = thicknessIndex & 0xF;
        return Loaded(kind == ArenaMapKind.Wilderness ? 40 + index : 24 + index, kind, boxScales);
    }

    /// <summary>
    ///     One word as a level loads it: the wilderness scale, then each <c>*CEILING</c> box scale of 32 or more in turn,
    ///     each truncated (two scales are not one multiplication by their product).
    /// </summary>
    private int Loaded(int word, ArenaMapKind kind, IReadOnlyList<int> boxScales)
    {
        ArgumentNullException.ThrowIfNull(boxScales);
        var value = (uint)_words[word];
        if (kind == ArenaMapKind.Wilderness)
        {
            value = Scale(value, WildernessScale);
        }

        foreach (var scale in boxScales)
        {
            if ((ushort)scale >= MinimumBoxScale)
            {
                value = Scale(value, (ushort)scale);
            }
        }

        return (int)value;
    }

    /// <summary>The game's <c>mul bx</c> then <c>shrd ax, dx, 8</c>: the 32-bit product shifted right 8, its low word kept.</summary>
    private static uint Scale(uint word, uint scale)
    {
        return (word * scale >> 8) & 0xFFFF;
    }
}

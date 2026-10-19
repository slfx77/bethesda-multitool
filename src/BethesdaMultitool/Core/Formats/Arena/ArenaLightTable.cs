// Ported from OpenTESArena (MIT License), https://github.com/afritz1/OpenTESArena
//   OpenTESArena/src/Assets/LGTFile.cpp / LGTFile.h. License texts are collected centrally in
//   THIRD_PARTY_LICENSES.

using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>
///     An Arena <c>.LGT</c> light table: 13 palette-remap rows of 256 bytes each, applied by the
///     software renderer to shade a surface by distance or light level. A row maps each palette
///     index to the index that should be drawn in its place, so shading costs one table lookup
///     rather than any arithmetic on colors.
///     <para>
///         The game ships two. In <c>NORMAL.LGT</c> row 0 is the identity (full light, no
///         substitution) and later rows walk indices toward darker entries; every interior loads it
///         at level load (ACD.EXE 0000:0B90, 0D4A), and 2294:0B8A reloads it (2294:0BBA) outdoors
///         once the clock leaves full day and wherever fog lifts. <c>FOG.LGT</c> tints from row 0
///         onward and lightens toward gray, and only the fog code loads it: the weather roll when it
///         sets the fog flag DGROUP:0F81 (0000:1014), and the per-frame fog switch 2294:0B01
///         (2294:0C17, 2294:0C7C; DGROUP:1A78 is "fog.lgt"; called through the hook DGROUP:CD1A that
///         the first exterior installs, 2294:0165), which acts for fog weather outdoors by day and for
///         the two fog interiors whose <c>*CEILING</c> line sets DGROUP:CB5C (ELDEN1.INF, MURK1.INF):
///         2294:0B01..0B06 tests CB5C first, and 2294:0C36..0C45 latches it and loads FOG.LGT. So it
///         is the look of fog, not of dungeons in general
///         (<c>TestOutput/arena-sprite-palettes-re-20261016-verify/VERDICT.txt</c> section 6;
///         docs/formats/arena-light-and-walk-20261010.md section 1.7). That corrects the verdict's
///         "interiors load NORMAL.LGT" (sections 6 and 7.4), which holds at level load only. In
///         both files indices 0-15 are left untouched by every row: those are the reserved
///         interface colors and must never shade.
///     </para>
///     <para>
///         <see cref="Apply" /> and <see cref="Shade" /> cover the 13 stored rows. The rows the game
///         appends to them (the fog silhouette and a translucent creature's fills) are not in the
///         file; <see cref="ArenaLightLevelTexels.BuildDrawTable" /> builds them.
///     </para>
/// </summary>
internal sealed class ArenaLightTable
{
    /// <summary>Rows in a .LGT file.</summary>
    public const int LevelCount = 13;

    /// <summary>Entries per row — one per palette index.</summary>
    public const int EntriesPerLevel = Palette.EntryCount;

    /// <summary>Exact byte length of a .LGT file.</summary>
    public const int FileLength = LevelCount * EntriesPerLevel;

    /// <summary>Palette indices below this are interface colors and are never remapped.</summary>
    public const int ReservedIndexCount = 16;

    private readonly byte[] _table;

    private ArenaLightTable(byte[] table)
    {
        _table = table;
    }

    /// <summary>Parses a .LGT file, which must be exactly <see cref="FileLength" /> bytes.</summary>
    public static ArenaLightTable Parse(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != FileLength)
        {
            throw new InvalidDataException(
                $"An Arena .LGT is exactly {FileLength} bytes ({LevelCount} levels x {EntriesPerLevel}); got {bytes.Length}.");
        }

        return new ArenaLightTable(bytes.ToArray());
    }

    /// <summary>One shading level's 256-entry remap row.</summary>
    public ReadOnlySpan<byte> Level(int level)
    {
        if (level is < 0 or >= LevelCount)
        {
            throw new ArgumentOutOfRangeException(nameof(level), level,
                $"An Arena light table has {LevelCount} levels (0..{LevelCount - 1}).");
        }

        return _table.AsSpan(level * EntriesPerLevel, EntriesPerLevel);
    }

    /// <summary>Whether a level substitutes nothing at all — true for level 0 of NORMAL.LGT.</summary>
    public bool IsIdentity(int level)
    {
        var row = Level(level);
        for (var i = 0; i < row.Length; i++)
        {
            if (row[i] != i)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     Applies a shading level to an indexed image, returning a new bitmap. Draw offsets are
    ///     preserved; the source is untouched.
    /// </summary>
    public IndexedBitmap Apply(IndexedBitmap source, int level)
    {
        ArgumentNullException.ThrowIfNull(source);

        var row = Level(level);
        var shaded = new byte[source.Indices.Length];
        for (var i = 0; i < shaded.Length; i++)
        {
            shaded[i] = row[source.Indices[i]];
        }

        return new IndexedBitmap(source.Width, source.Height, shaded, source.XOffset, source.YOffset);
    }

    /// <summary>
    ///     Bakes a shading level into a palette, so an already-decoded image can be displayed at
    ///     that light level without touching its pixels.
    /// </summary>
    public Palette Shade(Palette palette, int level)
    {
        ArgumentNullException.ThrowIfNull(palette);

        return palette.Remapped(Level(level));
    }
}

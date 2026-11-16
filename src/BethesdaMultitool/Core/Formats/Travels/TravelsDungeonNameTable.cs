using System.Collections.Immutable;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels;

/// <summary>
///     <c>dungnamesin.dat</c> — Stormhold's dungeon names. Original RE from the bytes
///     (2026-09-05).
///     <para>
///         <b>Headerless and countless:</b> exactly <see cref="TravelsGeometryTable.RowCount" />
///         pairs of strings — two display lines per dungeon, in dungeon-id order — with no count
///         word and no terminator. The engine hard-codes the 37, matching
///         <c>geomin.dat</c>'s 37 rows.
///     </para>
///     <para>
///         Retail: 563 bytes, 37 pairs, tiling exactly. <b>Stormhold-only</b> — Dawnstar's
///         <c>datfiles.lmp</c> ships <c>helptext.dat</c> in this slot; its dungeon names are the one
///         37-entry string list a class initializer stores (<c>i.class</c> on retail), which
///         <see cref="FromClassLiteral" /> carries in this same table, one string per dungeon.
///     </para>
/// </summary>
internal sealed record TravelsDungeonNameTable(ImmutableArray<TravelsDungeonName> Names)
{
    /// <summary>Name pairs in the file, one per dungeon.</summary>
    public const int PairCount = TravelsGeometryTable.RowCount;

    /// <summary>
    ///     The class file whose string list gave the names (<c>i.class</c> on retail Dawnstar), as the install lists it;
    ///     null when they come from <c>dungnamesin.dat</c>.
    /// </summary>
    public string? ClassPath { get; init; }

    /// <summary>
    ///     Parses <c>dungnamesin.dat</c>, throwing <see cref="InvalidDataException" /> — naming the
    ///     file and the offending byte position — when the 74 strings do not tile the payload.
    /// </summary>
    public static TravelsDungeonNameTable Parse(ReadOnlySpan<byte> bytes, string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        var reader = new TravelsDataReader(bytes, name);
        var names = ImmutableArray.CreateBuilder<TravelsDungeonName>(PairCount);
        for (var i = 0; i < PairCount; i++)
        {
            var first = reader.ReadUtf();
            var second = reader.ReadUtf();
            names.Add(new TravelsDungeonName(i + 1, first, second));
        }

        reader.ExpectEnd();

        return new TravelsDungeonNameTable(names.MoveToImmutable());
    }

    /// <summary>
    ///     The names of a class file's string list as a table: entry k becomes dungeon k + 1, its first line the entry as
    ///     stored and its second line empty (the game shows one string and wraps it on the handset at run time).
    /// </summary>
    /// <param name="names">Exactly <see cref="PairCount" /> names, in index order.</param>
    /// <param name="classPath">The class file that holds them.</param>
    /// <returns>The table, its <see cref="ClassPath" /> set.</returns>
    /// <exception cref="ArgumentException">The list does not hold <see cref="PairCount" /> names.</exception>
    public static TravelsDungeonNameTable FromClassLiteral(ImmutableArray<string> names, string classPath)
    {
        ArgumentNullException.ThrowIfNull(classPath);
        if (names.IsDefault || names.Length != PairCount)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"A class literal names exactly {PairCount} dungeons."),
                nameof(names));
        }

        var rows = ImmutableArray.CreateBuilder<TravelsDungeonName>(PairCount);
        for (var i = 0; i < PairCount; i++)
        {
            rows.Add(new TravelsDungeonName(i + 1, names[i], string.Empty));
        }

        return new TravelsDungeonNameTable(rows.MoveToImmutable()) { ClassPath = classPath };
    }
}

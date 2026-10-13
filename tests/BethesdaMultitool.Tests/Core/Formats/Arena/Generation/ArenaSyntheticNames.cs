using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Arena.Generation;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>
///     Synthetic inputs for the building-name rules: a NAMECHNK.DAT whose strings are made up but whose list COUNTS are the
///     retail file's, and made-up name pools.
///     <para>
///         The counts carry the rules over unchanged: a pick is <c>list[r % COUNT]</c>, so with the retail counts every
///         seed draws the same index from every list as it does on the retail file. String j of list L is
///         <c>[L:j]</c>, so a synthetic name spells out the lists and indices the generator picked. The expected names in
///         the tests come from the package's independent Python reference (TestOutput/arena-building-names-20261012,
///         scratch), which reproduces every RE vector on the retail file (63 of 63 generator vectors, 2,929 of 2,929
///         stores, 4,096 of 4,096 wilderness cells of each kind) and then gives the synthetic name for the same seed.
///     </para>
/// </summary>
internal static class ArenaSyntheticNames
{
    /// <summary>The string count of each of the 58 lists of the retail NAMECHNK.DAT (structure, not content).</summary>
    public static IReadOnlyList<int> ListCounts { get; } =
    [
        13, 13, 13, 13, 13, 13, 51, 5, 15, 22, 7, 13, 13, 13, 7, 13, 13, 12, 12, 12, 12, 12, 12, 12, 12, 12, 10, 12, 12,
        12, 12, 11, 10, 12, 12, 15, 16, 15, 15, 15, 15, 13, 13, 13, 12, 13, 13, 25, 16, 26, 12, 12, 12, 12, 3, 14, 14, 14
    ];

    /// <summary>The race list counts the executable holds (the only ones the table reader accepts).</summary>
    public static IReadOnlyList<byte> RaceListCounts { get; } = [6, 5, 6, 6, 6, 6, 6, 6];

    /// <summary>The race-2 suffix the synthetic generator appends (the retail word, so the RE vectors carry over).</summary>
    public const string NordSuffix = "sen";

    /// <summary>The equipment prefixes that carry <c>%ef</c> in the retail pool.</summary>
    private static readonly int[] FirstNamePrefixes = [0, 8, 15, 18, 19];

    /// <summary>
    ///     Made-up pools: tavern prefixes T0..T22, coastal suffixes C0..C22, inland suffixes I0..I22, temple prefixes
    ///     "P0 ".."P2 " (ending in a space as the retail ones do), temple suffixes Qa.b (5, 9 and 10), equipment prefixes
    ///     Ek with the tokens where the retail pool carries them (<c>%ef's</c> at 0, 8, 15, 18 and 19, <c>%n's</c> at 1,
    ///     <c>The %ct</c> at 2), equipment suffixes S0..S9.
    /// </summary>
    public static ArenaBuildingNamePools Pools { get; } = CreatePools();

    /// <summary>String <paramref name="index" /> of list <paramref name="list" />.</summary>
    public static string Text(int list, int index)
    {
        return string.Create(CultureInfo.InvariantCulture, $"[{list}:{index}]");
    }

    /// <summary>
    ///     The synthetic NAMECHNK.DAT: lists of the given counts (the retail ones by default), each a u16 size, a u8 count
    ///     and the strings.
    /// </summary>
    public static byte[] CreateChunkFile(IReadOnlyList<int>? counts = null)
    {
        counts ??= ListCounts;
        using var stream = new MemoryStream();
        Span<byte> size = stackalloc byte[2];
        for (var list = 0; list < counts.Count; list++)
        {
            using var body = new MemoryStream();
            for (var index = 0; index < counts[list]; index++)
            {
                body.Write(Encoding.ASCII.GetBytes(Text(list, index)));
                body.WriteByte(0);
            }

            BinaryPrimitives.WriteUInt16LittleEndian(size, (ushort)(body.Length + 3));
            stream.Write(size);
            stream.WriteByte((byte)counts[list]);
            body.Position = 0;
            body.CopyTo(stream);
        }

        return stream.ToArray();
    }

    /// <summary>The synthetic file, parsed.</summary>
    public static ArenaNameChunks Chunks()
    {
        return ArenaNameChunks.Parse(CreateChunkFile(), "NAMECHNK.DAT");
    }

    /// <summary>A generator over the synthetic file with the retail race list counts and suffix.</summary>
    public static ArenaNameGenerator Generator(string suffix = NordSuffix)
    {
        return new ArenaNameGenerator(Chunks(), new ArenaNameGeneratorTables("namechnk.dat", RaceListCounts, suffix));
    }

    private static ArenaBuildingNamePools CreatePools()
    {
        var equipment = Run("E", ArenaGenerationTables.EquipmentPrefixCount);
        foreach (var k in FirstNamePrefixes)
        {
            equipment[k] = "%ef's " + equipment[k];
        }

        equipment[1] = "%n's E1";
        equipment[2] = "The %ct E2";
        var templeSuffixes = new List<IReadOnlyList<string>>();
        for (var a = 0; a < ArenaGenerationTables.TempleSuffixCounts.Count; a++)
        {
            templeSuffixes.Add(Run(Indexed("Q", a) + ".", ArenaGenerationTables.TempleSuffixCounts[a]));
        }

        return new ArenaBuildingNamePools(
            Run("T", ArenaGenerationTables.TavernPoolSize), Run("C", ArenaGenerationTables.TavernPoolSize),
            Run("I", ArenaGenerationTables.TavernPoolSize), ["P0 ", "P1 ", "P2 "], templeSuffixes, equipment,
            Run("S", ArenaGenerationTables.EquipmentSuffixCount));
    }

    private static string[] Run(string letter, int count)
    {
        return [.. Enumerable.Range(0, count).Select(k => Indexed(letter, k))];
    }

    private static string Indexed(string letter, int k)
    {
        return letter + k.ToString(CultureInfo.InvariantCulture);
    }
}

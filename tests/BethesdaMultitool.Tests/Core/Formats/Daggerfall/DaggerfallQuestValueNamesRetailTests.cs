using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks of the quest value names against the retail files: the tables
///     <see cref="DaggerfallQuestValueTables" /> restates are in FALL.EXE 1.07 and the 1.0 CD's, found by content, and
///     the value census of the Steam install and the 1.0 CD is the read's (TestOutput/matrix-plan-20261116/
///     DF-QUEST-VALUES, READ.md sections 2 to 6 and VERIFY.md's census; the per-kind and per-value figures re-measured
///     by the package's read-only script, DF-QUEST-VALUE-NAMES/tools/measure_value_names.py, whose output is
///     measure/value_names.out.txt).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallQuestValueNamesRetailTests
{
    private const string FallExe107Sha256 = "0c89487dc2e08f5a811c548d509d873fc7c868c6ab5b191cdca087ccff4c1bea";
    private const string FallExeCd10Sha256 = "ee37d9e5ab6fdf052b6968c52e03e4149bbfe51a199613fb5e837f48cb062b53";
    private const int TemplateStride = 0x30;

    /// <summary>The CFG spellings the game never prints, each a near miss of a name FALL.EXE holds.</summary>
    private static readonly string[] CfgSpellings =
        ["Sorcerer", "Sabertooth Tiger", "Giant Scorpian", "Iron Atronach", "Vampire Ancient"];

    private static string RequireSteam()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Daggerfall (ARENA2)"));
        return root;
    }

    private static string RequireCd()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.DaggerfallCdArena2();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("the Daggerfall 1.0 CD (ARENA2)"));
        return root;
    }

    /// <summary>
    ///     Both builds hold the restated tables. Object 3 (based at 0x170000; the 1.0 CD 0x160000) is laid out from
    ///     file offset 0x1A9600 (0x1A3000), so the templates at 0x17D22A (0x16D0FE) sit at file offset 0x1B682A
    ///     (0x1B00FE): one run of 288 records of 0x30 bytes, each name with its NUL. The 26 group lists, each ended by
    ///     0xFFFF, are stored back to back once; the 13 talk building types once; the ten knightly-order ids at least
    ///     once. Every creature, class and talk name is a NUL-bounded string, and none of the CFG spellings the game
    ///     never prints is.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FallExe_HoldsTheRestatedTables(bool cd)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = cd ? RealAssetPaths.Classics.DaggerfallCdFallExe() : RealAssetPaths.Classics.DaggerfallFallExe();
        Assert.SkipWhen(path is null,
            RealAssetPaths.SkipMessage(cd ? "Daggerfall 1.0 CD FALL.EXE" : "Daggerfall 1.07 FALL.EXE"));
        var exe = File.ReadAllBytes(path);
        Assert.Equal(cd ? FallExeCd10Sha256 : FallExe107Sha256, Convert.ToHexStringLower(SHA256.HashData(exe)));

        var templates = DaggerfallQuestValueTables.ItemTemplateNames;
        var runs = Occurrences(exe, Bounded(templates[0])[1..])
            .Where(at => templates.Select((name, i) => (Name: name, At: at + i * TemplateStride))
                .All(record => Matches(exe, record.At, record.Name)))
            .ToList();
        Assert.Equal([cd ? 0x1B00FE : 0x1B682A], runs);

        var lists = DaggerfallQuestValueTables.ItemGroups.OfType<IReadOnlyList<int>>()
            .SelectMany(list => list.Append(0xFFFF))
            .SelectMany(index =>
            {
                var word = new byte[2];
                BinaryPrimitives.WriteUInt16LittleEndian(word, (ushort)index);
                return word;
            })
            .ToArray();
        Assert.Equal(644, lists.Length);
        Assert.Single(Occurrences(exe, lists));

        var talk = DaggerfallQuestValueTables.BuildingTalkNames.Keys.Order().Select(type => (byte)type).ToArray();
        Assert.Single(Occurrences(exe, talk));
        var orders = DaggerfallQuestValueTables.KnightlyOrders.SelectMany(id =>
        {
            var word = new byte[2];
            BinaryPrimitives.WriteInt16LittleEndian(word, (short)id);
            return word;
        }).ToArray();
        Assert.NotEmpty(Occurrences(exe, orders));

        var names = DaggerfallQuestValueTables.CreatureNames
            .Concat(DaggerfallQuestValueTables.ClassNames.OfType<string>())
            .Concat(DaggerfallQuestValueTables.BuildingTalkNames.Values);
        Assert.All(names, name => Assert.NotEmpty(Occurrences(exe, Bounded(name))));
        Assert.All(CfgSpellings, near => Assert.Empty(Occurrences(exe, Bounded(near))));
    }

    /// <summary>
    ///     Steam: every foe and every non-gold item value is named (READ: 393 foes in 54 values, 481 items in 99
    ///     values, none unexplained), every people group (67 in 11 values), faction type (53 in 6) and kind -7..-3
    ///     record too, with the read's per-value counts; and the verifier's item examples (VERIFY section 2) name what
    ///     it read.
    /// </summary>
    [Fact]
    public void Steam_EveryValueIsNamed_AndTheValueCensusIsTheReads()
    {
        var arena2 = RequireSteam();
        var programs = Programs(arena2, DaggerfallQbnBuild.Release107);
        var index = DaggerfallQuestReferenceIndex.ForDataRoot(ArchiveReader.Opener, arena2);
        Assert.Empty(index.Notes);

        Assert.Equal(new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["building place"] = "101 references: 101 named, 0 missing, 0 unavailable; 12 values",
            ["faction type"] = "53 references: 53 named, 0 missing, 0 unavailable; 6 values",
            ["foe"] = "393 references: 393 named, 0 missing, 0 unavailable; 54 values",
            ["item"] = "343 references: 343 named, 0 missing, 0 unavailable; 81 values",
            ["items"] = "481 items in 99 values, 138 gold",
            ["kind -3"] = "39 references: 39 named, 0 missing, 0 unavailable; 3 values",
            ["kind -4"] = "8 references: 8 named, 0 missing, 0 unavailable; 3 values",
            ["kind -5"] = "9 references: 9 named, 0 missing, 0 unavailable; 2 values",
            ["kind -6"] = "8 references: 8 named, 0 missing, 0 unavailable; 1 values",
            ["kind -7"] = "11 references: 11 named, 0 missing, 0 unavailable; 4 values",
            ["people group"] = "67 references: 67 named, 0 missing, 0 unavailable; 11 values"
        }, Census(programs, index));

        var references = Resolve(programs, index);
        Assert.Equal(
            "0 x5, 1 x2, 2 x2, 3 x4, 4 x4, 5 x3, 6 x6, 7 x3, 9 x10, 12 x5, 13 x6, 14 x8, 15 x3, 16 x7, 17 x8, 18 x6, " +
            "19 x7, 20 x5, 21 x9, 22 x5, 23 x6, 24 x6, 25 x9, 26 x7, 27 x16, 28 x9, 29 x15, 30 x9, 31 x1, 32 x4, " +
            "33 x1, 35 x3, 36 x6, 37 x3, 38 x3, 40 x1, 128 x12, 129 x26, 130 x18, 131 x5, 132 x2, 133 x13, 134 x2, " +
            "135 x5, 136 x10, 137 x1, 138 x12, 139 x12, 140 x6, 141 x3, 142 x6, 143 x7, 144 x14, 145 x32",
            Values(references, DaggerfallQuestReferenceKind.Foe, DaggerfallQbnSection.Foe));
        Assert.Equal("0 x14, 3 x2, 10 x8, 11 x1, 12 x1, 14 x5, 15 x12, 16 x8, 17 x3, 18 x12, 20 x1",
            Values(references.Where(r => r.Reference.Value >= 0).ToList(), DaggerfallQuestReferenceKind.Building,
                DaggerfallQbnSection.Npc));
        Assert.Equal("0 x10, 6 x18, 7 x7, 8 x2, 9 x9, 10 x7",
            Values(references, DaggerfallQuestReferenceKind.FactionType, DaggerfallQbnSection.Npc));
        Assert.All(references.Where(r => r.Reference is { Kind: DaggerfallQuestReferenceKind.Foe, Value: 131 }),
            r => Assert.Equal("Sorceror (stats from CLASS03.CFG)", r.Reference.Text));

        string ItemSummary(string quest, int item)
        {
            return Assert.Single(references, r => r.Quest == quest &&
                                                  r.Reference.Kind == DaggerfallQuestReferenceKind.Item &&
                                                  r.Reference.RecordIndex == item).Reference.Summary;
        }

        Assert.Equal("I0 item group 9, subgroup 5 = Parchment", ItemSummary("$CUREVAM", 0));
        Assert.Equal("I0 item group 5, subgroup 1 = The Mehrunes Razor", ItemSummary("Y0C00Y00", 0));
        Assert.Equal("I0 item group 5, subgroup 21 = Skeleton's Key", ItemSummary("40C00Y00", 0));
        Assert.Equal("I0 item group 5, subgroup 5 = Oghma Infinium", ItemSummary("W0C00Y00", 0));
        Assert.Equal("I1 item group 14, subgroup 3 = Diamond", ItemSummary("K0C30Y03", 1));
        Assert.Equal("I1 item group 13, subgroup 3 = Painting", ItemSummary("S0000017", 1));
    }

    /// <summary>
    ///     The 1.0 CD (READ: 397 foes, 498 items, 67 people groups in 11 values, 55 faction types), its own FACTION.TXT
    ///     and MAGIC.DEF read from its ARENA2.
    /// </summary>
    [Fact]
    public void Cd_EveryValueIsNamed_AndTheValueCensusIsTheReads()
    {
        var arena2 = RequireCd();
        var programs = Programs(arena2, DaggerfallQbnBuild.Release10);
        var index = DaggerfallQuestReferenceIndex.ForDataRoot(ArchiveReader.Opener, arena2);
        Assert.Empty(index.Notes);

        Assert.Equal(new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["building place"] = "109 references: 109 named, 0 missing, 0 unavailable; 13 values",
            ["faction type"] = "55 references: 55 named, 0 missing, 0 unavailable; 6 values",
            ["foe"] = "397 references: 397 named, 0 missing, 0 unavailable; 54 values",
            ["item"] = "361 references: 361 named, 0 missing, 0 unavailable; 85 values",
            ["items"] = "498 items in 103 values, 137 gold",
            ["kind -3"] = "37 references: 37 named, 0 missing, 0 unavailable; 3 values",
            ["kind -4"] = "8 references: 8 named, 0 missing, 0 unavailable; 3 values",
            ["kind -5"] = "9 references: 9 named, 0 missing, 0 unavailable; 2 values",
            ["kind -6"] = "10 references: 10 named, 0 missing, 0 unavailable; 1 values",
            ["kind -7"] = "11 references: 11 named, 0 missing, 0 unavailable; 4 values",
            ["people group"] = "67 references: 67 named, 0 missing, 0 unavailable; 11 values"
        }, Census(programs, index));
    }

    /// <summary>Every quest of the data root that has a decoded program, with its name.</summary>
    private static List<(string Quest, DaggerfallQbnFile Program)> Programs(string arena2, DaggerfallQbnBuild build)
    {
        var opcodes = DaggerfallQbnOpcodes.ForDataRoot(arena2, build);
        Assert.Empty(opcodes.Diagnostics);
        return
        [
            .. DaggerfallQuestFile.EnumerateNames(arena2)
                .Select(name => DaggerfallQuestFile.Load(arena2, name, opcodes))
                .Where(quest => quest.Program is not null)
                .Select(quest => (Quest: quest.Name, Program: quest.Program!))
        ];
    }

    private static List<(string Quest, DaggerfallQuestReference Reference)> Resolve(
        IEnumerable<(string Quest, DaggerfallQbnFile Program)> programs, DaggerfallQuestReferenceIndex index)
    {
        return
        [
            .. programs.SelectMany(pair =>
                index.Resolve(pair.Program).Select(reference => (Quest: pair.Quest, Reference: reference)))
        ];
    }

    /// <summary>
    ///     Per bucket: how many references, their statuses and their distinct values (an item's group and subgroup); a
    ///     building split by where it sits (a place, kind -6, a people group), a person by its kind; and the items,
    ///     gold included, by their distinct (gold, group, subgroup).
    /// </summary>
    private static SortedDictionary<string, string> Census(
        IReadOnlyList<(string Quest, DaggerfallQbnFile Program)> programs, DaggerfallQuestReferenceIndex index)
    {
        var buckets = new Dictionary<string, List<DaggerfallQuestReference>>(StringComparer.Ordinal);
        foreach (var (_, program) in programs)
        {
            foreach (var reference in index.Resolve(program))
            {
                var bucket = reference.Kind switch
                {
                    DaggerfallQuestReferenceKind.Foe => "foe",
                    DaggerfallQuestReferenceKind.Item => "item",
                    DaggerfallQuestReferenceKind.FactionType => "faction type",
                    DaggerfallQuestReferenceKind.Building when reference.Section == DaggerfallQbnSection.Place =>
                        "building place",
                    DaggerfallQuestReferenceKind.Building when reference.Value < 0 => "kind -6",
                    DaggerfallQuestReferenceKind.Building => "people group",
                    DaggerfallQuestReferenceKind.Person => string.Create(CultureInfo.InvariantCulture,
                        $"kind {program.Npcs[reference.RecordIndex].Kind}"),
                    _ => null
                };
                if (bucket is null)
                {
                    continue;
                }

                if (!buckets.TryGetValue(bucket, out var list))
                {
                    list = [];
                    buckets[bucket] = list;
                }

                list.Add(reference);
            }
        }

        var culture = CultureInfo.InvariantCulture;
        var census = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (bucket, list) in buckets)
        {
            var named = Count(list, DaggerfallQuestReferenceStatus.Named);
            var missing = Count(list, DaggerfallQuestReferenceStatus.Missing);
            var unavailable = Count(list, DaggerfallQuestReferenceStatus.Unavailable);
            var values = list.Select(reference => (reference.Value, reference.Subgroup)).Distinct().Count();
            census[bucket] = string.Create(culture,
                $"{list.Count} references: {named} named, {missing} missing, {unavailable} unavailable; " +
                $"{values} values");
        }

        var items = programs.SelectMany(pair => pair.Program.Items).ToList();
        var itemValues = items.Select(item => (item.IsGold, item.Word3, item.Word5)).Distinct().Count();
        census["items"] = string.Create(culture,
            $"{items.Count} items in {itemValues} values, {items.Count(item => item.IsGold)} gold");
        TestContext.Current.TestOutputHelper?.WriteLine("measured value census: " +
                                                        string.Join("; ", census.Select(p => p.Key + " " + p.Value)));
        return census;
    }

    private static int Count(List<DaggerfallQuestReference> references, DaggerfallQuestReferenceStatus status)
    {
        return references.Count(reference => reference.Status == status);
    }

    /// <summary>A kind's values in a section, ascending, each with its count: "0 x5, 1 x2".</summary>
    private static string Values(IReadOnlyList<(string Quest, DaggerfallQuestReference Reference)> references,
        DaggerfallQuestReferenceKind kind, DaggerfallQbnSection section)
    {
        return string.Join(", ", references
            .Where(r => r.Reference.Kind == kind && r.Reference.Section == section)
            .GroupBy(r => r.Reference.Value).OrderBy(group => group.Key)
            .Select(group => string.Create(CultureInfo.InvariantCulture, $"{group.Key} x{group.Count()}")));
    }

    /// <summary>A name with the NUL before and after it, as FALL.EXE's packed strings store it.</summary>
    private static byte[] Bounded(string name)
    {
        return [0, .. Encoding.Latin1.GetBytes(name), 0];
    }

    /// <summary>Whether a template record at <paramref name="at" /> starts with the name and its NUL.</summary>
    private static bool Matches(byte[] exe, int at, string name)
    {
        var expected = Bounded(name)[1..];
        return at >= 0 && at + expected.Length <= exe.Length && exe.AsSpan(at, expected.Length).SequenceEqual(expected);
    }

    /// <summary>Every offset at which <paramref name="needle" /> occurs in <paramref name="data" />.</summary>
    private static List<int> Occurrences(byte[] data, byte[] needle)
    {
        var found = new List<int>();
        var from = 0;
        while (from <= data.Length - needle.Length)
        {
            var at = data.AsSpan(from).IndexOf(needle);
            if (at < 0)
            {
                break;
            }

            found.Add(from + at);
            from += at + 1;
        }

        return found;
    }
}

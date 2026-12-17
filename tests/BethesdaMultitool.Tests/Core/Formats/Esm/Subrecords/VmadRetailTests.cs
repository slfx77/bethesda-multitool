using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Formats.Esm.Subrecords.Vmad;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Subrecords;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) census of every VMAD in the retail masters through <see cref="VmadReader" />.
///     Every pinned number is the design's independent reading (VMAD-PAPYRUS design/scripts/out/census-skyrim.txt,
///     census-skyrimse.txt, census-fallout4.txt, census-fallout76.txt, census-starfield.txt, fragments-*.txt,
///     fo76-perk-tail.txt, x360-keyed.txt), never this reader's own output.
///     <para>
///         The control that discriminates is the FormID test, not the byte fit: both object layouts are 8 bytes, so a
///         reader that ignores the stored object format still reads every VMAD to its last byte. Only the object
///         FormIDs that are records of the master tell the layouts apart, so each master pins both: unresolved under
///         the stored format (a few references into other files) and under format 1 forced on every payload (tens of
///         thousands). The PC masters are streamed one record at a time (<see cref="PluginRecordStream" />), so
///         SeventySix.esm and Starfield.esm stay within the memory cap.
///     </para>
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class VmadRetailTests
{
    /// <summary>VMAD records per type, census-skyrim.txt (the Special Edition master holds the same counts).</summary>
    private static readonly Dictionary<string, int> SkyrimTypes = new(StringComparer.Ordinal)
    {
        ["INFO"] = 5540,
        ["REFR"] = 5351,
        ["ACTI"] = 1382,
        ["QUST"] = 974,
        ["ACHR"] = 822,
        ["NPC_"] = 805,
        ["SCEN"] = 577,
        ["PACK"] = 324,
        ["MGEF"] = 242,
        ["FURN"] = 34,
        ["BOOK"] = 28,
        ["MISC"] = 11,
        ["ARMO"] = 8,
        ["WEAP"] = 8,
        ["CONT"] = 6,
        ["DOOR"] = 5,
        ["PERK"] = 5,
        ["KEYM"] = 4,
        ["FLOR"] = 3,
        ["PHZD"] = 3,
        ["INGR"] = 1
    };

    private static readonly Dictionary<string, int> Fallout4Types = new(StringComparer.Ordinal)
    {
        ["REFR"] = 5131,
        ["INFO"] = 4544,
        ["QUST"] = 920,
        ["ACTI"] = 636,
        ["ACHR"] = 516,
        ["SCEN"] = 485,
        ["NPC_"] = 382,
        ["TERM"] = 207,
        ["BOOK"] = 167,
        ["FURN"] = 157,
        ["MGEF"] = 156,
        ["PACK"] = 132,
        ["MISC"] = 83,
        ["CONT"] = 48,
        ["MSTT"] = 36,
        ["PERK"] = 34,
        ["FLOR"] = 18,
        ["DOOR"] = 17,
        ["ARMO"] = 11,
        ["NOTE"] = 5,
        ["TACT"] = 3,
        ["LIGH"] = 3,
        ["PGRE"] = 3,
        ["STAT"] = 1,
        ["WEAP"] = 1,
        ["KEYM"] = 1
    };

    private static readonly Dictionary<string, int> Fallout76Types = new(StringComparer.Ordinal)
    {
        ["REFR"] = 6578,
        ["INFO"] = 2164,
        ["ACTI"] = 2041,
        ["QUST"] = 1779,
        ["TERM"] = 1044,
        ["MGEF"] = 811,
        ["NPC_"] = 670,
        ["ACHR"] = 456,
        ["BOOK"] = 416,
        ["CONT"] = 351,
        ["SCEN"] = 322,
        ["FURN"] = 314,
        ["PACK"] = 184,
        ["MSTT"] = 124,
        ["MISC"] = 99,
        ["QMDL"] = 82,
        ["NOTE"] = 64,
        ["PERK"] = 51,
        ["DOOR"] = 23,
        ["TACT"] = 20,
        ["WEAP"] = 10,
        ["FLOR"] = 9,
        ["ARMO"] = 5,
        ["STAT"] = 2,
        ["KEYM"] = 2,
        ["PKIN"] = 2,
        ["PGRE"] = 1
    };

    private static readonly Dictionary<string, int> StarfieldTypes = new(StringComparer.Ordinal)
    {
        ["REFR"] = 3448,
        ["INFO"] = 1604,
        ["QUST"] = 1349,
        ["ACTI"] = 651,
        ["SCEN"] = 475,
        ["TERM"] = 368,
        ["NPC_"] = 205,
        ["TMLM"] = 186,
        ["MGEF"] = 180,
        ["ACHR"] = 156,
        ["BOOK"] = 130,
        ["PACK"] = 67,
        ["PGRE"] = 53,
        ["MSTT"] = 35,
        ["CONT"] = 23,
        ["FURN"] = 19,
        ["LVLN"] = 19,
        ["PKIN"] = 16,
        ["DOOR"] = 14,
        ["MISC"] = 11,
        ["GBFM"] = 10,
        ["PERK"] = 8,
        ["KEYM"] = 6,
        ["FLOR"] = 4,
        ["ARMO"] = 3,
        ["NAVM"] = 2,
        ["LVLI"] = 1,
        ["LVLB"] = 1
    };

    private static readonly Dictionary<int, int> SkyrimPropertyTypes = new()
    {
        [1] = 42885,
        [2] = 179,
        [3] = 3820,
        [4] = 634,
        [5] = 3625,
        [15] = 2
    };

    private static readonly Dictionary<int, int> Fallout4PropertyTypes = new()
    {
        [1] = 32602,
        [2] = 989,
        [3] = 6087,
        [4] = 579,
        [5] = 6395,
        [7] = 10,
        [11] = 1267,
        [12] = 64,
        [13] = 15,
        [14] = 2,
        [17] = 319
    };

    private static readonly Dictionary<int, int> Fallout76PropertyTypes = new()
    {
        [0] = 63,
        [1] = 70217,
        [2] = 8824,
        [3] = 24304,
        [4] = 5138,
        [5] = 17478,
        [7] = 56,
        [11] = 2508,
        [12] = 234,
        [13] = 611,
        [14] = 5,
        [17] = 2592
    };

    private static readonly Dictionary<int, int> StarfieldPropertyTypes = new()
    {
        [1] = 45835,
        [2] = 828,
        [3] = 9667,
        [4] = 1655,
        [5] = 5112,
        [7] = 197,
        [11] = 681,
        [12] = 5,
        [13] = 13,
        [14] = 3,
        [17] = 1023
    };

    private static readonly Dictionary<int, int> SkyrimVersions = new() { [4] = 2561, [5] = 13572 };

    private static readonly Dictionary<int, int> SkyrimFormats = new() { [1] = 2705, [2] = 13428 };

    private static readonly Dictionary<int, int> Fallout4Versions = new() { [5] = 1, [6] = 13696 };

    private static readonly Dictionary<int, int> Fallout4Formats = new() { [2] = 13697 };

    private static readonly Dictionary<int, int> Fallout76Versions = new() { [6] = 17624 };

    private static readonly Dictionary<int, int> Fallout76Formats = new() { [2] = 17624 };

    private static readonly Dictionary<int, int> StarfieldVersions = new() { [6] = 9044 };

    private static readonly Dictionary<int, int> StarfieldFormats = new() { [2] = 9044 };

    private static readonly MasterCensus SkyrimCensus = new(BethesdaGame.Skyrim, SkyrimTypes, SkyrimVersions,
        SkyrimFormats, SkyrimPropertyTypes, 12355, 44793, 39, 7969, 36369);

    [Fact]
    public void Skyrim_original_master_reads_every_VMAD()
    {
        var census = Census(RealAssetPaths.Masters.Skyrim(), "The Skyrim master", SkyrimCensus);

        Assert.Equal(16133, census.Stored.Complete);
    }

    [Fact]
    public void Skyrim_special_edition_master_reads_every_VMAD()
    {
        var census = Census(RealAssetPaths.SteamGameFile("Skyrim Special Edition", @"Data\Skyrim.esm"),
            "The Skyrim Special Edition master", SkyrimCensus);

        Assert.Equal(16133, census.Stored.Complete);
    }

    [Fact]
    public void Fallout4_master_reads_every_VMAD_with_its_structs()
    {
        var census = Census(RealAssetPaths.Masters.Fallout4(), "The Fallout 4 master",
            new MasterCensus(BethesdaGame.Fallout4, Fallout4Types, Fallout4Versions, Fallout4Formats,
                Fallout4PropertyTypes, 10565, 42203, 518, 3443, 38760));

        Assert.Equal(13697, census.Stored.Complete);
    }

    [Fact]
    public void Fallout76_master_reads_every_VMAD_and_keeps_the_perk_tail()
    {
        var census = Census(RealAssetPaths.Masters.SeventySix(), "SeventySix.esm",
            new MasterCensus(BethesdaGame.Fallout76, Fallout76Types, Fallout76Versions, Fallout76Formats,
                Fallout76PropertyTypes, 13747, 80448, 350, 16028, 62632));

        // fo76-perk-tail.txt: 37 of 51 PERK VMADs keep two trailing bytes; no other record keeps a trailing unknown.
        // Their value was measured by this test on the retail master (2026-11-16): 03 00 on 35 and 01 00 on 2 (the
        // design listed the first six only, all 03 00). The reader keeps the bytes as stored; nothing reads them.
        // Near miss: without the trailing unknown 17,587 of 17,624 read (census-fallout76.txt's toggled control).
        // The census is that of SeventySix.esm after the December 11, 2026 update, measured again by the same
        // independent reader (FO76-VMAD-PINS/oracle: 17,624 VMADs, 17,290 before; the 37 PERK tails unchanged).
        Assert.Equal(17624, census.Stored.Complete);
        Assert.Equal(37, census.Stored.Trailing.Count);
        Assert.All(census.Stored.Trailing, tail =>
        {
            Assert.Equal("PERK", tail.Type);
            Assert.Equal(2, tail.Bytes.Length);
        });
        var tails = census.Stored.Trailing.Select(tail => Convert.ToHexString(tail.Bytes)).ToList();
        Assert.Equal(35, tails.Count(hex => hex == "0300"));
        Assert.Equal(2, tails.Count(hex => hex == "0100"));
    }

    [Fact]
    public void Starfield_master_reads_every_VMAD_and_its_terminal_menus()
    {
        var census = Census(RealAssetPaths.Masters.Starfield(), "The Starfield master",
            new MasterCensus(BethesdaGame.Starfield, StarfieldTypes, StarfieldVersions, StarfieldFormats,
                StarfieldPropertyTypes, 11856, 50601, 497, 11911, 38358));

        // fragments-starfield.txt: 161 of 186 TMLM VMADs carry a fragment block.
        Assert.Equal(9044, census.Stored.Complete);
        Assert.Equal(161, census.Stored.TerminalMenusWithFragments);
    }

    [Fact]
    public async Task Xbox360_skyrim_reads_big_endian_and_names_the_pc_stage_fragments()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var consoleMaster = RealAssetPaths.Consoles.SkyrimX360Master();
        Assert.SkipWhen(consoleMaster is null, RealAssetPaths.SkipMessage("The Skyrim Xbox 360 master"));
        var pcMaster = RealAssetPaths.Masters.Skyrim();
        Assert.SkipWhen(pcMaster is null, RealAssetPaths.SkipMessage("The Skyrim master"));

        // Cache-owned result: never disposed. The records re-read their stored bytes through its open file.
        var result = await RealAssetEsmCache.LoadAsync(consoleMaster, TestContext.Current.CancellationToken);
        Assert.Equal(BethesdaGame.Skyrim, result.Records.Game);
        var withVmad = 0;
        var complete = 0;
        var consoleStages = new Dictionary<uint, List<(int Stage, int Entry, string Function)>>();
        foreach (var record in result.Records.GenericRecords)
        {
            if (RecordScriptData.Read(record, BethesdaGame.Skyrim) is not { } data)
            {
                continue;
            }

            withVmad++;
            complete += data.Status == VmadReadStatus.Complete ? 1 : 0;
            if (record.RecordType == "QUST" && data.Fragments is { } fragments)
            {
                consoleStages[record.FormId] = Stages(fragments);
            }
        }

        var layout = VmadLayout.For(BethesdaGame.Skyrim)!;
        var matched = 0;
        foreach (var record in PluginRecordStream.Read(pcMaster, type => type == "QUST"))
        {
            var vmad = record.Subrecords.FirstOrDefault(subrecord => subrecord.Signature == "VMAD");
            if (vmad.Data is null || VmadReader.Read(vmad.Data, "QUST", layout, false).Fragments is not { } pc)
            {
                continue;
            }

            var stages = Stages(pc);
            Assert.True(consoleStages.TryGetValue(record.FormId, out var onConsole),
                $"QUST 0x{record.FormId:X8} has no stage fragments on the Xbox 360 master");
            Assert.Equal(stages, onConsole);
            matched += stages.Count;
        }

        // 16,133 VMADs less the 5,351 REFR, 822 ACHR and 3 PHZD the parser does not list: 9,957, all read to the last
        // byte in big-endian. Near miss: the stage read as a u16 then an s16 agrees on 543 of 5,108 (x360-keyed.txt).
        Assert.Equal(9957, withVmad);
        Assert.Equal(9957, complete);
        Assert.Equal(5108, matched);
    }

    private static List<(int Stage, int Entry, string Function)> Stages(VmadFragments fragments)
    {
        return fragments.Items
            .Where(fragment => fragment.Slot == VmadFragmentSlot.Stage)
            .Select(fragment => (fragment.Index, fragment.EntryIndex, fragment.FunctionName))
            .OrderBy(stage => stage.Index)
            .ThenBy(stage => stage.EntryIndex)
            .ThenBy(stage => stage.FunctionName, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>Streams the master once, then reads every VMAD under the stored and the forced object format.</summary>
    private static (Tally Stored, Tally Forced) Census(string? master, string what, MasterCensus expected)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage(what));

        var known = new HashSet<uint>();
        var payloads = new List<(string Type, byte[] Data)>();
        foreach (var record in PluginRecordStream.Read(master, type => true))
        {
            known.Add(record.FormId);
            foreach (var subrecord in record.Subrecords)
            {
                if (subrecord.Signature == "VMAD")
                {
                    payloads.Add((record.Signature, subrecord.Data));
                }
            }
        }

        var layout = VmadLayout.For(expected.Game)!;
        var stored = new Tally(known);
        var forced = new Tally(known);
        foreach (var (type, data) in payloads)
        {
            stored.Add(type, VmadReader.Read(data, type, layout, false));
            forced.Add(type, VmadReader.ReadForcingObjectFormat(data, type, layout, false, 1));
        }

        Assert.Equal(expected.Types, stored.PerType);
        Assert.Equal(expected.Versions, stored.Versions);
        Assert.Equal(expected.Formats, stored.Formats);
        Assert.Equal(expected.PropertyTypes, stored.PropertyTypes);
        Assert.Equal(expected.Fragments, stored.Fragments);

        // The byte fit is a consistency check only: format 1 forced on every payload reads every byte too.
        Assert.Equal(payloads.Count, forced.Complete);

        // The control that discriminates: object FormIDs (nonzero) that are, and are not, records of the master.
        Assert.Equal(expected.StoredKnown, stored.Known);
        Assert.Equal(expected.StoredUnknown, stored.Unknown);
        Assert.Equal(expected.ForcedKnown, forced.Known);
        Assert.Equal(expected.ForcedUnknown, forced.Unknown);
        return (stored, forced);
    }

    /// <summary>One master's pinned census (VMAD-PAPYRUS design/scripts/out/census-*.txt).</summary>
    private sealed record MasterCensus(
        BethesdaGame Game,
        Dictionary<string, int> Types,
        Dictionary<int, int> Versions,
        Dictionary<int, int> Formats,
        Dictionary<int, int> PropertyTypes,
        int Fragments,
        int StoredKnown,
        int StoredUnknown,
        int ForcedKnown,
        int ForcedUnknown);

    /// <summary>The counts the census takes, counted over one reading of every payload.</summary>
    private sealed class Tally(HashSet<uint> known)
    {
        public Dictionary<string, int> PerType { get; } = new(StringComparer.Ordinal);

        public Dictionary<int, int> Versions { get; } = [];

        public Dictionary<int, int> Formats { get; } = [];

        public Dictionary<int, int> PropertyTypes { get; } = [];

        public List<(string Type, byte[] Bytes)> Trailing { get; } = [];

        public int Complete { get; private set; }

        public int Fragments { get; private set; }

        public int Known { get; private set; }

        public int Unknown { get; private set; }

        public int TerminalMenusWithFragments { get; private set; }

        public void Add(string type, VmadData data)
        {
            Increment(PerType, type);
            if (data.Status != VmadReadStatus.Complete)
            {
                return;
            }

            Complete++;
            // A Complete read always read its header.
            Increment(Versions, (int)data.Version.GetValueOrDefault());
            Increment(Formats, (int)data.ObjectFormat.GetValueOrDefault());
            CountScripts(data.Scripts);
            if (data.Fragments is not { } fragments)
            {
                return;
            }

            Fragments += fragments.Items.Count;
            TerminalMenusWithFragments += type == "TMLM" ? 1 : 0;
            CountScripts([fragments.Script]);
            foreach (var alias in fragments.Aliases)
            {
                CountObject(alias.Alias);
                CountScripts(alias.Scripts);
            }

            if (fragments.TrailingUnknown.Length > 0)
            {
                Trailing.Add((type, fragments.TrailingUnknown));
            }
        }

        private static void Increment<TKey>(Dictionary<TKey, int> counts, TKey key) where TKey : notnull
        {
            counts[key] = counts.GetValueOrDefault(key) + 1;
        }

        private void CountScripts(IEnumerable<VmadScript> scripts)
        {
            foreach (var script in scripts)
            {
                foreach (var property in script.Properties)
                {
                    CountProperty(property);
                }
            }
        }

        private void CountProperty(VmadProperty property)
        {
            Increment(PropertyTypes, (int)property.Type);
            CountValue(property.Value);
        }

        private void CountValue(VmadValue value)
        {
            switch (value)
            {
                case VmadObjectValue reference:
                    CountObject(reference);
                    break;
                case VmadStructValue structure:
                    foreach (var member in structure.Members)
                    {
                        CountProperty(member);
                    }

                    break;
                case VmadArrayValue array:
                    foreach (var element in array.Elements)
                    {
                        CountValue(element);
                    }

                    break;
            }
        }

        private void CountObject(VmadObjectValue reference)
        {
            if (reference.FormId == 0)
            {
                return;
            }

            if (known.Contains(reference.FormId))
            {
                Known++;
            }
            else
            {
                Unknown++;
            }
        }
    }
}

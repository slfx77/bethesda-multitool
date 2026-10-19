using BethesdaMultitool.Core.Formats.Bsa.Index;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks of every retail QBN, Steam 1.07 and the 1.0 CD, against the figures the
///     independent verifier measured (<c>TestOutput/daggerfall-qbn-re-verify-20261013/REPORT.md</c>, section 8) and a
///     standard-library mirror of this reader reproduced (<c>TestOutput/daggerfall-qbn-reader-20261013/receipts</c>).
///     Where a figure here differs from the verifier's, the receipts say why: macros are counted over every QRC table
///     entry read to its 0xFE (6,119, against the verifier's 6,113 over last-entry-per-id, next-offset ranges), and a
///     macro resolves only through the game's lookup sections (the CD's 50C00Y00 "2ndparton" names a state alone).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallQbnRetailTests
{
    private const string SteamPerOpcode =
        "0:72 1:206 2:191 3:56 4:211 5:8 6:492 7:172 8:30 9:207 10:51 11:94 12:353 13:9 17:2 19:152 21:152 22:203 " +
        "23:321 24:5 26:175 27:16 28:211 29:75 30:88 31:21 34:78 35:10 36:11 37:39 38:5 39:56 43:73 44:3 46:63 48:2 " +
        "49:2 50:10 51:449 52:491 53:32 54:100 55:21 56:20 57:55 58:2 59:2 60:1 61:200 63:2 64:1 65:13 68:33 69:31 " +
        "70:33 71:7 72:4 73:3 76:53 77:12 78:8 79:8 81:74 82:11 83:2 84:1 85:21 86:34 87:6";

    private const string CdPerOpcode =
        "0:89 1:203 2:194 3:55 4:210 5:8 6:490 7:173 8:30 9:216 10:65 11:103 12:351 13:6 17:2 19:150 21:156 22:206 " +
        "23:328 24:3 26:180 27:16 28:218 29:75 30:92 31:22 34:78 35:14 36:11 37:39 38:5 39:58 42:2 43:76 44:3 46:68 " +
        "48:2 49:2 50:9 51:454 52:498 53:33 54:97 55:20 56:19 57:58 58:2 59:2 60:1 61:194 63:2 64:1 65:13 68:33 " +
        "69:31 70:36 71:7 72:4 73:3 76:52 77:12 78:8 79:8 81:72 82:11 83:2 84:1 85:21 86:34";

    private static readonly string[] Unpaired = ["80C00Y00", "A0C00Y04", "N0C00Y01", "P0B1XL08", "R0C40Y23"];

    private static readonly string[] CountDiffers =
    [
        "80C00Y00#19", "A0C00Y06#16", "A0C01Y06#23", "B0C00Y13#17", "C0B3XY09#7", "C0B3XY09#22", "O0B00Y00#12",
        "O0B10Y00#12"
    ];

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

    private static List<DaggerfallQuestFile> LoadAll(string arena2, DaggerfallQbnBuild build)
    {
        // The install's own COUNT.DAT, which agrees with its build's baked table.
        var opcodes = DaggerfallQbnOpcodes.ForDataRoot(arena2, build);
        Assert.EndsWith("COUNT.DAT", opcodes.Source, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(opcodes.Diagnostics);
        return [.. DaggerfallQuestFile.EnumerateNames(arena2).Select(name => DaggerfallQuestFile.Load(arena2, name, opcodes))];
    }

    private static string Of(int part, int whole)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{part} of {whole}");
    }

    private static SortedDictionary<string, string> Census(IReadOnlyList<DaggerfallQuestFile> quests)
    {
        var culture = CultureInfo.InvariantCulture;
        var programs = quests.Select(q => q.Program).OfType<DaggerfallQbnFile>().ToList();
        var actions = programs.SelectMany(p => p.Actions).ToList();

        var operandKinds = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var program in programs)
        {
            foreach (var operand in program.Actions.SelectMany(a => a.Operands))
            {
                var key = operand.Kind.ToString();
                if (operand.Kind == DaggerfallQbnOperandKind.Reference)
                {
                    var consistent = DaggerfallQbnSections.IsDefined(operand.Section) &&
                                     program.Record((DaggerfallQbnSection)operand.Section, operand.RecordIndex) is not null &&
                                     operand.StoredSection == operand.Section && operand.StoredValue == operand.RecordIndex;
                    key = consistent ? "Reference" : "Reference (inconsistent)";
                }

                operandKinds[key] = operandKinds.GetValueOrDefault(key) + 1;
            }
        }

        var paired = quests.Where(q => q.Program is not null && q.Text is not null).ToList();
        var macros = paired.SelectMany(q => q.Macros().Select(m => (q.Program!, m.Macro))).ToList();
        var op9 = actions.Where(a => a.Opcode == 9).Select(a => a.Operands[3]).ToList();
        var op87 = actions.Where(a => a.Opcode == 87).ToList();
        var linked = programs.Sum(p => p.Clocks.Count(c => p.FindStatesByHash(c.Hash).Count > 0));
        var clocks = programs.Sum(p => p.Clocks.Count);

        return new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["QBN files"] = quests.Count(q => q.Compiled.Length > 0).ToString(culture),
            ["decoded"] = programs.Count.ToString(culture),
            ["items"] = programs.Sum(p => p.Items.Count).ToString(culture),
            ["NPCs"] = programs.Sum(p => p.Npcs.Count).ToString(culture),
            ["places"] = programs.Sum(p => p.Places.Count).ToString(culture),
            ["clocks"] = clocks.ToString(culture),
            ["foes"] = programs.Sum(p => p.Foes.Count).ToString(culture),
            ["states"] = programs.Sum(p => p.States.Count).ToString(culture),
            ["actions"] = actions.Count.ToString(culture),
            ["unused section records"] = programs.Sum(p => p.Counts[1] + p.Counts[2] + p.Counts[5]).ToString(culture),
            ["symbols"] = string.Create(culture,
                $"{programs.Sum(p => p.Symbols.Count)} in {programs.Count(p => p.Symbols.Count > 0)} files"),
            ["opcodes used"] = actions.Select(a => a.Opcode).Distinct().Count().ToString(culture),
            ["per opcode"] = string.Join(" ", actions.GroupBy(a => (int)a.Opcode).OrderBy(g => g.Key)
                .Select(g => string.Create(culture, $"{g.Key}:{g.Count()}"))),
            ["counts equal to COUNT.DAT"] =
                actions.Count(a => a.FileOperandCount == a.EffectiveOperandCount).ToString(culture),
            ["operands"] = string.Join(", ", operandKinds.Select(p => string.Create(culture, $"{p.Key}={p.Value}"))),
            ["residue slots"] = actions.Sum(a => a.Operands.Count(o => o.IsResidue)).ToString(culture),
            ["negated operands"] = actions.Sum(a => a.Operands.Count(o => o.IsNegated)).ToString(culture),
            ["diagnostics"] = string.Join(", ", quests.SelectMany(q => q.Diagnostics).GroupBy(d => d.Kind.ToString())
                .OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => string.Create(culture, $"{g.Key}={g.Count()}"))),
            ["messages (paired)"] = paired.Sum(q => q.Program!.MessageReferences.Count).ToString(culture),
            ["macros (paired)"] = Of(macros.Count(m => m.Item1.FindByHash(m.Macro.Hash).Count > 0), macros.Count),
            ["permanent places"] = programs.Sum(p => p.Places.Count(l => l.Scope == DaggerfallQbnPlaceScope.Permanent))
                .ToString(culture),
            ["foes by kind"] = string.Create(culture,
                $"{programs.Sum(p => p.Foes.Count(f => !f.IsClass))} creatures, {programs.Sum(p => p.Foes.Count(f => f.IsClass))} classes"),
            ["global states"] = programs.Sum(p => p.States.Count(s => s.IsGlobal)).ToString(culture),
            ["clock-state links"] = Of(linked, clocks),
            ["files with a duplicate state hash"] = programs
                .Count(p => p.States.GroupBy(s => s.Hash).Any(g => g.Count() > 1)).ToString(culture),
            ["op 87"] = string.Create(culture,
                $"{op87.Count} actions in {programs.Count(p => p.Actions.Any(a => a.Opcode == 87))} files"),
            ["op 9 chance word equals its value"] = Of(op9.Count(o => o.StoredSection == o.StoredValue), op9.Count),
            ["op 87 slot 3 words equal"] =
                Of(op87.Count(a => a.Operands[3].StoredSection == a.Operands[3].StoredValue), op87.Count)
        };
    }

    [Fact]
    public void Steam_EveryQbnDecodes_AndMatchesTheVerifiedCensus()
    {
        var quests = LoadAll(RequireSteam(), DaggerfallQbnBuild.Release107);

        Assert.Equal(new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["QBN files"] = "232",
            ["decoded"] = "232",
            ["items"] = "481",
            ["NPCs"] = "513",
            ["places"] = "288",
            ["clocks"] = "368",
            ["foes"] = "393",
            ["states"] = "2478",
            ["actions"] = "5655",
            ["unused section records"] = "0",
            ["symbols"] = "142 in 7 files",
            ["opcodes used"] = "69",
            ["per opcode"] = SteamPerOpcode,
            ["counts equal to COUNT.DAT"] = "5647",
            ["operands"] = "Absent=2415, AbsentListEntry=1392, Immediate=2055, Reference=10644, Reference (inconsistent)=1",
            ["residue slots"] = "24",
            ["negated operands"] = "301",
            ["diagnostics"] =
                "ClockWithoutState=3, MacroUnresolved=1, OperandCountDiffers=8, OperandIndexAliases=1, TextMissing=5",
            ["messages (paired)"] = "1404",
            ["macros (paired)"] = "6118 of 6119",
            ["permanent places"] = "30",
            ["foes by kind"] = "207 creatures, 186 classes",
            ["global states"] = "48",
            ["clock-state links"] = "365 of 368",
            ["files with a duplicate state hash"] = "9",
            ["op 87"] = "6 actions in 5 files",
            ["op 9 chance word equals its value"] = "207 of 207",
            ["op 87 slot 3 words equal"] = "0 of 6"
        }, Census(quests));
    }

    [Fact]
    public void Cd_EveryQbnDecodes_AndMatchesTheVerifiedCensus()
    {
        var quests = LoadAll(RequireCd(), DaggerfallQbnBuild.Release10);

        Assert.Equal(new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["QBN files"] = "231",
            ["decoded"] = "231",
            ["items"] = "498",
            ["NPCs"] = "515",
            ["places"] = "294",
            ["clocks"] = "367",
            ["foes"] = "397",
            ["states"] = "2505",
            ["actions"] = "5737",
            ["unused section records"] = "0",
            ["symbols"] = "142 in 7 files",
            ["opcodes used"] = "69",
            ["per opcode"] = CdPerOpcode,
            ["counts equal to COUNT.DAT"] = "5729",
            ["operands"] = "Absent=2473, AbsentListEntry=1425, Immediate=2080, Reference=10830, Reference (inconsistent)=1",
            ["residue slots"] = "24",
            ["negated operands"] = "305",
            ["diagnostics"] =
                "ClockWithoutState=3, MacroUnresolved=2, OperandCountDiffers=8, OperandIndexAliases=1, TextMissing=5",
            ["messages (paired)"] = "1443",
            ["macros (paired)"] = "6211 of 6213",
            ["permanent places"] = "29",
            ["foes by kind"] = "209 creatures, 188 classes",
            ["global states"] = "56",
            ["clock-state links"] = "364 of 367",
            ["files with a duplicate state hash"] = "9",
            ["op 87"] = "0 actions in 0 files",
            ["op 9 chance word equals its value"] = "216 of 216",
            ["op 87 slot 3 words equal"] = "0 of 0"
        }, Census(quests));
    }

    [Fact]
    public void Steam_TheAnomaliesAreTheVerifiedOnes()
    {
        var quests = LoadAll(RequireSteam(), DaggerfallQbnBuild.Release107);
        var byName = quests.ToDictionary(q => q.Name, StringComparer.Ordinal);

        // The 8 op-7 records whose file count is 2 where COUNT.DAT says 5.
        Assert.Equal(CountDiffers, quests.Where(q => q.Program is not null).SelectMany(q => q.Program!.Actions
            .Where(a => a.FileOperandCount != a.EffectiveOperandCount)
            .Select(a => string.Create(CultureInfo.InvariantCulture, $"{q.Name}#{a.Index}"))));

        // Their residue resolves: A0C00Y06 #16 slot 2 is state 4 (hash 0x1B7D3), which op 7 would clear.
        var clear = byName["A0C00Y06"].Program!.Actions[16].Operands[2];
        Assert.True(clear.IsResidue);
        Assert.Equal((DaggerfallQbnOperandKind.Reference, 9, 4), (clear.Kind, clear.Section, clear.RecordIndex));
        Assert.Equal(0x1B7D3u, byName["A0C00Y06"].Program!.States[4].Hash);

        // C0B3XY09 #7 slot 4 is the one reference whose stored words disagree: packed 0 (item 0), +7 = 0x04000000.
        var item = byName["C0B3XY09"].Program!.Actions[7].Operands[4];
        Assert.True(item.IsResidue);
        Assert.Equal((0, 0, 0x04000000), (item.Section, item.RecordIndex, item.StoredValue));
        Assert.Contains(byName["C0B3XY09"].Diagnostics, d => d.Kind == DaggerfallQbnDiagnosticKind.OperandIndexAliases);

        // The three clocks with no state, the five QBNs without text, the one literal "_ _".
        Assert.Equal(["S0000003", "S0000007", "S0000999"], quests
            .Where(q => q.Diagnostics.Any(d => d.Kind == DaggerfallQbnDiagnosticKind.ClockWithoutState))
            .Select(q => q.Name));
        Assert.Equal(Unpaired, quests
            .Where(q => q.Diagnostics.Any(d => d.Kind == DaggerfallQbnDiagnosticKind.TextMissing))
            .Select(q => q.Name));
        var unresolved = Assert.Single(quests.SelectMany(q => q.Diagnostics.Select(d => (q.Name, d))),
            x => x.d.Kind == DaggerfallQbnDiagnosticKind.MacroUnresolved);
        Assert.Equal("A0C00Y06", unresolved.Name);
        Assert.StartsWith("message 1011: macro ' ' (_x_, hash 0x20)", unresolved.d.Message, StringComparison.Ordinal);

        // Op 87 replaced op 9 in the Steam patch: five files.
        Assert.Equal(["K0C30Y03", "S0000009", "S0000010", "S0000012", "S0000021"],
            quests.Where(q => q.Program?.Actions.Any(a => a.Opcode == 87) == true).Select(q => q.Name));
    }

    [Fact]
    public void Steam_PairingOffersOnlyP0B10L08_ForP0B1XL08()
    {
        var notes = DaggerfallQuestPairing.Analyze(LoadAll(RequireSteam(), DaggerfallQbnBuild.Release107));

        Assert.Equal(Unpaired, notes.Select(n => n.QuestName));
        var sibling = Assert.Single(notes, n => n.ProbableSibling is not null);
        Assert.Equal(new DaggerfallQuestPairingNote("P0B1XL08", "P0B10L08", 33, 33), sibling);
    }

    [Fact]
    public void Steam_RecordsResolveAgainstFactionTxtAndMapsBsa()
    {
        var arena2 = RequireSteam();
        var programs = LoadAll(arena2, DaggerfallQbnBuild.Release107).Select(q => q.Program).OfType<DaggerfallQbnFile>()
            .ToList();

        AssertCrossReferences(arena2, programs, "94 of 94", "52 of 52", "11 exterior, 19 dungeon of 30");
    }

    [Fact]
    public void Cd_RecordsResolveAgainstFactionTxtAndMapsBsa()
    {
        var arena2 = RequireCd();
        var programs = LoadAll(arena2, DaggerfallQbnBuild.Release10).Select(q => q.Program).OfType<DaggerfallQbnFile>()
            .ToList();

        AssertCrossReferences(arena2, programs, "96 of 96", "49 of 49", "11 exterior, 18 dungeon of 29");
    }

    private static void AssertCrossReferences(string arena2, List<DaggerfallQbnFile> programs, string factions,
        string individuals, string places)
    {
        var factionIds = DaggerfallSaveVars.ParseFactionText(File.ReadAllBytes(Path.Combine(arena2, "FACTION.TXT")))
            .Keys.ToHashSet();
        var npcs = programs.SelectMany(p => p.Npcs).ToList();
        var kindFaction = npcs.Where(n => n.KindClass == DaggerfallQbnNpcKind.Faction).ToList();
        var kindIndividual = npcs.Where(n => n.KindClass == DaggerfallQbnNpcKind.Individual).ToList();
        Assert.Equal(factions, Of(kindFaction.Count(n => factionIds.Contains(n.Value)), kindFaction.Count));
        Assert.Equal(individuals, Of(kindIndividual.Count(n => factionIds.Contains(n.Value)), kindIndividual.Count));

        // A permanent place names an exterior by its header id, or a dungeon by the dungeon header's (exterior + 1).
        var maps = DaggerfallMapsFile.Open(ArchiveReader.Opener, Path.Combine(arena2, "MAPS.BSA"));
        var locations = maps.Regions.SelectMany(r => r.Locations).ToList();
        var exteriors = locations.Select(l => (int)l.LocationId).ToHashSet();
        var dungeons = locations.Where(l => l.Dungeon is not null).Select(l => (int)l.Dungeon!.LocationId).ToHashSet();
        var permanent = programs.SelectMany(p => p.Places).Where(l => l.Scope == DaggerfallQbnPlaceScope.Permanent)
            .ToList();
        Assert.Equal(places, string.Create(CultureInfo.InvariantCulture,
            $"{permanent.Count(l => exteriors.Contains(l.LocationId))} exterior, {permanent.Count(l => dungeons.Contains(l.LocationId))} dungeon of {permanent.Count}"));
    }
}

using BethesdaMultitool.Core.Formats.Bsa.Index;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks of the quest names against the retail installs, Steam 1.07 and the 1.0 CD:
///     the sites the 2026-10-14 investigator and verifier read ops 60, 63, 64 and 84 at, DAGGER.SND looked up by id,
///     the name census per record section, and the references the install's data names. The verifier's figures are
///     restored in <c>TestOutput/daggerfall-quest-q1q2-20261015/receipts/qbn-op60-63-84-recovered.md</c>.
/// </summary>
/// <remarks>
///     The name census and the movie and quest-start figures were measured by this class's first run (2026-10-15, the
///     Steam install and the 1.0 CD) and pinned from it, as every earlier QBN figure was pinned: they are regression
///     pins, and a change that moves a name between sources or leaves a reference unresolved shows here. The NPC row
///     moved on 2026-11-30, when faction people (kind -1) began to take their faction's name (the owner's answer of
///     2026-11-23): Steam 48 and the CD 49 records go from synthetic to game data, measured by a read-only Python
///     census of the same rule (TestOutput/matrix-plan-20261116/DF-QUEST-LABEL-REFS/tools/measure_name_census.py),
///     whose old-rule rows reproduce every figure pinned here before (the place row's game-data split excepted: it
///     does not read MAPS.BSA). The Item and Foe rows moved on 2026-12-01 (DF-QUEST-VALUE-NAMES), when a foe began to
///     take its creature or class name and an item the template name the game prints for it (never an artifact's or a
///     group 4 item's: an enchanted item prints through sub_4A56A, not read): Steam 313 foes and 45 items, the CD 317
///     and 53, go from synthetic to game data, measured by the package's read-only census
///     (TestOutput/matrix-plan-20261116/DF-QUEST-VALUE-NAMES/tools/measure_value_names.py, a Python mirror of the C#
///     rule, not an independent read), whose symbol-table and macro counts reproduce the rows' before.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallQuestReferenceRetailTests
{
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
        var opcodes = DaggerfallQbnOpcodes.ForDataRoot(arena2, build);
        Assert.Empty(opcodes.Diagnostics);
        return
        [
            .. DaggerfallQuestFile.EnumerateNames(arena2).Select(name => DaggerfallQuestFile.Load(arena2, name, opcodes))
        ];
    }

    private static Dictionary<string, DaggerfallQbnFile> Programs(IEnumerable<DaggerfallQuestFile> quests)
    {
        return quests.Where(q => q.Program is not null)
            .ToDictionary(q => q.Name, q => q.Program!, StringComparer.Ordinal);
    }

    private static string Sites(IReadOnlyDictionary<string, DaggerfallQbnFile> programs, int opcode)
    {
        return string.Join(" ", programs.OrderBy(p => p.Key, StringComparer.Ordinal)
            .SelectMany(p => p.Value.Actions.Where(a => a.Opcode == opcode)
                .Select(a => string.Create(CultureInfo.InvariantCulture, $"{p.Key}#{a.Index}"))));
    }

    private static List<(string Quest, DaggerfallQuestReference Reference)> Resolve(
        IReadOnlyDictionary<string, DaggerfallQbnFile> programs, DaggerfallQuestReferenceIndex index)
    {
        return
        [
            .. programs.OrderBy(p => p.Key, StringComparer.Ordinal)
                .SelectMany(p => index.Resolve(p.Value).Select(r => (p.Key, r)))
        ];
    }

    private static string StatusCensus(IEnumerable<DaggerfallQuestReference> references)
    {
        var list = references.ToList();
        var named = list.Count(r => r.Status == DaggerfallQuestReferenceStatus.Named);
        var ambiguous = list.Count(r => r.Status == DaggerfallQuestReferenceStatus.Ambiguous);
        var missing = list.Count(r => r.Status == DaggerfallQuestReferenceStatus.Missing);
        var unavailable = list.Count(r => r.Status == DaggerfallQuestReferenceStatus.Unavailable);
        return string.Create(CultureInfo.InvariantCulture,
            $"{named} named, {ambiguous} ambiguous, {missing} missing, {unavailable} unavailable");
    }

    /// <summary>
    ///     The verifier's sites, identical in both builds (the four QBNs involved are byte-identical across them): op
    ///     60 at B0B71Y03 #61 (owner S20, sound 19), op 63 at C0B00Y04 #7 (S1) and K0C00Y09 #9 (S3) on foe 0, op 64 at
    ///     K0C00Y09 #24 (S8) on foe 0, op 84 at S0000977 #7 (S3: sound 386 every 5 minutes, 25 at +7 and 0 at +5).
    /// </summary>
    private static void AssertVerifiedSites(Dictionary<string, DaggerfallQbnFile> programs)
    {
        Assert.Equal("B0B71Y03#61", Sites(programs, 60));
        Assert.Equal("C0B00Y04#7 K0C00Y09#9", Sites(programs, 63));
        Assert.Equal("K0C00Y09#24", Sites(programs, 64));
        Assert.Equal("S0000977#7", Sites(programs, 84));

        var playSound = programs["B0B71Y03"].Actions[61];
        Assert.Equal("play sound", DaggerfallQbnOpcodes.NameOf(playSound.Opcode));
        Assert.Equal((9, 20), (playSound.Owner!.Section, playSound.Owner.RecordIndex));
        Assert.Equal((DaggerfallQbnOperandKind.Immediate, 19),
            (playSound.Operands[1].Kind, playSound.Operands[1].StoredValue));

        foreach (var (quest, action, owner, opcode) in new[]
                 {
                     ("C0B00Y04", 7, 1, 63), ("K0C00Y09", 9, 3, 63), ("K0C00Y09", 24, 8, 64)
                 })
        {
            var face = programs[quest].Actions[action];
            Assert.Equal(opcode, face.Opcode);
            Assert.Equal((9, owner), (face.Owner!.Section, face.Owner.RecordIndex));
            Assert.Equal((DaggerfallQbnOperandKind.Reference, 7, 0),
                (face.Operands[1].Kind, face.Operands[1].Section, face.Operands[1].RecordIndex));
        }

        Assert.Equal("add foe face", DaggerfallQbnOpcodes.NameOf(63));
        Assert.Equal(0x8C, programs["C0B00Y04"].Foes[0].MonsterId);
        Assert.Equal(0x8E, programs["K0C00Y09"].Foes[0].MonsterId);

        var every = programs["S0000977"].Actions[7];
        Assert.Equal((9, 3), (every.Owner!.Section, every.Owner.RecordIndex));
        Assert.Equal((386, 5), (every.Operands[1].StoredValue, every.Operands[2].StoredValue));
        Assert.True(every.TryGetChance(out var chance));
        Assert.Equal(25, chance);

        // The near miss: the +5 word op 9 reads, and daggerfall-unity prints ("play sound vengence 5 0"), holds 0.
        Assert.Equal(0, every.Operands[3].StoredSection);
    }

    /// <summary>
    ///     Per named section: how many records take their display name from the symbol table, a QRC macro, the
    ///     install's data, or keep the synthetic label. Checks what must hold whatever the figures are, then compares
    ///     the figures. <paramref name="people" /> counts the NPCs FACTION.TXT can name: the individuals (kind -8) and
    ///     the faction people (kind -1).
    /// </summary>
    private static string NameCensus(IReadOnlyList<DaggerfallQuestFile> quests, DaggerfallQuestReferenceIndex index,
        Dictionary<DaggerfallQbnSection, int> totals, int permanentPlaces, int people)
    {
        var counts = DaggerfallQbnSections.Named.ToDictionary(s => s, _ => new int[4]);
        foreach (var quest in quests.Where(q => q.Program is not null))
        {
            var names = DaggerfallQbnNames.Resolve(quest, index.Resolve(quest.Program!));
            foreach (var record in names.Records)
            {
                counts[record.Section][(int)record.Source]++;
            }
        }

        foreach (var section in DaggerfallQbnSections.Named)
        {
            Assert.Equal(totals[section], counts[section].Sum());
        }

        // Game data names only permanent places, the FACTION.TXT people (individuals and faction people), foes and
        // non-gold items (gold is no reference), at most every one of them; never a clock or a state.
        var programs = quests.Where(q => q.Program is not null).Select(q => q.Program!).ToList();
        var nonGold = programs.Sum(program => program.Items.Count(item => !item.IsGold));
        var foes = programs.Sum(program => program.Foes.Count);
        Assert.Equal(0, counts[DaggerfallQbnSection.Clock][(int)DaggerfallQbnNameSource.GameData]);
        Assert.Equal(0, counts[DaggerfallQbnSection.State][(int)DaggerfallQbnNameSource.GameData]);
        Assert.InRange(counts[DaggerfallQbnSection.Place][(int)DaggerfallQbnNameSource.GameData], 0, permanentPlaces);
        Assert.InRange(counts[DaggerfallQbnSection.Npc][(int)DaggerfallQbnNameSource.GameData], 0, people);
        Assert.InRange(counts[DaggerfallQbnSection.Item][(int)DaggerfallQbnNameSource.GameData], 0, nonGold);
        Assert.InRange(counts[DaggerfallQbnSection.Foe][(int)DaggerfallQbnNameSource.GameData], 0, foes);

        // The 142 symbol-table entries name 142 records at most (a record two entries name counts once).
        Assert.InRange(counts.Values.Sum(c => c[(int)DaggerfallQbnNameSource.SymbolTable]), 1, 142);

        string Row(DaggerfallQbnSection section)
        {
            var c = counts[section];
            return string.Create(CultureInfo.InvariantCulture,
                $"{section} {c.Sum()}: {c[0]} symbol table, {c[1]} QRC macro, {c[2]} game data, {c[3]} synthetic");
        }

        var line = string.Join("; ", DaggerfallQbnSections.Named.Select(Row));
        TestContext.Current.TestOutputHelper?.WriteLine("measured name census: " + line);
        return line;
    }

    [Fact]
    public void Steam_Ops60To84_AreAtTheVerifiedSites()
    {
        AssertVerifiedSites(Programs(LoadAll(RequireSteam(), DaggerfallQbnBuild.Release107)));
    }

    [Fact]
    public void Cd_Ops60To84_AreAtTheVerifiedSites()
    {
        AssertVerifiedSites(Programs(LoadAll(RequireCd(), DaggerfallQbnBuild.Release10)));
    }

    [Fact]
    public void Steam_DaggerSnd_IsLookedUpById_TheFirstEntryWins()
    {
        var arena2 = RequireSteam();
        var sounds = DaggerfallSoundFile.Open(Path.Combine(arena2, DaggerfallSoundFile.FileName));

        Assert.Equal(459, sounds.Count);
        Assert.Equal((17, 75_935), (sounds.IndexOf(19), sounds.Samples(17).Length));
        Assert.Equal((455, 33_002), (sounds.IndexOf(386), sounds.Samples(455).Length));
        Assert.Equal([300, 376], Enumerable.Range(0, sounds.Count).Where(i => sounds.SoundId(i) == 220));
        Assert.Equal(300, sounds.IndexOf(220));

        // The near miss: no id equals its index (0 of 459), so a reader by index plays another sound for every id;
        // index 19 holds id 21.
        Assert.Equal(0, Enumerable.Range(0, sounds.Count).Count(i => sounds.SoundId(i) == i));
        Assert.Equal(21u, sounds.SoundId(19));

        var index = DaggerfallQuestReferenceIndex.ForDataRoot(ArchiveReader.Opener, arena2);
        var references = Resolve(Programs(LoadAll(arena2, DaggerfallQbnBuild.Release107)), index)
            .Where(r => r.Reference.Kind == DaggerfallQuestReferenceKind.Sound)
            .Select(r => r.Quest + " " + r.Reference.Summary);
        Assert.Equal(
            ["B0B71Y03 #61 sound 19 = DAGGER.SND entry 17, 6.89 s", "S0000977 #7 sound 386 = DAGGER.SND entry 455, 2.99 s"],
            references);
    }

    [Fact]
    public void Steam_NameCensus_PerSection()
    {
        var arena2 = RequireSteam();
        var quests = LoadAll(arena2, DaggerfallQbnBuild.Release107);
        var totals = new Dictionary<DaggerfallQbnSection, int>
        {
            [DaggerfallQbnSection.Item] = 481,
            [DaggerfallQbnSection.Npc] = 513,
            [DaggerfallQbnSection.Place] = 288,
            [DaggerfallQbnSection.Clock] = 368,
            [DaggerfallQbnSection.Foe] = 393,
            [DaggerfallQbnSection.State] = 2478
        };

        // 52 individuals and 94 faction people (Steam_References_NameWhatTheInstallHolds_AndEveryTargetIsARecordOfIt).
        var census = NameCensus(quests, DaggerfallQuestReferenceIndex.ForDataRoot(ArchiveReader.Opener, arena2),
            totals, 30, 52 + 94);

        Assert.Equal(
            "Item 481: 16 symbol table, 265 QRC macro, 45 game data, 155 synthetic; " +
            "Npc 513: 18 symbol table, 364 QRC macro, 98 game data, 33 synthetic; " +
            "Place 288: 9 symbol table, 237 QRC macro, 29 game data, 13 synthetic; " +
            "Clock 368: 10 symbol table, 186 QRC macro, 0 game data, 172 synthetic; " +
            "Foe 393: 13 symbol table, 67 QRC macro, 313 game data, 0 synthetic; " +
            "State 2478: 76 symbol table, 185 QRC macro, 0 game data, 2217 synthetic",
            census);
    }

    [Fact]
    public void Cd_NameCensus_PerSection()
    {
        var arena2 = RequireCd();
        var quests = LoadAll(arena2, DaggerfallQbnBuild.Release10);
        var totals = new Dictionary<DaggerfallQbnSection, int>
        {
            [DaggerfallQbnSection.Item] = 498,
            [DaggerfallQbnSection.Npc] = 515,
            [DaggerfallQbnSection.Place] = 294,
            [DaggerfallQbnSection.Clock] = 367,
            [DaggerfallQbnSection.Foe] = 397,
            [DaggerfallQbnSection.State] = 2505
        };

        // 49 individuals and 96 faction people (Cd_References_NameWhatTheInstallHolds_SoundsReadOutOfPackedDat).
        var census = NameCensus(quests, DaggerfallQuestReferenceIndex.ForDataRoot(ArchiveReader.Opener, arena2),
            totals, 29, 49 + 96);

        Assert.Equal(
            "Item 498: 16 symbol table, 259 QRC macro, 53 game data, 170 synthetic; " +
            "Npc 515: 18 symbol table, 367 QRC macro, 97 game data, 33 synthetic; " +
            "Place 294: 9 symbol table, 244 QRC macro, 28 game data, 13 synthetic; " +
            "Clock 367: 10 symbol table, 182 QRC macro, 0 game data, 175 synthetic; " +
            "Foe 397: 13 symbol table, 67 QRC macro, 317 game data, 0 synthetic; " +
            "State 2505: 76 symbol table, 182 QRC macro, 0 game data, 2247 synthetic",
            census);
    }

    [Fact]
    public void Steam_References_NameWhatTheInstallHolds_AndEveryTargetIsARecordOfIt()
    {
        var arena2 = RequireSteam();
        var index = DaggerfallQuestReferenceIndex.ForDataRoot(ArchiveReader.Opener, arena2);
        Assert.Empty(index.Notes);
        var references = Resolve(Programs(LoadAll(arena2, DaggerfallQbnBuild.Release107)), index);

        string Census(DaggerfallQuestReferenceKind kind)
        {
            return StatusCensus(references.Where(r => r.Reference.Kind == kind).Select(r => r.Reference));
        }

        // Measured: FACTION.TXT holds every kind -1 and -8 id (94/94, 52/52, DaggerfallQbnRetailTests) and DAGGER.SND
        // both sound ids (the verifier). The places are predicted from the pinned split, 11 exterior + 19 dungeon of 30,
        // assuming no id names two locations: confirm at validation.
        Assert.Equal("94 named, 0 ambiguous, 0 missing, 0 unavailable", Census(DaggerfallQuestReferenceKind.Faction));
        Assert.Equal("52 named, 0 ambiguous, 0 missing, 0 unavailable", Census(DaggerfallQuestReferenceKind.Individual));
        Assert.Equal("2 named, 0 ambiguous, 0 missing, 0 unavailable", Census(DaggerfallQuestReferenceKind.Sound));
        Assert.Equal("30 named, 0 ambiguous, 0 missing, 0 unavailable", Census(DaggerfallQuestReferenceKind.Place));
        var places = references.Where(r => r.Reference.Kind == DaggerfallQuestReferenceKind.Place)
            .SelectMany(r => r.Reference.Targets).ToList();
        Assert.Equal((11, 19), (places.Count(t => !t.IsDungeon), places.Count(t => t.IsDungeon)));

        // Op 50's 10 movies and op 8's 30 starts: which the install holds was never counted.
        var media = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["movies"] = Census(DaggerfallQuestReferenceKind.Movie),
            ["quests started"] = Census(DaggerfallQuestReferenceKind.Quest)
        };
        TestContext.Current.TestOutputHelper?.WriteLine(
            "measured: " + string.Join("; ", media.Select(p => p.Key + " " + p.Value)));
        Assert.Equal(new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["movies"] = "10 named, 0 ambiguous, 0 missing, 0 unavailable",
            ["quests started"] = "30 named, 0 ambiguous, 0 missing, 0 unavailable"
        }, media);

        // Every target is a record of the same install, built the way Explore builds it.
        var records = new RecordCollection { Game = BethesdaGame.Daggerfall };
        DaggerfallRecordSource.Populate(arena2, records, TestContext.Current.CancellationToken);
        var byFormId = records.GenericRecords.ToDictionary(r => r.FormId);
        var questNames = records.GenericRecords.Where(r => r.RecordType == DaggerfallRecordSource.QuestRecordType)
            .Select(r => r.EditorId).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var named = references.Where(r => r.Reference.Status == DaggerfallQuestReferenceStatus.Named);
        foreach (var (quest, reference) in named)
        {
            foreach (var target in reference.Targets)
            {
                AssertTargetIsARecord(quest, reference, target, byFormId, questNames);
            }
        }

        var b0b71y03 = records.GenericRecords.Single(r =>
            r.RecordType == DaggerfallRecordSource.QuestRecordType && r.EditorId == "B0B71Y03");
        Assert.Contains("#61 sound 19 = DAGGER.SND entry 17, 6.89 s",
            Assert.IsType<string>(b0b71y03.Fields["References"]), StringComparison.Ordinal);
    }

    [Fact]
    public void Cd_References_NameWhatTheInstallHolds_SoundsReadOutOfPackedDat()
    {
        var arena2 = RequireCd();
        var index = DaggerfallQuestReferenceIndex.ForDataRoot(ArchiveReader.Opener, arena2);

        // The CD keeps DAGGER.SND only inside PACKED.DAT (the verifier: no loose DAGGER.SND in the CD's ARENA2); it is
        // read out of the container in memory, so nothing is noted.
        Assert.Empty(index.Notes);
        var resolved = Resolve(Programs(LoadAll(arena2, DaggerfallQbnBuild.Release10)), index);
        var references = resolved.Select(r => r.Reference).ToList();

        string Census(DaggerfallQuestReferenceKind kind)
        {
            return StatusCensus(references.Where(r => r.Kind == kind));
        }

        Assert.Equal("96 named, 0 ambiguous, 0 missing, 0 unavailable", Census(DaggerfallQuestReferenceKind.Faction));
        Assert.Equal("49 named, 0 ambiguous, 0 missing, 0 unavailable", Census(DaggerfallQuestReferenceKind.Individual));
        Assert.Equal("2 named, 0 ambiguous, 0 missing, 0 unavailable", Census(DaggerfallQuestReferenceKind.Sound));
        Assert.Equal("29 named, 0 ambiguous, 0 missing, 0 unavailable", Census(DaggerfallQuestReferenceKind.Place));

        // The texts Steam's loose DAGGER.SND gives (Steam_DaggerSnd_IsLookedUpById_TheFirstEntryWins): the four QBNs
        // involved are byte-identical across the builds and the CD's packed DAGGER.SND is md5-identical to Steam's
        // loose one (DaggerfallPackedRetailTests), so the expected strings are Steam's measured ones (Inferred).
        Assert.Equal(
            [
                "B0B71Y03 #61 sound 19 = DAGGER.SND entry 17, 6.89 s",
                "S0000977 #7 sound 386 = DAGGER.SND entry 455, 2.99 s"
            ],
            resolved.Where(r => r.Reference.Kind == DaggerfallQuestReferenceKind.Sound)
                .Select(r => r.Quest + " " + r.Reference.Summary));

        var media = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["movies"] = Census(DaggerfallQuestReferenceKind.Movie),
            ["quests started"] = Census(DaggerfallQuestReferenceKind.Quest)
        };
        TestContext.Current.TestOutputHelper?.WriteLine(
            "measured: " + string.Join("; ", media.Select(p => p.Key + " " + p.Value)));
        Assert.Equal(new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["movies"] = "9 named, 0 ambiguous, 0 missing, 0 unavailable",
            ["quests started"] = "30 named, 0 ambiguous, 0 missing, 0 unavailable"
        }, media);
    }

    private static void AssertTargetIsARecord(string quest, DaggerfallQuestReference reference,
        DaggerfallQuestReferenceTarget target, Dictionary<uint, GenericEsmRecord> byFormId, HashSet<string> questNames)
    {
        var where = quest + " " + reference.Summary;
        switch (reference.Kind)
        {
            case DaggerfallQuestReferenceKind.Place:
                var location = DaggerfallRecordSource.LocationIndex(target.RegionIndex!.Value, target.LocationIndex!.Value);
                Assert.True(byFormId.ContainsKey(
                    ClassicFormIdScheme.Compose(DaggerfallRecordSource.LocationDomain, location)), where);
                break;
            case DaggerfallQuestReferenceKind.Sound:
                var sound = byFormId[ClassicFormIdScheme.Compose(DaggerfallRecordSource.SoundDomain,
                    (uint)target.SoundIndex!.Value)];
                Assert.Equal(reference.Value, sound.Fields["SoundId"]);
                break;
            case DaggerfallQuestReferenceKind.Movie:
                var movie = byFormId[ClassicFormIdScheme.Compose(DaggerfallRecordSource.VideoDomain,
                    (uint)target.FileIndex!.Value)];
                Assert.Equal(Path.GetFileNameWithoutExtension(target.Name), movie.EditorId);
                break;
            case DaggerfallQuestReferenceKind.Quest:
                Assert.Contains(ClassicRecordNaming.ToEditorId(target.Name), questNames);
                break;
        }
    }
}

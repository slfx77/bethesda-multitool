using BethesdaMultitool.Core.Formats.Bsa.Index;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Daggerfall.DaggerfallQbnFixture;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     The quest reference index on synthetic data: permanent places against MAPS.BSA by the exterior's and the
///     dungeon's own ids, NPCs against FACTION.TXT, sounds against the DAGGER.SND directory by id, and the file names
///     op 50 and op 8 format. Each test carries the near miss a plausible wrong lookup would get.
/// </summary>
public class DaggerfallQuestReferenceIndexTests
{
    /// <summary>
    ///     The fixture writes a dungeon header's id as its exterior's with bit 15 flipped (retail: exterior + 1).
    /// </summary>
    private const int DaggerfallDungeonId = 50026 ^ 0x8000;

    private static readonly string[] FactionText =
    [
        "#1", "name: Clavicus Vile", "", "#77", "name: The Guildmaster", "", "#77", "name: The Master of Initiates", "",
        "#393", "name: Lord Kilbar", ""
    ];

    /// <summary>A MAPS.BSA read from in-memory entries: the given regions, every other region authored empty.</summary>
    internal static DaggerfallMapsFile Maps(IReadOnlyDictionary<int, DaggerfallMapsFixture.Location[]> regions)
    {
        return DaggerfallMapsFile.FromEntries(name =>
        {
            var region = int.Parse(name[^3..], NumberStyles.None, CultureInfo.InvariantCulture);
            if (!regions.TryGetValue(region, out var locations))
            {
                return name.StartsWith("MAPDITEM", StringComparison.Ordinal) ? new byte[4] : [];
            }

            return name[..8] switch
            {
                "MAPNAMES" => DaggerfallMapsFixture.Names(locations),
                "MAPTABLE" => DaggerfallMapsFixture.Table(locations),
                "MAPPITEM" => DaggerfallMapsFixture.Exteriors(locations),
                _ => DaggerfallMapsFixture.Dungeons(locations)
            };
        });
    }

    /// <summary>Daggerfall in region 17: exterior id 50026 and a one-block dungeon.</summary>
    internal static DaggerfallMapsFixture.Location DaggerfallCity()
    {
        return DaggerfallMapsFixture.Make("Daggerfall", 26504, 36664, locationId: 50026, dungeonType: 2,
            dungeon: [new DaggerfallMapsFixture.DungeonBlock(0, 0, 1, 0, true)]);
    }

    /// <summary>FACTION.TXT as the game ships it: "#id" then "name:" lines, id 77 declared twice.</summary>
    internal static IReadOnlyDictionary<int, IReadOnlyList<string>> Factions()
    {
        return DaggerfallSaveVars.ParseFactionText(Encoding.ASCII.GetBytes(string.Join("\n", FactionText)));
    }

    private static DaggerfallQbnFile Decode(IReadOnlyList<byte[]> places, IReadOnlyList<byte[]> npcs,
        IReadOnlyList<byte[]> actions)
    {
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.Place] = places,
            [DaggerfallQbnSection.Npc] = npcs,
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
            [DaggerfallQbnSection.Action] = actions
        };
        return DaggerfallQbnFile.Parse(Build(sections), "TEST.QBN");
    }

    private static DaggerfallQuestReference At(IReadOnlyList<DaggerfallQuestReference> references, int action, int slot)
    {
        return Assert.Single(references,
            r => r.Section == DaggerfallQbnSection.Action && r.RecordIndex == action && r.Slot == slot);
    }

    [Fact]
    public void Places_NameTheExteriorAndTheDungeonByTheirOwnIds_AndListAnIdTwoLocationsShare()
    {
        var maps = Maps(new Dictionary<int, DaggerfallMapsFixture.Location[]>
        {
            [0] = [DaggerfallMapsFixture.Make("Alpha", 1280, 1280, locationId: 7)],
            [17] = [DaggerfallCity(), DaggerfallMapsFixture.Make("Betony Farm", 26600, 36000, 3, 7)]
        });
        var program = Decode(
            [
                Place(0, 0, 50026, 1, 0, Hash("castle")),
                Place(1, 0, DaggerfallDungeonId, 2, 0, Hash("crypt")),
                Place(2, 0, 1, 1, 0, Hash("farm")),
                Place(3, 0, 7, 1, 0, Hash("shared")),
                Place(4, 2, 0, -1, -1, Hash("remote"))
            ],
            [],
            [ActionRecord(51, 1, -1, Reference(9, 0))]);

        var references = DaggerfallQuestReferenceIndex.Create(maps).Resolve(program);

        // The four permanent places, in record order; a remote place carries no location id.
        Assert.Equal([0, 1, 2, 3], references.Select(r => r.RecordIndex));
        Assert.All(references, r => Assert.Equal(DaggerfallQuestReferenceKind.Place, r.Kind));
        Assert.All(references, r => Assert.Equal(DaggerfallQuestNameProvenance.GameData, r.Provenance));

        var exterior = references[0];
        Assert.Equal(DaggerfallQuestReferenceStatus.Named, exterior.Status);
        Assert.Equal("Daggerfall (exterior, Daggerfall region)", exterior.Text);
        Assert.Equal<int?>(17, Assert.Single(exterior.Targets).RegionIndex);
        Assert.Equal<int?>(0, exterior.Targets[0].LocationIndex);
        Assert.False(exterior.Targets[0].IsDungeon);
        Assert.Equal("L0 place 50026 = Daggerfall (exterior, Daggerfall region)", exterior.Summary);

        // The dungeon is found by the dungeon header's own id, never by the exterior's.
        var dungeon = references[1];
        Assert.Equal("Daggerfall (dungeon, Daggerfall region)", dungeon.Text);
        Assert.True(Assert.Single(dungeon.Targets).IsDungeon);

        // The near miss: 1 is Betony Farm's MAPNAMES index, not any location's id; a reader by index would name it.
        Assert.Equal(DaggerfallQuestReferenceStatus.Missing, references[2].Status);
        Assert.Equal("not in MAPS.BSA", references[2].Text);
        Assert.Equal("L2 place 1 (not in MAPS.BSA)", references[2].Summary);

        // An id two locations carry is listed, never resolved: nothing read says which one the game takes.
        var shared = references[3];
        Assert.Equal(DaggerfallQuestReferenceStatus.Ambiguous, shared.Status);
        Assert.Equal(2, shared.Targets.Count);
        Assert.Equal(
            "2 MAPS.BSA locations carry the id: Alpha (exterior, Alik'r Desert region); Betony Farm (exterior, Daggerfall region)",
            shared.Text);

        // Without MAPS.BSA every place is unavailable, not missing.
        Assert.All(DaggerfallQuestReferenceIndex.Empty.Resolve(program),
            r => Assert.Equal(DaggerfallQuestReferenceStatus.Unavailable, r.Status));
    }

    [Fact]
    public void Npcs_TakeEveryFactionTxtNameOfTheirId_AndOnlyKindsMinus1AndMinus8AreLookedUpAsIds()
    {
        var program = Decode(
            [],
            [
                Npc(0, 0x0001, -1, 77, Hash("guild")),
                Npc(1, 0x0001, -8, 393, Hash("lord")),
                Npc(2, 0x0001, -8, 5, Hash("ghost")),
                Npc(3, 0x0001, -2, 77, Hash("type")),
                Npc(4, 0x0001, 21, 77, Hash("questor"))
            ],
            [ActionRecord(51, 1, -1, Reference(9, 0))]);

        var references = DaggerfallQuestReferenceIndex.Create(factions: Factions()).Resolve(program);

        Assert.Equal([0, 1, 2, 3], references.Select(r => r.RecordIndex));
        Assert.Equal(
            [DaggerfallQuestReferenceKind.Faction, DaggerfallQuestReferenceKind.Individual,
                DaggerfallQuestReferenceKind.Individual, DaggerfallQuestReferenceKind.FactionType],
            references.Select(r => r.Kind));

        // Id 77 is declared twice; both names are kept, in file order (a first-name-wins map would drop the second).
        Assert.Equal("The Guildmaster / The Master of Initiates", references[0].Text);
        Assert.Equal<int?>(77, Assert.Single(references[0].Targets).FactionId);
        Assert.Equal("P1 individual 393 = Lord Kilbar", references[1].Summary);
        Assert.Equal(DaggerfallQuestReferenceStatus.Missing, references[2].Status);
        Assert.Equal("not in FACTION.TXT", references[2].Text);

        // The near miss: kind -2's value is a faction TYPE and kind 21 the questor; reading either as a faction id
        // would name both "The Guildmaster / The Master of Initiates". Kind -2 is looked up as a type (FACTION.TXT's
        // names are given here but not its types, so unavailable, and not "no FACTION.TXT"), the questor not at all.
        Assert.Equal("P3 faction type 77 (FACTION.TXT's types not read)", references[3].Summary);
        Assert.Empty(references[3].Targets);
        Assert.DoesNotContain(references, r => r.RecordIndex == 4);
    }

    [Fact]
    public void Sounds_ResolveById_TheFirstEntryCarryingTheIdWins()
    {
        // Entry 0 carries id 2 and entry 2 carries id 0, so a lookup by index and one by id disagree; id 220 is stored
        // twice, as retail stores it at entries 300 and 376.
        (uint Id, int Bytes)[] directory = [(2, 100), (220, 22050), (0, 11025), (220, 50)];
        var program = Decode(
            [],
            [],
            [
                ActionRecord(60, 2, -1, Reference(9, 0), Immediate(2)),
                ActionRecord(84, 4, -1, Reference(9, 0), Immediate(220), Immediate(5), Immediate(25)),
                ActionRecord(60, 2, -1, Reference(9, 0), Immediate(4)),
                ActionRecord(60, 1, -1, Reference(9, 0), Immediate(2))
            ]);

        var references = DaggerfallQuestReferenceIndex.Create(soundDirectory: directory).Resolve(program);

        // By id: entry 0 (100 bytes). By index, the near miss, it would be entry 2, id 0, a whole second long.
        var byId = At(references, 0, 1);
        Assert.Equal(DaggerfallQuestReferenceKind.Sound, byId.Kind);
        Assert.Equal("DAGGER.SND entry 0, 0.01 s", byId.Text);
        Assert.Equal<int?>(0, Assert.Single(byId.Targets).SoundIndex);

        // A repeated id: the first entry, as the engine's bsa_find returns it; the near miss (the last) is entry 3.
        var repeated = At(references, 1, 1);
        Assert.Equal<int?>(1, Assert.Single(repeated.Targets).SoundIndex);
        Assert.Equal("DAGGER.SND entry 1, 2.00 s; the id is also entry 3, and the engine plays the first", repeated.Text);
        Assert.Equal("#1 sound 220 = " + repeated.Text, repeated.Summary);

        // A missing id is reported with the engine's consequence.
        var missing = At(references, 2, 1);
        Assert.Equal(DaggerfallQuestReferenceStatus.Missing, missing.Status);
        Assert.Contains("internal error", missing.Text, StringComparison.Ordinal);

        // Slot 1 of action 3 is residue (the file stores one operand where COUNT.DAT gives two): not named. Op 84's
        // interval and chance slots are not sounds either.
        Assert.Equal(3, references.Count);

        // Without the directory (neither a loose nor a packed DAGGER.SND was read) every sound is unavailable.
        Assert.Equal("no DAGGER.SND", At(DaggerfallQuestReferenceIndex.Empty.Resolve(program), 0, 1).Text);
    }

    [Fact]
    public void MoviesAndQuests_AreTheFileNamesTheHandlersFormat_CheckedAgainstTheInstallsFiles()
    {
        var index = DaggerfallQuestReferenceIndex.Create(
            movieFileNames: ["DAG2.VID", "ANIM0007.VID", "anim0002.vid", "README.TXT"],
            questNames: ["S0000977", "S0000010", "S0000012", "$CUREVAM", "S000001", "S00000123"]);
        var program = Decode(
            [],
            [],
            [
                ActionRecord(50, 2, -1, Reference(9, 0), Immediate(7)),
                ActionRecord(50, 2, -1, Reference(9, 0), Immediate(3)),
                ActionRecord(8, 3, -1, Reference(9, 0), Immediate(977), Immediate(977)),
                ActionRecord(8, 3, -1, Reference(9, 0), Immediate(10), Immediate(15)),
                ActionRecord(8, 3, -1, Reference(9, 0), Immediate(20), Immediate(20)),
                ActionRecord(8, 3, -1, Reference(9, 0), Immediate(15), Immediate(10)),
                ActionRecord(8, 3, -1, Reference(9, 0), Immediate(123), Immediate(123))
            ]);

        var references = index.Resolve(program);

        // anim%04d.vid: ANIM0007.VID is the second VID in name order ignoring case (the DVID records' order), after
        // anim0002.vid; README.TXT is not a movie.
        var movie = At(references, 0, 1);
        Assert.Equal(DaggerfallQuestNameProvenance.ExecutableFormat, movie.Provenance);
        Assert.Equal("ANIM0007.VID", movie.Text);
        Assert.Equal<int?>(1, Assert.Single(movie.Targets).FileIndex);
        Assert.Equal("ANIM0003.VID, not in this install", At(references, 1, 1).Text);
        Assert.Contains("3 VID file(s)", index.Describe(), StringComparison.Ordinal);

        // s%07d.qbn for a number in [slot 1, slot 2]: one name, a range with the names the install holds, a missing
        // quest, and a range that runs backwards.
        var single = At(references, 2, 1);
        Assert.Equal((DaggerfallQuestReferenceStatus.Named, "S0000977"), (single.Status, single.Text));
        Assert.Equal("#2 quest 977 = S0000977", single.Summary);
        var range = At(references, 3, 1);
        Assert.Equal("S0000010..S0000015: S0000010, S0000012 in this install (2 of 6)", range.Text);
        Assert.Equal(["S0000010", "S0000012"], range.Targets.Select(t => t.Name));
        Assert.Equal("#3 quest 10..15 = " + range.Text, range.Summary);
        Assert.Equal("S0000020, not in this install", At(references, 4, 1).Text);
        Assert.Equal(DaggerfallQuestReferenceStatus.Missing, At(references, 5, 1).Status);

        // The near miss: S00000123 has eight digits, which %07d writes for 123 only as S0000123; it names no quest here.
        Assert.Equal("S0000123, not in this install", At(references, 6, 1).Text);
        Assert.Equal(7, references.Count);
    }

    [Fact]
    public void ForDataRoot_ReadsTheFilesBesideTheQuests_AndNotesWhatIsMissing()
    {
        var root = Path.Combine(Path.GetTempPath(), "bmt-df-references-" + Guid.NewGuid().ToString("N"));
        var packedOnly = Path.Combine(root, "cd");
        Directory.CreateDirectory(packedOnly);
        try
        {
            var regions = new Dictionary<int, IReadOnlyList<DaggerfallMapsFixture.Location>> { [17] = [DaggerfallCity()] };
            File.WriteAllBytes(Path.Combine(root, "MAPS.BSA"), DaggerfallMapsFixture.Archive(regions));
            File.WriteAllText(Path.Combine(root, "FACTION.TXT"), string.Join("\n", FactionText));
            File.WriteAllBytes(Path.Combine(root, "DAGGER.SND"),
                DaggerfallSoundFileTests.Archive((19, new byte[11025]), (386, new byte[22050])));
            // The index lists file names only: a movie's bytes are never read here.
            byte[] movie = [0x56, 0x49, 0x44];
            File.WriteAllBytes(Path.Combine(root, "ANIM0007.VID"), movie);
            File.WriteAllBytes(Path.Combine(root, "S0000977.QRC"),
                DaggerfallTextFixture.TextRsc((1000, DaggerfallTextFixture.Bytes("text"))));
            File.WriteAllBytes(Path.Combine(root, "MAGIC.DEF"),
                DaggerfallQuestValueNamesTests.MagicDef(("Silent %it", 0), ("The Masque of Clavicus", 1)));
            File.WriteAllBytes(Path.Combine(packedOnly, "PACKED.DAT"), movie);

            var index = DaggerfallQuestReferenceIndex.ForDataRoot(ArchiveReader.Opener, root);
            Assert.Empty(index.Notes);
            Assert.Equal(
                "MAPS.BSA (1 locations), FACTION.TXT (3 ids), DAGGER.SND (2 entries), 1 VID file(s), 1 quest " +
                "name(s), MAGIC.DEF (2 records), FALL.EXE tables (creatures, classes, items, buildings, knightly " +
                "orders)",
                index.Describe());

            var program = Decode(
                [Place(0, 0, 50026, 1, 0, Hash("castle"))],
                [Npc(0, 0x0001, -8, 393, Hash("lord"))],
                [
                    ActionRecord(84, 4, -1, Reference(9, 0), Immediate(386), Immediate(5), Immediate(25)),
                    ActionRecord(50, 2, -1, Reference(9, 0), Immediate(7)),
                    ActionRecord(8, 3, -1, Reference(9, 0), Immediate(977), Immediate(977))
                ]);
            Assert.All(index.Resolve(program),
                r => Assert.Equal(DaggerfallQuestReferenceStatus.Named, r.Status));
            Assert.Equal("DAGGER.SND entry 1, 2.00 s", At(index.Resolve(program), 0, 1).Text);

            // A data root whose PACKED.DAT no archive reader opens (three junk bytes): each missing file is noted, the
            // container's failure in words, and nothing is thrown. Near misses: a silent empty note for the container,
            // and "it holds no DAGGER.SND", which claims to know what a container nobody opened holds.
            var cd = DaggerfallQuestReferenceIndex.ForDataRoot(ArchiveReader.Opener, packedOnly);
            Assert.Equal(
                [
                    "no MAPS.BSA", "no FACTION.TXT", "PACKED.DAT does not read: no archive reader opens it",
                    "no MAGIC.DEF"
                ],
                cd.Notes);
            Assert.All(cd.Resolve(program).Take(3),
                r => Assert.Equal(DaggerfallQuestReferenceStatus.Unavailable, r.Status));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    /// <summary>
    ///     The 1.0 CD's shape: DAGGER.SND only inside PACKED.DAT. The directory is read out of the container in
    ///     memory, so op 84's sound 386 names the second entry, 22,050 samples at 11,025 Hz = 2.00 s, as the loose file
    ///     names it. Near miss: the reader that took the loose file only (a note and an unavailable sound).
    /// </summary>
    /// <summary>
    ///     A PACKED.DAT that opens and holds ARCH3D.BSA but no DAGGER.SND: the note says what the opened container
    ///     holds not. Near miss: "no archive reader opens it", the text of the other cause (the container opened).
    /// </summary>
    [Fact]
    public void ForDataRoot_NotesAPackedDatThatHoldsNoDaggerSnd()
    {
        var root = Path.Combine(Path.GetTempPath(), "bmt-df-references-nosnd-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllBytes(Path.Combine(root, "PACKED.DAT"), DaggerfallPackedArchiveTests.BuildContainer("ARENA2",
                [("ARCH3D.BSA", DaggerfallSoundFileTests.Archive((451, [0x11, 0x12])))]));

            var index = DaggerfallQuestReferenceIndex.ForDataRoot(ArchiveReader.Opener, root);

            Assert.Equal(
                ["no MAPS.BSA", "no FACTION.TXT", "PACKED.DAT does not read: it holds no DAGGER.SND", "no MAGIC.DEF"],
                index.Notes);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [Fact]
    public void ForDataRoot_ReadsDaggerSndOutOfPackedDat()
    {
        var root = Path.Combine(Path.GetTempPath(), "bmt-df-references-packed-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllBytes(Path.Combine(root, "PACKED.DAT"), DaggerfallPackedArchiveTests.BuildContainer("ARENA2",
                [("DAGGER.SND", DaggerfallSoundFileTests.Archive((19, new byte[11025]), (386, new byte[22050])))]));

            var index = DaggerfallQuestReferenceIndex.ForDataRoot(ArchiveReader.Opener, root);
            Assert.Equal(["no MAPS.BSA", "no FACTION.TXT", "no MAGIC.DEF"], index.Notes);
            Assert.Contains("DAGGER.SND (2 entries)", index.Describe(), StringComparison.Ordinal);

            var program = Decode(
                [],
                [],
                [ActionRecord(84, 4, -1, Reference(9, 0), Immediate(386), Immediate(5), Immediate(25))]);
            var sound = At(index.Resolve(program), 0, 1);
            Assert.Equal(DaggerfallQuestReferenceStatus.Named, sound.Status);
            Assert.Equal("DAGGER.SND entry 1, 2.00 s", sound.Text);
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }
}

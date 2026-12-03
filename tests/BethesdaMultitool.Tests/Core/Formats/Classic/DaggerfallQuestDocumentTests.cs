using BethesdaMultitool.Core.Formats.Bsa.Index;
using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Localization;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Daggerfall.DaggerfallQbnFixture;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     The quest page's document: every navigable reference inside the document's own domain and opening what its label
///     names, the rows inside Shared's budget, and every label a key of the English resources that formats with the
///     arguments the lowering passes.
/// </summary>
public class DaggerfallQuestDocumentTests
{
    private static readonly string[] Movies = ["ANIM0007.VID"];

    private static readonly string[] InstalledQuests = ["S0000977"];

    private static readonly string[] Starters = ["S0000002"];

    // The kitchen sink's task rows as the English resources word them: S0's steps #1, #2 and #3, then S1's #4, #5 and
    // #6, then S2's #7. A sound has one row (it opens its DSND record itself); a movie has its row and its record's; a
    // face has one row per sheet it may come from: P0 (a questor of either sex, its faction not stated) five, F0 (a
    // foe, creature 5, named by FALL.EXE's creature table) the four FACE sheets.
    private static readonly string[] TaskLinks =
    [
        "Task S0 · Sound 19 (action #1): DAGGER.SND entry 0, 1.00 s",
        "Task S0 · Sound 386 (action #2): not in DAGGER.SND; the engine stops with an internal error when sound is on",
        "Task S0 · Movie (action #3): ANIM0007.VID",
        "Task S0 · Movie record ANIM0007 (action #3)",
        "Task S1 · Action #4 starts quest S0000977",
        "Task S1 · Action #5 starts a quest: S0000030..S0000031, none in this install",
        "Task S1 · Face of P0:qgiver (action #6): FACE00I0.CIF (male, race byte 0)",
        "Task S1 · Face of P0:qgiver (action #6): FACE01I0.CIF (male, race byte 1)",
        "Task S1 · Face of P0:qgiver (action #6): FACE10I0.CIF (female, race byte 0)",
        "Task S1 · Face of P0:qgiver (action #6): FACE11I0.CIF (female, race byte 1)",
        "Task S1 · Face of P0:qgiver (action #6): KIDS00I0.CIF record 0 or 1 or 2 or 3, if the person belongs to " +
        "faction 514",
        "Task S2 · Face of F0=\"Sabretooth tiger\" (action #7): FACE00I0.CIF (male, race byte 0)",
        "Task S2 · Face of F0=\"Sabretooth tiger\" (action #7): FACE01I0.CIF (male, race byte 1)",
        "Task S2 · Face of F0=\"Sabretooth tiger\" (action #7): FACE10I0.CIF (female, race byte 0)",
        "Task S2 · Face of F0=\"Sabretooth tiger\" (action #7): FACE11I0.CIF (female, race byte 1)"
    ];

    // MarkerQuest's place rows: L0 to L3, their +8 words 0, 1, -1 and 7.
    private static readonly string[] MarkerRows =
    [
        "local building, type random, Quest marker",
        "remote dungeon, type 3, Quest item marker",
        "local dungeon, type random, Any quest marker",
        "remote building, type 2, marker selector 7, not -1, 0 or 1"
    ];

    private static readonly string[] FaceSheets =
        ["FACE00I0.CIF", "FACE01I0.CIF", "FACE10I0.CIF", "FACE11I0.CIF", "KIDS00I0.CIF"];

    private static readonly (uint Id, int Bytes)[] Sounds = [(19, 11025)];

    // Artificial presentation substitutions, not verified opcode roles.
    private static readonly (int Opcode, DaggerfallQuestOwnerRole Role)[] SyntheticRoles =
        [(51, DaggerfallQuestOwnerRole.Condition), (30, DaggerfallQuestOwnerRole.Sets)];

    private static DaggerfallQuestReferenceIndex Index()
    {
        return DaggerfallQuestReferenceIndex.Create(
            DaggerfallQuestReferenceIndexTests.Maps(new Dictionary<int, DaggerfallMapsFixture.Location[]>
            {
                [17] = [DaggerfallQuestReferenceIndexTests.DaggerfallCity()]
            }),
            DaggerfallQuestReferenceIndexTests.Factions(), Sounds, Movies, InstalledQuests);
    }

    /// <summary>
    ///     Four local and remote places, one per marker selector the page words (the word at +8: 0, 1, -1) and one
    ///     value no retail place holds (7), with the state and action a decoded program needs.
    /// </summary>
    internal static DaggerfallQuestFile MarkerQuest()
    {
        return DaggerfallQuestFile.Create("S0000098", null, Build(
            new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
            {
                [DaggerfallQbnSection.Place] =
                [
                    Place(0, 1, 0, -1, 0, Hash("inn")), Place(1, 2, 1, 3, 1, Hash("cave")),
                    Place(2, 1, 1, -1, -1, Hash("crypt")), Place(3, 2, 0, 2, 7, Hash("odd"))
                ],
                [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
                [DaggerfallQbnSection.Action] = [ActionRecord(51, 1, -1, Reference(9, 0))]
            }));
    }

    /// <summary>
    ///     A quest with one of nearly everything the page shows: every place scope, NPC kind and sex rule, item kind, foe
    ///     kind and timer kind, media, op 8 with and without a target, residue, a prompt, a log step, a rumor, a repeated,
    ///     an unused and a missing message, two variants and a macro that resolves and one that does not. P7's flags
    ///     (0x398C) carry every NPC flag part the row words: the mode bit, a stored face value and a bit no source names.
    /// </summary>
    private static DaggerfallQuestFile KitchenSink()
    {
        var placeMessages = Place(4, 2, 0, 2, 1, Hash("tavern"), 1017);
        BinaryPrimitives.WriteUInt16LittleEndian(placeMessages.AsSpan(0x14), 1016);
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.Item] =
            [
                Item(0, 0x02, -1, -1, Hash("gold1")), Item(1, 0x02, 500, 100, Hash("gold2")),
                Item(2, 0, 9, 5, Hash("letter"), 0, 1011), Item(3, 0, 4, -1, Hash("thing"), 1014, 1015)
            ],
            [DaggerfallQbnSection.Npc] =
            [
                Npc(0, 0x0000, 21, 0, Hash("qgiver")), Npc(1, 0x0201, 3, 0, Hash("guard")),
                Npc(2, 0x04FF, -1, 77, Hash("member")), Npc(3, 0x0601, -1, 5, Hash("stranger")),
                Npc(4, 0x0001, -2, 3, Hash("kind")), Npc(5, 0x0001, -8, 393, Hash("lord")),
                Npc(6, 0x0001, -8, 6, Hash("ghost")), Npc(7, 0x398C, -5, 2, Hash("odd"), 1012, 1013)
            ],
            [DaggerfallQbnSection.Place] =
            [
                Place(0, 0, 50026, 1, 0, Hash("castle")), Place(1, 0, 999, 1, 0, Hash("nowhere")),
                Place(2, 1, 0, -1, -1, Hash("shop")), Place(3, 2, 1, 3, 0, Hash("crypt")), placeMessages,
                Place(5, 7, 0, 0, 0, Hash("limbo"))
            ],
            [DaggerfallQbnSection.Clock] =
            [
                Clock(0, 0, 0, Hash("c0"), minutes: (60, 1500)), Clock(1, 0, 1, Hash("s5"), minutes: (2880, 0)),
                Clock(2, 0, 2, Hash("c2")), Clock(3, 0x200, 3, Hash("c3")), Clock(4, 0x100, 4, Hash("c4")),
                Clock(5, 0x10, 5, Hash("c5"), (0, 1)), Clock(6, 0, 9, Hash("lonely"))
            ],
            [DaggerfallQbnSection.Foe] = [Foe(0, 5, 2, Hash("rat")), Foe(1, 0x82, 1, Hash("mage"))],
            [DaggerfallQbnSection.State] =
            [
                State(0, false, 0, Hash("c0")), State(1, true, 7, Hash("s1")), State(2, false, 0, Hash("s2")),
                State(3, false, 0, Hash("s3")), State(4, false, 0, Hash("s4")), State(5, false, 0, Hash("s5"))
            ],
            [DaggerfallQbnSection.Action] =
            [
                ActionRecord(30, 3, -1, Absent(9), Reference(3, 0), Reference(4, 0)),
                ActionRecord(60, 2, -1, Reference(9, 0), Immediate(19)),
                ActionRecord(84, 4, -1, Reference(9, 0), Immediate(386), Immediate(5), Immediate(25)),
                ActionRecord(50, 2, -1, Reference(9, 0), Immediate(7)),
                ActionRecord(8, 3, -1, Reference(9, 1), Immediate(977), Immediate(977)),
                ActionRecord(8, 3, -1, Reference(9, 1), Immediate(30), Immediate(31)),
                ActionRecord(55, 2, -1, Reference(9, 1), Reference(3, 0)),
                ActionRecord(63, 2, -1, Reference(9, 2), Reference(7, 0)),
                ActionRecord(7, 2, -1, Reference(9, 2), Reference(9, 0), Reference(9, 1), Absent(9, -2), Immediate(5)),
                ActionRecord(29, 4, -1, Absent(9), Reference(9, 3), Reference(9, 4), Immediate(1021)),
                ActionRecord(23, 3, -1, Reference(9, 3), Immediate(1020), Absent(9)),
                ActionRecord(38, 2, -1, Reference(9, 3), Immediate(1022)),
                ActionRecord(51, 1, 1000, Reference(9, 0)),
                ActionRecord(51, 1, -1, Reference(9, 4)),
                ActionRecord(6, 1, -1, Absent(9, -2)),
                ActionRecord(65, 2, -1, Reference(9, 4), Immediate(-10)),
                ActionRecord(87, 5, -1, Reference(9, 4), Reference(7, 1), Immediate(50), Immediate(5), Immediate(10)),
                ActionRecord(12, 2, -1, Reference(9, 5), Reference(6, 0)),
                ActionRecord(51, 1, 1040, Reference(9, 5))
            ]
        };
        var qrc = DaggerfallTextFixture.TextRsc(
            (1000, DaggerfallTextFixture.Bytes("Will you help, _qgiver_?")),
            (1001, DaggerfallTextFixture.Bytes("Then go.")),
            (1002, DaggerfallTextFixture.Bytes("Good.")),
            (1006, DaggerfallTextFixture.Bytes("Farewell, _nobody_.")),
            (1011, DaggerfallTextFixture.Bytes("Dear friend.")),
            (1012, DaggerfallTextFixture.Bytes("Ask me anything.")),
            (1013, DaggerfallTextFixture.Bytes("Rumors.")),
            (1014, DaggerfallTextFixture.Bytes("Item one.")),
            (1015, DaggerfallTextFixture.Bytes("Item two.")),
            (1016, DaggerfallTextFixture.Bytes("Place one.")),
            (1017, DaggerfallTextFixture.Bytes("Place two.")),
            (1020, DaggerfallTextFixture.Bytes("Log entry.")),
            (1021, [.. "Yes or no?"u8, 0xFF, .. "Well?"u8]),
            (1022, DaggerfallTextFixture.Bytes("A rumor.")),
            (1023, DaggerfallTextFixture.Bytes("Nobody uses this.")),
            (1030, DaggerfallTextFixture.Bytes("First.")),
            (1030, DaggerfallTextFixture.Bytes("Second.")));
        return DaggerfallQuestFile.Create("K0C00Y21", qrc, Build(sections));
    }

    /// <summary>
    ///     A quest whose one face action (#0) adds the face of P1, while message 1000's macro names P0, whom no face
    ///     action names.
    /// </summary>
    private static DaggerfallQuestFile FaceOfAnotherQuest()
    {
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.Npc] = [Npc(0, 0x0001, 21, 0, Hash("qgiver")), Npc(1, 0x0201, 3, 0, Hash("guard"))],
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
            [DaggerfallQbnSection.Action] =
            [
                ActionRecord(55, 2, -1, Reference(9, 0), Reference(3, 1)), ActionRecord(51, 1, 1000, Reference(9, 0))
            ]
        };
        var qrc = DaggerfallTextFixture.TextRsc((1000, DaggerfallTextFixture.Bytes("Tell _qgiver_.")));
        return DaggerfallQuestFile.Create("S0000098", qrc, Build(sections));
    }

    /// <summary>Every row the document charges against Shared's budget, counted as StructuredDocument counts them.</summary>
    private static int Rows(StructuredDocument document)
    {
        return document.Facts.Count + document.Links.Count + document.Incoming.Count + document.Properties.Count +
               document.Sections.Sum(section => 1 + section.Properties.Count + section.Lines.Count);
    }

    private static string Describe(DaggerfallQuestLinkTarget target)
    {
        var culture = CultureInfo.InvariantCulture;
        return target.Kind switch
        {
            DaggerfallQuestLinkKind.Record => string.Create(culture, $"{target.RecordType} 0x{target.FormId:X8}"),
            DaggerfallQuestLinkKind.MapLocation => string.Create(culture,
                $"map {target.RegionIndex}/{target.LocationIndex}{(target.IsDungeon ? " dungeon" : " exterior")}"),
            DaggerfallQuestLinkKind.Asset => "asset " + target.FileName,
            _ => string.Create(culture, $"sound {target.SoundIndex}")
        };
    }

    private static List<DocumentText> Texts(StructuredDocument document)
    {
        var texts = new List<DocumentText> { document.Title };
        if (document.Caption is { } caption)
        {
            texts.Add(caption);
        }

        var properties = document.Facts.Concat(document.Properties)
            .Concat(document.Sections.SelectMany(section => section.Properties));
        texts.AddRange(properties.SelectMany(property => new[] { property.Name, property.Value }));
        texts.AddRange(document.Links.Concat(document.Incoming).Select(reference => reference.Label));
        texts.AddRange(document.Sections.Select(section => section.Title));
        texts.AddRange(document.Sections.SelectMany(section => section.Lines));
        texts.AddRange(new[] { document.Text, document.Note }.OfType<DocumentText>());
        return texts;
    }

    [Fact]
    public void Build_EveryNavigableReferenceIsAnOccurrenceOfTheDocumentsDomain_InTheOrderShown()
    {
        var view = DaggerfallQuestView.Build(KitchenSink(), Index());
        var source = new object();

        var page = DaggerfallQuestDocument.Build(view, source, 3, startedBy: Starters);
        var document = page.Document;

        Assert.Same(source, document.Domain.SourceIdentity);
        Assert.Equal(3, document.Domain.SourceGeneration);
        Assert.Equal("K0C00Y21", document.Domain.CatalogIdentity);
        Assert.Equal(DaggerfallQuestDocument.Provider, document.Domain.ProviderIdentity);
        Assert.Equal(page.Targets.Count, document.Domain.TargetCount);

        var navigable = document.Links.Concat(document.Incoming).Select(reference => reference.Target)
            .OfType<InspectionTarget>().ToList();
        Assert.All(navigable, target => Assert.Same(document.Domain, target.Domain));
        Assert.Equal(Enumerable.Range(0, page.Targets.Count), navigable.Select(target => target.OccurrenceIndex));

        // What each occurrence opens, in order: the exterior a permanent place names (its DLOC and its Maps entry; L1's
        // id is in no location, so it is shown only), then task S0's links in file order (#1's sound, which opens its
        // DSND record, #3's movie in Assets and its DVID record), then task S1's (#4's started quest's DQST, #6's five
        // face sheets in Assets), then task S2's (#7's four face sheets), then the quest that starts this one.
        var location = ClassicFormIdScheme.Compose(DaggerfallRecordSource.LocationDomain,
            DaggerfallRecordSource.LocationIndex(17, 0));
        string[] occurrences =
        [
            string.Create(CultureInfo.InvariantCulture, $"DLOC 0x{location:X8}"),
            "map 17/0 exterior",
            "sound 0",
            "asset ANIM0007.VID",
            string.Create(CultureInfo.InvariantCulture,
                $"DVID 0x{ClassicFormIdScheme.Compose(DaggerfallRecordSource.VideoDomain, 0):X8}"),
            string.Create(CultureInfo.InvariantCulture, $"DQST 0x{DaggerfallRecordSource.QuestFormId("S0000977"):X8}"),
            .. FaceSheets.Select(sheet => "asset " + sheet),
            .. FaceSheets.Take(4).Select(sheet => "asset " + sheet),
            string.Create(CultureInfo.InvariantCulture, $"DQST 0x{DaggerfallRecordSource.QuestFormId("S0000002"):X8}")
        ];
        Assert.Equal(string.Join(", ", occurrences), string.Join(", ", page.Targets.Select(Describe)));

        // Shown, not linked: L1 (not in MAPS.BSA), the four faction and individual NPCs (FACTION.TXT entries have no
        // record yet), the range no installed quest falls in and the sound DAGGER.SND does not hold. Every face sheet
        // link opens here: no host filter refused one.
        Assert.Equal(7, document.Links.Count(reference => reference.Target is null));

        // TargetOf answers for this document's occurrences and refuses another's.
        Assert.Equal(page.Targets[1], page.TargetOf(navigable[1]));
        var foreign = DaggerfallQuestDocument.Build(view, source, 3, startedBy: Starters);
        Assert.Throws<ArgumentException>(() => page.TargetOf(foreign.Document.Links.Select(r => r.Target)
            .OfType<InspectionTarget>().First()));
    }

    [Fact]
    public void Build_EveryRecordTargetIsARecordOfTheSameInstall()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "bmt-df-quest-document-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataRoot);
        try
        {
            var regions = new Dictionary<int, IReadOnlyList<DaggerfallMapsFixture.Location>>
            {
                [17] = [DaggerfallQuestReferenceIndexTests.DaggerfallCity()]
            };
            File.WriteAllBytes(Path.Combine(dataRoot, "MAPS.BSA"), DaggerfallMapsFixture.Archive(regions));
            File.WriteAllText(Path.Combine(dataRoot, "FACTION.TXT"), "#393\nname: Lord Kilbar\n");
            File.WriteAllBytes(Path.Combine(dataRoot, "DAGGER.SND"),
                DaggerfallSoundFileTests.Archive((19, new byte[11025])));
            File.WriteAllBytes(Path.Combine(dataRoot, "S0000020.QBN"), Build(
                new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
                {
                    [DaggerfallQbnSection.Npc] = [Npc(0, 0x0001, -8, 393, Hash("lord"))],
                    [DaggerfallQbnSection.Place] =
                    [
                        Place(0, 0, 50026, 1, 0, Hash("castle")), Place(1, 0, 50026 ^ 0x8000, 2, 0, Hash("crypt"))
                    ],
                    [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
                    [DaggerfallQbnSection.Action] =
                    [
                        ActionRecord(60, 2, -1, Reference(9, 0), Immediate(19)),
                        ActionRecord(8, 3, -1, Reference(9, 0), Immediate(977), Immediate(977))
                    ]
                }));
            File.WriteAllBytes(Path.Combine(dataRoot, "S0000020.QRC"),
                DaggerfallTextFixture.TextRsc((1000, DaggerfallTextFixture.Bytes("Go."))));
            File.WriteAllBytes(Path.Combine(dataRoot, "S0000977.QRC"),
                DaggerfallTextFixture.TextRsc((1000, DaggerfallTextFixture.Bytes("Started."))));
            File.WriteAllBytes(Path.Combine(dataRoot, "S0000002.QBN"), Build(
                new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
                {
                    [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
                    [DaggerfallQbnSection.Action] =
                        [ActionRecord(8, 3, -1, Reference(9, 0), Immediate(20), Immediate(20))]
                }));

            var records = new RecordCollection { Game = BethesdaGame.Daggerfall };
            DaggerfallRecordSource.Populate(dataRoot, records, TestContext.Current.CancellationToken);
            var index = DaggerfallQuestReferenceIndex.ForDataRoot(ArchiveReader.Opener, dataRoot);
            var views = DaggerfallQuestFile.EnumerateNames(dataRoot)
                .Select(name => DaggerfallQuestView.Build(DaggerfallQuestFile.Load(dataRoot, name), index)).ToList();
            var startedBy = DaggerfallQuestView.StartedBy(views);
            var view = Assert.Single(views, v => v.Quest.Name == "S0000020");

            var page = DaggerfallQuestDocument.Build(view, records, 1, startedBy: startedBy["S0000020"]);

            // Every record target is a record the install's analysis built, of the signature the target names: the
            // location (twice, exterior and dungeon), then task S0's started quest, then the starting quest.
            var byFormId = records.GenericRecords.ToDictionary(record => record.FormId);
            var recordTargets = page.Targets.Where(target => target.Kind == DaggerfallQuestLinkKind.Record).ToList();
            Assert.Equal("DLOC DLOC DQST DQST",
                string.Join(" ", recordTargets.Select(target => target.RecordType)));
            Assert.All(recordTargets, target => Assert.Equal(target.RecordType, byFormId[target.FormId].RecordType));
            Assert.Equal("S0000977", byFormId[recordTargets[2].FormId].EditorId);
            Assert.Equal("S0000002", byFormId[recordTargets[3].FormId].EditorId);

            // The map entries are the location's exterior and dungeon, by its MAPS.BSA keys.
            Assert.Equal("map 17/0 exterior, map 17/0 dungeon", string.Join(", ", page.Targets
                .Where(target => target.Kind == DaggerfallQuestLinkKind.MapLocation).Select(Describe)));

            // Task S0's sound is one row, and it opens the DSND record the install's analysis built for entry 0.
            var sound = Assert.Single(page.Targets, target => target.Kind == DaggerfallQuestLinkKind.Sound);
            Assert.Equal(0, sound.SoundIndex);
            var built = Assert.Single(records.GenericRecords,
                record => record.RecordType == DaggerfallRecordSource.SoundRecordType);
            Assert.Equal(built.FormId, sound.FormId);
            Assert.Equal(DaggerfallRecordSource.SoundRecordType, sound.RecordType);
            Assert.Equal("SOUND19", built.EditorId);
        }
        finally
        {
            Directory.Delete(dataRoot, true);
        }
    }

    /// <summary>
    ///     The Links list puts the places and people first, then each task's rows in the order the Tasks sections show
    ///     the groups, every step in file order and each row led by its task's title, a face's sheets in its step's
    ///     place (the quest view design's Q5 fallback). ⛔ Rivals: grouping by kind (every started quest, then every
    ///     sound and movie, then every record), and the face sheets listed once at the end for every face action.
    /// </summary>
    [Fact]
    public void Build_LinksAreGroupedByTask_AfterPlacesAndPeople()
    {
        var catalog = new EnglishCatalog();

        var page = DaggerfallQuestDocument.Build(DaggerfallQuestView.Build(KitchenSink(), Index()), new object(), 0,
            startedBy: Starters);
        var labels = page.Document.Links.Select(link => link.Label.Resolve(catalog)).ToList();

        // L0's record and map rows and L1's row, the four FACTION.TXT people, then task S0's, S1's and S2's 15 rows.
        Assert.Equal(22, labels.Count);
        Assert.All(labels.Take(3), label => Assert.StartsWith("Place L", label, StringComparison.Ordinal));
        Assert.All(labels.Skip(3).Take(4), label => Assert.StartsWith("Person P", label, StringComparison.Ordinal));
        Assert.Equal(TaskLinks, labels.Skip(7));
        Assert.DoesNotContain(labels, label => label.StartsWith("Face sheet ", StringComparison.Ordinal));
        Assert.Empty(catalog.Missing);
    }

    /// <summary>
    ///     A host's navigable filter keeps every row and its label, and drops only the refused link's occurrence: the
    ///     target table shrinks by one, the occurrences stay 0..n-1 in the order shown, and each opens what the same
    ///     row opened before. ⛔ Rivals: dropping the row, or filtering the rows but not the table (the indices shift).
    /// </summary>
    [Fact]
    public void Build_ANavigableFilter_KeepsTheRowAndDropsOnlyItsOccurrence()
    {
        var view = DaggerfallQuestView.Build(KitchenSink(), Index());
        var catalog = new EnglishCatalog();

        var all = DaggerfallQuestDocument.Build(view, new object(), 0, startedBy: Starters);
        var filtered = DaggerfallQuestDocument.Build(view, new object(), 0, startedBy: Starters,
            navigable: target => target.Kind != DaggerfallQuestLinkKind.Sound);

        Assert.Equal(all.Document.Links.Count, filtered.Document.Links.Count);
        var rows = all.Document.Links.Zip(filtered.Document.Links, (before, after) => (Before: before, After: after))
            .ToList();
        Assert.All(rows, row => Assert.Equal(row.Before.Label.Resolve(catalog), row.After.Label.Resolve(catalog)));
        var sound = Assert.Single(rows, row => row.Before.Target is { } target &&
                                               all.TargetOf(target).Kind == DaggerfallQuestLinkKind.Sound);
        Assert.Null(sound.After.Target);
        Assert.All(rows.Where(row => !ReferenceEquals(row.Before, sound.Before)),
            row => Assert.Equal(row.Before.Target is null, row.After.Target is null));

        Assert.Equal(all.Targets.Count - 1, filtered.Document.Domain.TargetCount);
        var navigable = filtered.Document.Links.Concat(filtered.Document.Incoming).Select(reference => reference.Target)
            .OfType<InspectionTarget>().ToList();
        Assert.Equal(Enumerable.Range(0, filtered.Targets.Count), navigable.Select(target => target.OccurrenceIndex));
        Assert.Equal(all.Targets.Where(target => target.Kind != DaggerfallQuestLinkKind.Sound).Select(Describe),
            navigable.Select(target => Describe(filtered.TargetOf(target))));
        // What the refused row would have opened is kept for the page's links note (sound 19 is DAGGER.SND entry 0);
        // nothing is refused without a filter.
        Assert.Empty(all.Refused);
        var refused = Assert.Single(filtered.Refused);
        Assert.Equal(DaggerfallQuestLinkKind.Sound, refused.Kind);
        Assert.Equal(0, refused.SoundIndex);
    }

    [Fact]
    public void Build_TheLargestShapes_StayFarInsideTheRowBudget()
    {
        // 135 actions over 50 tasks and 135 messages with two macros each: retail's largest program (K0C00Y06) has 135
        // actions in 50 tasks.
        var states = Enumerable.Range(0, 50)
            .Select(i => State(i, false, 0, Hash(string.Create(CultureInfo.InvariantCulture, $"s{i}")))).ToList();
        var actions = Enumerable.Range(0, 135)
            .Select(i => ActionRecord(51, 1, (short)(1000 + i), Reference(9, i % 50))).ToList();
        var qrc = DaggerfallTextFixture.TextRsc([
            .. Enumerable.Range(0, 135).Select(i => ((ushort)(1000 + i),
                (byte[]?)DaggerfallTextFixture.Bytes("Tell _qgiver_ about _castle_.")))
        ]);
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.Npc] = [Npc(0, 0x0001, 21, 0, Hash("qgiver"))],
            [DaggerfallQbnSection.Place] = [Place(0, 0, 50026, 1, 0, Hash("castle"))],
            [DaggerfallQbnSection.State] = states,
            [DaggerfallQbnSection.Action] = actions
        };
        var view = DaggerfallQuestView.Build(DaggerfallQuestFile.Create("S0000099", qrc, Build(sections)), Index());

        var document = DaggerfallQuestDocument.Build(view, new object(), 0).Document;

        Assert.Equal(50, view.Tasks.Count);
        Assert.All(view.Tasks, task => Assert.True(task.IsScattered));
        var rows = Rows(document);
        Assert.InRange(rows, 900, 2_000);
        Assert.True(rows < StructuredDocument.MaximumRows / 30);
    }

    [Fact]
    public void Build_EveryLabelIsAnEnglishResource_ThatFormatsWithTheArgumentsTheLoweringPasses()
    {
        var kitchen = KitchenSink();
        var undecodable = DaggerfallQuestFile.Create("bad", DaggerfallTextFixture.TextRsc(
            (1000, DaggerfallTextFixture.Bytes("Some text."))), new byte[64]);
        var textOnly = DaggerfallQuestFile.Create("P0B10L08", DaggerfallTextFixture.TextRsc(
            (1000, DaggerfallTextFixture.Bytes("Text alone."))), null);
        var refused = DaggerfallQuestFile.Create("N0C00Y01", null, Build(
            new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
            {
                [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
                [DaggerfallQbnSection.Action] = [ActionRecord(51, 1, -1, Reference(9, 0))]
            }));
        var documents = new[]
        {
            DaggerfallQuestDocument.Build(DaggerfallQuestView.Build(kitchen, Index()), new object(), 0,
                startedBy: Starters),
            DaggerfallQuestDocument.Build(DaggerfallQuestView.Build(kitchen), new object(), 0),
            DaggerfallQuestDocument.Build(
                DaggerfallQuestView.Build(DaggerfallQuestViewTests.GroupedQuest(), null,
                    new DaggerfallQuestRoles(SyntheticRoles)), new object(), 0),
            DaggerfallQuestDocument.Build(DaggerfallQuestView.Build(undecodable), new object(), 0),
            DaggerfallQuestDocument.Build(DaggerfallQuestView.Build(textOnly), new object(), 0),
            DaggerfallQuestDocument.Build(DaggerfallQuestView.Build(refused), new object(), 0,
                new DaggerfallQuestPairingNote("N0C00Y01", "P0B10L08", 2, 2)),
            // Four marker selectors, one of them a value no retail place holds (MarkerOther).
            DaggerfallQuestDocument.Build(DaggerfallQuestView.Build(MarkerQuest()), new object(), 0),
            // A child of faction 514, whose face comes from KIDS00I0 alone.
            DaggerfallQuestDocument.Build(DaggerfallQuestFacesTests.FacesQuest(), new object(), 0),
            // A macro naming a person no face action names, which the kitchen sink no longer has (MacroTarget).
            DaggerfallQuestDocument.Build(DaggerfallQuestView.Build(FaceOfAnotherQuest()), new object(), 0)
        };

        var catalog = new EnglishCatalog();
        var resolved = documents.SelectMany(page => Texts(page.Document)).Select(text => text.Resolve(catalog)).ToList();

        Assert.NotEmpty(resolved);
        Assert.Empty(catalog.Missing);

        // The documents use every key the lowering lists, and only those: so each listed key is held to the format
        // arguments it is really given, here.
        Assert.Equal(string.Join("\n", DaggerfallQuestDocument.ResourceKeys.Order(StringComparer.Ordinal)),
            string.Join("\n", catalog.Keys));
        Assert.All(DaggerfallQuestDocument.ResourceKeys, key =>
        {
            Assert.True(EnglishResources.All.TryGetValue(key, out var text), key);
            Assert.False(string.IsNullOrWhiteSpace(text), key);
            Assert.DoesNotContain((char)0x2014, text);
            Assert.DoesNotContain((char)0x2013, text);
        });
    }

    [Fact]
    public void Build_ATaskLineWordsSlot0ThroughTheRoleTable_AndTheListingIsTheText()
    {
        var quest = DaggerfallQuestViewTests.GroupedQuest();
        var catalog = new EnglishCatalog();

        var neutral = DaggerfallQuestDocument.Build(DaggerfallQuestView.Build(quest), new object(), 0).Document;
        var read = DaggerfallQuestDocument.Build(
            DaggerfallQuestView.Build(quest, null, new DaggerfallQuestRoles(SyntheticRoles)), new object(), 0).Document;

        string Line(StructuredDocument document, string title, int line)
        {
            var section = Assert.Single(document.Sections, s => s.Title.Resolve(catalog) == title);
            return section.Lines[line].Resolve(catalog);
        }

        // A task's own state in slot 0 is what the section's title says, so the neutral words are left out; a read role
        // is worded, and so is a negated state (#6 names not S2 under Task S2). The opcode number stays in the listing.
        Assert.Equal("#2 say", Line(neutral, "Task S1", 0));
        Assert.Equal("#2 say; while S1 is set", Line(read, "Task S1", 0));
        Assert.Equal("#6 say; owner not S2", Line(neutral, "Task S2", 1));

        // The always group's note line comes first, then its step: its absent slot 0 is the title's, unless a role is
        // read for the opcode.
        Assert.Equal("#0 place npc at; P0 -", Line(neutral, "Always: slot 0 absent", 1));
        Assert.Equal("#0 place npc at; sets -; P0 -", Line(read, "Always: slot 0 absent", 1));

        // The program listing is the document's text, and it carries the tasks section; the diagnostics are the note.
        Assert.Contains("tasks (3)", neutral.Text!.Resolve(catalog), StringComparison.Ordinal);
        Assert.StartsWith("TextMissing: no TEST0010.QRC", neutral.Note!.Resolve(catalog), StringComparison.Ordinal);
    }

    /// <summary>
    ///     A step's line on the page drops the opcode number and the empty list entries, and quotes its message whole on
    ///     one line, while the program listing keeps its technical form (op 52's five slots with their ~ entries, and the
    ///     message cut at 60 characters). ⛔ Rivals: the listing's 60-character excerpt on the page (the cut line the
    ///     looks of November 24 showed), or "op 52" left in the line.
    /// </summary>
    [Fact]
    public void Build_AStepLineQuotesItsMessageWhole_WithoutTheOpcodeNumber()
    {
        const string said = "I am the witch of the deep wood. So, you want the bow. It is true that I know where it " +
                            "lies, but nothing I know is free.";
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.State] =
                [State(0, false, 0, Hash("s0")), State(1, false, 0, Hash("s1")), State(2, false, 0, Hash("s2"))],
            [DaggerfallQbnSection.Action] =
            [
                ActionRecord(52, 5, 1000, Reference(9, 0), Reference(9, 1), Reference(9, 2), Absent(9, -2),
                    Absent(9, -2))
            ]
        };
        var quest = DaggerfallQuestFile.Create("TEST0021",
            DaggerfallTextFixture.TextRsc((1000, DaggerfallTextFixture.Bytes(said))), Build(sections));
        var catalog = new EnglishCatalog();

        var document = DaggerfallQuestDocument.Build(DaggerfallQuestView.Build(quest), new object(), 0).Document;

        var task = Assert.Single(document.Sections, section => section.Title.Resolve(catalog) == "Task S0");
        Assert.Equal("#0 when and; S1 S2; message 1000 \"" + said + "\"",
            Assert.Single(task.Lines).Resolve(catalog));
        var listing = document.Text!.Resolve(catalog);
        Assert.Contains("message 1000 \"" + said[..57] + "...\"", listing, StringComparison.Ordinal);
        Assert.Contains("S1 S2 ~ ~", listing, StringComparison.Ordinal);
    }

    [Fact]
    public void Build_ThePromptStepQuotesTheFullQuestion()
    {
        const string question = "What happens to this long question when the plain program listing cuts it?";
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
            [DaggerfallQbnSection.Action] =
                [ActionRecord(29, 4, -1, Reference(9, 0), Absent(9), Absent(9), Immediate(1025))]
        };
        var qrc = DaggerfallTextFixture.TextRsc((1025, DaggerfallTextFixture.Bytes(question)));
        var view = DaggerfallQuestView.Build(DaggerfallQuestFile.Create("TEST", qrc, Build(sections)));
        var document = DaggerfallQuestDocument.Build(view, new object(), 0).Document;
        var catalog = new EnglishCatalog();

        var task = Assert.Single(document.Sections, section => section.Title.Resolve(catalog) == "Task S0");
        Assert.Contains("message 1025 \"" + question + "\"", Assert.Single(task.Lines).Resolve(catalog),
            StringComparison.Ordinal);
        Assert.Contains("message 1025 \"" + question[..57] + "...\"", document.Text!.Resolve(catalog),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     An NPC row words the flags by the names the format notes give them and shows no flags word: the scope and the
    ///     sex are already in words, then the mode bit, the face value the game clears at load and, as stored, a bit no
    ///     source names. A place's word at +8 names the quest marker it selects (L3, 0: a quest marker). ⛔ Rivals: the
    ///     whole flags word in hex ("flags 0x0101" in the looks of November 24); the place's old "filter only locations
    ///     with flag 0x4000 set (the flag has no known name)".
    /// </summary>
    [Fact]
    public void Build_NpcFlagsAreWorded_AndNoRowShowsTheFlagsWord()
    {
        var catalog = new EnglishCatalog();

        var document = DaggerfallQuestDocument.Build(DaggerfallQuestView.Build(KitchenSink(), Index()), new object(), 0)
            .Document;

        var people = Assert.Single(document.Sections, section => section.Title.Resolve(catalog) == "People");
        var values = people.Properties.Select(property => property.Value.Resolve(catalog)).ToList();
        Assert.All(values, value => Assert.DoesNotContain("flags 0x", value, StringComparison.Ordinal));
        Assert.Contains("kind -5, value 2: a member of P2's faction; remote (scope byte 0x8C); either sex, chosen at " +
                        "random; mode bit set (what it does is not read yet); face value 3 stored in the file, which " +
                        "the game clears at load; other flag bits 0x0800, not named", values);
        // A people group names its building type (P1, kind 3); the near miss is the bare "people group 3".
        Assert.Contains(values, value => value.StartsWith("people group 3 = Banks; ", StringComparison.Ordinal));
        Assert.Contains(values, value => value.EndsWith(
            "female (both the female and the male flag are set; the game reads the female flag first)",
            StringComparison.Ordinal));
        var places = Assert.Single(document.Sections, section => section.Title.Resolve(catalog) == "Places");
        Assert.Contains(places.Properties,
            property => property.Value.Resolve(catalog) == "remote dungeon, type 3, Quest marker");
        Assert.DoesNotContain(places.Properties,
            property => property.Value.Resolve(catalog).Contains("filter", StringComparison.Ordinal));
        Assert.Empty(catalog.Missing);
    }

    /// <summary>
    ///     A local or remote place's word at +8 reads as the quest marker it selects (Foundation-aux's reading of
    ///     1.07's dungeon loop at 0x32C00 and building gate at 0x33921): 0 a quest marker, 1 a quest item marker, -1
    ///     any quest marker; 7, which no retail place holds, as stored with the three the game reads. Near misses: the
    ///     old "filter any location" and "filter only locations with flag 0x1000 set"; a bare "7"; "marker: Quest
    ///     marker" (the marker word twice).
    /// </summary>
    [Fact]
    public void Build_APlacesMarkerSelector_IsNamed()
    {
        var catalog = new EnglishCatalog();

        var document = DaggerfallQuestDocument.Build(DaggerfallQuestView.Build(MarkerQuest()), new object(), 0)
            .Document;

        var places = Assert.Single(document.Sections, section => section.Title.Resolve(catalog) == "Places");
        Assert.Equal(MarkerRows, places.Properties.Select(property => property.Value.Resolve(catalog)));
        Assert.Empty(catalog.Missing);
    }

    /// <summary>
    ///     A faction person's row and link carry its faction's name as the person's name (the owner's answer of
    ///     2026-11-23, ask-df-quest-display-20261123), and the row still says it is a member of the faction. Near
    ///     misses: the row named "P2" as before the answer, and P3, whose faction id FACTION.TXT lacks, named at all.
    /// </summary>
    [Fact]
    public void Build_AFactionPerson_IsNamedByItsFaction_OnItsRowAndItsLink()
    {
        var catalog = new EnglishCatalog();

        var document = DaggerfallQuestDocument.Build(DaggerfallQuestView.Build(KitchenSink(), Index()), new object(), 0)
            .Document;

        var people = Assert.Single(document.Sections, section => section.Title.Resolve(catalog) == "People");
        var names = people.Properties.Select(property => property.Name.Resolve(catalog)).ToList();
        var member = Assert.Single(people.Properties,
            property => property.Name.Resolve(catalog) == "P2=\"The Guildmaster / The Master of Initiates\"");
        Assert.Equal(
            "a member of FACTION.TXT faction 77 = The Guildmaster / The Master of Initiates; " +
            "local or remote, chosen at random; male", member.Value.Resolve(catalog));
        Assert.DoesNotContain("P2", names);
        Assert.Contains("P3", names);
        Assert.Contains(
            "Person P2=\"The Guildmaster / The Master of Initiates\": a member of FACTION.TXT faction 77 " +
            "(The Guildmaster / The Master of Initiates)", document.Links.Select(link => link.Label.Resolve(catalog)));
        Assert.Empty(catalog.Missing);
    }

    /// <summary>Resolves keys from the English resources, recording each key asked for and each one missing.</summary>
    private sealed class EnglishCatalog : IStringCatalog
    {
        public SortedSet<string> Keys { get; } = new(StringComparer.Ordinal);

        public SortedSet<string> Missing { get; } = new(StringComparer.Ordinal);

        public CultureInfo Culture => CultureInfo.InvariantCulture;

        public string GetString(string key)
        {
            Keys.Add(key);
            if (EnglishResources.All.TryGetValue(key, out var text))
            {
                return text;
            }

            Missing.Add(key);
            return key;
        }

        public string Format(string key, params object?[] arguments)
        {
            return string.Format(CultureInfo.InvariantCulture, GetString(key), arguments);
        }
    }

    [Fact]
    public void Build_RepeatedMessagesCannotExceedTheAggregateDocumentBudget()
    {
        var qrc = DaggerfallTextFixture.TextRsc(Enumerable.Range(0, 80)
            .Select(_ => ((ushort)1011, (byte[]?)DaggerfallTextFixture.Bytes("Repeated wording."))).ToArray());
        var sections = new Dictionary<DaggerfallQbnSection, IReadOnlyList<byte[]>>
        {
            [DaggerfallQbnSection.State] = [State(0, false, 0, Hash("s0"))],
            [DaggerfallQbnSection.Action] = Enumerable.Range(0, 1000)
                .Select(_ => ActionRecord(51, 1, 1011, Reference(9, 0))).ToArray()
        };
        var quest = DaggerfallQuestFile.Create("test0019", qrc, Build(sections));
        Assert.NotNull(quest.Program);
        var view = DaggerfallQuestView.Build(quest);
        Assert.Equal(80, view.Messages.Count);
        Assert.Equal(1000, view.Messages[0].Uses.Count);

        // Each message section is below the limit; their repeated uses exceed the aggregate budget.
        Assert.Throws<ArgumentOutOfRangeException>(() => DaggerfallQuestDocument.Build(view, new object(), 0));
    }

    [Fact]
    public void Build_IncomingLinksStopAtTheBudgetBeforeEnumeratingUnboundedInput()
    {
        var view = DaggerfallQuestView.Build(DaggerfallQuestFile.Create("test0020", null, []));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DaggerfallQuestDocument.Build(view, new object(), 0, startedBy: new ExcessiveStartedBy()));
    }

    private sealed class ExcessiveStartedBy : IReadOnlyList<string>
    {
        public int Count => int.MaxValue;

        public string this[int index] => "S0000001";

        public IEnumerator<string> GetEnumerator()
        {
            for (var index = 0; index <= StructuredDocument.MaximumRows; index++)
            {
                yield return "S0000001";
            }

            throw new InvalidOperationException("The document did not stop enumerating at its row limit.");
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>
    ///     A face action's sheets are named where its person or foe is shown: a row under the person's or the foe's own
    ///     row with every sheet the game may draw from and how it picks among them, and the macro of a message that
    ///     names the person, which points to that action. ⛔ Near misses: a face row for a person no face action names
    ///     (P1..P7), KIDS00I0 offered to a foe, a single sheet claimed for a questor whose sex the record leaves to
    ///     chance, and a macro pointed to the face action of another person.
    /// </summary>
    [Fact]
    public void Build_AFaceAction_IsNamedOnItsPersonsRow_ItsFoesRow_AndWhereAMessageNamesThePerson()
    {
        var catalog = new EnglishCatalog();

        var document = DaggerfallQuestDocument.Build(DaggerfallQuestView.Build(KitchenSink(), Index()), new object(), 0)
            .Document;

        List<(string Name, string Value)> SectionRows(string title)
        {
            var section = Assert.Single(document.Sections, candidate => candidate.Title.Resolve(catalog) == title);
            return [.. section.Properties.Select(row => (row.Name.Resolve(catalog), row.Value.Resolve(catalog)))];
        }

        var people = SectionRows("People");
        var face = Assert.Single(people, row => row.Name.StartsWith("Face (action", StringComparison.Ordinal));
        Assert.Equal("Face (action #6)", face.Name);
        Assert.Equal("P0:qgiver", people[people.IndexOf(face) - 1].Name);
        Assert.StartsWith(
            "FACE00I0.CIF (male, race byte 0) or FACE01I0.CIF (male, race byte 1) or FACE10I0.CIF (female, race " +
            "byte 0) or FACE11I0.CIF (female, race byte 1), one of images 0 to 9 at random; KIDS00I0.CIF record 0 or " +
            "1 or 2 or 3, if the person belongs to faction 514; op 55 adds the face", face.Value,
            StringComparison.Ordinal);

        var foes = SectionRows("Foes");
        Assert.Equal<string>(["F0=\"Sabretooth tiger\"", "Face (action #7)", "F1=\"Battlemage\""],
            foes.Select(row => row.Name));
        Assert.StartsWith("FACE00I0.CIF (male, race byte 0) or FACE01I0.CIF (male, race byte 1) or FACE10I0.CIF " +
                          "(female, race byte 0) or FACE11I0.CIF (female, race byte 1), one of images 0 to 9 at " +
                          "random; op 63 adds the face", foes[1].Value, StringComparison.Ordinal);
        Assert.DoesNotContain("KIDS00I0", foes[1].Value, StringComparison.Ordinal);

        var offer = SectionRows("Message 1000");
        Assert.Equal("P0:qgiver (mode 0x00); face added by action #6",
            Assert.Single(offer, row => row.Name == "_qgiver_").Value);
        // A macro naming nothing, or naming someone without a face, keeps its old words, even in a quest whose face
        // action adds another person's face.
        Assert.Equal("names no item, place, NPC, foe or clock (mode 0x00)",
            Assert.Single(SectionRows("Message 1006"), row => row.Name == "_nobody_").Value);
        var other = DaggerfallQuestDocument.Build(DaggerfallQuestView.Build(FaceOfAnotherQuest()), new object(), 0)
            .Document;
        var named = Assert.Single(other.Sections, section => section.Title.Resolve(catalog) == "Message 1000");
        Assert.Equal("P0:qgiver (mode 0x00)",
            Assert.Single(named.Properties, row => row.Name.Resolve(catalog) == "_qgiver_").Value.Resolve(catalog));
        Assert.Empty(catalog.Missing);
    }

    /// <summary>
    ///     What a person's record states narrows the face links, one per sheet: a woman of faction 40 links her two
    ///     sheets, a boy of faction 514 KIDS00I0 alone (records 0 and 2, f + 2r). A host whose tree lacks a sheet keeps
    ///     its rows, display-only, and refuses each of them (Q4c: availability through the live source). ⛔ Near misses:
    ///     a man's sheet linked for the woman, a FACE sheet for the child, records 0 and 1 (2f + r), and a refused row
    ///     dropped.
    /// </summary>
    [Fact]
    public void Build_AStatedSexAndFaction_NarrowTheFaceLinks_AndAHostRefusesTheSheetsItsTreeLacks()
    {
        var catalog = new EnglishCatalog();
        var view = DaggerfallQuestFacesTests.FacesQuest();

        var all = DaggerfallQuestDocument.Build(view, new object(), 0);
        var filtered = DaggerfallQuestDocument.Build(view, new object(), 0,
            navigable: target => target.FileName != "FACE11I0.CIF");

        var labels = all.Document.Links.Select(link => link.Label.Resolve(catalog)).ToList();
        Assert.Equal<string>(
        [
            "Task S0 · Face of P0 (action #0): FACE10I0.CIF (female, race byte 0)",
            "Task S0 · Face of P0 (action #0): FACE11I0.CIF (female, race byte 1)",
            "Task S0 · Face of P1 (action #1): KIDS00I0.CIF record 0 or 2 (a person of faction 514)"
        ], labels.Take(3));
        Assert.Equal(19, labels.Count);
        Assert.All(all.Targets, target => Assert.Equal(DaggerfallQuestLinkKind.Asset, target.Kind));
        Assert.Equal(19, all.Targets.Count);

        Assert.Equal(all.Document.Links.Count, filtered.Document.Links.Count);
        Assert.Equal(5, filtered.Refused.Count);
        Assert.All(filtered.Refused, target => Assert.Equal("FACE11I0.CIF", target.FileName));
        Assert.Equal(14, filtered.Targets.Count);
        Assert.DoesNotContain(filtered.Targets, target => target.FileName == "FACE11I0.CIF");
        Assert.All(filtered.Document.Links.Where(link => link.Label.Resolve(catalog).Contains("FACE11I0.CIF",
            StringComparison.Ordinal)), link => Assert.Null(link.Target));
        Assert.Empty(catalog.Missing);
    }
}

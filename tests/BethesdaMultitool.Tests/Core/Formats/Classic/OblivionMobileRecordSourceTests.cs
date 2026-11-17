using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Formats.Travels;
using BethesdaMultitool.Tests.Core.Media.Sprite;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Synthetic coverage for <see cref="OblivionMobileRecordSource" />: a hand-built install of a
///     tile map, an atlas, three scripts and two lang tables, mounted through
///     <see cref="LooseFileSystem" /> exactly as a JAR mount would be.
///     <para>
///         The interesting behaviour is not the field copying — it is the three joins the record
///         source has to perform because no single file carries them: a map learns its atlas from a
///         script's LOADMAP pair, a script learns its lang overlay from whichever script LOADSCR'd
///         it, and an atlas learns its frames overhang from the PNG's IHDR. Each has its own test,
///         plus the two ways this source is meant to fail loudly (a hashed stem collision and a
///         lang id outside the record key's budget).
///     </para>
/// </summary>
public sealed class OblivionMobileRecordSourceTests : IDisposable
{
    /// <summary>
    ///     Two stems whose <see cref="ClassicNameHash" /> values agree in the low 23 bits — the
    ///     width the geometry domain leaves below its family tag. Found by exhaustive search over
    ///     short names, so this is a real collision rather than a mocked one.
    /// </summary>
    private const string CollidingStemA = "yx";

    private const string CollidingStemB = "d0u";

    /// <summary>The <c>File</c> of each text record of the two-table binary install, in record order.</summary>
    private static readonly string[] BinaryTableFiles = ["lang_0.dat", "lang_0.dat", "lang_3.dat", "lang_3.dat"];

    /// <summary>The text records of the single <c>lang.dat</c> install: keyed by 1-based record position.</summary>
    private static readonly string[] SingleTableEditorIds = ["Lang0_1", "Lang0_2"];

    /// <summary>The ids the single <c>lang.dat</c> install stores, which its engine never reads.</summary>
    private static readonly int[] SingleTableStoredIds = [0, 5];

    /// <summary>The first text byte of each record of the single <c>lang.dat</c> install.</summary>
    private static readonly int[] SingleTableOffsets = [6, 15];

    /// <summary>
    ///     The instruction lines of <c>child.scr</c> in the listing test: MSG lang 11 at 7 and MSG lang 42 at 13 (6 bytes
    ///     each: 27, then F0 0B or F0 2A, then seconds, color and position 0), RET at 19.
    /// </summary>
    private static readonly string[] ChildListingLines =
    [
        "      7  MSG          text=lang 11 \"Base\", seconds=0, color=0 (black), position=0 (bottom line, centered)",
        "     13  MSG          text=lang 42 \"Overlay line\", seconds=0, color=0 (black), position=0 (bottom line, centered)",
        "     19  RET"
    ];

    /// <summary>A line break, for the multi-line fields of the conversation records.</summary>
    private const char LineBreak = (char)10;

    /// <summary>The Starts field of a level start.</summary>
    private const string LevelStartLine =
        "level start: the loader CALLs label 1; always, once each time the script is loaded";

    /// <summary>The AuditConfidence field of a conversation record of the 2006-7-14 build.</summary>
    private const string EnglishAudit =
        """Read (docs/formats/reference/travels-mobile.md, Oblivion mobile: conversations): no jump or condition exists, so these lines come in this order whenever the start runs; SAY and SAYAT wait for FIRE, MSG does not; the speaker rules of SAY and SAYAT. Inferred: that one start's lines are one exchange; a speaker taken from level start or from another start (play decides which runs first); the join ": " between a name and its text.""";

    /// <summary>The OMCV records of the conversation install, in ordinal order.</summary>
    private static readonly string[] ConversationEditorIds =
        ["a_Conversation01", "a_Conversation02", "b_Conversation02", "b_Conversation03"];

    /// <summary>The scripts of the miniature install that reach no dialog line.</summary>
    private static readonly string[] ScriptsWithoutConversations = ["startup", "child", "demo"];

    /// <summary>
    ///     a.scr: label 1 at 10: SPAWN lang 10 slot 1 at 10, TRIGRECT (2,3)..(4,5) enter 0 leave 0 action 2 at 19, SPAWN
    ///     lang 11 slot 1 at 27, STATE0 36, SAYAT 1 icon 0 lang 1 at 37, RET 42; label 2 at 46: SAYAT 1 icon 0 lang 7 at
    ///     46, RET 51 (52 bytes). The span is 9 cells and label 2 writes none.
    /// </summary>
    private static readonly byte[] ConversationScriptA = OblivionMobileScriptBytes.Build(
    [
        OblivionMobileScriptBytes.Chunk(1,
        [
            .. OblivionMobileScriptBytes.Spawn(0xF00A, 1, 1, 0, 0), 0x32, 0x02, 0x03, 0x04, 0x05, 0x00, 0x00, 0x02,
            .. OblivionMobileScriptBytes.Spawn(0xF00B, 1, 1, 0, 0), 0x0C, 0x35, 0x01, 0x00, 0xF0, 0x01, 0x02
        ]),
        OblivionMobileScriptBytes.Chunk(2, 0x35, 0x01, 0x00, 0xF0, 0x07, 0x02)
    ]);

    /// <summary>
    ///     b.scr: label 1 at 13: TRIGRECT (6,8)..(7,10) action 2 at 13, TRIGRECT (1,1)..(1,1) action 3 at 21, STATE0 29,
    ///     RET 30; label 2 at 34: TRIGRECTCLR (6,9)..(7,10) at 34, SAY lang 4 at 39, RET 42; label 3 at 46: TRIGCELLCLR
    ///     (1,1) at 46, TRIGRECTCLR (6,8)..(7,8) at 49, SAY lang 5 at 54, RET 57 (58 bytes). Label 2's own walk clears 4 of
    ///     its 6 cells, (6,8) and (7,8) stay; label 3's clears its one cell.
    /// </summary>
    private static readonly byte[] ConversationScriptB = OblivionMobileScriptBytes.Build(
    [
        OblivionMobileScriptBytes.Chunk(1, 0x32, 0x06, 0x08, 0x07, 0x0A, 0x00, 0x00, 0x02, 0x32, 0x01, 0x01, 0x01, 0x01,
            0x00, 0x00, 0x03, 0x0C, 0x02),
        OblivionMobileScriptBytes.Chunk(2, 0x33, 0x06, 0x09, 0x07, 0x0A, 0x03, 0xF0, 0x04, 0x02),
        OblivionMobileScriptBytes.Chunk(3, 0x1B, 0x01, 0x01, 0x33, 0x06, 0x08, 0x07, 0x08, 0x03, 0xF0, 0x05, 0x02)
    ]);

    /// <summary>
    ///     c.scr's code, one label at 7: STATE0 7, SPAWN lang 10 slot 1 at 8, DESPAWN 1 at 17, SAYAT 1 icon 0 lang 1 at 19,
    ///     SAYAT 3 icon 5 lang 1 at 24, RET 29.
    /// </summary>
    private static readonly byte[] EmptySlotCode =
    [
        0x0C, .. OblivionMobileScriptBytes.Spawn(0xF00A, 1, 1, 0, 0), 0x14, 0x01, 0x35, 0x01, 0x00, 0xF0, 0x01, 0x35,
        0x03, 0x05, 0xF0, 0x01, 0x02
    ];

    /// <summary>d.scr's code, one label at 7: STATE0 7, SAY lang 7 at 8, CALL 5 at 11, SAY lang 1 at 13, RET 16.</summary>
    private static readonly byte[] MissingCallCode = [0x0C, 0x03, 0xF0, 0x07, 0x17, 0x05, 0x03, 0xF0, 0x01, 0x02];

    /// <summary>e.scr's code, one label at 7: CALL 5 at 7, RET 9.</summary>
    private static readonly byte[] MissingCallOnlyCode = [0x17, 0x05, 0x02];

    /// <summary>a's level start's Lines: the STATE0 marker (a has another start), then Jauffre, placed at 27, says lang 1.</summary>
    private static readonly string LinesOfLevelStartOfA =
        "   (STATE0 at 36, label 1: from here on another start of this script can run whole between two lines)"
        + LineBreak + """1. Jauffre: "First"  [SAYAT at 37, label 1, lang 1; slot 1 (SPAWN at 27)]""";

    /// <summary>a's start 2's Lines: the slot as the level start left it (Jauffre, not Martin of the arming time).</summary>
    private const string LinesOfActionStartOfA =
        """1. Jauffre: "Second"  [SAYAT at 46, label 2, lang 7; slot 1 as placed at level start (SPAWN at 27)]""";

    /// <summary>a's level start: the STATE0 marker (a has another start), then Jauffre, placed at 27, says lang 1.</summary>
    private static readonly (string Key, object Value)[] LevelStartOfA =
    [
        ("Script", "a.scr"),
        ("StartLabel", 1),
        ("Starts", LevelStartLine),
        ("Repeatable", "once each time the script is loaded"),
        ("DialogLines", 1),
        ("Prompts", 0),
        ("Pages", 0),
        ("Speakers", "Jauffre"),
        ("Lines", LinesOfLevelStartOfA),
        ("Labels", "1"),
        ("End", "returns: RET at 42 (label 1)"),
        ("BetweenLines",
            "before STATE0 at 36 (label 1) nothing; after it, another start of this script can run whole between two lines (depends on play)"),
        ("AuditConfidence", EnglishAudit)
    ];

    /// <summary>a's start 2: the slot as the level start left it (Jauffre, not Martin of the arming time).</summary>
    private static readonly (string Key, object Value)[] ActionStartOfA =
    [
        ("Script", "a.scr"),
        ("StartLabel", 2),
        ("Starts",
            "the action key on cells (2,3)..(4,5): action label of TRIGRECT at 19 (label 1), set on the level start's walk; each time the player presses the action key while on these cells; repeatable: its walk leaves its 9 cells set (another start may clear them: depends on play)"),
        ("Repeatable", "yes"),
        ("DialogLines", 1),
        ("Prompts", 0),
        ("Pages", 0),
        ("Speakers", "Jauffre"),
        ("Lines", LinesOfActionStartOfA),
        ("Labels", "2"),
        ("End", "returns: RET at 51 (label 2)"),
        ("BetweenLines", "nothing: this script sets no other event start"),
        ("AuditConfidence", EnglishAudit)
    ];

    /// <summary>b's start 2: its own walk clears 4 of its 6 cells.</summary>
    private static readonly (string Key, object Value)[] PartlyRepeatableStartOfB =
    [
        ("Script", "b.scr"),
        ("StartLabel", 2),
        ("Starts",
            "the action key on cells (6,8)..(7,10): action label of TRIGRECT at 13 (label 1), set on the level start's walk; each time the player presses the action key while on these cells; repeatable on 2 of 6 cells, (6,8), (7,8): its walk clears the others (TRIGRECTCLR at 34)"),
        ("Repeatable", "yes, on 2 of 6 cells"),
        ("DialogLines", 1),
        ("Prompts", 0),
        ("Pages", 0),
        ("Speakers", "Wesley"),
        ("Lines", """1. Wesley: "Wesley: Hi"  [SAY at 39, label 2, lang 4; the text before its first colon]"""),
        ("Labels", "2"),
        ("End", "returns: RET at 42 (label 2)"),
        ("BetweenLines", "another start of this script can run whole between two of these lines (depends on play)"),
        ("AuditConfidence", EnglishAudit)
    ];

    /// <summary>b's start 3: its own walk clears its one cell, and its SAY has no colon.</summary>
    private static readonly (string Key, object Value)[] OnceStartOfB =
    [
        ("Script", "b.scr"),
        ("StartLabel", 3),
        ("Starts",
            "the action key on cell (1,1): action label of TRIGRECT at 21 (label 1), set on the level start's walk; each time the player presses the action key while on this cell; once per load of the script: its walk clears its cell (TRIGCELLCLR at 46)"),
        ("Repeatable", "once per load of the script"),
        ("DialogLines", 1),
        ("Prompts", 0),
        ("Pages", 0),
        ("Speakers", "(none)"),
        ("Lines", """1. (no name): "Bye"  [SAY at 54, label 3, lang 5; SAY with no colon in the text]"""),
        ("Labels", "3"),
        ("End", "returns: RET at 57 (label 3)"),
        ("BetweenLines", "another start of this script can run whole between two of these lines (depends on play)"),
        ("AuditConfidence", EnglishAudit)
    ];

    /// <summary>c's level start: two SAYAT on empty slots, two defects, the Defects field before AuditConfidence.</summary>
    private static readonly (string Key, object Value)[] EmptySlotStartOfC =
    [
        ("Script", "c.scr"),
        ("StartLabel", 1),
        ("Starts", LevelStartLine),
        ("Repeatable", "once each time the script is loaded"),
        ("DialogLines", 2),
        ("Prompts", 0),
        ("Pages", 0),
        ("Speakers", "(none)"),
        ("Lines",
            """1. (not known): "First"  [SAYAT at 19, label 1, lang 1; slot 1: emptied by DESPAWN at 17, nothing fills it again on this walk (the game would fault here, Inferred)]"""
            + LineBreak
            + """2. (not known): "First"  [SAYAT at 24, label 1, lang 1; slot 3: nothing on this walk fills it (with icon 5 the game keeps the name and camera of before, Inferred)]"""),
        ("Labels", "1"),
        ("End", "returns: RET at 29 (label 1)"),
        ("BetweenLines", "nothing: this script sets no other start"),
        ("Defects",
            "SAYAT at 19 (label 1) on slot 1, which DESPAWN at 17 emptied and nothing on this walk fills again"
            + LineBreak
            + "SAYAT at 24 (label 1) on slot 3, which nothing on this walk fills, and no other start fills"),
        ("AuditConfidence", EnglishAudit)
    ];

    private readonly List<string> _roots = [];

    public void Dispose()
    {
        foreach (var root in _roots)
        {
            try
            {
                Directory.Delete(root, true);
            }
            catch (IOException)
            {
                // A leftover temp tree is not worth failing a test over.
            }
        }
    }

    /// <summary>
    ///     The whole install, one record per level stem, atlas, script and lang record: 1 + 1 + 3 +
    ///     4 here, in the three reserved domains and nowhere else.
    /// </summary>
    [Fact]
    public void SyntheticInstall_EmitsOneRecordPerMapAtlasScriptAndLangString()
    {
        var records = Populate(BuildInstall());

        Assert.Equal(1, Count(records, OblivionMobileRecordSource.TileMapRecordType));
        Assert.Equal(1, Count(records, OblivionMobileRecordSource.AtlasRecordType));
        Assert.Equal(3, Count(records, OblivionMobileRecordSource.ScriptRecordType));
        Assert.Equal(4, Count(records, OblivionMobileRecordSource.TextRecordType));
        Assert.Equal(9, records.GenericRecords.Count);
        Assert.All(records.GenericRecords, r => Assert.InRange(
            ClassicFormIdScheme.DomainOf(r.FormId),
            OblivionMobileRecordSource.FirstDomain,
            OblivionMobileRecordSource.LastDomain));
    }

    /// <summary>
    ///     The map record's geometry, and the two facts it can only get from the scripts: which
    ///     atlas draws it and which scripts name it. Every tile id it uses must resolve in that
    ///     atlas — that cross-check is the point of pairing them at all.
    /// </summary>
    [Fact]
    public void TileMapRecord_CarriesGeometryPairingAndNamingScripts()
    {
        var record = Single(Populate(BuildInstall()), OblivionMobileRecordSource.TileMapRecordType);

        Assert.Equal("demo", record.EditorId);
        Assert.Equal("demo.jtm", Field<string>(record, "File"));
        Assert.Equal(2, Field<int>(record, "Width"));
        Assert.Equal(1, Field<int>(record, "Height"));
        Assert.Equal(2, Field<int>(record, "Cells"));
        Assert.Equal(2, Field<int>(record, "Layers"));
        Assert.Equal(1, Field<int>(record, "BlockedCells"));
        Assert.Equal(1, Field<int>(record, "OpenCells"));
        Assert.Equal("0=1, 1=1", Field<string>(record, "Passability"));
        Assert.Equal(1, Field<int>(record, "DistinctTileIds"));
        Assert.Equal("5", Field<string>(record, "TileIds"));
        Assert.Equal(1, Field<int>(record, "PlacedTiles"));
        Assert.Equal("demo.cml", Field<string>(record, "Atlas"));
        Assert.Equal("/sheet.png", Field<string>(record, "PrimarySheet"));
        Assert.Equal(0, Field<int>(record, "UnresolvedTileIds"));
        Assert.Equal("demo (27 B)", Field<string>(record, "Scripts"));
    }

    /// <summary>
    ///     A map no script loads is recorded as unreferenced rather than paired with a guess — the
    ///     retail JAR has exactly one such orphan, <c>l01_r.jtm</c>.
    /// </summary>
    [Fact]
    public void MapNoScriptLoads_IsRecordedAsUnreferenced()
    {
        var root = BuildInstall();
        File.Delete(Path.Combine(root, "demo.scr"));

        var record = Single(Populate(root), OblivionMobileRecordSource.TileMapRecordType);

        Assert.Equal(OblivionMobileRecordSource.Unreferenced, Field<string>(record, "Atlas"));
        Assert.Equal("(none)", Field<string>(record, "Scripts"));
        Assert.False(record.Fields.ContainsKey("PrimarySheet"));
    }

    /// <summary>
    ///     The atlas record's sprite/frame census, and the one number that needs the PNG: a frame
    ///     whose source rectangle leaves its sheet. Five of retail's 612 frames overhang, so this
    ///     must be counted rather than rejected.
    /// </summary>
    [Fact]
    public void AtlasRecord_CountsSpritesFramesAndOverhangingFrames()
    {
        var inside = Single(Populate(BuildInstall()), OblivionMobileRecordSource.AtlasRecordType);

        Assert.Equal("demo", inside.EditorId);
        Assert.Equal(1, Field<int>(inside, "Sheets"));
        Assert.Equal("/sheet.png", Field<string>(inside, "SheetPaths"));
        Assert.Equal(0, Field<int>(inside, "WholeImageSheets"));
        Assert.Equal(1, Field<int>(inside, "Sprites"));
        Assert.Equal(1, Field<int>(inside, "Frames"));
        Assert.Equal(0, Field<int>(inside, "MirroredFrames"));
        Assert.Equal(0, Field<int>(inside, "OutOfBoundsFrames"));
        Assert.Equal("(none)", Field<string>(inside, "MissingSheets"));
        Assert.Equal("demo", Field<string>(inside, "DrawnMaps"));

        // The same atlas over a 16-wide frame on an 8-wide sheet: one overhang, still a record.
        var overhang = BuildInstall(16);
        var wide = Single(Populate(overhang), OblivionMobileRecordSource.AtlasRecordType);
        Assert.Equal(1, Field<int>(wide, "OutOfBoundsFrames"));
    }

    /// <summary>
    ///     A sheet the install does not ship is listed, not thrown on, and contributes no overhang
    ///     count. Retail's <c>startup.cml</c> names <c>/4.png</c>, which the engine skips too.
    /// </summary>
    [Fact]
    public void AtlasRecord_ListsSheetsTheInstallDoesNotShip()
    {
        var root = BuildInstall();
        File.Delete(Path.Combine(root, "sheet.png"));

        var record = Single(Populate(root), OblivionMobileRecordSource.AtlasRecordType);

        Assert.Equal("/sheet.png", Field<string>(record, "MissingSheets"));
        Assert.Equal(0, Field<int>(record, "OutOfBoundsFrames"));
    }

    /// <summary>
    ///     The overlay in force is a property of the LOADSCR chain, not of the file: <c>child.scr</c>
    ///     carries no LOADLANG and must still resolve id 42 out of <c>lang_3.txt</c>, while
    ///     <c>demo.scr</c> — which nothing loads and which loads no overlay — resolves out of
    ///     lang_0 alone.
    /// </summary>
    [Fact]
    public void ScriptRecord_InheritsTheOverlayInForceAndResolvesEnglishText()
    {
        var records = Populate(BuildInstall());
        var scripts = records.GenericRecords
            .Where(r => r.RecordType == OblivionMobileRecordSource.ScriptRecordType)
            .ToDictionary(r => r.EditorId!, StringComparer.Ordinal);

        var startup = scripts["startup"];
        Assert.Equal("3", Field<string>(startup, "OverlayIndex"));
        Assert.Equal("3", Field<string>(startup, "OverlayInForce"));
        Assert.Equal("child.scr", Field<string>(startup, "LoadedScripts"));

        var child = scripts["child"];
        Assert.Equal("(none)", Field<string>(child, "OverlayIndex"));
        Assert.Equal("3", Field<string>(child, "OverlayInForce"));
        Assert.Equal(1, Field<int>(child, "LangIds"));
        Assert.Equal(0, Field<int>(child, "UnresolvedLangIds"));
        Assert.Equal("Overlay line", Field<string>(child, "Lang42"));

        var demo = scripts["demo"];
        Assert.Equal("(none)", Field<string>(demo, "OverlayInForce"));
        Assert.Equal("demo.jtm + demo.cml", Field<string>(demo, "Maps"));
        Assert.Equal(2, Field<int>(demo, "Instructions"));
        Assert.Equal(1, Field<int>(demo, "Labels"));
        Assert.Equal(0, Field<int>(demo, "Blocks"));
        Assert.Equal("RET=1, LOADMAP=1", Field<string>(demo, "OpcodeCensus"));
    }

    /// <summary>
    ///     Text records key on <c>overlay * 1024 + id</c> — arithmetic, not a hash — and flag the
    ///     ids an overlay repeats verbatim from lang_0 (nine such cases on retail).
    /// </summary>
    [Fact]
    public void TextRecords_KeyOnOverlayAndId_AndFlagBaseTableDuplicates()
    {
        var records = Populate(BuildInstall());
        var text = records.GenericRecords
            .Where(r => r.RecordType == OblivionMobileRecordSource.TextRecordType)
            .ToDictionary(r => r.FormId);

        var baseSeven = text[ClassicFormIdScheme.Compose(OblivionMobileRecordSource.TextDomain, 7)];
        Assert.Equal("Lang0_7", baseSeven.EditorId);
        Assert.Equal("Loading", baseSeven.FullName);
        Assert.Equal(0, Field<int>(baseSeven, "Overlay"));
        Assert.False(Field<bool>(baseSeven, "DuplicatesBaseTable"));

        var overlaySeven = text[ClassicFormIdScheme.Compose(
            OblivionMobileRecordSource.TextDomain, 3 * OblivionMobileRecordSource.TextIdsPerOverlay + 7)];
        Assert.Equal("lang_3.txt", Field<string>(overlaySeven, "File"));
        Assert.True(Field<bool>(overlaySeven, "DuplicatesBaseTable"));

        var overlayLine = text[ClassicFormIdScheme.Compose(
            OblivionMobileRecordSource.TextDomain, 3 * OblivionMobileRecordSource.TextIdsPerOverlay + 42)];
        Assert.Equal("Overlay line", Field<string>(overlayLine, "Text"));
        Assert.False(Field<bool>(overlayLine, "DuplicatesBaseTable"));
    }

    /// <summary>
    ///     A map and an atlas sharing a stem (<c>demo.jtm</c> / <c>demo.cml</c>, exactly as retail's
    ///     <c>l01_1</c> pair does) must not collide: the geometry domain's top index bit is the
    ///     family tag, so the two ids differ by that bit and nothing else.
    /// </summary>
    [Fact]
    public void MapAndAtlasSharingAStem_DifferOnlyByTheFamilyTagBit()
    {
        var records = Populate(BuildInstall());

        var map = Single(records, OblivionMobileRecordSource.TileMapRecordType).FormId;
        var atlas = Single(records, OblivionMobileRecordSource.AtlasRecordType).FormId;

        Assert.NotEqual(map, atlas);
        Assert.Equal(1u << OblivionMobileRecordSource.GeometryHashBits, atlas - map);
    }

    /// <summary>Nothing in the install may share a FormID, whatever family it came from.</summary>
    [Fact]
    public void EveryFormId_IsUnique()
    {
        var records = Populate(BuildInstall());

        Assert.Equal(
            records.GenericRecords.Count,
            records.GenericRecords.Select(r => r.FormId).Distinct().Count());
    }

    /// <summary>
    ///     An install with none of these files leaves the collection empty. The analyzer runs on
    ///     whatever ships, and the retail JAR is itself a trimmed repack.
    /// </summary>
    [Fact]
    public void InstallWithNoOblivionMobileFiles_LeavesTheCollectionEmpty()
    {
        var root = NewRoot();
        File.WriteAllText(Path.Combine(root, "readme.md"), "not a MIDlet");

        Assert.Empty(Populate(root).GenericRecords);
    }

    /// <summary>
    ///     Two stems that hash to the same 23-bit index must stop the load with a message naming
    ///     both, never be quietly renumbered — renumbering would defeat the whole point of hashing
    ///     source identity, which is that two installs diff against each other.
    /// </summary>
    [Fact]
    public void CollidingStems_ThrowRatherThanRenumber()
    {
        var root = NewRoot();
        File.WriteAllBytes(Path.Combine(root, CollidingStemA + ".jtm"), TileMapBytes());
        File.WriteAllBytes(Path.Combine(root, CollidingStemB + ".jtm"), TileMapBytes());

        var error = Assert.Throws<InvalidOperationException>(() => Populate(root));

        Assert.Contains(CollidingStemA, error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(CollidingStemB, error.Message, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     A lang id at or beyond the 1,024 the record key reserves per overlay would silently land
    ///     on the next overlay's ids, so it is refused with the file and byte position named.
    /// </summary>
    [Fact]
    public void LangIdBeyondTheOverlayBudget_Throws()
    {
        var root = NewRoot();
        File.WriteAllBytes(Path.Combine(root, "lang_1.txt"), LangBytes(("2000", "Far too high")));

        var error = Assert.Throws<InvalidDataException>(() => Populate(root));

        Assert.Contains("lang_1.txt", error.Message, StringComparison.Ordinal);
        Assert.Contains("2000", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A China 2007-9-20 install carries <c>lang_N.dat</c> tables instead of <c>lang_N.txt</c>:
    ///     they are read, keyed by their stored ids and walked with the same overlay rule. Near miss:
    ///     a source that still reads only <c>.txt</c> gives no text record and "(unresolved)".
    /// </summary>
    [Fact]
    public void BinaryLangTables_AreReadWhenTheInstallHasNoTextTable()
    {
        var root = BuildInstall();
        File.Delete(Path.Combine(root, "lang_0.txt"));
        File.Delete(Path.Combine(root, "lang_3.txt"));
        File.WriteAllBytes(Path.Combine(root, "lang_0.dat"), LangBinaryBytes((7, "Loading"), (9, "Exit")));
        File.WriteAllBytes(Path.Combine(root, "lang_3.dat"), LangBinaryBytes((7, "Loading"), (42, "Overlay line")));

        var records = Populate(root);
        var text = records.GenericRecords
            .Where(r => r.RecordType == OblivionMobileRecordSource.TextRecordType)
            .ToList();

        Assert.Equal(BinaryTableFiles, text.Select(r => Field<string>(r, "File")));
        Assert.All(text, r => Assert.False(r.Fields.ContainsKey("StoredId")));

        var byFormId = text.ToDictionary(r => r.FormId);
        var overlayLine = byFormId[ClassicFormIdScheme.Compose(
            OblivionMobileRecordSource.TextDomain, 3 * OblivionMobileRecordSource.TextIdsPerOverlay + 42)];
        Assert.Equal("Overlay line", Field<string>(overlayLine, "Text"));
        Assert.Equal(17, Field<int>(overlayLine, "Offset"));
        Assert.False(Field<bool>(overlayLine, "DuplicatesBaseTable"));

        var overlaySeven = byFormId[ClassicFormIdScheme.Compose(
            OblivionMobileRecordSource.TextDomain, 3 * OblivionMobileRecordSource.TextIdsPerOverlay + 7)];
        Assert.True(Field<bool>(overlaySeven, "DuplicatesBaseTable"));

        var child = records.GenericRecords.Single(r =>
            r.RecordType == OblivionMobileRecordSource.ScriptRecordType && r.EditorId == "child");
        Assert.Equal("Overlay line", Field<string>(child, "Lang42"));
        Assert.Equal("3", Field<string>(child, "OverlayInForce"));
    }

    /// <summary>
    ///     The China 2007-9-20 getter answers from table 0 first and only then from the overlay in
    ///     force, so an overlay text under an id table 0 also holds is never shown (as with
    ///     <c>lang_8.dat</c> id 366 and <c>lang_10.dat</c> id 365 on retail). Near miss: asking the
    ///     overlay first gives <c>Lang11</c> "Shadowed".
    /// </summary>
    [Fact]
    public void BinaryLangTables_AnswerFromTheBaseTableBeforeTheOverlay()
    {
        var root = BuildInstall();
        File.Delete(Path.Combine(root, "lang_0.txt"));
        File.Delete(Path.Combine(root, "lang_3.txt"));
        File.WriteAllBytes(Path.Combine(root, "child.scr"), ScriptBytes([.. Message(11), .. Message(42), .. Return()]));
        File.WriteAllBytes(Path.Combine(root, "lang_0.dat"), LangBinaryBytes((7, "Loading"), (11, "Base")));
        File.WriteAllBytes(Path.Combine(root, "lang_3.dat"), LangBinaryBytes((11, "Shadowed"), (42, "Overlay line")));

        var records = Populate(root);

        var child = records.GenericRecords.Single(r =>
            r.RecordType == OblivionMobileRecordSource.ScriptRecordType && r.EditorId == "child");
        Assert.Equal("3", Field<string>(child, "OverlayInForce"));
        Assert.Equal("Base", Field<string>(child, "Lang11"));
        Assert.Equal("Overlay line", Field<string>(child, "Lang42"));
        Assert.Equal(0, Field<int>(child, "UnresolvedLangIds"));

        var shadowed = records.GenericRecords.Single(r =>
            r.FormId == ClassicFormIdScheme.Compose(
                OblivionMobileRecordSource.TextDomain, 3 * OblivionMobileRecordSource.TextIdsPerOverlay + 11));
        Assert.Equal("Shadowed", Field<string>(shadowed, "Text"));
        Assert.False(Field<bool>(shadowed, "DuplicatesBaseTable"));
    }

    /// <summary>
    ///     Each build's loader opens one family, so the source reads one: any <c>lang_N.txt</c>
    ///     wins over the binary tables. Near miss: reading every family hands the script records
    ///     three tables of index 0, and keying them by index throws.
    /// </summary>
    [Fact]
    public void TextTablesWin_WhenAnInstallCarriesMoreThanOneFamily()
    {
        var root = BuildInstall();
        File.WriteAllBytes(Path.Combine(root, "lang_0.dat"), LangBinaryBytes((7, "Binary")));
        File.WriteAllBytes(Path.Combine(root, "lang.dat"), LangBinaryBytes((0, "Single")));

        var text = Populate(root).GenericRecords
            .Where(r => r.RecordType == OblivionMobileRecordSource.TextRecordType)
            .ToList();

        Assert.Equal(4, text.Count);
        Assert.All(text, r => Assert.EndsWith(".txt", Field<string>(r, "File"), StringComparison.Ordinal));
    }

    /// <summary>
    ///     The China 2007-9-10 install: one <c>lang.dat</c> keyed by record position, and no overlay
    ///     in force even where a script carries LOADLANG (that engine discards its operands). Near
    ///     misses: keyed by stored id, <c>Lang2</c> is "(unresolved)" and a record <c>Lang0_5</c>
    ///     appears; with the overlay walk left on, startup's overlay in force is "3".
    /// </summary>
    [Fact]
    public void SingleLangDat_IsOneTableKeyedByPosition_WithNoOverlayInForce()
    {
        var root = BuildInstall();
        File.Delete(Path.Combine(root, "lang_0.txt"));
        File.Delete(Path.Combine(root, "lang_3.txt"));
        File.WriteAllBytes(Path.Combine(root, "child.scr"), ScriptBytes([.. Message(2), .. Return()]));
        File.WriteAllBytes(Path.Combine(root, "lang.dat"), LangBinaryBytes((0, "First"), (5, "Second")));

        var records = Populate(root);
        var text = records.GenericRecords
            .Where(r => r.RecordType == OblivionMobileRecordSource.TextRecordType)
            .ToList();

        Assert.Equal(2, text.Count);
        Assert.Equal(SingleTableEditorIds, text.Select(r => r.EditorId!));
        Assert.Equal(
            new[]
            {
                ClassicFormIdScheme.Compose(OblivionMobileRecordSource.TextDomain, 1),
                ClassicFormIdScheme.Compose(OblivionMobileRecordSource.TextDomain, 2)
            },
            text.Select(r => r.FormId));
        Assert.Equal(SingleTableStoredIds, text.Select(r => Field<int>(r, "StoredId")));
        Assert.Equal(SingleTableOffsets, text.Select(r => Field<int>(r, "Offset")));
        Assert.All(text, r => Assert.Equal("lang.dat", Field<string>(r, "File")));
        Assert.All(text, r => Assert.Equal(0, Field<int>(r, "Overlay")));

        var scripts = records.GenericRecords
            .Where(r => r.RecordType == OblivionMobileRecordSource.ScriptRecordType)
            .ToDictionary(r => r.EditorId!, StringComparer.Ordinal);

        var child = scripts["child"];
        Assert.Equal("Second", Field<string>(child, "Lang2"));
        Assert.Equal(0, Field<int>(child, "UnresolvedLangIds"));
        Assert.Equal("(none)", Field<string>(child, "OverlayInForce"));

        var startup = scripts["startup"];
        Assert.Equal("3", Field<string>(startup, "OverlayIndex"));
        Assert.Equal("(none)", Field<string>(startup, "OverlayInForce"));
    }

    /// <summary>
    ///     Every script record carries its listing, and a lang operand there resolves exactly as the record's Lang fields
    ///     do. The binary-table install plus <c>lang_5.dat</c> (42 "Wrong line") and <c>other.scr</c> (LOADLANG 5, then
    ///     RET), which nothing loads: <c>child.scr</c> inherits overlay 3 from <c>startup.scr</c>, so 11 is table 0's
    ///     "Base" (lang_3's "Shadowed" is never shown) and 42 is lang_3's "Overlay line"; <c>other.scr</c> keeps its own
    ///     overlay 5. The tables are lang_N.dat, so the build is 2007-9-20. Near misses: one overlay for every script shows
    ///     "Wrong line" in child; asking the overlay first shows "Shadowed"; the 2007-9-10 rule drops other's overlay gloss.
    /// </summary>
    [Fact]
    public void ScriptListing_ResolvesTextAsTheRecordsLangFieldsDo()
    {
        var root = BuildInstall();
        File.Delete(Path.Combine(root, "lang_0.txt"));
        File.Delete(Path.Combine(root, "lang_3.txt"));
        File.WriteAllBytes(Path.Combine(root, "child.scr"), ScriptBytes([.. Message(11), .. Message(42), .. Return()]));
        File.WriteAllBytes(Path.Combine(root, "other.scr"), ScriptBytes([.. LoadLang(5), .. Return()]));
        File.WriteAllBytes(Path.Combine(root, "lang_0.dat"), LangBinaryBytes((7, "Loading"), (11, "Base")));
        File.WriteAllBytes(Path.Combine(root, "lang_3.dat"), LangBinaryBytes((11, "Shadowed"), (42, "Overlay line")));
        File.WriteAllBytes(Path.Combine(root, "lang_5.dat"), LangBinaryBytes((42, "Wrong line")));

        // FIRST-RUN: other.scr's 24-bit name hash was not computed by hand; should it meet another record of this
        // install, Populate throws naming both, and the main session renames the file and pins its listing lines again.
        var scripts = Populate(root).GenericRecords
            .Where(r => r.RecordType == OblivionMobileRecordSource.ScriptRecordType)
            .ToDictionary(r => r.EditorId!, StringComparer.Ordinal);

        Assert.Equal(4, scripts.Count);
        Assert.All(scripts.Values, r => Assert.StartsWith("; ", Field<string>(r, "Listing"), StringComparison.Ordinal));

        var child = Field<string>(scripts["child"], "Listing").Split('\n');
        Assert.Contains("; Build: 2007-9-20 (China).", child);
        foreach (var line in ChildListingLines)
        {
            Assert.Contains(line, child);
        }

        Assert.DoesNotContain(child, line => line.Contains("Wrong line", StringComparison.Ordinal));
        Assert.DoesNotContain(child, line => line.Contains("Shadowed", StringComparison.Ordinal));
        Assert.Equal("Base", Field<string>(scripts["child"], "Lang11"));

        var other = Field<string>(scripts["other"], "Listing").Split('\n');
        Assert.Contains(other, line =>
            line.StartsWith("; Text: lang_0.dat, then lang_5.dat (the overlay in force);", StringComparison.Ordinal));
        Assert.Contains("      7  LOADLANG     file=\"\" (ignored), table=5 (overlay)", other);
    }

    /// <summary>
    ///     The player's name comes from the new-game script: the binary-table install of
    ///     <c>ScriptListing_ResolvesTextAsTheRecordsLangFieldsDo</c> with lang_0.dat holding 7 "Loading", 11 "Base", 12
    ///     "Second" and 414 "Champion" (each id once), plus <c>l01_1.scr</c>: SPAWN F1 9E (lang 414) slot 0 at 7 (9 bytes),
    ///     SAYAT slot 0 icon 4 lang 12 at 16 (5 bytes), RET at 21; and <c>l02.scr</c>: SPAWN with a zero word slot 0 at 7,
    ///     the same SAYAT at 16, RET at 21. Both SAYAT lines name Champion, l02's too although its own SPAWN names nobody.
    ///     Near misses: the player's name taken from each script's own slot-0 SPAWN (l02 would print the no-name words); no
    ///     player name handed to the listing at all.
    /// </summary>
    [Fact]
    public void ScriptListing_NamesThePlayerFromTheNewGameScript()
    {
        var root = BuildInstall();
        File.Delete(Path.Combine(root, "lang_0.txt"));
        File.Delete(Path.Combine(root, "lang_3.txt"));
        File.WriteAllBytes(Path.Combine(root, "l01_1.scr"),
            ScriptBytes([.. OblivionMobileScriptBytes.Spawn(0xF19E, 0, 1, 0, 0), .. PlayerSayAt(12), .. Return()]));
        File.WriteAllBytes(Path.Combine(root, "l02.scr"),
            ScriptBytes([.. OblivionMobileScriptBytes.Spawn(0, 0, 1, 0, 0), .. PlayerSayAt(12), .. Return()]));
        File.WriteAllBytes(Path.Combine(root, "lang_0.dat"),
            LangBinaryBytes((7, "Loading"), (11, "Base"), (12, "Second"), (414, "Champion")));
        File.WriteAllBytes(Path.Combine(root, "lang_3.dat"), LangBinaryBytes((11, "Shadowed"), (42, "Overlay line")));

        // The 24-bit name hashes of l01_1.scr and l02.scr were not computed by hand: they meet no other record of this
        // install (the first run passed). Should a later change make one collide, Populate throws naming both.
        var scripts = Populate(root).GenericRecords
            .Where(r => r.RecordType == OblivionMobileRecordSource.ScriptRecordType)
            .ToDictionary(r => r.EditorId!, StringComparer.Ordinal);

        const string expected = "     16  SAYAT        slot=0 (player), icon=4 (backdrop 202 only), text=lang 12 \"Second\"  ; "
                                + "speaker: Champion (the player)";
        Assert.Contains(expected, Field<string>(scripts["l01_1"], "Listing").Split('\n'));
        Assert.Contains(expected, Field<string>(scripts["l02"], "Listing").Split('\n'));
    }

    /// <summary>Opcode 53: SAYAT of slot 0 with icon 4 and a 0xFxxx text reference.</summary>
    private static byte[] PlayerSayAt(ushort langId)
    {
        return [0x35, 0x00, 0x04, (byte)(0xF0 | (langId >> 8)), (byte)langId];
    }

    /// <summary>
    ///     The single <c>lang.dat</c> install: <c>child.scr</c>'s MSG lang 2 at 7 shows "Second", record position 2, and
    ///     <c>startup.scr</c>'s LOADLANG 3 at 7 prints its table bare with the 2007-9-10 note, since that engine drops it.
    ///     Near misses: keyed by stored id the text is not found; the overlay gloss printed on this build.
    /// </summary>
    [Fact]
    public void ScriptListing_OfASingleLangDat_ReadsByPositionAndDropsLoadLang()
    {
        var root = BuildInstall();
        File.Delete(Path.Combine(root, "lang_0.txt"));
        File.Delete(Path.Combine(root, "lang_3.txt"));
        File.WriteAllBytes(Path.Combine(root, "child.scr"), ScriptBytes([.. Message(2), .. Return()]));
        File.WriteAllBytes(Path.Combine(root, "lang.dat"), LangBinaryBytes((0, "First"), (5, "Second")));

        var scripts = Populate(root).GenericRecords
            .Where(r => r.RecordType == OblivionMobileRecordSource.ScriptRecordType)
            .ToDictionary(r => r.EditorId!, StringComparer.Ordinal);

        var child = Field<string>(scripts["child"], "Listing").Split('\n');
        Assert.Contains("; Build: 2007-9-10 (China).", child);
        Assert.Contains(
            "      7  MSG          text=lang 2 \"Second\", seconds=0, color=0 (black), position=0 (bottom line, centered)",
            child);

        var startup = Field<string>(scripts["startup"], "Listing").Split('\n');
        Assert.Contains(startup, line =>
            line.StartsWith("; Text: lang.dat by record position (one table, no overlay);", StringComparison.Ordinal));
        Assert.Contains(
            "      7  LOADLANG     file=\"\" (ignored), table=3  ; 2007-9-10 reads both operands and drops them", startup);
    }

    /// <summary>
    ///     The header's tables phrase (line 4 of a listing) for each case the record source can meet, on the text-table
    ///     install: demo.scr has no overlay in force (lang_0.txt only); child.scr inherits overlay 3 (lang_0.txt, then
    ///     lang_3.txt); without lang_3.txt child names overlay 3 as missing; without lang_0.txt child has no base table;
    ///     without both, demo has no table at all and its build is not recognized. Near misses: an overlay missing from
    ///     the install named as if present; a missing base table dropped silently.
    /// </summary>
    [Fact]
    public void ScriptListing_NamesTheTablesItResolvesThrough()
    {
        var full = ScriptsOf(BuildInstall());
        Assert.StartsWith("; Text: lang_0.txt only (no overlay in force);", TextLine(full["demo"]), StringComparison.Ordinal);
        Assert.StartsWith("; Text: lang_0.txt, then lang_3.txt (the overlay in force);", TextLine(full["child"]),
            StringComparison.Ordinal);

        var noOverlay = BuildInstall();
        File.Delete(Path.Combine(noOverlay, "lang_3.txt"));
        Assert.StartsWith("; Text: lang_0.txt only (overlay 3 is in force; the install has no such table);",
            TextLine(ScriptsOf(noOverlay)["child"]), StringComparison.Ordinal);

        var noBase = BuildInstall();
        File.Delete(Path.Combine(noBase, "lang_0.txt"));
        Assert.StartsWith("; Text: no base table, then lang_3.txt (the overlay in force);",
            TextLine(ScriptsOf(noBase)["child"]), StringComparison.Ordinal);

        var none = BuildInstall();
        File.Delete(Path.Combine(none, "lang_0.txt"));
        File.Delete(Path.Combine(none, "lang_3.txt"));
        var demo = Field<string>(ScriptsOf(none)["demo"], "Listing").Split('\n');
        Assert.Equal("; Build: not recognized (no text table).", demo[2]);
        Assert.StartsWith("; Text: no text table;", demo[3], StringComparison.Ordinal);
    }

    private static Dictionary<string, GenericEsmRecord> ScriptsOf(string root)
    {
        return Populate(root).GenericRecords
            .Where(r => r.RecordType == OblivionMobileRecordSource.ScriptRecordType)
            .ToDictionary(r => r.EditorId!, StringComparer.Ordinal);
    }

    /// <summary>Line 4 of a script record's listing: the tables its lang ids resolve through.</summary>
    private static string TextLine(GenericEsmRecord record)
    {
        return Field<string>(record, "Listing").Split('\n')[3];
    }

    /// <summary>
    ///     An atlas record names its repeated ids and counts its palette pairs only when it has
    ///     some, so no English or China 2007-9-20 record changes. Near miss: unconditional fields
    ///     change every English atlas record (the first half fails).
    /// </summary>
    [Fact]
    public void AtlasRecord_NamesRepeatedIdsAndPalettePairs_OnlyWhenTheAtlasHasThem()
    {
        var plain = Single(Populate(BuildInstall()), OblivionMobileRecordSource.AtlasRecordType);

        Assert.False(plain.Fields.ContainsKey("RepeatedTileIds"));
        Assert.False(plain.Fields.ContainsKey("PalettePairs"));

        var root = BuildInstall();
        var name = Encoding.ASCII.GetBytes("/sheet.png");
        byte[] atlas =
        [
            0x00,
            0x01, (byte)name.Length, .. name, 0x00, 0x00,
            0x02, 0x10, 0x20, 0x30, 0x40, 0x50, 0x60, 0x11, 0x21, 0x31, 0x41, 0x51, 0x61,
            0x02,
            0x02, 0x04, 0x05, 0x00, 0x01, 0x01, 0xE0, 0x00, 0x00, 0x00, 0x00, 0x04, 0x04,
            0x02, 0x04, 0x05, 0x00, 0x01, 0x01, 0xE0, 0x00, 0x04, 0x00, 0x00, 0x04, 0x04
        ];
        File.WriteAllBytes(Path.Combine(root, "demo.cml"), atlas);

        var records = Populate(root);
        var repeated = Single(records, OblivionMobileRecordSource.AtlasRecordType);

        Assert.Equal(2, Field<int>(repeated, "Sprites"));
        Assert.Equal(2, Field<int>(repeated, "Frames"));
        Assert.Equal(1, Field<int>(repeated, "DistinctTileIds"));
        Assert.Equal("5", Field<string>(repeated, "TileIds"));
        Assert.Equal("5", Field<string>(repeated, "RepeatedTileIds"));
        Assert.Equal(2, Field<int>(repeated, "PalettePairs"));
        Assert.Equal(0, Field<int>(repeated, "OutOfBoundsFrames"));
        Assert.Equal(0, Field<int>(Single(records, OblivionMobileRecordSource.TileMapRecordType), "UnresolvedTileIds"));
    }

    /// <summary>
    ///     R-new: <c>startup.scr</c> stores "Iron" (an inline kind-1 name), then templates 3 ("/a.cml", Level 5) and 7
    ///     ("/b.cml"), so the block string table is "Iron", "/a.cml", "/b.cml" and the rows hold indices 1 and 2;
    ///     <c>l.scr</c> spawns template 3 into slots 2 and 4 (no name, then lang 7, "Guard" in <c>lang_0.txt</c>) and
    ///     template 7 into slot 5 ("Bob"); <c>a.cml</c> holds sprites 1, 2 (mirrored), 3 and 4 in entry 0 and sprite 200 in
    ///     entry 1, and the install holds no <c>b.cml</c>. Two OMAC records, FormIDs 0x4E800003 and 0x4E800007
    ///     (0x4E &lt;&lt; 24 | 1 &lt;&lt; 23 | row). Near misses: the family bit missing (0x4E000007 meets lang_0 id 7's
    ///     OMTX record and <c>Populate</c> throws); a 1-based string index (2 and 3); a picture label for the missing atlas.
    ///     Template 3 names Armor row 1, the kind-1 row "Iron": "1 (Iron)" (keys 10 and 11 swapped give "1").
    /// </summary>
    [Fact]
    public void ActorTemplates_BecomeOmacRecords()
    {
        var root = NewRoot();
        File.WriteAllBytes(Path.Combine(root, "startup.scr"), OblivionMobileScriptBytes.Build(
            [OblivionMobileScriptBytes.Chunk(1, 0x02)],
            [
                0x1E, 0x01, 0x00, 0x01, 0x01, .. OblivionMobileScriptBytes.Text8("Iron"), 0x1F,
                0x1E, 0x00, 0x00, 0x03, 0x01, .. OblivionMobileScriptBytes.Text8("/a.cml"), 0x02, 0x05, 0x0B, 0x01, 0x1F,
                0x1E, 0x00, 0x00, 0x07, 0x01, .. OblivionMobileScriptBytes.Text8("/b.cml"), 0x1F
            ]));
        File.WriteAllBytes(Path.Combine(root, "l.scr"), OblivionMobileScriptBytes.Build(
        [
            OblivionMobileScriptBytes.Chunk(1,
            [
                .. OblivionMobileScriptBytes.Spawn(0, 2, 3, 0, 0),
                .. OblivionMobileScriptBytes.Spawn(0xF007, 4, 3, 0, 0),
                .. OblivionMobileScriptBytes.Spawn(3, 5, 7, 0, 0, "Bob"),
                0x02
            ])
        ]));
        File.WriteAllBytes(Path.Combine(root, "lang_0.txt"), LangBytes(("7", "Guard")));
        File.WriteAllBytes(Path.Combine(root, "a.cml"), OblivionMobileAtlasFixture.Cml(
            OblivionMobileAtlasFixture.PlainEntry("/s.png",
                OblivionMobileAtlasFixture.SpriteBlock(1, 1, OblivionMobileAtlasFixture.Frame(0, 0, 1, 1)),
                OblivionMobileAtlasFixture.SpriteBlock(2, 1, OblivionMobileAtlasFixture.Frame(1, 0, 1, 1, mirror: true)),
                OblivionMobileAtlasFixture.SpriteBlock(3, 1, OblivionMobileAtlasFixture.Frame(2, 0, 1, 1)),
                OblivionMobileAtlasFixture.SpriteBlock(4, 1, OblivionMobileAtlasFixture.Frame(3, 0, 1, 1))),
            OblivionMobileAtlasFixture.PlainEntry("/t.png",
                OblivionMobileAtlasFixture.SpriteBlock(200, 0, OblivionMobileAtlasFixture.Frame(0, 0, 1, 1)))));

        var templates = Populate(root).GenericRecords
            .Where(static r => r.RecordType == OblivionMobileRecordSource.ActorTemplateRecordType)
            .ToDictionary(static r => r.FormId);

        Assert.Equal(2, templates.Count);
        var three = templates[0x4E800003u];
        Assert.Equal("Template03", three.EditorId);
        Assert.Equal("a", three.FullName);
        Assert.Equal(3, Field<int>(three, "Row"));
        Assert.Equal("/a.cml", Field<string>(three, "SpriteSet"));
        Assert.Equal(1, Field<int>(three, "StringIndex"));
        Assert.Equal("key 1", Field<string>(three, "SpriteSetFrom"));
        Assert.Equal(OblivionMobileRecordSource.AtlasPresent, Field<string>(three, "Atlas"));
        Assert.Equal(5, Field<int>(three, "Level"));
        Assert.Equal("1 (Iron)", Field<string>(three, "Armor"));
        Assert.False(three.Fields.ContainsKey("Weapon"));
        Assert.False(three.Fields.ContainsKey("Team"));
        Assert.Equal(2, Field<int>(three, "Spawns"));
        Assert.Equal(2, Field<int>(three, "SpawnsOutsideSlot0"));
        Assert.Equal("Guard", Field<string>(three, "SpawnNames"));
        Assert.Equal(2, Field<int>(three, "SpawnFacing"));
        Assert.Equal("e00_s000_id001_f00", Field<string>(three, "Facing1"));
        Assert.Equal("e00_s001_id002_f00 (stored mirrored)", Field<string>(three, "Facing2"));
        Assert.Equal("e00_s002_id003_f00", Field<string>(three, "Facing3"));
        Assert.Equal("e00_s003_id004_f00", Field<string>(three, "Facing4"));
        Assert.Equal("e01_s000_id200_f00", Field<string>(three, "Shadow"));
        Assert.Equal("2", Field<string>(three, "MirroredFacings"));
        Assert.False(three.Fields.ContainsKey("BlockStringWriters"));

        var seven = templates[0x4E800007u];
        Assert.Equal("/b.cml", Field<string>(seven, "SpriteSet"));
        Assert.Equal(2, Field<int>(seven, "StringIndex"));
        Assert.Equal(OblivionMobileRecordSource.AtlasMissing, Field<string>(seven, "Atlas"));
        Assert.Equal(1, Field<int>(seven, "Spawns"));
        Assert.Equal(1, Field<int>(seven, "SpawnsOutsideSlot0"));
        Assert.Equal("Bob", Field<string>(seven, "SpawnNames"));
        Assert.Equal("no picture: the install holds no /b.cml", Field<string>(seven, "Facing1"));
        Assert.Equal("no picture: the install holds no /b.cml", Field<string>(seven, "Shadow"));
        Assert.False(seven.Fields.ContainsKey("MirroredFacings"));
    }

    /// <summary>
    ///     OM-BLOCKS: <c>startup.scr</c> holds template T at 4 (17 bytes), weapon A at 21 (24: row 1, inline "Iron Sword",
    ///     type 2, rating 10, price u16 40) and armor B at 45 (22: row 2, lang 414, price u16 100); <c>l.scr</c> holds pickup
    ///     G at 4 (1E 06 00 01 02 00 19 1F: gold u16 25), pickup H at 12 (1E 06 00 02 03 01 04 02 1F: weapon 1, armor 2),
    ///     generator K at 21 (33 bytes, key 20 = 1 then 2) and shop list M at 54 (1E 07 00 01 01 02 02 01 1F);
    ///     <c>lang_0.txt</c> holds 38 "Gold" and 414 "Champion". Six block records (the template is the OMAC record), each in
    ///     0x4E with index bit 22 set and bit 23 clear. Near misses: a record for the kind-0 block; a FormID without the
    ///     family bit (it could meet an OMTX index); H named from the weapon (armor is tried first). The six
    ///     22-bit hashes of the identities (startup.scr|4|1|0, startup.scr|1|2|0, l.scr|6|1|0, l.scr|6|2|0, l.scr|9|1|0,
    ///     l.scr|7|-|0) were not computed by hand and no value is pinned on them; a throw from Populate would mean two
    ///     of them share a 22-bit hash (the first run, 2026-11-17, did not throw).
    /// </summary>
    [Fact]
    public void DefinitionBlocks_BecomeOneRecordEach()
    {
        var root = NewRoot();
        byte[] startup =
        [
            0x1E, 0x00, 0x00, 0x01, 0x01, .. OblivionMobileScriptBytes.Text8("/oh_pc.cml"), 0x1F,
            0x1E, 0x04, 0x00, 0x01, 0x01, .. OblivionMobileScriptBytes.Text8("Iron Sword"), 0x02, 0x02, 0x03, 0x0A, 0x07,
            0x00, 0x28, 0x1F,
            0x1E, 0x01, 0x00, 0x02, 0x01, 0xF1, 0x9E, 0x02, 0x02, 0x03, 0x07, 0x04, 0x05, 0x05, 0x04, 0x93, 0xE0, 0x06,
            0x09, 0x00, 0x64, 0x1F
        ];
        byte[] level =
        [
            0x1E, 0x06, 0x00, 0x01, 0x02, 0x00, 0x19, 0x1F,
            0x1E, 0x06, 0x00, 0x02, 0x03, 0x01, 0x04, 0x02, 0x1F,
            0x1E, 0x09, 0x00, 0x01, 0x01, 0x00, 0x28, 0x02, 0x00, 0x1E, 0x03, 0x05, 0x04, 0x06, 0x0D, 0x07, 0x0E, 0x02,
            0x0F, 0x04, 0x10, 0x03, 0x11, 0x01, 0x12, 0x06, 0x13, 0x04, 0x14, 0x01, 0x14, 0x02, 0x1F,
            0x1E, 0x07, 0x00, 0x01, 0x01, 0x02, 0x02, 0x01, 0x1F
        ];
        File.WriteAllBytes(Path.Combine(root, "startup.scr"),
            OblivionMobileScriptBytes.Build([OblivionMobileScriptBytes.Chunk(1, 0x02)], startup));
        File.WriteAllBytes(Path.Combine(root, "l.scr"),
            OblivionMobileScriptBytes.Build([OblivionMobileScriptBytes.Chunk(1, 0x02)], level));
        File.WriteAllBytes(Path.Combine(root, "lang_0.txt"), LangBytes(("38", "Gold"), ("414", "Champion")));

        var records = Populate(root);
        var blocks = records.GenericRecords
            .Where(static record => OblivionMobileRecordSource.BlockRecordTypes.Contains(record.RecordType))
            .ToDictionary(static record => record.EditorId!, StringComparer.Ordinal);

        Assert.Equal(6, blocks.Count);
        Assert.Equal(OblivionMobileRecordSource.WeaponRecordType, blocks["startup_Weapon01"].RecordType);
        Assert.Equal(OblivionMobileRecordSource.ArmorRecordType, blocks["startup_Armor02"].RecordType);
        Assert.Equal(OblivionMobileRecordSource.PickupRecordType, blocks["l_Pickup01"].RecordType);
        Assert.Equal(OblivionMobileRecordSource.PickupRecordType, blocks["l_Pickup02"].RecordType);
        Assert.Equal(OblivionMobileRecordSource.LevelGeneratorRecordType, blocks["l_LevelGenerator01"].RecordType);
        Assert.Equal(OblivionMobileRecordSource.ShopStockRecordType, blocks["l_ShopStock1"].RecordType);
        Assert.All(blocks.Values, static record =>
        {
            Assert.Equal(OblivionMobileRecordSource.TextDomain, ClassicFormIdScheme.DomainOf(record.FormId));
            Assert.NotEqual(0u, record.FormId & (1u << 22));
            Assert.Equal(0u, record.FormId & (1u << 23));
        });
        Assert.DoesNotContain(blocks.Values, static record =>
            record.Fields["Script"] is "startup.scr" && record.Fields["Offset"] is 4);

        var weapon = blocks["startup_Weapon01"];
        Assert.Equal("Iron Sword", weapon.FullName);
        Assert.Equal("startup.scr", Field<string>(weapon, "Script"));
        Assert.Equal(21, Field<int>(weapon, "Offset"));
        Assert.Equal(24, Field<int>(weapon, "Length"));
        Assert.Equal("4 (Weapon)", Field<string>(weapon, "Kind"));
        Assert.Equal("40 gold (sells for 10)", Field<string>(weapon, "Price"));
        Assert.Equal("Champion", blocks["startup_Armor02"].FullName);
        Assert.Equal("25 Gold", blocks["l_Pickup01"].FullName);
        Assert.Equal("armor row 2, Champion", blocks["l_Pickup02"].FullName);
        Assert.Equal("6 (Pickup)", Field<string>(blocks["l_Pickup02"], "Kind"));
        Assert.Null(blocks["l_LevelGenerator01"].FullName);
        Assert.Equal(54, Field<int>(blocks["l_ShopStock1"], "Offset"));

        var script = records.GenericRecords.Single(static record =>
            record.RecordType == OblivionMobileRecordSource.ScriptRecordType && record.EditorId == "l");
        Assert.Equal("1 (gives 25 Gold), 2 (gives armor row 2, Champion)", Field<string>(script, "ScriptPickupList"));
        Assert.Contains(
            "\n; script pickup list (kind 9 key 20; one list for the whole script): 1 (gives 25 Gold), 2 (gives armor row 2, Champion)\n",
            Field<string>(script, "Listing"), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Two pickups of <c>l.scr</c> with no key 0 (1E 06 02 00 05 1F at 4, 1E 06 02 00 06 1F at 10): each fills row 0,
    ///     the identity keeps "-" as its row text with its own ordinal (l.scr|6|-|0 and l.scr|6|-|1), and the EditorIDs say
    ///     so. No lang table, so gold reads "Gold". Near misses: the EditorID of a real row 0 (<c>l_Pickup00</c>); one
    ///     identity for both (Populate would throw). The two FormIDs differ by construction: the identities differ only in
    ///     their last character ('0' and '1'); with u the FNV-1a state after that character's XOR, the two states are u x P
    ///     and (u ^ 1) x P = u x P + P or - P (P = 0x01000193), so if the low 16 bits do not carry, the high halves differ
    ///     by 0x0100 and the low halves by 0x193 and the fold's bits 0 to 15 differ, and if they carry, bit 16 flips
    ///     (ClassicNameHash.Of; worked in the package review, B2).
    /// </summary>
    [Fact]
    public void BlockWithoutKeyZero_IsNamedNone()
    {
        var root = NewRoot();
        byte[] level = [0x1E, 0x06, 0x02, 0x00, 0x05, 0x1F, 0x1E, 0x06, 0x02, 0x00, 0x06, 0x1F];
        File.WriteAllBytes(Path.Combine(root, "l.scr"),
            OblivionMobileScriptBytes.Build([OblivionMobileScriptBytes.Chunk(1, 0x02)], level));

        var pickups = Populate(root).GenericRecords
            .Where(static record => record.RecordType == OblivionMobileRecordSource.PickupRecordType)
            .ToList();

        Assert.Equal(2, pickups.Count);
        Assert.Equal("l_Pickup_none", pickups[0].EditorId);
        Assert.Equal("l_Pickup_none_2", pickups[1].EditorId);
        // Different by construction (the summary's working): one FNV-1a step on '0' against '1' always separates the fold.
        Assert.NotEqual(pickups[0].FormId, pickups[1].FormId);
        Assert.Equal("0 (the block names no row; the game copies it over row 0)", Field<string>(pickups[0], "Slot"));
        Assert.Equal("the block at 10 (it fills the same row; the game copies each block's whole row at its 0x1F)",
            Field<string>(pickups[0], "RewrittenBy"));
        Assert.Equal("5 Gold", pickups[0].FullName);
        Assert.Equal("6 Gold", pickups[1].FullName);
    }

    /// <summary>
    ///     One OMCV record per start whose walk reaches a dialog line, on the text-table install (the 2006-7-14 build) with
    ///     lang_0.txt holding 1 "First", 2 "Guard: Halt!", 4 "Wesley: Hi", 5 "Bye", 7 "Second", 10 "Martin", 11
    ///     "Jauffre" and 414 "Champion", plus a.scr and b.scr (their bytes beside <see cref="ConversationScriptA" /> and
    ///     <see cref="ConversationScriptB" />): four records, each field the conversation reader's own text, in its order;
    ///     b's label 1 and startup, child and demo make none (no dialog line on their walks). Wrong implementations
    ///     caught: a record for a start without a dialog line (b's label 1; child's prompt-only walk); a FormID without
    ///     index bit 23 or 22 (it could meet an OMAC, block or OMTX index); an identity other than "a.scr|1"; a China
    ///     sentence in the English AuditConfidence; the script's listing built without its conversations (the line at 37
    ///     loses its speaker note); the script's conversation fields placed after its Lang fields; those fields on a
    ///     script with no conversation. The 24-bit hashes of a.scr and b.scr and the four 22-bit identity hashes were not
    ///     computed by hand: should two records of this install meet, Populate throws naming both.
    /// </summary>
    [Fact]
    public void Conversations_BecomeOneRecordEach()
    {
        var records = Populate(ConversationInstall());
        var conversations = records.GenericRecords
            .Where(static record => record.RecordType == OblivionMobileRecordSource.ConversationRecordType)
            .ToDictionary(static record => record.EditorId!, StringComparer.Ordinal);

        Assert.Equal(ConversationEditorIds, conversations.Keys.Order(StringComparer.Ordinal));
        Assert.All(conversations.Values, static record =>
        {
            Assert.Equal(OblivionMobileRecordSource.TextDomain, ClassicFormIdScheme.DomainOf(record.FormId));
            Assert.Equal(0xC00000u, record.FormId & 0xC00000u);
        });
        Assert.Equal(0x4EC00000u | ClassicNameHash.Of("a.scr|1", 22), conversations["a_Conversation01"].FormId);
        Assert.Equal(OblivionMobileRecordSource.ConversationFormId("b.scr", 3), conversations["b_Conversation03"].FormId);
        AssertFields(conversations["a_Conversation01"], LevelStartOfA);
        AssertFields(conversations["a_Conversation02"], ActionStartOfA);
        AssertFields(conversations["b_Conversation02"], PartlyRepeatableStartOfB);
        AssertFields(conversations["b_Conversation03"], OnceStartOfB);
        Assert.Equal("Jauffre: First", conversations["a_Conversation01"].FullName);
        Assert.Equal("Jauffre: Second", conversations["a_Conversation02"].FullName);
        Assert.Equal("Wesley: Hi", conversations["b_Conversation02"].FullName);
        Assert.Equal("Bye", conversations["b_Conversation03"].FullName);

        var scripts = ScriptRecords(records);
        Assert.Equal("a_Conversation01, a_Conversation02", Field<string>(scripts["a"], "Conversations"));
        Assert.Equal("b_Conversation02, b_Conversation03", Field<string>(scripts["b"], "Conversations"));
        foreach (var name in ScriptsWithoutConversations)
        {
            Assert.Equal("(none)", Field<string>(scripts[name], "Conversations"));
            Assert.False(scripts[name].Fields.ContainsKey("UnreachedDialogLines"));
            Assert.False(scripts[name].Fields.ContainsKey("ConversationDefects"));
        }

        var keys = scripts["a"].Fields.Keys.ToList();
        var at = keys.IndexOf("Conversations");
        Assert.True(at > 0, "a: no Conversations field.");
        Assert.Equal("LangIds", keys[at - 1]);
        Assert.StartsWith("Lang", keys[at + 1], StringComparison.Ordinal);
        Assert.NotEqual("LangIds", keys[at + 1]);
        Assert.Equal("Listing", keys[^1]);
        Assert.Contains(
            """     37  SAYAT        slot=1, icon=0 (none), text=lang 1 "First"  ; speaker: Jauffre (SPAWN at 27)""",
            Field<string>(scripts["a"], "Listing").Split(LineBreak));
    }

    /// <summary>
    ///     Defects are fields, never exceptions, on the conversation install plus c.scr, d.scr and e.scr (their code beside
    ///     <see cref="EmptySlotCode" />, <see cref="MissingCallCode" /> and <see cref="MissingCallOnlyCode" />): c's
    ///     record carries its two defects in a Defects field before AuditConfidence; d's record ends at its CALL to a
    ///     missing label and says so, and d's script record names the line no start reaches; e's walk reaches no dialog
    ///     line, so e makes no record and its script record carries the walk's defect after its start. Wrong
    ///     implementations caught: a throw out of Populate; a walk's defect dropped with the record it does not make; the
    ///     unreached line left off the script record; two defects joined without a line break.
    /// </summary>
    [Fact]
    public void ConversationDefects_AreFieldsOnTheRecords()
    {
        var root = ConversationInstall();
        File.WriteAllBytes(Path.Combine(root, "c.scr"), ScriptBytes(EmptySlotCode));
        File.WriteAllBytes(Path.Combine(root, "d.scr"), ScriptBytes(MissingCallCode));
        File.WriteAllBytes(Path.Combine(root, "e.scr"), ScriptBytes(MissingCallOnlyCode));

        var records = Populate(root);
        var conversations = records.GenericRecords
            .Where(static record => record.RecordType == OblivionMobileRecordSource.ConversationRecordType)
            .ToDictionary(static record => record.EditorId!, StringComparer.Ordinal);

        AssertFields(conversations["c_Conversation01"], EmptySlotStartOfC);
        var stopped = conversations["d_Conversation01"];
        Assert.Equal("stopped: CALL at 11 (label 1) to label 5, which the script lacks", Field<string>(stopped, "End"));
        Assert.Equal(
            "CALL at 11 (label 1) to label 5, which the script lacks: the engine reads offset 0 and runs label 1's code (Inferred); the walk stops here",
            Field<string>(stopped, "Defects"));
        Assert.False(conversations.ContainsKey("e_Conversation01"));

        var scripts = ScriptRecords(records);
        Assert.Equal("d_Conversation01", Field<string>(scripts["d"], "Conversations"));
        Assert.Equal("label 1: SAY at 13", Field<string>(scripts["d"], "UnreachedDialogLines"));
        Assert.False(scripts["d"].Fields.ContainsKey("ConversationDefects"));
        Assert.Equal("(none)", Field<string>(scripts["e"], "Conversations"));
        Assert.Equal(
            "start label 1 (level start): CALL at 7 (label 1) to label 5, which the script lacks: the engine reads offset 0 and runs label 1's code (Inferred); the walk stops here",
            Field<string>(scripts["e"], "ConversationDefects"));
        Assert.False(scripts["e"].Fields.ContainsKey("UnreachedDialogLines"));
        Assert.False(scripts["c"].Fields.ContainsKey("UnreachedDialogLines"));
        Assert.False(scripts["c"].Fields.ContainsKey("ConversationDefects"));
        var unreachedKeys = scripts["d"].Fields.Keys.ToList();
        Assert.Equal(unreachedKeys.IndexOf("Conversations") + 1, unreachedKeys.IndexOf("UnreachedDialogLines"));
        var defectKeys = scripts["e"].Fields.Keys.ToList();
        Assert.Equal(defectKeys.IndexOf("Conversations") + 1, defectKeys.IndexOf("ConversationDefects"));
    }

    /// <summary>
    ///     The budget of one script's Lines fields, at its edge, on the conversation install: a's two
    ///     records hold the Lines texts <see cref="LinesOfLevelStartOfA" /> and <see cref="LinesOfActionStartOfA" />,
    ///     needed characters in all. With a budget of exactly that, both texts are whole and a's script record carries no
    ///     ConversationDefects; with one character less, start 1's text is whole (kept first, in start label order),
    ///     start 2's is replaced by the budget's sentence with its length, its entry count 1 and the budget, every other
    ///     field of that record is unchanged, the record count is the same, and a's script record names start 2. b's two
    ///     shorter texts stay whole under both budgets: the budget is each script's own. Wrong implementations caught: no
    ///     budget; a budget off by one (the text that fills it exactly cut, or one character more kept); the cut start
    ///     left unnamed; the record dropped or another of its fields changed; a budget for the whole install (b's start 3
    ///     would be cut).
    /// </summary>
    [Fact]
    public void ConversationLinesBudget_KeepsWholeTextsUpToItsEdge()
    {
        var root = ConversationInstall();
        var needed = LinesOfLevelStartOfA.Length + LinesOfActionStartOfA.Length;

        var atEdge = Populate(root, needed);
        var whole = ConversationRecords(atEdge);
        Assert.Equal(LinesOfLevelStartOfA, Field<string>(whole["a_Conversation01"], "Lines"));
        Assert.Equal(LinesOfActionStartOfA, Field<string>(whole["a_Conversation02"], "Lines"));
        Assert.False(ScriptRecords(atEdge)["a"].Fields.ContainsKey("ConversationDefects"));

        var underEdge = Populate(root, needed - 1);
        var cut = ConversationRecords(underEdge);
        Assert.Equal(atEdge.GenericRecords.Count, underEdge.GenericRecords.Count);
        Assert.Equal(LinesOfLevelStartOfA, Field<string>(cut["a_Conversation01"], "Lines"));
        var length = LinesOfActionStartOfA.Length.ToString(CultureInfo.InvariantCulture);
        var budget = (needed - 1).ToString(CultureInfo.InvariantCulture);
        Assert.Equal(
            "not kept: this conversation's Lines text (" + length + " characters, entry count 1) would take its script's Lines fields past their budget of "
            + budget + " characters",
            Field<string>(cut["a_Conversation02"], "Lines"));
        Assert.Equal(
            "start label 2 (a_Conversation02): its Lines text is not kept: " + length + " characters (entry count 1) would take this script's Lines fields past their budget of "
            + budget + " characters",
            Field<string>(ScriptRecords(underEdge)["a"], "ConversationDefects"));
        Assert.Equal(ActionStartOfA.Select(static field => field.Key), cut["a_Conversation02"].Fields.Keys);
        foreach (var (key, value) in ActionStartOfA)
        {
            if (key != "Lines")
            {
                Assert.Equal(value, cut["a_Conversation02"].Fields[key]);
            }
        }

        Assert.Equal(whole["a_Conversation02"].FormId, cut["a_Conversation02"].FormId);
        Assert.Equal("Jauffre: Second", cut["a_Conversation02"].FullName);
        AssertFields(cut["b_Conversation02"], PartlyRepeatableStartOfB);
        AssertFields(cut["b_Conversation03"], OnceStartOfB);
        Assert.False(ScriptRecords(underEdge)["b"].Fields.ContainsKey("ConversationDefects"));
    }

    /// <summary>The conversation records by EditorID.</summary>
    private static Dictionary<string, GenericEsmRecord> ConversationRecords(RecordCollection records)
    {
        return records.GenericRecords
            .Where(static record => record.RecordType == OblivionMobileRecordSource.ConversationRecordType)
            .ToDictionary(static record => record.EditorId!, StringComparer.Ordinal);
    }

    /// <summary>The install's records with a budget for one script's Lines fields other than the record source's.</summary>
    private static RecordCollection Populate(string root, int maximumScriptLinesCharacters)
    {
        var records = new RecordCollection();
        using var install = new LooseFileSystem(root);
        OblivionMobileRecordSource.Populate(install, records, maximumScriptLinesCharacters,
            TestContext.Current.CancellationToken);
        return records;
    }

    /// <summary>
    ///     The miniature install with lang_0.txt holding the conversation tests' texts, and a.scr and b.scr beside its
    ///     three scripts.
    /// </summary>
    private string ConversationInstall()
    {
        var root = BuildInstall();
        File.WriteAllBytes(Path.Combine(root, "lang_0.txt"), LangBytes(("1", "First"), ("2", "Guard: Halt!"),
            ("4", "Wesley: Hi"), ("5", "Bye"), ("7", "Second"), ("10", "Martin"), ("11", "Jauffre"), ("414", "Champion")));
        File.WriteAllBytes(Path.Combine(root, "a.scr"), ConversationScriptA);
        File.WriteAllBytes(Path.Combine(root, "b.scr"), ConversationScriptB);
        return root;
    }

    /// <summary>The script records by EditorID.</summary>
    private static Dictionary<string, GenericEsmRecord> ScriptRecords(RecordCollection records)
    {
        return records.GenericRecords
            .Where(static record => record.RecordType == OblivionMobileRecordSource.ScriptRecordType)
            .ToDictionary(static record => record.EditorId!, StringComparer.Ordinal);
    }

    /// <summary>The record's fields are exactly these keys, in this order, with these values.</summary>
    private static void AssertFields(GenericEsmRecord record, (string Key, object Value)[] expected)
    {
        Assert.Equal(expected.Select(static field => field.Key), record.Fields.Keys);
        foreach (var (key, value) in expected)
        {
            Assert.Equal(value, record.Fields[key]);
        }
    }

    private static int Count(RecordCollection records, string recordType)
    {
        return records.GenericRecords.Count(r => r.RecordType == recordType);
    }

    private static GenericEsmRecord Single(RecordCollection records, string recordType)
    {
        return records.GenericRecords.Single(r => r.RecordType == recordType);
    }

    private static T Field<T>(GenericEsmRecord record, string key)
    {
        Assert.True(record.Fields.ContainsKey(key), $"{record.EditorId}: no field '{key}'.");
        return Assert.IsType<T>(record.Fields[key]);
    }

    private static RecordCollection Populate(string root)
    {
        var records = new RecordCollection();
        using var install = new LooseFileSystem(root);
        OblivionMobileRecordSource.Populate(install, records);
        return records;
    }

    private string NewRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), "obmobile-records-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        _roots.Add(root);
        return root;
    }

    /// <summary>
    ///     A miniature install: one 2x1 map, one atlas over one 8x8 sheet, three scripts (a root
    ///     that loads the overlay and a child, the child that references text, and one that loads
    ///     the map) and the base plus overlay lang tables.
    /// </summary>
    private string BuildInstall(byte frameWidth = 4)
    {
        var root = NewRoot();
        File.WriteAllBytes(Path.Combine(root, "demo.jtm"), TileMapBytes());
        File.WriteAllBytes(Path.Combine(root, "demo.cml"), AtlasBytes(frameWidth));
        File.WriteAllBytes(Path.Combine(root, "sheet.png"), PngHeaderBytes(8, 8));

        File.WriteAllBytes(
            Path.Combine(root, "startup.scr"),
            ScriptBytes([.. LoadLang(3), .. LoadScript("/child.scr"), .. Return()]));
        File.WriteAllBytes(Path.Combine(root, "child.scr"), ScriptBytes([.. Message(42), .. Return()]));
        File.WriteAllBytes(
            Path.Combine(root, "demo.scr"),
            ScriptBytes([.. LoadMap("demo.jtm", "demo.cml"), .. Return()]));

        File.WriteAllBytes(Path.Combine(root, "lang_0.txt"), LangBytes(("7", "Loading"), ("9", "Exit")));
        File.WriteAllBytes(Path.Combine(root, "lang_3.txt"), LangBytes(("7", "Loading"), ("42", "Overlay line")));

        // Not lang tables, and deliberately present: they must not become records.
        File.WriteAllBytes(Path.Combine(root, "start.txt"), Encoding.ASCII.GetBytes("Loading|"));
        File.WriteAllText(Path.Combine(root, "eso.ver"), "2.424\r\n");
        return root;
    }

    /// <summary>
    ///     <c>demo.jtm</c>: W=2, H=1, two literal-encoded layers — passability {open, blocked} and
    ///     one tile layer {5, none}.
    /// </summary>
    private static byte[] TileMapBytes()
    {
        return [0x02, 0x01, 0x00, 0x01, 0x05, 0x00];
    }

    /// <summary>
    ///     <c>demo.cml</c>: empty prefix, one sheet <c>/sheet.png</c> with an empty attribute mask,
    ///     no pair table, one sprite (mask 0x204 = id + loop) carrying one frame (mask 0x1E0 = sx,
    ///     sy, w, h) at the sheet origin.
    /// </summary>
    private static byte[] AtlasBytes(byte frameWidth)
    {
        var name = Encoding.ASCII.GetBytes("/sheet.png");
        var bytes = new List<byte> { 0x00, 0x01, (byte)name.Length };
        bytes.AddRange(name);
        bytes.AddRange([0x00, 0x00, 0x00, 0x01]);
        bytes.AddRange([0x02, 0x04, 0x05, 0x00]);
        bytes.Add(0x01);
        bytes.AddRange([0x01, 0xE0, 0x00, 0x00, 0x00, 0x00, frameWidth, 0x04]);
        return [.. bytes];
    }

    /// <summary>The 8-byte signature plus the IHDR length/tag/width/height the record source reads.</summary>
    private static byte[] PngHeaderBytes(int width, int height)
    {
        var bytes = new List<byte> { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D };
        bytes.AddRange(Encoding.ASCII.GetBytes("IHDR"));
        bytes.AddRange([(byte)(width >> 24), (byte)(width >> 16), (byte)(width >> 8), (byte)width]);
        bytes.AddRange([(byte)(height >> 24), (byte)(height >> 16), (byte)(height >> 8), (byte)height]);
        return [.. bytes];
    }

    /// <summary>
    ///     One label whose chunk holds <paramref name="code" />: u8 label count, the 3-byte table
    ///     entry {id 1, absolute offset 7}, no definition blocks, then the marker <c>00 01 01</c>.
    /// </summary>
    private static byte[] ScriptBytes(byte[] code)
    {
        var bytes = new List<byte> { 0x01, 0x01, 0x00, 0x07, 0x00, 0x01, 0x01 };
        bytes.AddRange(code);
        return [.. bytes];
    }

    private static byte[] LoadMap(string tileMap, string spriteSet)
    {
        var bytes = new List<byte> { 0x08 };
        AppendString8(bytes, tileMap);
        AppendString8(bytes, spriteSet);
        return [.. bytes];
    }

    private static byte[] LoadScript(string path)
    {
        var bytes = new List<byte> { 0x1D };
        AppendString8(bytes, path);
        return [.. bytes];
    }

    /// <summary>Opcode 56: a discarded string operand then the overlay index.</summary>
    private static byte[] LoadLang(byte overlay)
    {
        return [0x38, 0x00, overlay];
    }

    /// <summary>Opcode 39: a 0xFxxx text reference (the low 12 bits are the lang id) then three flags.</summary>
    private static byte[] Message(ushort langId)
    {
        return [0x27, (byte)(0xF0 | (langId >> 8)), (byte)langId, 0x00, 0x00, 0x00];
    }

    private static byte[] Return()
    {
        return [0x02];
    }

    private static void AppendString8(List<byte> bytes, string value)
    {
        var encoded = Encoding.ASCII.GetBytes(value);
        bytes.Add((byte)encoded.Length);
        bytes.AddRange(encoded);
    }

    /// <summary>Records <c>"&lt;id&gt; &lt;text&gt;|"</c> joined by CRLF, with no trailing CRLF.</summary>
    private static byte[] LangBytes(params (string Id, string Text)[] entries)
    {
        return Encoding.ASCII.GetBytes(string.Join("\r\n", entries.Select(e => $"{e.Id} {e.Text}|")));
    }

    /// <summary>
    ///     A China binary text table: a big-endian u16 count, then per record the big-endian s16 id,
    ///     the big-endian u16 byte length and the ASCII text.
    /// </summary>
    private static byte[] LangBinaryBytes(params (short Id, string Text)[] entries)
    {
        var bytes = new List<byte> { (byte)(entries.Length >> 8), (byte)entries.Length };
        foreach (var (id, text) in entries)
        {
            var encoded = Encoding.ASCII.GetBytes(text);
            bytes.AddRange([(byte)(id >> 8), (byte)id, (byte)(encoded.Length >> 8), (byte)encoded.Length]);
            bytes.AddRange(encoded);
        }

        return [.. bytes];
    }
}

/// <summary>
///     Opt-in checks of <see cref="OblivionMobileRecordSource" /> against the retail Oblivion mobile
///     MIDlet JAR (<c>RUN_BUCKET_B=1</c>). The JAR is a fixed fixture, so every count here is exact:
///     17 <c>OMAP</c>, 21 <c>OATL</c>, 32 <c>OMSC</c>, 546 <c>OMTX</c>, 20 <c>OMAC</c>, 550 definition block records and
///     75 <c>OMCV</c> conversation records, 1,261 records in all.
///     <para>
///         The counts are what make this worth having. A record source over a game with no plugin
///         file is only as good as the joins it performs, and each of these numbers moves if one
///         breaks: the 16 pairings come from the scripts, the 5 overhanging frames come from the
///         PNGs, the 12 inherited overlays come from the LOADSCR chain, and the 0 unresolved lang
///         ids come from all three at once.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class OblivionMobileRecordSourceRetailTests
{
    /// <summary>Per level: stem, W, H, layers, blocked cells, distinct ids, placed tiles, atlas.</summary>
    private static readonly (string Stem, int Width, int Height, int Layers, int Blocked, int Ids, int Placed, string
        Atlas)[]
        LevelCensus =
        [
            ("l01_1", 44, 59, 5, 420, 26, 2435, "l01_1.cml"),
            ("l01_r", 1, 1, 2, 0, 1, 1, "(unreferenced)"),
            ("l02_1", 33, 27, 5, 210, 18, 612, "l02_l2.cml"),
            ("l03_1", 51, 53, 5, 375, 31, 2174, "l03_l3.cml"),
            ("l04_1", 40, 39, 5, 280, 23, 1629, "l01_1.cml"),
            ("l05_1", 35, 35, 5, 414, 17, 1290, "l05_l5.cml"),
            ("l06_1", 52, 53, 5, 350, 29, 2180, "l03_l3.cml"),
            ("l06_a", 1, 1, 2, 0, 1, 1, "l11_l11.cml"),
            ("l06_b", 1, 1, 2, 0, 1, 1, "l02_l2.cml"),
            ("l07_1", 48, 34, 5, 399, 17, 1216, "l05_l5.cml"),
            ("l08_1", 53, 50, 4, 1040, 12, 2077, "l08_l8.cml"),
            ("l09_1", 57, 52, 5, 986, 26, 3132, "l09_l9.cml"),
            ("l10_1", 42, 32, 4, 318, 17, 712, "l02_l2.cml"),
            ("l11_1", 46, 40, 5, 705, 24, 2397, "l11_l11.cml"),
            ("l12_1", 43, 52, 5, 873, 17, 2367, "l12_l12.cml"),
            ("l13_clrl", 17, 22, 4, 61, 6, 402, "l13_clrl.cml"),
            ("l14_1", 15, 15, 3, 55, 6, 202, "l14_l14.cml")
        ];

    /// <summary>
    ///     The overlay in force for the four scripts that show the inheritance working: two that
    ///     load their own, one that inherits along the chain, and <c>startup.scr</c>, the one script
    ///     with no overlay at all.
    /// </summary>
    private static readonly (string Script, string Overlay)[] OverlaySpotChecks =
    [
        ("startup", "(none)"),
        ("startup2", "0"),
        ("l06_6_ba", "6"),
        ("end_15", "7")
    ];

    private static RecordCollection Populate()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = RealAssetPaths.Travels.OblivionMobileJar();
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage("the Oblivion mobile JAR"));

        var records = new RecordCollection();
        using var install = new ArchiveFileSystem(jar);
        OblivionMobileRecordSource.Populate(install, records);
        return records;
    }

    private static List<GenericEsmRecord> OfType(RecordCollection records, string recordType)
    {
        return [.. records.GenericRecords.Where(r => r.RecordType == recordType)];
    }

    private static T Field<T>(GenericEsmRecord record, string key)
    {
        Assert.True(record.Fields.ContainsKey(key), $"{record.EditorId}: no field '{key}'.");
        return Assert.IsType<T>(record.Fields[key]);
    }

    /// <summary>
    ///     A per-id resolved-text field (<c>Lang43</c>), as opposed to the <c>LangIds</c> count that
    ///     shares the prefix.
    /// </summary>
    private static bool IsResolvedTextField(string key)
    {
        return key.StartsWith("Lang", StringComparison.Ordinal)
               && key.Length > 4
               && key.Skip(4).All(char.IsAsciiDigit);
    }

    /// <summary>
    ///     17 maps, 21 atlases, 32 scripts, 546 lang records, 20 actor templates, 550 definition block records (570 blocks
    ///     less the 20 of kind 0; TestOutput/mobile-20261111/OM-BLOCKS/measure/measure-out.txt line 3) and 75 conversation
    ///     records (TestOutput/mobile-20261111/OM-DIALOGUE/measure/measure-out-3.txt line 133), and nothing else. Near
    ///     miss: a record for a start whose walk reaches no dialog line (the conversation count rises).
    /// </summary>
    [Fact]
    public void RetailJar_EmitsTheFullRecordCensus()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var records = Populate();

        Assert.Equal(17, OfType(records, OblivionMobileRecordSource.TileMapRecordType).Count);
        Assert.Equal(21, OfType(records, OblivionMobileRecordSource.AtlasRecordType).Count);
        Assert.Equal(32, OfType(records, OblivionMobileRecordSource.ScriptRecordType).Count);
        Assert.Equal(546, OfType(records, OblivionMobileRecordSource.TextRecordType).Count);
        Assert.Equal(20, OfType(records, OblivionMobileRecordSource.ActorTemplateRecordType).Count);
        Assert.Equal(550, records.GenericRecords.Count(static record =>
            OblivionMobileRecordSource.BlockRecordTypes.Contains(record.RecordType)));
        Assert.Equal(75, OfType(records, OblivionMobileRecordSource.ConversationRecordType).Count);
        Assert.Equal(1261, records.GenericRecords.Count);
    }

    /// <summary>
    ///     No two of the 1,261 records share a FormID, and every one sits in 0x4C..0x4E. The hash is a
    ///     23/24-bit fold, so this is the check that says the fold is wide enough for this corpus.
    /// </summary>
    [Fact]
    public void EveryFormId_IsUniqueAndInTheReservedDomains()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var records = Populate();

        var ids = records.GenericRecords.Select(r => r.FormId).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.All(records.GenericRecords, r => Assert.InRange(
            ClassicFormIdScheme.DomainOf(r.FormId),
            OblivionMobileRecordSource.FirstDomain,
            OblivionMobileRecordSource.LastDomain));
    }

    /// <summary>
    ///     Every level's geometry and its paired atlas. The pairing is not in the <c>.jtm</c>: l04_1
    ///     drawing with l01's atlas, l06_1 with l03's and l10_1 with l02's is the LOADMAP join
    ///     working, and l01_r staying unreferenced is it declining to guess.
    /// </summary>
    [Fact]
    public void LevelRecords_MatchTheMeasuredCensusAndTheScriptRecoveredPairing()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var records = Populate();
        var maps = OfType(records, OblivionMobileRecordSource.TileMapRecordType)
            .ToDictionary(r => r.EditorId!, StringComparer.Ordinal);

        Assert.Equal(LevelCensus.Length, maps.Count);
        foreach (var (stem, width, height, layers, blocked, ids, placed, atlas) in LevelCensus)
        {
            var record = maps[stem];
            Assert.Equal(width, Field<int>(record, "Width"));
            Assert.Equal(height, Field<int>(record, "Height"));
            Assert.Equal(width * height, Field<int>(record, "Cells"));
            Assert.Equal(layers, Field<int>(record, "Layers"));
            Assert.Equal(blocked, Field<int>(record, "BlockedCells"));
            Assert.Equal(ids, Field<int>(record, "DistinctTileIds"));
            Assert.Equal(placed, Field<int>(record, "PlacedTiles"));
            Assert.Equal(atlas, Field<string>(record, "Atlas"));
        }

        Assert.Equal(24999, maps.Values.Sum(r => Field<int>(r, "Cells")));
        Assert.Equal(22828, maps.Values.Sum(r => Field<int>(r, "PlacedTiles")));
        Assert.Equal(71, maps.Values.Sum(r => Field<int>(r, "Layers")));
        Assert.Equal("/ts_lvl9.png", Field<string>(maps["l11_1"], "PrimarySheet"));
    }

    /// <summary>
    ///     Every tile id every paired map uses resolves in the atlas the scripts paired it with —
    ///     16 of the 17 maps, since l01_r has no pairing to check. A wrong pairing would show up
    ///     here before anywhere else.
    /// </summary>
    [Fact]
    public void EveryPairedMap_ResolvesAllItsTileIdsInItsAtlas()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var maps = OfType(Populate(), OblivionMobileRecordSource.TileMapRecordType);

        var paired = maps.Where(r => r.Fields.ContainsKey("UnresolvedTileIds")).ToList();
        Assert.Equal(16, paired.Count);
        Assert.All(paired, r => Assert.Equal(0, Field<int>(r, "UnresolvedTileIds")));
    }

    /// <summary>
    ///     The atlas census: 48 sheets, 513 sprites, 612 frames, 8 whole-image entries, 99 mirrored
    ///     frames and the 5 frames that overhang their PNG. <c>/4.png</c> is the only referenced
    ///     sheet this trimmed repack does not ship.
    /// </summary>
    [Fact]
    public void AtlasRecords_MatchTheMeasuredSpriteFrameAndOverhangCensus()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var atlases = OfType(Populate(), OblivionMobileRecordSource.AtlasRecordType);

        Assert.Equal(48, atlases.Sum(r => Field<int>(r, "Sheets")));
        Assert.Equal(513, atlases.Sum(r => Field<int>(r, "Sprites")));
        Assert.Equal(612, atlases.Sum(r => Field<int>(r, "Frames")));
        Assert.Equal(8, atlases.Sum(r => Field<int>(r, "WholeImageSheets")));
        Assert.Equal(99, atlases.Sum(r => Field<int>(r, "MirroredFrames")));
        Assert.Equal(5, atlases.Sum(r => Field<int>(r, "OutOfBoundsFrames")));

        var startup = atlases.Single(r => r.EditorId == "startup");
        Assert.Equal("/4.png", Field<string>(startup, "MissingSheets"));
        Assert.Equal(OblivionMobileRecordSource.Unreferenced, Field<string>(startup, "DrawnMaps"));

        var withMissing = atlases.Count(r => Field<string>(r, "MissingSheets") != "(none)");
        Assert.Equal(1, withMissing);
    }

    /// <summary>
    ///     The script corpus totals — 394 labels, 570 definition blocks, 3,844 instructions — plus
    ///     the single file with dead bytes, and the overlay inheritance that lets every referenced
    ///     lang id resolve.
    /// </summary>
    [Fact]
    public void ScriptRecords_MatchTheCorpusTotalsAndResolveEveryLangId()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var scripts = OfType(Populate(), OblivionMobileRecordSource.ScriptRecordType);
        var byName = scripts.ToDictionary(r => r.EditorId!, StringComparer.Ordinal);

        Assert.Equal(394, scripts.Sum(r => Field<int>(r, "Labels")));
        Assert.Equal(570, scripts.Sum(r => Field<int>(r, "Blocks")));
        Assert.Equal(3844, scripts.Sum(r => Field<int>(r, "Instructions")));
        Assert.All(scripts, r => Assert.Equal(0, Field<int>(r, "UnresolvedLangIds")));

        var withDeadBytes = scripts.Where(r => Field<int>(r, "DeadBytes") > 0).ToList();
        var only = Assert.Single(withDeadBytes);
        Assert.Equal("l04_4b", only.EditorId);
        Assert.Equal(5, Field<int>(only, "DeadBytes"));

        foreach (var (script, overlay) in OverlaySpotChecks)
        {
            Assert.Equal(overlay, Field<string>(byName[script], "OverlayInForce"));
        }

        // 20 of the 32 carry LOADLANG; the other 12 inherit along the LOADSCR chain, and only
        // startup.scr ends up with no overlay at all.
        Assert.Equal(20, scripts.Count(r => Field<string>(r, "OverlayIndex") != "(none)"));
        Assert.Equal(31, scripts.Count(r => Field<string>(r, "OverlayInForce") != "(none)"));

        // The English text itself landed on the records: one field per referenced id, 331 distinct
        // ids across the corpus, and not one of them left as "(unresolved)".
        var textFields = scripts
            .SelectMany(r => r.Fields.Where(f => IsResolvedTextField(f.Key)))
            .ToList();
        Assert.Equal(331, textFields.Select(f => f.Key).Distinct(StringComparer.Ordinal).Count());
        Assert.All(textFields, f => Assert.NotEqual("(unresolved)", (string?)f.Value));
        Assert.Contains(textFields, f => (f.Value as string)?.Length > 0);
    }

    /// <summary>
    ///     546 lang records across 13 tables with the measured per-table counts, keyed by
    ///     <c>overlay * 1024 + id</c>, and the 9 ids an overlay repeats verbatim from lang_0.
    /// </summary>
    [Fact]
    public void TextRecords_CoverThirteenTablesAndFlagTheNineBaseDuplicates()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var text = OfType(Populate(), OblivionMobileRecordSource.TextRecordType);

        Assert.Equal(546, text.Count);
        Assert.Equal(13, text.Select(r => Field<int>(r, "Overlay")).Distinct().Count());
        Assert.Equal(305, text.Count(r => Field<int>(r, "Overlay") == 0));
        Assert.Equal(9, text.Count(r => Field<bool>(r, "DuplicatesBaseTable")));

        foreach (var record in text)
        {
            var expected = ClassicFormIdScheme.Compose(
                OblivionMobileRecordSource.TextDomain,
                (uint)(Field<int>(record, "Overlay") * OblivionMobileRecordSource.TextIdsPerOverlay
                       + Field<int>(record, "Id")));
            Assert.Equal(expected, record.FormId);
        }
    }
}
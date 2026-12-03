using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Synthetic checks of the Shadowkey creature noise fields: a creature placement's script and final slots on its
///     <c>SENT</c>, its zone's summaries on the <c>SZON</c>, the placements per slot on each <c>SSND</c> and the setter
///     calls on each <c>SSIM</c>, from a hand-built application directory read through
///     <see cref="ShadowkeyRecordSource.Populate" /> over a <see cref="LooseFileSystem" />; and the place guard, the
///     unread-script state and the slot rule of <see cref="ShadowkeyCreatureNoises" /> called directly. The binary files
///     are LITTLE-endian (the N-Gage's ARM). Every fixture is an invented literal, every expected text and number below is
///     written out by hand from the fixture, never computed by the source, and every line counts CR LF, LF and a lone CR
///     each as one line end.
/// </summary>
public sealed class ShadowkeyCreatureNoisesTests : IDisposable
{
    /// <summary>alpha's sound list: four files, one of them in a folder the install lacks, and a vacant slot 4.</summary>
    private const string AlphaSounds = "0 a.wav\r\n1 b.wav\r\n2 Sounds\\c.wav\r\n3 d.wav\r\n4 NULL.wav\r\n";

    /// <summary>beta's sound list: only slot 0 names a file.</summary>
    private const string BetaSounds = "0 a.wav\r\n1 NULL.wav\r\n2 NULL.wav\r\n";

    /// <summary>The NoiseScope field of a zone record with a creature, written out here and not read from the source.</summary>
    private const string NoiseScope =
        "Slots after zone load: the constructor's 3, 4 and 5, then the last Init setter of the script the placement's own row names. Not covered: creatures created later, later writes by the game (one sets the hit slot to 5 or 91), a sound a slot keeps from an earlier list, and whether an event happens or is heard.";

    /// <summary>What follows the row's name when the list leaves the slot vacant.</summary>
    private const string FillsNothing = ", so the zone's list fills nothing into the slot";

    /// <summary>The constructor's attack slot 3 in alpha's list.</summary>
    private const string InitialAttack = "slot 3 (initial): d.wav";

    /// <summary>The constructor's death slot 4 in alpha's list: NULL.wav.</summary>
    private const string InitialDeath = "slot 4 (initial): NULL.wav" + FillsNothing;

    /// <summary>The constructor's hit slot 5 in alpha's list, which holds slots 0 to 4.</summary>
    private const string InitialHit =
        "slot 5 (initial): past the zone's list of 5 rows, so the list fills nothing into the slot";

    /// <summary>A slot of a placement whose script BMT's reader did not read.</summary>
    private const string SeeNoiseScript = "not read: see NoiseScript";

    /// <summary>The three zones; each is visited because it has a .zon.</summary>
    private static readonly string[] ZoneStems = ["alpha", "beta", "gamma"];

    /// <summary>The sound files at the application directory's root.</summary>
    private static readonly string[] RootSounds = ["a.wav", "b.wav", "c.wav", "d.wav"];

    /// <summary>The last four fields of a creature's SENT, in order.</summary>
    private static readonly string[] SentNoiseFields = ["NoiseScript", "AttackNoise", "DeathNoise", "HitNoise"];

    /// <summary>alpha's .ent rows that are no creature: row 0 (id 1, a player start) and row 7 (kind 1).</summary>
    private static readonly int[] NotCreatureRows = [0, 7];

    /// <summary>
    ///     Every creature placement of the fixture with its NoiseScript, AttackNoise, DeathNoise and HitNoise, in zone
    ///     order, then row order.
    /// </summary>
    private static readonly (string Zone, int Row, string NoiseScript, string Attack, string Death, string Hit)[]
        Creatures =
        [
            ("alpha", 1, @"monsters\wolf.s",
                "slot 1 (SetAttackNoise at line 4 in Init): b.wav",
                "slot 0 (SetDeathNoise at line 5 in Init): a.wav",
                @"slot 2 (SetIsHitNoise at line 6 in Init): Sounds\c.wav (no such file in the install)"),
            ("alpha", 2,
                "none: 'null' fails the script rule (its character two before the end is not '.'), so the initial slots stay",
                InitialAttack, InitialDeath, InitialHit),
            ("alpha", 3, "idle.s (BMT's reader kept no Init, so the initial slots stay)",
                InitialAttack, InitialDeath, InitialHit),
            ("alpha", 4, "trader.s", InitialAttack, InitialDeath, InitialHit),
            ("alpha", 5, "crystal.s",
                "slot 300 (SetAttackNoise at line 8 in Init): outside the game's 256 slots (what the game does with it is not read)",
                "slot -1 (SetDeathNoise at line 7 in Init): the death path skips -1",
                "slot 6 (SetIsHitNoise at line 6 in Init): past the zone's list of 5 rows, so the list fills nothing into the slot"),
            ("alpha", 6, "rat.s",
                "not read: SetAttackNoise(0) at line 6 in Init is not evaluated (inside a condition)",
                "not read: GetPlayer().SetDeathNoise(2) at line 10 in Init is not evaluated (it names a receiver)",
                "slot 0 (SetIsHitNoise at line 8 in Init): the hit path requests only slots above 0"),
            ("alpha", 8, @"none: no file is named 'monsters\ghost.s', so nothing loads and the initial slots stay",
                InitialAttack, InitialDeath, InitialHit),
            ("alpha", 9,
                "none: 'door' fails the script rule (its character two before the end is not '.'), so the initial slots stay",
                InitialAttack, "slot 4 (initial): kind 13 skips its death sound", InitialHit),
            ("alpha", 10, "stub.s: not read by BMT's reader (no '{' opens the member list)",
                SeeNoiseScript, SeeNoiseScript, SeeNoiseScript),
            ("alpha", 11, "shade.s",
                "not read: SetAttackNoise(x) at line 5 in Init is not evaluated (no integer literal)",
                "slot -25536 (SetDeathNoise at line 6 in Init): outside the game's 256 slots (what the game does with it is not read)",
                InitialHit),
            ("beta", 0, @"monsters\wolf.s",
                "slot 1 (SetAttackNoise at line 4 in Init): NULL.wav" + FillsNothing,
                "slot 0 (SetDeathNoise at line 5 in Init): a.wav",
                "slot 2 (SetIsHitNoise at line 6 in Init): NULL.wav" + FillsNothing),
            ("gamma", 0, @"monsters\wolf.s",
                "slot 1 (SetAttackNoise at line 4 in Init): no sound list read for the zone",
                "slot 0 (SetDeathNoise at line 5 in Init): no sound list read for the zone",
                "slot 2 (SetIsHitNoise at line 6 in Init): no sound list read for the zone")
        ];

    /// <summary>
    ///     alpha's zone record fields, in order: the creature fields stand after the sound list's and before MissingFiles
    ///     (alpha ships no .stn, .pth, .sur, .zmp, .ztx or .pal).
    /// </summary>
    private static readonly string[] AlphaZoneFields =
    [
        "Stem", "TriggerCount", "LockCount", "PathCount", "PathPointCount", "SurfaceCount", "EntityCount",
        "SoundSlotsNamed", "SoundList", "SoundsAbsent", "Creatures", "AttackNoises", "DeathNoises", "HitNoises",
        "NoiseScope", "MissingFiles"
    ];

    /// <summary>The three per-event summary fields of a zone record.</summary>
    private static readonly string[] SummaryFields = ["AttackNoises", "DeathNoises", "HitNoises"];

    /// <summary>The sound records of the fixture: the four slots alpha's or beta's list names a file for.</summary>
    private static readonly string[] SoundIds = ["Sound000", "Sound001", "Sound002", "Sound003"];

    /// <summary>
    ///     Each sound record's AttackPlacements, DeathPlacements and HitPlacements, and its CreatureNoises lines.
    /// </summary>
    private static readonly (string Sound, int Attack, int Death, int Hit, string[] Lines)[] SoundUsers =
    [
        ("Sound000", 0, 2, 0,
            [@"death in alpha: 1 placement, monsters\wolf.s line 5", @"death in beta: 1 placement, monsters\wolf.s line 5"]),
        ("Sound001", 1, 0, 0, [@"attack in alpha: 1 placement, monsters\wolf.s line 4"]),
        ("Sound002", 0, 0, 1, [@"hit in alpha: 1 placement, monsters\wolf.s line 6, file absent"]),
        ("Sound003", 5, 0, 0, ["attack in alpha: 5 placements, initial"])
    ];

    /// <summary>Sound000's fields, in order: the placement counts and lines appended after PlaySoundScripts.</summary>
    private static readonly string[] Sound000Fields =
    [
        "Slot", "File", "Music", "FileFound", "ListsNaming", "Lists", "PlaySoundCalls", "PlaySoundScripts",
        "AttackPlacements", "DeathPlacements", "HitPlacements", "CreatureNoises"
    ];

    /// <summary>wolf.s's script record fields, in order: Noises right after Sounds and before Source.</summary>
    private static readonly string[] WolfScriptFields =
    [
        "File", "Folder", "Bytes", "LineEndings", "Reader", "Members", "PlacementsLoading", "ZonesLoading", "Sounds",
        "Noises", "Source"
    ];

    /// <summary>Each script that calls a setter, with its Noises lines.</summary>
    private static readonly (string File, string[] Lines)[] ScriptNoises =
    [
        (@"monsters\wolf.s",
        [
            "line 4: SetAttackNoise(1): slot 1, b.wav",
            "line 5: SetDeathNoise(0): slot 0, a.wav",
            @"line 6: SetIsHitNoise(2): slot 2, Sounds\c.wav (no such file in the install)"
        ]),
        ("crystal.s",
        [
            "line 4: SetIsHitNoise(1): slot 1, b.wav; replaced at line 6",
            "line 6: SetIsHitNoise(6): slot 6, past every list",
            "line 7: SetDeathNoise(-1): slot -1, which the death path skips",
            "line 8: SetAttackNoise(300): slot 300, outside the game's 256 slots (what the game does with it is not read)"
        ]),
        ("rat.s",
        [
            "line 6: SetAttackNoise(0): not evaluated (inside a condition)",
            "line 8: SetIsHitNoise(0): slot 0, which the hit path does not request (it requests only slots above 0)",
            "line 9: SetDeathNoise(0): slot 0, a.wav; line 10 follows, not evaluated",
            "line 10: GetPlayer().SetDeathNoise(2): not evaluated (it names a receiver)",
            "line 15: SetAttackNoise(1): not applied (in OnHit, not Init)"
        ]),
        ("prop.s", [@"line 4: SetAttackNoise(2): slot 2, Sounds\c.wav (no such file in the install)"]),
        ("shade.s",
        [
            "line 4: SetAttackNoise(1): slot 1, b.wav; line 5 follows, not evaluated",
            "line 5: SetAttackNoise(x): not evaluated (no integer literal)",
            "line 6: SetDeathNoise(40000): slot -25536, outside the game's 256 slots (what the game does with it is not read) (the game stores the low 16 bits)"
        ])
    ];

    /// <summary>The scripts that call no setter: an Init with SetName, no Init, and a file the reader refuses.</summary>
    private static readonly string[] NoNoiseScripts = ["trader.s", "idle.s", "stub.s"];

    /// <summary>
    ///     Zone and first placement record indexes that put a noise field on the wrong record of
    ///     <see cref="HandBuiltRecords" />: the zone at the placement, the placement at the zone, the placement past the end.
    /// </summary>
    private static readonly (int ZoneRecord, int FirstPlacementRecord)[] MisplacedIndexes = [(1, 1), (0, 0), (0, 2)];

    /// <summary>A script index of one file listed at 2,000,000 bytes, past the bytes a script record reads.</summary>
    private static readonly ShadowkeyScriptFile[] BigScript = [new("big.s", "big.s", "big.s", 2_000_000, [])];

    /// <summary>The three events.</summary>
    private static readonly ShadowkeyNoiseEvent[] Events =
        [ShadowkeyNoiseEvent.Attack, ShadowkeyNoiseEvent.Death, ShadowkeyNoiseEvent.Hit];

    private readonly string _root = Path.Combine(
        Path.GetTempPath(), "shadowkey-creature-noises-" + Guid.NewGuid().ToString("N"));

    public ShadowkeyCreatureNoisesTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
            // A leftover temp directory is not a test failure.
        }
    }

    /// <summary>
    ///     A created row of kind 2, 7 or 13 carries its script and its three final slots after its other fields; the id-1
    ///     row and the kind-1 row carry none. One row per state of the script rule: setters (wolf), a field that fails the
    ///     '.' rule (null, door), a field that names no file (ghost), no Init (idle), an Init without a setter (trader), a
    ///     file the reader refuses (stub); then the last write (crystal), calls that are not evaluated (rat, shade), and
    ///     the same script under other spellings in beta (whose list leaves slots 1 and 2 vacant) and in list-less
    ///     gamma. Catches: id 1 or kind 1 taken as a creature; kind 2 only (trader and the kind-13 door lose their
    ///     fields); the entities.txt name instead of the row's field (row 2 would carry wolf's slots); the first write
    ///     winning (crystal's hit would be slot 1, b.wav); an earlier literal standing in for a call that is not
    ///     evaluated (shade's attack would be slot 1, rat's death slot 0); a conditional or receiver call counted;
    ///     hit 0 requested or death 0 skipped; slot 300 read as past the list; a case-sensitive script key (gamma's
    ///     MONSTERS/Wolf.s would name no file); LF-only lines (crystal ends every line but the last in a lone CR, so
    ///     its calls would all be on line 1); a number kept at its original width (shade's death is slot -25536).
    /// </summary>
    [Fact]
    public void CreaturePlacementsGetTheirFinalSlots()
    {
        WriteInstall();

        var records = Populate();

        foreach (var row in NotCreatureRows)
        {
            Assert.False(Sent(records, "alpha", row).Fields.ContainsKey("NoiseScript"));
        }

        Assert.Equal(SentNoiseFields, Sent(records, "alpha", 1).Fields.Keys.TakeLast(SentNoiseFields.Length));
        foreach (var (zone, row, noiseScript, attack, death, hit) in Creatures)
        {
            var placement = Sent(records, zone, row);
            Assert.Equal(noiseScript, placement.Fields["NoiseScript"]);
            Assert.Equal(attack, placement.Fields["AttackNoise"]);
            Assert.Equal(death, placement.Fields["DeathNoise"]);
            Assert.Equal(hit, placement.Fields["HitNoise"]);
        }

        Assert.Equal(12, records.Count(static r => r.RecordType == "SENT" && r.Fields.ContainsKey("NoiseScript")));
    }

    /// <summary>
    ///     Each zone record counts its creatures and, per event, their outcomes in label order (nonzero only), then how
    ///     many slots Init set and how many are initial (a slot not read counts in neither), then NoiseScope, all before
    ///     MissingFiles. Control: beta and gamma place the same script, and their summaries follow their own list or the
    ///     lack of one. Catches: id 1 counted (alpha would hold 11 creatures); kind 2 only (8); a not-read slot counted as
    ///     set or initial; another zone's list used; the fields appended after MissingFiles.
    /// </summary>
    [Fact]
    public void ZoneRecordsSummarizeTheirCreatures()
    {
        WriteInstall();

        var records = Populate();

        var alpha = Single(records, "alpha");
        Assert.Equal(AlphaZoneFields, alpha.Fields.Keys);
        Assert.Equal(10, alpha.Fields["Creatures"]);
        Assert.Equal("6 file found, 1 outside the 256 slots, 3 not read; 2 set in Init, 5 initial",
            alpha.Fields["AttackNoises"]);
        Assert.Equal("1 file found, 4 vacant (NULL.wav), 1 outside the 256 slots, 2 not requested, 2 not read; 3 set in Init, 5 initial",
            alpha.Fields["DeathNoises"]);
        Assert.Equal("1 file absent, 7 past the list, 1 not requested, 1 not read; 3 set in Init, 6 initial",
            alpha.Fields["HitNoises"]);
        Assert.Equal(NoiseScope, alpha.Fields["NoiseScope"]);

        var beta = Single(records, "beta");
        Assert.Equal(1, beta.Fields["Creatures"]);
        Assert.Equal("1 vacant (NULL.wav); 1 set in Init", beta.Fields["AttackNoises"]);
        Assert.Equal("1 file found; 1 set in Init", beta.Fields["DeathNoises"]);
        Assert.Equal("1 vacant (NULL.wav); 1 set in Init", beta.Fields["HitNoises"]);
        Assert.Equal(NoiseScope, beta.Fields["NoiseScope"]);

        var gamma = Single(records, "gamma");
        Assert.Equal(1, gamma.Fields["Creatures"]);
        foreach (var field in SummaryFields)
        {
            Assert.Equal("1 no sound list; 1 set in Init", gamma.Fields[field]);
        }
    }

    /// <summary>
    ///     Each sound record counts per event the creatures whose final slot it is and whose own zone list names a file
    ///     there, found or absent, and gives one line per zone and source, appended after its PlaySound fields. Control:
    ///     wolf's attack slot 1 is placed in all three zones, and only alpha's list names a file there. Catches: a slot
    ///     counted whatever the zone's list holds (Sound001's attack would be 2 or 3); one script's placements in two
    ///     zones merged into one line; the absent file not said; an initial slot credited to a script; a not-read slot
    ///     counted.
    /// </summary>
    [Fact]
    public void SoundRecordsCountTheCreaturesUsingThem()
    {
        WriteInstall();

        var records = Populate();

        Assert.Equal(SoundIds, records.Where(static r => r.RecordType == "SSND").Select(static r => r.EditorId));
        foreach (var (sound, attack, death, hit, lines) in SoundUsers)
        {
            var record = Single(records, sound);
            Assert.Equal(attack, record.Fields["AttackPlacements"]);
            Assert.Equal(death, record.Fields["DeathPlacements"]);
            Assert.Equal(hit, record.Fields["HitPlacements"]);
            Assert.Equal(lines, ((string)record.Fields["CreatureNoises"]!).Split('\n'));
        }

        Assert.Equal(Sound000Fields, Single(records, "Sound000").Fields.Keys);
    }

    /// <summary>
    ///     A script that calls a setter lists every call on its script record, after Sounds and before Source: an
    ///     evaluated Init call with what its slot gives (or why the event's path does not request it, or that it lies
    ///     outside the 256 slots), an Init call that is not evaluated with the reason, a later Init call of the same event
    ///     named, and a call outside Init as not applied. Control: trader.s, idle.s and stub.s call no setter and get no
    ///     field. Catches: Noises after Source; the reader's LF-only line (crystal's calls would be on line 1); a call in a
    ///     comment counted (rat line 11); a call outside Init applied; a receiver or a condition ignored.
    /// </summary>
    [Fact]
    public void ScriptRecordsListTheirNoiseSetters()
    {
        WriteInstall();

        var records = Populate();

        Assert.Equal(WolfScriptFields, Script(records, @"monsters\wolf.s").Fields.Keys);
        foreach (var (file, lines) in ScriptNoises)
        {
            Assert.Equal(lines, ((string)Script(records, file).Fields["Noises"]!).Split('\n'));
        }

        foreach (var file in NoNoiseScripts)
        {
            Assert.False(Script(records, file).Fields.ContainsKey("Noises"));
        }
    }

    /// <summary>
    ///     The same install read with and without entities.txt: without it no placement, zone or sound record gets a
    ///     creature field, every script record's Noises is the same, and the records come in the same FormID order once
    ///     the definition records (which only entities.txt makes) are left out. Control: with entities.txt the fields are
    ///     there (12 placements, 3 zones, 4 sound records, 5 scripts). Catches: a record added or moved by the creature
    ///     fields; a creature assumed without a kind; Noises tied to entities.txt.
    /// </summary>
    [Fact]
    public void WithoutEntitiesTxtNoRecordMovesAndNoCreatureFieldIsWritten()
    {
        WriteInstall();
        var withTable = Populate();
        File.Delete(Path.Combine(_root, "entities.txt"));
        var withoutTable = Populate();

        Assert.Equal(12, withTable.Count(static r => r.RecordType == "SENT" && r.Fields.ContainsKey("NoiseScript")));
        Assert.Equal(3, withTable.Count(static r => r.RecordType == "SZON" && r.Fields.ContainsKey("Creatures")));
        Assert.Equal(4, withTable.Count(static r => r.RecordType == "SSND" && r.Fields.ContainsKey("AttackPlacements")));
        Assert.Equal(9, withTable.Count(static r => r.RecordType == "SDEF"));

        Assert.DoesNotContain(withoutTable, static r => r.RecordType == "SENT" && r.Fields.ContainsKey("NoiseScript"));
        Assert.DoesNotContain(withoutTable, static r => r.RecordType == "SZON" && r.Fields.ContainsKey("Creatures"));
        Assert.DoesNotContain(withoutTable,
            static r => r.RecordType == "SSND" && r.Fields.ContainsKey("AttackPlacements"));

        var noises = NoisesOf(withTable);
        Assert.Equal(5, noises.Count(static script => script.Noises is not null));
        Assert.Equal(noises, NoisesOf(withoutTable));

        Assert.Equal(withTable.Where(static r => r.RecordType != "SDEF").Select(static r => r.FormId),
            withoutTable.Select(static r => r.FormId));
    }

    /// <summary>
    ///     The zone and placement fields are written only on the records at their indexes, which must carry the zone's
    ///     and the placement's FormIDs; otherwise the load stops and no placement field is written anywhere. Control: the
    ///     right indexes pass and the fields appear. Catches: a field written on whatever record sits at an index; an
    ///     index past the end read as a miss.
    /// </summary>
    [Fact]
    public void APlacementFieldOutOfPlaceStopsTheLoad()
    {
        var creature = new ShadowkeyPlacedCreature("alpha", 0, @"monsters\wolf.s", @"monsters\wolf.s",
            new ShadowkeyNoiseSlot(3, null, ShadowkeyNoiseOutcome.NoSoundList, null),
            new ShadowkeyNoiseSlot(4, null, ShadowkeyNoiseOutcome.NoSoundList, null),
            new ShadowkeyNoiseSlot(5, null, ShadowkeyNoiseOutcome.NoSoundList, null));

        var records = HandBuiltRecords();
        ShadowkeyCreatureNoises.AddZoneAndPlacementFields(records, [AlphaZone(0, 1)], [creature]);
        Assert.Equal(2, records.Count);
        Assert.Equal(1, records[0].Fields["Creatures"]);
        Assert.Equal("1 no sound list; 1 initial", records[0].Fields["AttackNoises"]);
        Assert.Equal("MissingFiles", records[0].Fields.Keys.Last());
        Assert.Equal(@"monsters\wolf.s", records[1].Fields["NoiseScript"]);
        Assert.Equal("slot 3 (initial): no sound list read for the zone", records[1].Fields["AttackNoise"]);

        foreach (var (zoneRecord, firstPlacementRecord) in MisplacedIndexes)
        {
            var misplaced = HandBuiltRecords();
            var error = Assert.Throws<InvalidOperationException>(() =>
                ShadowkeyCreatureNoises.AddZoneAndPlacementFields(
                    misplaced, [AlphaZone(zoneRecord, firstPlacementRecord)], [creature]));
            Assert.Contains("'alpha' is not at its place", error.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(misplaced, static r => r.Fields.ContainsKey("NoiseScript"));
        }
    }

    /// <summary>
    ///     A creature whose script file is listed but whose bytes were not read (past the bytes a script record reads)
    ///     says so, and none of its slots is read. Control: the same row with the file parsed reads its initial slots.
    ///     Catches: an unread script taken as one without setters, so the constructor's slots shown as known.
    /// </summary>
    [Fact]
    public void AScriptWhoseBytesWereNotReadIsNotRead()
    {
        var zone = new ShadowkeyNoiseZone("alpha", 0, 1,
            [new ShadowkeyEntity(0, 0, 0, 0, 0, 0, 256, 20, "noname", "big.s")], null);
        var entities = ShadowkeyTextTables.ParseEntities("20 0 2 big.s", "entities.txt");
        var catalog = new ShadowkeySoundCatalog([], new HashSet<string>(StringComparer.OrdinalIgnoreCase));
        var setters = new Dictionary<string, List<ShadowkeyNoiseSetter>>(StringComparer.Ordinal);
        var cancellationToken = TestContext.Current.CancellationToken;

        var unread = Assert.Single(
            ShadowkeyCreatureNoises.Assign([zone], entities, BigScript, [], setters, catalog, cancellationToken));
        Assert.Equal("big.s: not read by BMT's reader (its bytes were not read)", unread.NoiseScript);
        Assert.Equal("big.s", unread.ScriptPath);
        Assert.All(Events, noiseEvent =>
        {
            var slot = unread.Of(noiseEvent);
            Assert.Equal(ShadowkeyNoiseOutcome.NotRead, slot.Outcome);
            Assert.Null(slot.Slot);
            Assert.Null(slot.Setter);
        });

        const string text = "{ Init[ () { SetName(1); } ] }";
        var parsed = new ShadowkeyParsedScript("big.s", "big.s", text,
            ShadowkeySimkinScript.ParseText(text, "big.s", true), ShadowkeySimkinLines.Starts(text));
        var read = Assert.Single(
            ShadowkeyCreatureNoises.Assign([zone], entities, BigScript, [parsed], setters, catalog, cancellationToken));
        Assert.Equal("big.s", read.NoiseScript);
        Assert.Equal(ShadowkeyNoiseOutcome.NoSoundList, read.Attack.Outcome);
        Assert.Equal<short?>(3, read.Attack.Slot);
    }

    /// <summary>
    ///     One slot resolved in alpha's list (slots 0 to 4: a.wav, b.wav, Sounds\c.wav, d.wav, NULL.wav; the root holds
    ///     a.wav to d.wav), the first rule that applies: the hit path requests only slots above 0 and the death path
    ///     skips -1; outside 0 to 255; no list; past the list; vacant; the file found or absent. Each event is checked on
    ///     a slot another event treats differently, and slot 1 with and without the list. Catches: the hit filter applied
    ///     to death or attack, death 0 skipped, 256 or -1 read as past the list, a missing list read as an empty one.
    /// </summary>
    [Theory]
    [InlineData(ShadowkeyNoiseEvent.Hit, 0, true, ShadowkeyNoiseOutcome.NotRequested)]
    [InlineData(ShadowkeyNoiseEvent.Hit, -3, true, ShadowkeyNoiseOutcome.NotRequested)]
    [InlineData(ShadowkeyNoiseEvent.Hit, 300, true, ShadowkeyNoiseOutcome.OutsideTable)]
    [InlineData(ShadowkeyNoiseEvent.Death, -1, true, ShadowkeyNoiseOutcome.NotRequested)]
    [InlineData(ShadowkeyNoiseEvent.Death, 0, true, ShadowkeyNoiseOutcome.FileFound)]
    [InlineData(ShadowkeyNoiseEvent.Attack, -1, true, ShadowkeyNoiseOutcome.NotRequested)]
    [InlineData(ShadowkeyNoiseEvent.Attack, -2, true, ShadowkeyNoiseOutcome.OutsideTable)]
    [InlineData(ShadowkeyNoiseEvent.Attack, 256, true, ShadowkeyNoiseOutcome.OutsideTable)]
    [InlineData(ShadowkeyNoiseEvent.Attack, 255, true, ShadowkeyNoiseOutcome.PastList)]
    [InlineData(ShadowkeyNoiseEvent.Attack, 4, true, ShadowkeyNoiseOutcome.Vacant)]
    [InlineData(ShadowkeyNoiseEvent.Attack, 2, true, ShadowkeyNoiseOutcome.FileAbsent)]
    [InlineData(ShadowkeyNoiseEvent.Attack, 1, true, ShadowkeyNoiseOutcome.FileFound)]
    [InlineData(ShadowkeyNoiseEvent.Attack, 1, false, ShadowkeyNoiseOutcome.NoSoundList)]
    internal void ResolveFollowsTheEventFilters(ShadowkeyNoiseEvent noiseEvent, int slot, bool withList,
        ShadowkeyNoiseOutcome expected)
    {
        var list = ShadowkeySoundList.Parse(AlphaSounds, "alpha_sounds.txt");
        var catalog = new ShadowkeySoundCatalog([new ShadowkeySoundListFile("alpha", list)],
            new HashSet<string>(RootSounds, StringComparer.OrdinalIgnoreCase));

        var resolved = ShadowkeyCreatureNoises.Resolve(noiseEvent, checked((short)slot), null,
            withList ? list : null, catalog);

        Assert.Equal(expected, resolved.Outcome);
        Assert.Equal<short?>(checked((short)slot), resolved.Slot);
    }

    /// <summary>The first exact Init selects the receiver and the signed low-halfword store.</summary>
    [Theory]
    [InlineData("Init[(){setattacknoise(7); }]", 7, null)]
    [InlineData("init[(){SetAttackNoise(7); }]", 3, null)]
    [InlineData("init[(){SetAttackNoise(9); }] Init[(){SetAttackNoise(7); }]", 7, null)]
    [InlineData("Init[(){SetAttackNoise(7); }] Init[(){SetAttackNoise(8); }]", 7, null)]
    [InlineData("Init[(){self.SetAttackNoise(32768); }]", -32768, null)]
    [InlineData("Init[(){SetAttackNoise(-32769); }]", 32767, null)]
    [InlineData("Init[(){SetAttackNoise(65535); }]", -1, null)]
    [InlineData("Init[(){SetAttackNoise(70000); }]", 4464, null)]
    [InlineData("Init[(){SetAttackNoise(2147483648); }]", null, "does not fit the signed 32-bit interpreter integer")]
    [InlineData("Init[(){Level.SetAttackNoise(7); }]", null, "it names a receiver")]
    [InlineData("Init[(){Self.SetAttackNoise(7); }]", null, "it names a receiver")]
    public void InitUsesTheGameNameReceiverAndIntegerRules(string members, int? expected, string? reason)
    {
        WriteInstall();
        WriteText("shade.s", "{" + members + "}");

        var records = Populate();
        var field = Assert.IsType<string>(Sent(records, "alpha", 11).Fields["AttackNoise"]);
        if (expected.HasValue)
        {
            Assert.StartsWith(FormattableString.Invariant($"slot {expected.Value} ("), field, StringComparison.Ordinal);
            if (expected == -1)
            {
                Assert.Contains("the attack sound request skips -1", field, StringComparison.Ordinal);
            }
        }
        else
        {
            Assert.Contains(reason!, field, StringComparison.Ordinal);
        }
    }

    /// <summary>A kind-13 death skips a positive slot that an ordinary creature with the same script requests.</summary>
    [Fact]
    public void Kind13SkipsEvenAPositiveDeathSlot()
    {
        WriteInstall();
        WriteText("shade.s", "{ Init[(){self.SetDeathNoise(4); }] }");
        File.WriteAllBytes(Path.Combine(_root, "alpha.ent"),
            Ent(Placement(80, "special", "shade.s"), Placement(20, "ordinary", "shade.s")));

        var records = Populate();
        Assert.Equal("slot 4 (SetDeathNoise at line 1 in Init): kind 13 skips its death sound",
            Sent(records, "alpha", 0).Fields["DeathNoise"]);
        Assert.Equal("slot 4 (SetDeathNoise at line 1 in Init): NULL.wav" + FillsNothing,
            Sent(records, "alpha", 1).Fields["DeathNoise"]);
    }

    /// <summary>Non-ASCII letters accepted by ParseText never match a native ASCII command.</summary>
    [Fact]
    public void NativeNamesFoldAsciiLettersOnly()
    {
        const string name = "\u017fetAttackNoise";
        const string body = "{ Init[(){ " + name + "(7); }] }";
        var script = ShadowkeySimkinScript.ParseText(body, "case.s", true);
        Assert.Equal(name, Assert.Single(Assert.Single(script.Methods).Calls).Method);
        Assert.Null(ShadowkeyCreatureNoises.EventOf(name));
    }

    private List<GenericEsmRecord> Populate()
    {
        var records = new RecordCollection();
        using var install = new LooseFileSystem(_root);
        ShadowkeyRecordSource.Populate(install, records, TestContext.Current.CancellationToken);
        return records.GenericRecords;
    }

    private static GenericEsmRecord Single(List<GenericEsmRecord> records, string editorId)
    {
        return records.Single(r => r.EditorId == editorId);
    }

    /// <summary>The placement record of row <paramref name="index" /> of <paramref name="zone" />'s .ent.</summary>
    private static GenericEsmRecord Sent(List<GenericEsmRecord> records, string zone, int index)
    {
        return records.Single(r =>
            r.RecordType == "SENT" && (string?)r.Fields["Zone"] == zone && (int)r.Fields["Index"]! == index);
    }

    /// <summary>The script record of the file the install spells <paramref name="file" />.</summary>
    private static GenericEsmRecord Script(List<GenericEsmRecord> records, string file)
    {
        return records.Single(r => r.RecordType == "SSIM" && (string?)r.Fields["File"] == file);
    }

    /// <summary>Every script record's file and Noises (null when it has none), in record order.</summary>
    private static List<(string? File, string? Noises)> NoisesOf(List<GenericEsmRecord> records)
    {
        return records.Where(static r => r.RecordType == "SSIM")
            .Select(static r => ((string?)r.Fields["File"], r.Fields.GetValueOrDefault("Noises") as string))
            .ToList();
    }

    /// <summary>alpha with its zone record and first placement record at the given indexes, and no list.</summary>
    private static ShadowkeyNoiseZone AlphaZone(int zoneRecord, int firstPlacementRecord)
    {
        return new ShadowkeyNoiseZone("alpha", zoneRecord, firstPlacementRecord, [], null);
    }

    /// <summary>alpha's zone record, then its row-0 placement record, as the source lays them out.</summary>
    private static List<GenericEsmRecord> HandBuiltRecords()
    {
        return
        [
            new GenericEsmRecord
            {
                FormId = ShadowkeyRecordSource.ZoneFormId("alpha"),
                RecordType = "SZON",
                EditorId = "alpha",
                Fields = new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["Stem"] = "alpha",
                    ["MissingFiles"] = "alpha.stn"
                }
            },
            new GenericEsmRecord
            {
                FormId = ShadowkeyRecordSource.EntityFormId("alpha", 0),
                RecordType = "SENT",
                EditorId = "alpha_0000_wolf",
                Fields = new Dictionary<string, object?>(StringComparer.Ordinal)
                {
                    ["Zone"] = "alpha",
                    ["Index"] = 0
                }
            }
        ];
    }

    /// <summary>
    ///     Three zones, each a .zon with one trigger: alpha's .ent holds twelve rows (a player start, creatures of kinds 2, 7
    ///     and 13 in every state of the script rule, and a kind-1 prop), beta's and gamma's one row each naming wolf.s in
    ///     another spelling; entities.txt (9 rows), alpha's and beta's sound lists (gamma has none), four sound files at
    ///     the root, and eight scripts (crystal.s ends every line but the last in a lone CR).
    /// </summary>
    private void WriteInstall()
    {
        foreach (var stem in ZoneStems)
        {
            File.WriteAllBytes(Path.Combine(_root, stem + ".zon"), Zon(("gate", 0, 0, 1, 1)));
        }

        File.WriteAllBytes(Path.Combine(_root, "alpha.ent"), Ent(
            Placement(1, "start", string.Empty),
            Placement(20, "wolf", @"monsters\Wolf.s"),
            Placement(20, "nul", "null"),
            Placement(20, "idle", "idle.s"),
            Placement(70, "trader", "trader.s"),
            Placement(30, "crystal", "crystal.s"),
            Placement(40, "rat", "rat.s"),
            Placement(50, "prop", "prop.s"),
            Placement(60, "ghost", @"monsters\ghost.s"),
            Placement(80, "golem", "door"),
            Placement(90, "stub", "stub.s"),
            Placement(30, "shade", "shade.s")));
        File.WriteAllBytes(Path.Combine(_root, "beta.ent"), Ent(Placement(20, "wolf", @"monsters\wolf.s")));
        File.WriteAllBytes(Path.Combine(_root, "gamma.ent"), Ent(Placement(20, "wolf", "MONSTERS/Wolf.s")));

        WriteText("entities.txt",
            "1 0 2 !player\r\n20 0 2 monsters\\Wolf.s\r\n70 0 7 trader.s\r\n30 0 2 crystal.s\r\n40 0 2 rat.s\r\n" +
            "50 0 1 prop.s\r\n60 0 2 monsters\\ghost.s\r\n80 0 13 !golem\r\n90 0 2 stub.s\r\n");
        WriteText("alpha_sounds.txt", AlphaSounds);
        WriteText("beta_sounds.txt", BetaSounds);
        foreach (var sound in RootSounds)
        {
            File.WriteAllBytes(Path.Combine(_root, sound), [0x52, 0x49, 0x46, 0x46]);
        }

        WriteText(@"monsters\wolf.s",
            "{\r\n\tInit[ (s)\r\n\t{\r\n\t\tSetAttackNoise(1);\r\n\t\tSetDeathNoise(0);\r\n\t\tSetIsHitNoise(2);\r\n" +
            "\t\tPlaySound(0);\r\n\t}]\r\n}");

        // Every line but the last ends in a lone CR: the record rule counts them, the reader's LF-only line does not.
        WriteText("crystal.s",
            "{\rInit[()\r{\rSetIsHitNoise(1);\r// note\rSetIsHitNoise(6);\rSetDeathNoise(-1);\rSetAttackNoise(300);\r}]\r}");
        WriteText("rat.s",
            "{\r\n\tInit[ (s)\r\n\t{\r\n\t\tif (s)\r\n\t\t{\r\n\t\t\tSetAttackNoise(0);\r\n\t\t}\r\n" +
            "\t\tSetIsHitNoise(0);\r\n\t\tSetDeathNoise(0);\r\n\t\tGetPlayer().SetDeathNoise(2);\r\n" +
            "\t\t// SetDeathNoise(1);\r\n\t}]\r\n\tOnHit[ (s)\r\n\t{\r\n\t\tSetAttackNoise(1);\r\n\t}]\r\n}");
        WriteText("shade.s",
            "{\r\n\tInit[()\r\n\t{\r\n\t\tSetAttackNoise(1);\r\n\t\tSetAttackNoise(x);\r\n\t\tSetDeathNoise(40000);\r\n" +
            "\t}]\r\n}");
        WriteText("prop.s", "{\r\n\tInit[()\r\n\t{\r\n\t\tSetAttackNoise(2);\r\n\t}]\r\n}");
        WriteText("trader.s", "{\r\n\tInit[()\r\n\t{\r\n\t\tSetName(1);\r\n\t}]\r\n}");
        WriteText("idle.s", "{\r\n\tOnUse[ (s)\r\n\t{\r\n\t\tSetName(1);\r\n\t}]\r\n}");

        // No '{': the reader refuses the file.
        WriteText("stub.s", "Init");
    }

    /// <summary>Writes a text file below the temporary directory, one byte per character; a backslash is a folder.</summary>
    private void WriteText(string relative, string text)
    {
        var path = Path.Combine(_root, relative.Replace('\\', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Encoding.Latin1.GetBytes(text));
    }

    private static byte[] Zon(params (string Name, ushort X0, ushort Y0, ushort X1, ushort Y1)[] rectangles)
    {
        var bytes = new byte[2 + 72 * rectangles.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)rectangles.Length);
        for (var i = 0; i < rectangles.Length; i++)
        {
            var record = bytes.AsSpan(2 + i * 72);
            BinaryPrimitives.WriteUInt16LittleEndian(record, rectangles[i].X0);
            BinaryPrimitives.WriteUInt16LittleEndian(record[2..], rectangles[i].Y0);
            BinaryPrimitives.WriteUInt16LittleEndian(record[4..], rectangles[i].X1);
            BinaryPrimitives.WriteUInt16LittleEndian(record[6..], rectangles[i].Y1);
            WriteFixedText(record.Slice(8, 64), rectangles[i].Name);
        }

        return bytes;
    }

    private static byte[] Ent(params byte[][] placements)
    {
        var bytes = new byte[4 + 72 * placements.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, (uint)placements.Length);
        for (var i = 0; i < placements.Length; i++)
        {
            placements[i].CopyTo(bytes.AsSpan(4 + i * 72));
        }

        return bytes;
    }

    /// <summary>A 72-byte .ent row at the origin with scale 1 (256), naming <paramref name="entityId" />.</summary>
    private static byte[] Placement(uint entityId, string name, string script)
    {
        var record = new byte[72];
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(24), 256);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(26), 0xCCCC);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(28), entityId);
        WriteFixedText(record.AsSpan(32, 8), name);
        WriteFixedText(record.AsSpan(40, 32), script);
        return record;
    }

    /// <summary>A fixed-width text field: the text, a NUL, then 0xCC fill, as the game's editor wrote them.</summary>
    private static void WriteFixedText(Span<byte> field, string text)
    {
        field.Fill(0xCC);
        var bytes = Encoding.Latin1.GetBytes(text);
        bytes.AsSpan(0, Math.Min(bytes.Length, field.Length)).CopyTo(field);
        if (bytes.Length < field.Length)
        {
            field[bytes.Length] = 0;
        }
    }
}

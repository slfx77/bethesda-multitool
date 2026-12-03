using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>A creature event whose sound slot a Shadowkey script sets (<see cref="ShadowkeyCreatureNoises" />).</summary>
internal enum ShadowkeyNoiseEvent
{
    /// <summary>The attack slot: <c>SetAttackNoise</c>; the creature constructor sets 3.</summary>
    Attack,

    /// <summary>The death slot: <c>SetDeathNoise</c>; the creature constructor sets 4.</summary>
    Death,

    /// <summary>The hit slot: <c>SetIsHitNoise</c>; the creature constructor sets 5.</summary>
    Hit
}

/// <summary>
///     What a creature's final slot leads to in the sound list of the placement's own zone
///     (<see cref="ShadowkeyCreatureNoises.Resolve" />).
/// </summary>
internal enum ShadowkeyNoiseOutcome
{
    /// <summary>The list names a file for the slot, and the install holds a file at that path (case ignored).</summary>
    FileFound,

    /// <summary>The list names a file for the slot that the install does not hold at that path.</summary>
    FileAbsent,

    /// <summary>The list's row is <c>NULL.wav</c> (case ignored): the list fills nothing into the slot.</summary>
    Vacant,

    /// <summary>The slot lies past the list's last row: the list fills nothing into it.</summary>
    PastList,

    /// <summary>The slot lies outside the game's 256 slots; what the game does with it is not read.</summary>
    OutsideTable,

    /// <summary>The event's path does not request the slot: a hit slot below 1, an attack or death slot of -1, or a kind-13 death.</summary>
    NotRequested,

    /// <summary>No sound list was read for the zone.</summary>
    NoSoundList,

    /// <summary>
    ///     Not read: the script's bytes were not read or BMT's reader refused the script, or the last Init setter of the
    ///     event is not evaluated.
    /// </summary>
    NotRead
}

/// <summary>
///     One creature noise setter call of a script, as the records read it: the event, the method it sits in, whether that
///     method is the Init BMT's reader takes, the call's line, the call as written, and for an Init call the slot when it
///     is evaluated, else the reason.
/// </summary>
/// <param name="Event">The event the setter writes.</param>
/// <param name="Member">The name of the kept method that holds the call.</param>
/// <param name="InInit">Whether the call belongs to the first method named exactly Init.</param>
/// <param name="Line">The line of the call's name; CR LF, LF and a lone CR each end a line.</param>
/// <param name="Call">The call as written (<see cref="ShadowkeySimkinCall.Describe" />).</param>
/// <param name="Slot">The slot, for an Init call that is evaluated; else null.</param>
/// <param name="Unevaluated">Why an Init call is not evaluated; null when it is, and for a call outside Init.</param>
internal sealed record ShadowkeyNoiseSetter(
    ShadowkeyNoiseEvent Event, string Member, bool InInit, int Line, string Call, short? Slot, string? Unevaluated)
{
    /// <summary>The integer reached the setter but changed when the game stored its low 16 bits.</summary>
    public bool UsedLow16Bits { get; init; }
}

/// <summary>
///     One zone as the record source visited it: the index of its <c>SZON</c> among the collection's generic records, the
///     index of its first <c>SENT</c>, its <c>.ent</c> rows, and its own sound list.
/// </summary>
/// <param name="Stem">The zone's stem.</param>
/// <param name="ZoneRecord">The index of the zone's <c>SZON</c>.</param>
/// <param name="FirstPlacementRecord">The index of the zone's first <c>SENT</c>; row i's is this index plus i.</param>
/// <param name="Placements">The zone's <c>.ent</c> rows, in file order.</param>
/// <param name="SoundList">The zone's own sound list, or null when the zone has none.</param>
internal sealed record ShadowkeyNoiseZone(
    string Stem, int ZoneRecord, int FirstPlacementRecord, IReadOnlyList<ShadowkeyEntity> Placements,
    ShadowkeySoundList? SoundList);

/// <summary>One event's final slot of a creature placement.</summary>
/// <param name="Slot">The slot; null when it is not read.</param>
/// <param name="Setter">
///     The Init setter that decides the slot; null for the constructor's slot, and when the script was not read.
/// </param>
/// <param name="Outcome">What the slot leads to in the zone's list.</param>
/// <param name="Row">The zone list's row of the slot, when the slot is requested, inside the table and in the list.</param>
internal sealed record ShadowkeyNoiseSlot(
    short? Slot, ShadowkeyNoiseSetter? Setter, ShadowkeyNoiseOutcome Outcome, ShadowkeySoundSlot? Row)
{
    /// <summary>Kind 13 skips the death request even when its stored slot is positive or unknown.</summary>
    public bool SkippedByKind13 { get; init; }
}

/// <summary>One creature placement and its three final slots.</summary>
/// <param name="Zone">The zone's stem.</param>
/// <param name="Index">The row's index in the zone's <c>.ent</c>.</param>
/// <param name="NoiseScript">
///     The text of the placement's NoiseScript field: the script loaded, or why the slots are the initial ones or not
///     read.
/// </param>
/// <param name="ScriptPath">
///     The path of the script file the row names, as the install spells it; null when the field loads no file.
/// </param>
/// <param name="Attack">The attack slot.</param>
/// <param name="Death">The death slot.</param>
/// <param name="Hit">The hit slot.</param>
internal sealed record ShadowkeyPlacedCreature(
    string Zone,
    int Index,
    string NoiseScript,
    string? ScriptPath,
    ShadowkeyNoiseSlot Attack,
    ShadowkeyNoiseSlot Death,
    ShadowkeyNoiseSlot Hit)
{
    /// <summary>The slot of <paramref name="noiseEvent" />.</summary>
    /// <param name="noiseEvent">The event.</param>
    /// <returns>The slot.</returns>
    public ShadowkeyNoiseSlot Of(ShadowkeyNoiseEvent noiseEvent)
    {
        return noiseEvent switch
        {
            ShadowkeyNoiseEvent.Attack => Attack,
            ShadowkeyNoiseEvent.Death => Death,
            ShadowkeyNoiseEvent.Hit => Hit,
            _ => throw new ArgumentOutOfRangeException(nameof(noiseEvent))
        };
    }
}

/// <summary>
///     The creature noises of a Shadowkey (2004, N-Gage) application directory, as fields on records that already exist:
///     the sound slot each creature placement holds for its attack, its death and its hit once its zone is loaded, and
///     what the placement's own zone list gives in that slot. No record is added or moved. The scripts are Latin-1 text
///     and the lists plain text; J2ME is BIG-endian; Shadowkey's binary files are LITTLE-endian (the N-Gage's ARM);
///     nothing here reads them. What the game does: 6r51.app, read 2026-12-03; docs/formats/reference/shadowkey.md.
///     <list type="number">
///         <item>
///             A creature is a <c>.ent</c> row whose id, read signed, is above 1 (id 1 is a player start, and a lower id
///             creates nothing) and whose <c>entities.txt</c> row has kind 2, 7 or 13 (<see cref="IsCreatureKind" />).
///             Without <c>entities.txt</c> no row is a creature, and no placement, zone or sound record gets a creature
///             noise field.
///         </item>
///         <item>
///             The creature constructor sets attack slot 3, death slot 4 and hit slot 5 (<see cref="InitialSlot" />);
///             kind 7 keeps them.
///         </item>
///         <item>
///             The script is the row's own field at +40, never the <c>entities.txt</c> name, and there is no default
///             script. The first state that applies: the field fails <see cref="ShadowkeyScriptFiles.LoadsScript" />,
///             or its key (<see cref="ShadowkeyScriptFiles.Normalize" />: / as \, ASCII letters folded to lower case;
///             that the device folds case and separator is Inferred, see <see cref="ShadowkeyScriptFiles" />) names no
///             file of the script index: none, and the initial slots stay; the file's bytes were not read, or BMT's
///             reader refused the script: not read; the reader kept no method named exactly Init: the initial
///             slots; else the setters of Init.
///         </item>
///         <item>
///             The three native names SetAttackNoise, SetDeathNoise and SetIsHitNoise match with ASCII case folded.
///             The reader omits comments and skipped tokens. Each kept setter is listed on its script record (at most
///             <see cref="MaximumNoiseLines" /> lines, then a count of the rest); only those of Init apply.
///         </item>
///         <item>
///             An Init call is evaluated when it names no receiver or names self, sits in no if, else, while, for, switch or foreach
///             block, its first argument folds to an integer, and the number fits the signed 32-bit interpreter integer.
///             The game stores its low 16 bits and reads them signed. The first failed check supplies the reason.
///         </item>
///         <item>
///             The last Init call of an event decides the slot. When that call is not evaluated, the event is not read
///             and no earlier number takes its place; with no call, the initial slot stays.
///         </item>
///         <item>
///             A slot resolves in the placement's own zone list (<see cref="Resolve" />), the first that applies: a hit
///             slot below 1, an attack or death slot of -1, or a kind-13 death is not requested; a slot outside 0 to 255 is outside the game's
///             table; no list was read for the zone; the slot is past the list; its row is <c>NULL.wav</c> (vacant);
///             the install holds the row's file, or it does not.
///         </item>
///         <item>
///             Lines count CR LF, LF and a lone CR each as one line end
///             (<see cref="ShadowkeyMenuOpenings.LineOfCall" />).
///         </item>
///         <item>
///             Init runs once, at zone load. Not covered: creatures created later, later writes by the game, a sound a
///             slot keeps from an earlier list, and whether an event happens or is heard.
///         </item>
///     </list>
/// </summary>
internal static class ShadowkeyCreatureNoises
{
    /// <summary>The slots of the game's sound table that a zone's list fills, 0 to 255.</summary>
    public const int SlotTableSize = 256;

    /// <summary>The most lines a script record's Noises and a sound record's CreatureNoises hold.</summary>
    public const int MaximumNoiseLines = 256;

    /// <summary>The NoiseScope field of every zone record with a creature.</summary>
    public const string NoiseScopeSentence =
        "Slots after zone load: the constructor's 3, 4 and 5, then the last Init setter of the script the placement's own row names. Not covered: creatures created later, later writes by the game (one sets the hit slot to 5 or 91), a sound a slot keeps from an earlier list, and whether an event happens or is heard.";

    private const string AttackSetter = "SetAttackNoise";
    private const string DeathSetter = "SetDeathNoise";
    private const string HitSetter = "SetIsHitNoise";

    private const short InitialAttackSlot = 3;
    private const short InitialDeathSlot = 4;
    private const short InitialHitSlot = 5;

    private const string NoisesField = "Noises";
    private const string NoiseScriptField = "NoiseScript";
    private const string CreaturesField = "Creatures";
    private const string NoiseScopeField = "NoiseScope";
    private const string CreatureNoisesField = "CreatureNoises";
    private const string SlotField = "Slot";

    private const string OutsideTableText =
        "outside the game's 256 slots (what the game does with it is not read)";

    private const string FillsNothing = "so the zone's list fills nothing into the slot";

    /// <summary>The script record's fields that Noises goes before.</summary>
    private static readonly HashSet<string> SourceFields = new(["Source", "SourceOmitted"], StringComparer.Ordinal);

    /// <summary>The zone record's fields that the creature summaries go before.</summary>
    private static readonly HashSet<string> ZoneTableFields =
        new(["Locks", "Paths", "PathPoints", "StatePlacementRecords", "MissingFiles"], StringComparer.Ordinal);

    /// <summary>No field: the added fields go last.</summary>
    private static readonly HashSet<string> NoFields = new(StringComparer.Ordinal);

    /// <summary>The events, in the order every field and line names them.</summary>
    private static readonly ShadowkeyNoiseEvent[] Events =
    [
        ShadowkeyNoiseEvent.Attack,
        ShadowkeyNoiseEvent.Death,
        ShadowkeyNoiseEvent.Hit
    ];

    /// <summary>The outcomes in the order a zone summary names them, each with its label.</summary>
    private static readonly (ShadowkeyNoiseOutcome Outcome, string Label)[] SummaryLabels =
    [
        (ShadowkeyNoiseOutcome.FileFound, "file found"),
        (ShadowkeyNoiseOutcome.FileAbsent, "file absent"),
        (ShadowkeyNoiseOutcome.Vacant, "vacant (NULL.wav)"),
        (ShadowkeyNoiseOutcome.PastList, "past the list"),
        (ShadowkeyNoiseOutcome.OutsideTable, "outside the 256 slots"),
        (ShadowkeyNoiseOutcome.NotRequested, "not requested"),
        (ShadowkeyNoiseOutcome.NoSoundList, "no sound list"),
        (ShadowkeyNoiseOutcome.NotRead, "not read")
    ];

    /// <summary>
    ///     Whether an <c>entities.txt</c> kind builds a creature: 2, 7 (the merchants, on the same creature base) or 13
    ///     (which chains to it too; no shipped row uses it, and its event paths are not read).
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>True for 2, 7 and 13.</returns>
    public static bool IsCreatureKind(int kind)
    {
        return kind is 2 or 7 or 13;
    }

    /// <summary>The slot the creature constructor sets for <paramref name="noiseEvent" />: attack 3, death 4, hit 5.</summary>
    /// <param name="noiseEvent">The event.</param>
    /// <returns>The slot.</returns>
    public static short InitialSlot(ShadowkeyNoiseEvent noiseEvent)
    {
        return noiseEvent switch
        {
            ShadowkeyNoiseEvent.Attack => InitialAttackSlot,
            ShadowkeyNoiseEvent.Death => InitialDeathSlot,
            ShadowkeyNoiseEvent.Hit => InitialHitSlot,
            _ => throw new ArgumentOutOfRangeException(nameof(noiseEvent))
        };
    }

    /// <summary>The name of the setter of <paramref name="noiseEvent" /> as the scripts write it.</summary>
    /// <param name="noiseEvent">The event.</param>
    /// <returns><c>SetAttackNoise</c>, <c>SetDeathNoise</c> or <c>SetIsHitNoise</c>.</returns>
    public static string SetterName(ShadowkeyNoiseEvent noiseEvent)
    {
        return noiseEvent switch
        {
            ShadowkeyNoiseEvent.Attack => AttackSetter,
            ShadowkeyNoiseEvent.Death => DeathSetter,
            ShadowkeyNoiseEvent.Hit => HitSetter,
            _ => throw new ArgumentOutOfRangeException(nameof(noiseEvent))
        };
    }

    /// <summary>The event whose setter <paramref name="method" /> names, after ASCII-only case folding, or null.</summary>
    /// <param name="method">A call's method name.</param>
    /// <returns>The event, or null for any other name.</returns>
    public static ShadowkeyNoiseEvent? EventOf(string method)
    {
        ArgumentNullException.ThrowIfNull(method);
        foreach (var noiseEvent in Events)
        {
            if (Ascii.EqualsIgnoreCase(method, SetterName(noiseEvent)))
            {
                return noiseEvent;
            }
        }

        return null;
    }

    /// <summary>
    ///     The setter calls of the parsed scripts, per script key (ordinal; a script with no setter has no entry): in
    ///     method order, then call order, each with its line by the record rule
    ///     (<see cref="ShadowkeyMenuOpenings.LineOfCall" />); a call in the first method named exactly Init
    ///     is evaluated (see the type summary), any other call is
    ///     listed only.
    /// </summary>
    /// <param name="parsed">The scripts as the script records parsed them, with kept tokens.</param>
    /// <param name="cancellationToken">Checked before each script.</param>
    /// <returns>The setter calls per script key.</returns>
    public static Dictionary<string, List<ShadowkeyNoiseSetter>> SetterCalls(List<ShadowkeyParsedScript> parsed,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(parsed);
        var setters = new Dictionary<string, List<ShadowkeyNoiseSetter>>(StringComparer.Ordinal);
        foreach (var script in parsed)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var init = ExactInit(script.Script);
            var own = new List<ShadowkeyNoiseSetter>();
            foreach (var method in script.Script.Methods)
            {
                var inInit = ReferenceEquals(method, init);
                for (var j = 0; j < method.Calls.Count; j++)
                {
                    var call = method.Calls[j];
                    if (EventOf(call.Method) is not { } noiseEvent)
                    {
                        continue;
                    }

                    short? slot = null;
                    string? unevaluated = null;
                    if (inInit)
                    {
                        unevaluated = Unevaluated(call, out var value);
                        if (unevaluated is null)
                        {
                            slot = value;
                        }
                    }

                    own.Add(new ShadowkeyNoiseSetter(noiseEvent, method.Name, inInit,
                        ShadowkeyMenuOpenings.LineOfCall(script, method, j), call.Describe(), slot, unevaluated)
                    {
                        UsedLow16Bits = slot.HasValue && call.Arguments[0].Value is < short.MinValue or > short.MaxValue
                    });
                }
            }

            if (own.Count > 0)
            {
                setters.TryAdd(script.Key, own);
            }
        }

        return setters;
    }

    /// <summary>
    ///     Where <paramref name="slot" /> of <paramref name="noiseEvent" /> leads, the first that applies: a hit slot below
    ///     1 or an attack or death slot of -1, <see cref="ShadowkeyNoiseOutcome.NotRequested" />; a slot outside 0 to 255,
    ///     <see cref="ShadowkeyNoiseOutcome.OutsideTable" />; no list, <see cref="ShadowkeyNoiseOutcome.NoSoundList" />;
    ///     a slot the list does not reach, <see cref="ShadowkeyNoiseOutcome.PastList" />; a <c>NULL.wav</c> row,
    ///     <see cref="ShadowkeyNoiseOutcome.Vacant" />; else <see cref="ShadowkeyNoiseOutcome.FileFound" /> or
    ///     <see cref="ShadowkeyNoiseOutcome.FileAbsent" /> by <see cref="ShadowkeySoundCatalog.HasFile" />.
    /// </summary>
    /// <param name="noiseEvent">The event.</param>
    /// <param name="slot">The slot.</param>
    /// <param name="setter">The Init setter that decides the slot, or null for the constructor's slot.</param>
    /// <param name="list">The sound list of the placement's own zone, or null when the zone has none.</param>
    /// <param name="catalog">The install's sound lists and files.</param>
    /// <returns>The final slot.</returns>
    public static ShadowkeyNoiseSlot Resolve(ShadowkeyNoiseEvent noiseEvent, short slot, ShadowkeyNoiseSetter? setter,
        ShadowkeySoundList? list, ShadowkeySoundCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if ((noiseEvent == ShadowkeyNoiseEvent.Hit && slot < 1) ||
            (slot == -1 && noiseEvent is ShadowkeyNoiseEvent.Attack or ShadowkeyNoiseEvent.Death))
        {
            return new ShadowkeyNoiseSlot(slot, setter, ShadowkeyNoiseOutcome.NotRequested, null);
        }

        if (slot < 0 || slot >= SlotTableSize)
        {
            return new ShadowkeyNoiseSlot(slot, setter, ShadowkeyNoiseOutcome.OutsideTable, null);
        }

        if (list is null)
        {
            return new ShadowkeyNoiseSlot(slot, setter, ShadowkeyNoiseOutcome.NoSoundList, null);
        }

        if (list.Find(slot) is not { } row)
        {
            return new ShadowkeyNoiseSlot(slot, setter, ShadowkeyNoiseOutcome.PastList, null);
        }

        if (row.IsEmpty)
        {
            return new ShadowkeyNoiseSlot(slot, setter, ShadowkeyNoiseOutcome.Vacant, row);
        }

        var outcome = catalog.HasFile(row) ? ShadowkeyNoiseOutcome.FileFound : ShadowkeyNoiseOutcome.FileAbsent;
        return new ShadowkeyNoiseSlot(slot, setter, outcome, row);
    }

    /// <summary>
    ///     The creature placements of the zones, in zone order, then row order, each with its script and its three final
    ///     slots (see the type summary): a row whose id, read signed, is above 1 and whose <c>entities.txt</c> kind is a
    ///     creature's (<see cref="IsCreatureKind" />).
    /// </summary>
    /// <param name="zones">The zones, in visit order.</param>
    /// <param name="entities">The install's <c>entities.txt</c>.</param>
    /// <param name="scripts">The install's script index (<see cref="ShadowkeyScriptInventory" />).</param>
    /// <param name="parsed">The scripts whose bytes were read, as the script records parsed them.</param>
    /// <param name="setters">The setter calls per script key (<see cref="SetterCalls" />).</param>
    /// <param name="catalog">The install's sound lists and files.</param>
    /// <param name="cancellationToken">Checked before each zone.</param>
    /// <returns>The creature placements.</returns>
    public static List<ShadowkeyPlacedCreature> Assign(
        List<ShadowkeyNoiseZone> zones,
        ShadowkeyEntityTable entities,
        IReadOnlyList<ShadowkeyScriptFile> scripts,
        List<ShadowkeyParsedScript> parsed,
        Dictionary<string, List<ShadowkeyNoiseSetter>> setters,
        ShadowkeySoundCatalog catalog,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(zones);
        ArgumentNullException.ThrowIfNull(entities);
        ArgumentNullException.ThrowIfNull(scripts);
        ArgumentNullException.ThrowIfNull(parsed);
        ArgumentNullException.ThrowIfNull(setters);
        ArgumentNullException.ThrowIfNull(catalog);

        var files = new Dictionary<string, ShadowkeyScriptFile>(StringComparer.Ordinal);
        foreach (var script in scripts)
        {
            files.TryAdd(script.Key, script);
        }

        var read = new Dictionary<string, ShadowkeyParsedScript>(StringComparer.Ordinal);
        foreach (var script in parsed)
        {
            read.TryAdd(script.Key, script);
        }

        var creatures = new List<ShadowkeyPlacedCreature>();
        foreach (var zone in zones)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var i = 0; i < zone.Placements.Count; i++)
            {
                var row = zone.Placements[i];
                if (unchecked((int)row.EntityId) <= 1 || entities.Find(row.EntityId) is not { } definition ||
                    !IsCreatureKind(definition.Kind))
                {
                    continue;
                }

                var creature = Place(zone, i, row.Script, files, read, setters, catalog);
                if (definition.Kind == 13)
                {
                    var death = creature.Death with
                    {
                        Outcome = ShadowkeyNoiseOutcome.NotRequested,
                        Row = null,
                        SkippedByKind13 = true
                    };
                    creature = creature with { Death = death };
                }

                creatures.Add(creature);
            }
        }

        return creatures;
    }

    /// <summary>
    ///     The script records with a <c>Noises</c> field on each whose script calls a setter, placed before <c>Source</c>
    ///     or <c>SourceOmitted</c> (so after <c>Sounds</c>), else last; every other record unchanged. One line per call,
    ///     in method order, then call order, at most <see cref="MaximumNoiseLines" />, then <c>... and N more</c>:
    ///     <c>line L: Call: </c> and, for an evaluated Init call, its slot (a hit slot below 1 the hit path does not
    ///     request, an attack or death slot of -1 its request skips, a slot outside the game's 256 slots, else
    ///     <see cref="ShadowkeySoundRecords.DescribeSlot" /> over every list read, the menu's included, as for
    ///     <c>Sounds</c>); for an Init call that is not evaluated, <c>not evaluated (reason)</c>; either followed by
    ///     <c>; replaced at line L2</c> or <c>; line L2 follows, not evaluated</c> when a later Init call writes
    ///     the same event; for a call outside Init, <c>not applied (in Member, not Init)</c>.
    /// </summary>
    /// <param name="scriptRecords">The script records.</param>
    /// <param name="setters">The setter calls per script key (<see cref="SetterCalls" />).</param>
    /// <param name="catalog">The install's sound lists and files.</param>
    /// <returns>The records, in their order.</returns>
    public static List<GenericEsmRecord> WithScriptNoises(List<GenericEsmRecord> scriptRecords,
        Dictionary<string, List<ShadowkeyNoiseSetter>> setters, ShadowkeySoundCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(scriptRecords);
        ArgumentNullException.ThrowIfNull(setters);
        ArgumentNullException.ThrowIfNull(catalog);

        var byScript = new Dictionary<uint, List<ShadowkeyNoiseSetter>>();
        foreach (var (key, calls) in setters)
        {
            var formId = ShadowkeyScriptRecords.FormIdOf(key);
            if (!byScript.TryGetValue(formId, out var own))
            {
                own = [];
                byScript.Add(formId, own);
            }

            own.AddRange(calls);
        }

        var result = new List<GenericEsmRecord>(scriptRecords.Count);
        foreach (var record in scriptRecords)
        {
            var lines = byScript.TryGetValue(record.FormId, out var own) ? NoiseLines(own, catalog) : [];
            if (ShadowkeyMenuRecords.Bounded(lines, MaximumNoiseLines, string.Empty) is not { } noises)
            {
                result.Add(record);
                continue;
            }

            result.Add(record with { Fields = WithFieldsBefore(record.Fields, [(NoisesField, noises)], SourceFields) });
        }

        return result;
    }

    /// <summary>
    ///     Replaces, in place, each zone's <c>SZON</c> and each creature placement's <c>SENT</c> with the same record plus
    ///     its creature noise fields. On the <c>SZON</c>, before <c>Locks</c>, <c>Paths</c>, <c>PathPoints</c>,
    ///     <c>StatePlacementRecords</c> or <c>MissingFiles</c>, else last: <c>Creatures</c> (int), and, when the zone
    ///     has a creature, <c>AttackNoises</c>, <c>DeathNoises</c> and <c>HitNoises</c> (the nonzero counts per
    ///     outcome, then how many slots Init set and how many are initial) and <c>NoiseScope</c>
    ///     (<see cref="NoiseScopeSentence" />). On the <c>SENT</c>, last: <c>NoiseScript</c>, <c>AttackNoise</c>,
    ///     <c>DeathNoise</c> and <c>HitNoise</c>.
    /// </summary>
    /// <param name="records">The collection's generic records.</param>
    /// <param name="zones">The zones, in visit order, with the indexes of their records.</param>
    /// <param name="creatures">The creature placements (<see cref="Assign" />).</param>
    /// <exception cref="InvalidOperationException">
    ///     A zone's or a placement's record is not at its index (the index is out of range, or the record there has
    ///     another FormID); a noise field is never written on another record.
    /// </exception>
    public static void AddZoneAndPlacementFields(List<GenericEsmRecord> records, List<ShadowkeyNoiseZone> zones,
        List<ShadowkeyPlacedCreature> creatures)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(zones);
        ArgumentNullException.ThrowIfNull(creatures);

        var byZone = new Dictionary<string, List<ShadowkeyPlacedCreature>>(StringComparer.Ordinal);
        foreach (var creature in creatures)
        {
            if (!byZone.TryGetValue(creature.Zone, out var own))
            {
                own = [];
                byZone.Add(creature.Zone, own);
            }

            own.Add(creature);
        }

        foreach (var zone in zones)
        {
            List<ShadowkeyPlacedCreature> own = byZone.TryGetValue(zone.Stem, out var found) ? found : [];
            var zoneRecord = RecordAt(records, zone.ZoneRecord, ShadowkeyRecordSource.ZoneFormId(zone.Stem), zone.Stem);
            records[zone.ZoneRecord] =
                zoneRecord with { Fields = WithFieldsBefore(zoneRecord.Fields, ZoneFields(own), ZoneTableFields) };

            foreach (var creature in own)
            {
                var index = zone.FirstPlacementRecord + creature.Index;
                var placement = RecordAt(records, index,
                    ShadowkeyRecordSource.EntityFormId(zone.Stem, creature.Index), zone.Stem);
                records[index] = placement with
                {
                    Fields = WithFieldsBefore(placement.Fields, PlacementFields(creature, zone.SoundList), NoFields)
                };
            }
        }
    }

    /// <summary>
    ///     The sound records with, appended on each, <c>AttackPlacements</c>, <c>DeathPlacements</c> and
    ///     <c>HitPlacements</c> (int: the creature placements whose final slot of the event is the record's <c>Slot</c>
    ///     and whose own zone list names a file there, found or absent) and, when there is one, <c>CreatureNoises</c>: one
    ///     line per event, zone and source, <c>event in zone: N placements, path line L</c> (or <c>initial</c>), with
    ///     <c>, file absent</c> when the zone list's file is absent; by event (attack, death, hit), then zone visit order,
    ///     then first placement; at most <see cref="MaximumNoiseLines" />, then <c>... and N more</c>. A record without an
    ///     int <c>Slot</c> is unchanged.
    /// </summary>
    /// <param name="soundRecords">The sound records.</param>
    /// <param name="creatures">The creature placements (<see cref="Assign" />).</param>
    /// <returns>The records, in their order.</returns>
    public static List<GenericEsmRecord> WithSoundNoises(List<GenericEsmRecord> soundRecords,
        List<ShadowkeyPlacedCreature> creatures)
    {
        ArgumentNullException.ThrowIfNull(soundRecords);
        ArgumentNullException.ThrowIfNull(creatures);

        var result = new List<GenericEsmRecord>(soundRecords.Count);
        foreach (var record in soundRecords)
        {
            if (!record.Fields.TryGetValue(SlotField, out var value) || value is not int slot)
            {
                result.Add(record);
                continue;
            }

            var added = new List<(string Key, object? Value)>(Events.Length + 1);
            var lines = new List<string>();
            foreach (var noiseEvent in Events)
            {
                var users = creatures.Where(creature => Plays(creature.Of(noiseEvent), slot)).ToList();
                added.Add((EventName(noiseEvent) + "Placements", users.Count));
                lines.AddRange(GroupLines(users, noiseEvent));
            }

            if (ShadowkeyMenuRecords.Bounded(lines, MaximumNoiseLines, string.Empty) is { } groups)
            {
                added.Add((CreatureNoisesField, groups));
            }

            result.Add(record with { Fields = WithFieldsBefore(record.Fields, added, NoFields) });
        }

        return result;
    }

    /// <summary>The game's script member lookup takes the first match, with case significant.</summary>
    private static ShadowkeySimkinMethod? ExactInit(ShadowkeySimkinScript script)
    {
        return script.Methods.FirstOrDefault(static method => method.Name == ShadowkeyInitState.InitMethod);
    }

    /// <summary>The reason an Init call is not evaluated (the first test that fails), or null with its slot.</summary>
    private static string? Unevaluated(ShadowkeySimkinCall call, out short slot)
    {
        slot = 0;
        if (call.Receiver.Length > 0 && call.Receiver != "self")
        {
            return "it names a receiver";
        }

        if (call.IsConditional)
        {
            return "inside a condition";
        }

        if (call.Arguments.Count == 0 || call.Arguments[0].Kind != ShadowkeySimkinArgumentKind.Integer)
        {
            return "no integer literal";
        }

        var value = call.Arguments[0].Value;
        if (value is < int.MinValue or > int.MaxValue)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{value} does not fit the signed 32-bit interpreter integer");
        }

        slot = unchecked((short)value);
        return null;
    }

    /// <summary>
    ///     One creature placement: its script by the first state that applies (see the type summary), then its slots.
    /// </summary>
    private static ShadowkeyPlacedCreature Place(
        ShadowkeyNoiseZone zone,
        int index,
        string field,
        Dictionary<string, ShadowkeyScriptFile> files,
        Dictionary<string, ShadowkeyParsedScript> read,
        Dictionary<string, List<ShadowkeyNoiseSetter>> setters,
        ShadowkeySoundCatalog catalog)
    {
        if (!ShadowkeyScriptFiles.LoadsScript(field))
        {
            return Initial(zone, index,
                $"none: '{field}' fails the script rule (its character two before the end is not '.'), " +
                "so the initial slots stay", null, catalog);
        }

        var key = ShadowkeyScriptFiles.Normalize(field);
        if (!files.TryGetValue(key, out var file))
        {
            return Initial(zone, index,
                $"none: no file is named '{field}', so nothing loads and the initial slots stay", null, catalog);
        }

        var path = file.RelativePath;
        if (!read.TryGetValue(key, out var script))
        {
            return NotRead(zone, index, $"{path}: not read by BMT's reader (its bytes were not read)", path);
        }

        if (!script.Script.IsParsed)
        {
            return NotRead(zone, index, $"{path}: not read by BMT's reader ({script.Script.Refusal})", path);
        }

        if (ExactInit(script.Script) is null)
        {
            return Initial(zone, index, $"{path} (BMT's reader kept no Init, so the initial slots stay)", path,
                catalog);
        }

        var own = setters.GetValueOrDefault(key);
        return new ShadowkeyPlacedCreature(zone.Stem, index, path, path,
            Final(ShadowkeyNoiseEvent.Attack, own, zone.SoundList, catalog),
            Final(ShadowkeyNoiseEvent.Death, own, zone.SoundList, catalog),
            Final(ShadowkeyNoiseEvent.Hit, own, zone.SoundList, catalog));
    }

    /// <summary>A creature placement that keeps the constructor's three slots.</summary>
    private static ShadowkeyPlacedCreature Initial(ShadowkeyNoiseZone zone, int index, string noiseScript,
        string? path, ShadowkeySoundCatalog catalog)
    {
        return new ShadowkeyPlacedCreature(zone.Stem, index, noiseScript, path,
            Resolve(ShadowkeyNoiseEvent.Attack, InitialAttackSlot, null, zone.SoundList, catalog),
            Resolve(ShadowkeyNoiseEvent.Death, InitialDeathSlot, null, zone.SoundList, catalog),
            Resolve(ShadowkeyNoiseEvent.Hit, InitialHitSlot, null, zone.SoundList, catalog));
    }

    /// <summary>A creature placement whose script was not read: its three slots are not read.</summary>
    private static ShadowkeyPlacedCreature NotRead(ShadowkeyNoiseZone zone, int index, string noiseScript, string path)
    {
        var unread = new ShadowkeyNoiseSlot(null, null, ShadowkeyNoiseOutcome.NotRead, null);
        return new ShadowkeyPlacedCreature(zone.Stem, index, noiseScript, path, unread, unread, unread);
    }

    /// <summary>
    ///     An event's final slot from the script's setters: the last Init call of the event decides it; when that call is
    ///     not evaluated it is not read; with none, the constructor's slot.
    /// </summary>
    private static ShadowkeyNoiseSlot Final(ShadowkeyNoiseEvent noiseEvent, List<ShadowkeyNoiseSetter>? own,
        ShadowkeySoundList? list, ShadowkeySoundCatalog catalog)
    {
        ShadowkeyNoiseSetter? last = null;
        if (own is not null)
        {
            foreach (var setter in own)
            {
                if (setter.InInit && setter.Event == noiseEvent)
                {
                    last = setter;
                }
            }
        }

        if (last is null)
        {
            return Resolve(noiseEvent, InitialSlot(noiseEvent), null, list, catalog);
        }

        return last.Slot is { } slot
            ? Resolve(noiseEvent, slot, last, list, catalog)
            : new ShadowkeyNoiseSlot(null, last, ShadowkeyNoiseOutcome.NotRead, null);
    }

    /// <summary>The Noises lines of one script's setter calls (see <see cref="WithScriptNoises" />).</summary>
    private static List<string> NoiseLines(List<ShadowkeyNoiseSetter> own, ShadowkeySoundCatalog catalog)
    {
        var lines = new List<string>(own.Count);
        for (var i = 0; i < own.Count; i++)
        {
            var setter = own[i];
            var head = string.Create(CultureInfo.InvariantCulture, $"line {setter.Line}: {setter.Call}: ");
            if (!setter.InInit)
            {
                lines.Add(head + "not applied (in " + setter.Member + ", not Init)");
                continue;
            }

            var text = setter.Slot is { } slot
                ? head + CallSlot(setter.Event, slot, catalog)
                : head + "not evaluated (" + setter.Unevaluated + ")";
            if (setter.UsedLow16Bits)
            {
                text += " (the game stores the low 16 bits)";
            }

            lines.Add(text + Follower(own, i));
        }

        return lines;
    }

    /// <summary>What an evaluated Init call's slot is, as a script record's Noises line states it.</summary>
    private static string CallSlot(ShadowkeyNoiseEvent noiseEvent, short slot, ShadowkeySoundCatalog catalog)
    {
        var culture = CultureInfo.InvariantCulture;
        if (noiseEvent == ShadowkeyNoiseEvent.Hit && slot < 1)
        {
            return string.Create(culture,
                $"slot {slot}, which the hit path does not request (it requests only slots above 0)");
        }

        if (slot == -1 && noiseEvent is ShadowkeyNoiseEvent.Attack or ShadowkeyNoiseEvent.Death)
        {
            return noiseEvent == ShadowkeyNoiseEvent.Attack
                ? "slot -1, which the attack sound request skips"
                : "slot -1, which the death path skips";
        }

        if (slot < 0 || slot >= SlotTableSize)
        {
            return string.Create(culture, $"slot {slot}, {OutsideTableText}");
        }

        return ShadowkeySoundRecords.DescribeSlot(slot, catalog);
    }

    /// <summary>
    ///     The suffix of Init call <paramref name="index" /> when a later Init call writes the same event:
    ///     <c>; replaced at line L2</c> when that call is evaluated, else <c>; line L2 follows, not evaluated</c>; empty
    ///     when there is none.
    /// </summary>
    private static string Follower(List<ShadowkeyNoiseSetter> own, int index)
    {
        var noiseEvent = own[index].Event;
        for (var i = index + 1; i < own.Count; i++)
        {
            var next = own[i];
            if (!next.InInit || next.Event != noiseEvent)
            {
                continue;
            }

            return next.Slot is null
                ? string.Create(CultureInfo.InvariantCulture, $"; line {next.Line} follows, not evaluated")
                : string.Create(CultureInfo.InvariantCulture, $"; replaced at line {next.Line}");
        }

        return string.Empty;
    }

    /// <summary>The zone record's creature fields (see <see cref="AddZoneAndPlacementFields" />).</summary>
    private static List<(string Key, object? Value)> ZoneFields(List<ShadowkeyPlacedCreature> own)
    {
        var fields = new List<(string Key, object? Value)> { (CreaturesField, own.Count) };
        if (own.Count == 0)
        {
            return fields;
        }

        foreach (var noiseEvent in Events)
        {
            fields.Add((EventName(noiseEvent) + "Noises", Summary(own, noiseEvent)));
        }

        fields.Add((NoiseScopeField, NoiseScopeSentence));
        return fields;
    }

    /// <summary>
    ///     One event's zone summary: the nonzero counts per outcome in <see cref="SummaryLabels" /> order, then, after
    ///     <c>; </c>, the nonzero counts of slots set in Init and of initial slots (a slot not read counts in neither).
    /// </summary>
    private static string Summary(List<ShadowkeyPlacedCreature> own, ShadowkeyNoiseEvent noiseEvent)
    {
        var culture = CultureInfo.InvariantCulture;
        var parts = new List<string>(SummaryLabels.Length);
        foreach (var (outcome, label) in SummaryLabels)
        {
            var count = own.Count(creature => creature.Of(noiseEvent).Outcome == outcome);
            if (count > 0)
            {
                parts.Add(string.Create(culture, $"{count} {label}"));
            }
        }

        var set = own.Count(creature =>
            creature.Of(noiseEvent) is { Slot: not null, Setter: not null });
        var initial = own.Count(creature =>
            creature.Of(noiseEvent) is { Slot: not null, Setter: null });
        var sources = new List<string>(2);
        if (set > 0)
        {
            sources.Add(string.Create(culture, $"{set} set in Init"));
        }

        if (initial > 0)
        {
            sources.Add(string.Create(culture, $"{initial} initial"));
        }

        var text = string.Join(", ", parts);
        return sources.Count == 0 ? text : text + "; " + string.Join(", ", sources);
    }

    /// <summary>The placement record's creature fields (see <see cref="AddZoneAndPlacementFields" />).</summary>
    private static List<(string Key, object? Value)> PlacementFields(ShadowkeyPlacedCreature creature,
        ShadowkeySoundList? list)
    {
        var fields = new List<(string Key, object? Value)>(Events.Length + 1)
        {
            (NoiseScriptField, creature.NoiseScript)
        };
        foreach (var noiseEvent in Events)
        {
            fields.Add((EventName(noiseEvent) + "Noise", SlotText(creature.Of(noiseEvent), noiseEvent, list)));
        }

        return fields;
    }

    /// <summary>
    ///     A placement's slot text: <c>slot S (Setter at line L in Init): </c> or <c>slot S (initial): </c> and the
    ///     outcome; else <c>not read: Call at line L in Init is not evaluated (reason)</c> or
    ///     <c>not read: see NoiseScript</c>.
    /// </summary>
    private static string SlotText(ShadowkeyNoiseSlot slot, ShadowkeyNoiseEvent noiseEvent, ShadowkeySoundList? list)
    {
        var culture = CultureInfo.InvariantCulture;
        if (slot.SkippedByKind13 && slot.Slot is null)
        {
            return "slot not read: kind 13 skips its death sound";
        }

        if (slot.Outcome == ShadowkeyNoiseOutcome.NotRead)
        {
            return slot.Setter is { } unread
                ? string.Create(culture,
                    $"not read: {unread.Call} at line {unread.Line} in Init is not evaluated ({unread.Unevaluated})")
                : "not read: see NoiseScript";
        }

        var head = slot.Setter is { } setter
            ? string.Create(culture, $"slot {slot.Slot} ({SetterName(setter.Event)} at line {setter.Line} in Init): ")
            : string.Create(culture, $"slot {slot.Slot} (initial): ");
        return head + OutcomeText(slot, noiseEvent, list);
    }

    /// <summary>What a placement's slot gives in its zone's list, as its slot text states it.</summary>
    private static string OutcomeText(ShadowkeyNoiseSlot slot, ShadowkeyNoiseEvent noiseEvent,
        ShadowkeySoundList? list)
    {
        var name = slot.Row?.Name ?? string.Empty;
        return slot.Outcome switch
        {
            ShadowkeyNoiseOutcome.FileFound => name,
            ShadowkeyNoiseOutcome.FileAbsent => name + " (no such file in the install)",
            ShadowkeyNoiseOutcome.Vacant => name + ", " + FillsNothing,
            ShadowkeyNoiseOutcome.PastList => PastListText(list),
            ShadowkeyNoiseOutcome.OutsideTable => OutsideTableText,
            ShadowkeyNoiseOutcome.NotRequested => slot.SkippedByKind13
                ? "kind 13 skips its death sound"
                : NotRequestedText(noiseEvent),
            _ => "no sound list read for the zone"
        };
    }

    /// <summary>The outcome text of a slot past the zone's list.</summary>
    private static string PastListText(ShadowkeySoundList? list)
    {
        var rows = list?.Slots.Count ?? 0;
        return string.Create(CultureInfo.InvariantCulture,
                   $"past the zone's list of {rows} {ShadowkeyMenuReader.Plural(rows, "row", "rows")}") +
               ", so the list fills nothing into the slot";
    }

    /// <summary>The outcome text of a slot the event's path does not request.</summary>
    private static string NotRequestedText(ShadowkeyNoiseEvent noiseEvent)
    {
        return noiseEvent switch
        {
            ShadowkeyNoiseEvent.Attack => "the attack sound request skips -1",
            ShadowkeyNoiseEvent.Death => "the death path skips -1",
            ShadowkeyNoiseEvent.Hit => "the hit path requests only slots above 0",
            _ => throw new ArgumentOutOfRangeException(nameof(noiseEvent))
        };
    }

    /// <summary>
    ///     Whether a final slot is <paramref name="slot" /> and the zone's list names a file there, found or absent.
    /// </summary>
    private static bool Plays(ShadowkeyNoiseSlot final, int slot)
    {
        return final.Slot == slot &&
               final.Outcome is ShadowkeyNoiseOutcome.FileFound or ShadowkeyNoiseOutcome.FileAbsent;
    }

    /// <summary>
    ///     The CreatureNoises lines of one event: the users grouped by zone and source, in the order each group's first
    ///     placement comes (see <see cref="WithSoundNoises" />).
    /// </summary>
    private static List<string> GroupLines(List<ShadowkeyPlacedCreature> users, ShadowkeyNoiseEvent noiseEvent)
    {
        var culture = CultureInfo.InvariantCulture;
        var groups = new List<(string Zone, string Source, bool Absent, int Count)>();
        foreach (var creature in users)
        {
            var final = creature.Of(noiseEvent);
            var source = final.Setter is { } setter
                ? string.Create(culture, $"{creature.ScriptPath} line {setter.Line}")
                : "initial";
            var index = groups.FindIndex(existing =>
                string.Equals(existing.Zone, creature.Zone, StringComparison.Ordinal) &&
                string.Equals(existing.Source, source, StringComparison.Ordinal));
            if (index < 0)
            {
                groups.Add((creature.Zone, source, final.Outcome == ShadowkeyNoiseOutcome.FileAbsent, 1));
                continue;
            }

            var group = groups[index];
            groups[index] = (group.Zone, group.Source, group.Absent, group.Count + 1);
        }

        var word = EventWord(noiseEvent);
        var lines = new List<string>(groups.Count);
        foreach (var (zone, source, absent, count) in groups)
        {
            var placements = ShadowkeyMenuReader.Plural(count, "placement", "placements");
            var line = string.Create(culture, $"{word} in {zone}: {count} {placements}, {source}");
            lines.Add(absent ? line + ", file absent" : line);
        }

        return lines;
    }

    /// <summary>The event's name in a field name: <c>Attack</c>, <c>Death</c> or <c>Hit</c>.</summary>
    private static string EventName(ShadowkeyNoiseEvent noiseEvent)
    {
        return noiseEvent switch
        {
            ShadowkeyNoiseEvent.Attack => "Attack",
            ShadowkeyNoiseEvent.Death => "Death",
            ShadowkeyNoiseEvent.Hit => "Hit",
            _ => throw new ArgumentOutOfRangeException(nameof(noiseEvent))
        };
    }

    /// <summary>The event's word in a CreatureNoises line: <c>attack</c>, <c>death</c> or <c>hit</c>.</summary>
    private static string EventWord(ShadowkeyNoiseEvent noiseEvent)
    {
        return noiseEvent switch
        {
            ShadowkeyNoiseEvent.Attack => "attack",
            ShadowkeyNoiseEvent.Death => "death",
            ShadowkeyNoiseEvent.Hit => "hit",
            _ => throw new ArgumentOutOfRangeException(nameof(noiseEvent))
        };
    }

    /// <summary>The record at <paramref name="index" />, which must carry <paramref name="formId" />; else it throws.</summary>
    private static GenericEsmRecord RecordAt(List<GenericEsmRecord> records, int index, uint formId, string stem)
    {
        if (index < 0 || index >= records.Count || records[index].FormId != formId)
        {
            throw new InvalidOperationException(
                $"Shadowkey records: the zone or placement record of '{stem}' is not at its place; " +
                "the noise fields are never moved.");
        }

        return records[index];
    }

    /// <summary>
    ///     The fields with <paramref name="added" />, in order, placed before the first key of <paramref name="anchors" />,
    ///     else last (the shape of the sound records' Sounds placement).
    /// </summary>
    private static Dictionary<string, object?> WithFieldsBefore(IReadOnlyDictionary<string, object?> fields,
        List<(string Key, object? Value)> added, HashSet<string> anchors)
    {
        var result = new Dictionary<string, object?>(fields.Count + added.Count, StringComparer.Ordinal);
        var placed = false;
        foreach (var (key, field) in fields)
        {
            if (!placed && anchors.Contains(key))
            {
                AddAll(result, added);
                placed = true;
            }

            result[key] = field;
        }

        if (!placed)
        {
            AddAll(result, added);
        }

        return result;
    }

    private static void AddAll(Dictionary<string, object?> result, List<(string Key, object? Value)> added)
    {
        foreach (var (key, value) in added)
        {
            result[key] = value;
        }
    }
}

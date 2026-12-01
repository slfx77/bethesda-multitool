using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Inspection;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>What a link of the quest page opens.</summary>
internal enum DaggerfallQuestLinkKind
{
    /// <summary>A record the same install's records analysis synthesizes (Explore &gt; Data &gt; Records).</summary>
    Record,

    /// <summary>
    ///     A MAPS.BSA location in Explore &gt; Maps, by its region and MAPNAMES index, exterior or dungeon. The catalog
    ///     entry's identity is the world catalog's to compose (<c>DaggerfallWorldIds.Exterior</c> or <c>Dungeon</c>, in
    ///     Core/Worlds, which depends on this layer and so cannot be referenced from it).
    /// </summary>
    MapLocation,

    /// <summary>
    ///     A file of the install's data root (ARENA2), revealed in Explore &gt; Assets: a movie, or a face sheet whose
    ///     images the Assets preview steps through (<see cref="DaggerfallQuestFaces.IsFaceSheet" />).
    /// </summary>
    Asset,

    /// <summary>
    ///     A DAGGER.SND entry, by directory index: the one the engine plays for the id; it opens the entry's
    ///     <c>DSND</c> record, where the sound plays.
    /// </summary>
    Sound
}

/// <summary>
///     What one navigable occurrence of a quest page opens (<see cref="DaggerfallQuestDocument.Targets" />): the
///     identities are composed here, from the keys <see cref="DaggerfallQuestReferenceTarget" /> carries, the way the
///     records analysis composes them (<see cref="DaggerfallRecordSource" />).
/// </summary>
internal sealed record DaggerfallQuestLinkTarget
{
    /// <summary>What the link opens.</summary>
    public required DaggerfallQuestLinkKind Kind { get; init; }

    /// <summary>A record's FormID; for a sound, its <c>DSND</c> record's.</summary>
    public uint FormId { get; init; }

    /// <summary>
    ///     A record's signature: <c>DQST</c>, <c>DLOC</c>, <c>DSND</c> or <c>DVID</c>; a sound's is <c>DSND</c>.
    /// </summary>
    public string? RecordType { get; init; }

    /// <summary>A map location's MAPS.BSA region index.</summary>
    public int RegionIndex { get; init; }

    /// <summary>A map location's index in its region's MAPNAMES table.</summary>
    public int LocationIndex { get; init; }

    /// <summary>Whether a map link opens the location's dungeon rather than its exterior.</summary>
    public bool IsDungeon { get; init; }

    /// <summary>An asset's file name in the data root, as FALL.EXE names it (<c>ANIM0007.VID</c>, <c>FACE00I0.CIF</c>).</summary>
    public string? FileName { get; init; }

    /// <summary>A sound's DAGGER.SND directory index.</summary>
    public int SoundIndex { get; init; }

    /// <summary>A link to a record of the same install.</summary>
    public static DaggerfallQuestLinkTarget Record(string recordType, uint formId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recordType);
        return new DaggerfallQuestLinkTarget
        {
            Kind = DaggerfallQuestLinkKind.Record, RecordType = recordType, FormId = formId
        };
    }

    /// <summary>A link to a location's exterior or dungeon in Explore &gt; Maps.</summary>
    public static DaggerfallQuestLinkTarget Map(int regionIndex, int locationIndex, bool isDungeon)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(regionIndex);
        ArgumentOutOfRangeException.ThrowIfNegative(locationIndex);
        return new DaggerfallQuestLinkTarget
        {
            Kind = DaggerfallQuestLinkKind.MapLocation,
            RegionIndex = regionIndex,
            LocationIndex = locationIndex,
            IsDungeon = isDungeon
        };
    }

    /// <summary>A link to a file of the data root in Explore &gt; Assets.</summary>
    public static DaggerfallQuestLinkTarget Asset(string fileName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        return new DaggerfallQuestLinkTarget { Kind = DaggerfallQuestLinkKind.Asset, FileName = fileName };
    }

    /// <summary>
    ///     A link to a DAGGER.SND entry, carrying the FormID of the entry's <c>DSND</c> record (the records
    ///     analysis numbers DSND records by directory index: <see cref="DaggerfallRecordSource.BuildSoundRecord" />),
    ///     which a host that opens records opens, and where the sound plays.
    /// </summary>
    public static DaggerfallQuestLinkTarget Sound(int soundIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(soundIndex);
        return new DaggerfallQuestLinkTarget
        {
            Kind = DaggerfallQuestLinkKind.Sound,
            SoundIndex = soundIndex,
            RecordType = DaggerfallRecordSource.SoundRecordType,
            FormId = ClassicFormIdScheme.Compose(DaggerfallRecordSource.SoundDomain, (uint)soundIndex)
        };
    }
}

/// <summary>
///     A quest lowered to Shared's <see cref="StructuredDocument" /> (the quest view design's section 3.2) with the
///     table of what each navigable occurrence opens: title and caption; facts (records, tasks, operand counts, text
///     pairing, questor faction, build notes, names, game data, diagnostics); the links (places with their map entries
///     and people first, then each task's started quests, sounds (each opening its record), movies with their records
///     and faces (one row per candidate sheet, each opening its sheet in Assets), each label led by its task) and the
///     quests that start this one; one section per offer and outcome message, place, person (with the faces a face
///     action may draw for it), item, foe (likewise), timer, task group and message (a macro naming someone with a face
///     says which action adds it); the diagnostics as the note; the listing as the text.
/// </summary>
/// <remarks>
///     <para>
///         Labels are resource keys (<c>DaggerfallQuest_*</c> in <c>Strings/en-US/Resources.resw</c>, every one listed in
///         <see cref="ResourceKeys" />); what comes from the game's files (names, labels, message text, the program's
///         lines) is raw text and never translated. A step's line words its slot 0 through
///         <see cref="DaggerfallQuestRoles" />, whose production table is deliberately neutral.
///     </para>
///     <para>
///         A reference the install's data does not name (missing, ambiguous, unavailable) and a person (no record type
///         exists for FACTION.TXT entries) are display-only links, and so is a link the page's host cannot open (the
///         <c>navigable</c> filter of <see cref="Build" />): its row keeps its label and takes no occurrence, and what
///         it would have opened is kept in <see cref="Refused" />, for the page's note. Links inside sections wait for
///         a Shared change (section references and scroll-to-row, the design's Q5): until then the page's links are
///         the document's Links and Incoming lists, the Links grouped by task in the order the Tasks sections show the
///         groups (the design's Q5 fallback; the grouping is BMT's, as the sections' is).
///     </para>
/// </remarks>
internal sealed class DaggerfallQuestDocument
{
    /// <summary>The inspection domain's provider identity.</summary>
    public const string Provider = "bmt.daggerfall.quest";

    /// <summary>The inspection domain's granularity identity: one occurrence per navigable link.</summary>
    public const string Granularity = "daggerfall.quest.link";

    private const string Prefix = "DaggerfallQuest_";

    private static readonly int[] EngineMessageIds = [1000, 1001, 1002, 1004, 1005, 1006, 1007];

    private DaggerfallQuestDocument(StructuredDocument document, DaggerfallQuestLinkTarget[] targets,
        DaggerfallQuestLinkTarget[] refused)
    {
        Document = document;
        Targets = targets;
        Refused = refused;
    }

    /// <summary>
    ///     Every resource key the lowering can use, so a test can hold the English resources to all of them; each takes
    ///     the arguments its use passes.
    /// </summary>
    public static IReadOnlyList<string> ResourceKeys { get; } =
    [
        Key("CaptionProgram"), Key("CaptionUndecoded"), Key("CaptionTextOnly"), Key("CaptionText"),
        Key("CaptionNoText"), Key("FactSummary"), Key("FactRecords"), Key("FactRecordsValue"), Key("FactTasks"),
        Key("FactTasksValue"), Key("FactOperandCounts"), Key("FactOperandCountsValue"), Key("FactText"),
        Key("FactTextOwn"), Key("FactTextNone"), Key("FactProbableText"), Key("FactProbableTextValue"),
        Key("FactQuestor"), Key("FactQuestorYes"), Key("FactQuestorNo"), Key("FactBuildNote"), Key("BuildNoteRefused"),
        Key("BuildNoteOp87"), Key("BuildNoteOp65"), Key("FactNames"), Key("FactNamesValue"), Key("FactGameData"),
        Key("FactDiagnostics"), Key("Number"), Key("LinkPlace"), Key("LinkPlaceMap"), Key("LinkFaction"),
        Key("LinkIndividual"), Key("LinkQuestStarted"), Key("LinkQuestRange"), Key("LinkSound"), Key("LinkMovie"),
        Key("LinkFace"), Key("LinkMovieRecord"), Key("LinkStartedBy"), Key("LinkInTask"),
        Key("FaceRow"), Key("FacePart"), Key("FaceOr"), Key("FaceSheetChoice"), Key("FaceSheets"), Key("FaceKids"),
        Key("FaceKidsIf"), Key("FaceSexMale"), Key("FaceSexFemale"), Key("FaceNpcNote"), Key("FaceFoeNote"),
        Key("MacroTargetFace"),
        Key("SectionOffer"), Key("EngineMessageName"), Key("EngineOffer"), Key("EngineGivePc"), Key("EngineAfterLoad"),
        Key("EngineEndQuest"), Key("NotInQrc"), Key("SectionPlaces"), Key("PlacePermanent"),
        Key("PlacePermanentNamed"), Key("PlacePermanentNote"), Key("PlaceRandom"), Key("PlaceScopeByte"),
        Key("ScopeLocal"), Key("ScopeRemote"), Key("ScopeRemoteByte"), Key("ScopeRandom"), Key("PlaceBuilding"),
        Key("PlaceDungeon"), Key("Random"), Key("FilterAny"), Key("FilterFlag"), Key("RecordMessages"),
        Key("SectionPeople"), Key("Npc"), Key("NpcQuestor"), Key("NpcGroup"), Key("NpcGroupNamed"), Key("NpcFaction"),
        Key("NpcFactionNamed"), Key("NpcFactionType"), Key("NpcIndividual"), Key("NpcIndividualNamed"), Key("NpcOther"),
        Key("NpcOtherNamed"), Key("NpcPart"),
        Key("NpcModeBit"), Key("NpcFace"), Key("NpcOtherFlags"), Key("SexFemale"),
        Key("SexFemaleBoth"), Key("SexMale"), Key("SexRandom"), Key("NpcMessages"), Key("SectionItems"),
        Key("ItemGoldLevel"), Key("ItemGoldRange"), Key("ItemLetter"), Key("ItemTemplate"), Key("SectionFoes"),
        Key("FoeCreature"), Key("FoeClass"), Key("SectionTimers"), Key("TimerRow"), Key("TimerRandom"),
        Key("TimerFixed"), Key("TimerTravelTo"), Key("TimerTravelBetween"), Key("TimerTravelToKind4"),
        Key("TimerTravelToThenBetween"), Key("TimerKind"), Key("TimerDoubled"), Key("TimerSets"),
        Key("TimerSetsNothing"), Key("Duration"), Key("SectionTasks"), Key("TasksNote"), Key("TaskAlways"),
        Key("AlwaysNote"), Key("TaskTitle"), Key("TaskOther"), Key("OtherNote"), Key("TaskSteps"), Key("TaskStepsValue"),
        Key("TaskGlobal"), Key("TaskTimers"), Key("TaskSetBy"), Key("StepLine"), Key("StepLineBare"),
        DaggerfallQuestRoles.UnreadKey, DaggerfallQuestRoles.ConditionKey, DaggerfallQuestRoles.SetsKey,
        Key("MessageTitle"), Key("MessageEngine"), Key("MessageUse"), Key("UseAction"), Key("UseLogStep"),
        Key("UsePrompt"), Key("UseRumor"), Key("UseItemMessage1"), Key("UseItemMessage2"), Key("UseLetter"),
        Key("UseNpcMessage1"), Key("UseNpcMessage2"), Key("UsePlaceMessage1"), Key("UsePlaceMessage2"),
        Key("MessageNotUsed"), Key("MessageRepeated"), Key("MessageRepeatedValue"), Key("MessageQrc"),
        Key("MessageMissing"),
        Key("MacroTarget"), Key("MacroUnresolved"), Key("Variant")
    ];

    /// <summary>The document, its every navigable reference inside <see cref="InspectionDomain" />.</summary>
    public StructuredDocument Document { get; }

    /// <summary>What each occurrence of the domain opens, by occurrence index.</summary>
    public IReadOnlyList<DaggerfallQuestLinkTarget> Targets { get; }

    /// <summary>
    ///     What the links the page's host refused would have opened (the <c>navigable</c> filter of
    ///     <see cref="Build" />), in row order; their rows are display-only. Empty without a filter.
    /// </summary>
    public IReadOnlyList<DaggerfallQuestLinkTarget> Refused { get; }

    /// <summary>
    ///     What a navigable occurrence of this document opens.
    /// </summary>
    /// <exception cref="ArgumentException">The occurrence belongs to another document's domain.</exception>
    public DaggerfallQuestLinkTarget TargetOf(InspectionTarget target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (!ReferenceEquals(target.Domain, Document.Domain))
        {
            throw new ArgumentException("The occurrence belongs to another quest document.", nameof(target));
        }

        return Targets[target.OccurrenceIndex];
    }

    /// <summary>
    ///     Lowers a quest view. <paramref name="sourceIdentity" /> and <paramref name="sourceGeneration" /> name the
    ///     browse source the page belongs to (the inspection domain's source); <paramref name="pairing" /> is the
    ///     quest's pairing note; <paramref name="startedBy" /> the quests whose op 8 ranges name this one
    ///     (<see cref="DaggerfallQuestView.StartedBy" />), install-wide; <paramref name="navigable" /> says which
    ///     targets the page's host can open (null: every one), and a link it refuses stays a display-only row with its
    ///     label.
    /// </summary>
    public static DaggerfallQuestDocument Build(DaggerfallQuestView view, object sourceIdentity, long sourceGeneration,
        DaggerfallQuestPairingNote? pairing = null, IReadOnlyList<string>? startedBy = null,
        Func<DaggerfallQuestLinkTarget, bool>? navigable = null)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(sourceIdentity);

        var faces = DaggerfallQuestFaces.Of(view);
        var links = new List<Link>();
        AddPlaceLinks(links, view);
        AddPersonLinks(links, view);
        AddTaskLinks(links, view, faces);
        var incoming = new List<Link>();
        foreach (var name in startedBy ?? [])
        {
            if (links.Count + incoming.Count == StructuredDocument.MaximumRows)
            {
                throw new ArgumentOutOfRangeException(nameof(startedBy), "Quest links exceed the document row limit.");
            }

            AddLink(incoming, new Link(Text("LinkStartedBy", name),
                DaggerfallQuestLinkTarget.Record(DaggerfallRecordSource.QuestRecordType,
                    DaggerfallRecordSource.QuestFormId(name))));
        }

        // A link the host cannot open keeps its row and takes no occurrence: the predicate runs once per link, so the
        // target table and the rows below are built from the same admitted lists, and the refused targets are kept.
        var refused = new List<DaggerfallQuestLinkTarget>();
        Admit(links, navigable, refused);
        Admit(incoming, navigable, refused);

        // Occurrence i is the i-th link with a target, the Links first and then the Incoming, in the order shown.
        var targets = links.Concat(incoming).Select(link => link.Target).OfType<DaggerfallQuestLinkTarget>().ToArray();
        var domain = new InspectionDomain(sourceIdentity, sourceGeneration, view.Quest.Name, Provider, Granularity,
            targets.Length);
        var occurrence = 0;
        var linkRows = new List<DocumentReference>(links.Count);
        foreach (var link in links)
        {
            linkRows.Add(Row(link, domain, ref occurrence));
        }

        var incomingRows = new List<DocumentReference>(incoming.Count);
        foreach (var link in incoming)
        {
            incomingRows.Add(Row(link, domain, ref occurrence));
        }

        var listing = view.Quest.Compiled.Length > 0
            ? DocumentText.Raw(DaggerfallQbnDumpWriter.Write(view, pairing))
            : null;
        var document = new StructuredDocument(domain, DocumentText.Raw(view.Quest.Name),
            caption: Caption(view), facts: Facts(view, pairing), links: linkRows, incoming: incomingRows,
            text: listing, note: Note(view.Quest), sections: Sections(view, faces));
        return new DaggerfallQuestDocument(document, targets, [.. refused]);
    }

    private static string Key(string name)
    {
        return Prefix + name;
    }

    /// <summary>A link's reference: display-only without a target, else the next occurrence of the domain.</summary>
    private static DocumentReference Row(Link link, InspectionDomain domain, ref int occurrence)
    {
        if (link.Target is null)
        {
            return new DocumentReference(link.Label);
        }

        var reference = new DocumentReference(link.Label, new InspectionTarget(domain, occurrence));
        occurrence++;
        return reference;
    }

    private static DocumentText Text(string name, params object?[] arguments)
    {
        return DocumentText.Resource(Prefix + name, arguments);
    }

    private static DocumentText Caption(DaggerfallQuestView view)
    {
        var quest = view.Quest;
        var text = quest.Text is { } qrc
            ? Text("CaptionText", quest.Name, qrc.Records.Count)
            : Text("CaptionNoText", quest.Name);
        if (quest.Program is { } program)
        {
            return Text("CaptionProgram", program.Actions.Count, view.Tasks.Count, text);
        }

        return quest.Compiled.Length > 0
            ? Text("CaptionUndecoded", quest.ProgramError ?? string.Empty, text)
            : Text("CaptionTextOnly", text);
    }

    private static List<DocumentProperty> Facts(DaggerfallQuestView view, DaggerfallQuestPairingNote? pairing)
    {
        var quest = view.Quest;
        var facts = new List<DocumentProperty>();
        if (FirstMessage(quest) is { } summary)
        {
            facts.Add(new DocumentProperty(Text("FactSummary"),
                DocumentText.Raw(ClassicRecordNaming.Summarize(summary))));
        }

        if (quest.Program is { } program)
        {
            facts.Add(new DocumentProperty(Text("FactRecords"), Text("FactRecordsValue", program.Items.Count,
                program.Npcs.Count, program.Places.Count, program.Clocks.Count, program.Foes.Count, program.States.Count,
                program.Actions.Count)));
            facts.Add(new DocumentProperty(Text("FactTasks"), Text("FactTasksValue", view.Tasks.Count,
                view.Tasks.Count(task => task.IsScattered), view.Always?.Steps.Count ?? 0)));
            facts.Add(new DocumentProperty(Text("FactOperandCounts"), Text("FactOperandCountsValue",
                program.Opcodes.Source, DaggerfallQbnOpcodes.BuildLabel(program.Opcodes.Build),
                program.Opcodes.OpcodeCount)));
        }

        facts.Add(new DocumentProperty(Text("FactText"), quest.Text is { } text
            ? Text("FactTextOwn", quest.Name, text.Records.Count)
            : Text("FactTextNone", quest.Name)));
        if (pairing?.ProbableSibling is { } sibling)
        {
            facts.Add(new DocumentProperty(Text("FactProbableText"),
                Text("FactProbableTextValue", sibling, pairing.SiblingMacroHits, pairing.SiblingMacroCount)));
        }

        // FALL.EXE sets the questor faction when the name's sixth letter is 'Y' (the format doc's section 1).
        var questor = quest.Name.Length > 5 && quest.Name[5] == 'Y';
        facts.Add(new DocumentProperty(Text("FactQuestor"), Text(questor ? "FactQuestorYes" : "FactQuestorNo")));
        facts.AddRange(BuildNotes(quest).Select(note => new DocumentProperty(Text("FactBuildNote"), Text(note))));
        if (quest.Program is not null)
        {
            var names = view.Names;
            facts.Add(new DocumentProperty(Text("FactNames"), Text("FactNamesValue",
                names.Count(DaggerfallQbnNameSource.SymbolTable), names.Count(DaggerfallQbnNameSource.QrcMacro),
                names.Count(DaggerfallQbnNameSource.GameData), names.Count(DaggerfallQbnNameSource.Synthetic))));
        }

        if (view.ReferenceIndex is { } index)
        {
            facts.Add(new DocumentProperty(Text("FactGameData"), DocumentText.Raw(index.Describe())));
        }

        facts.Add(new DocumentProperty(Text("FactDiagnostics"), Text("Number", quest.Diagnostics.Count)));
        return facts;
    }

    /// <summary>The first non-empty variant of the quest's text, which the DQST record's full name summarizes too.</summary>
    private static string? FirstMessage(DaggerfallQuestFile quest)
    {
        return (quest.Text?.Records ?? []).SelectMany(record => record.Subrecords)
            .FirstOrDefault(variant => variant.Length > 0);
    }

    /// <summary>The build differences that apply to the quest (the format doc's section 4).</summary>
    private static List<string> BuildNotes(DaggerfallQuestFile quest)
    {
        var notes = new List<string>();
        if (string.Equals(quest.Name, "N0C00Y01", StringComparison.Ordinal))
        {
            notes.Add("BuildNoteRefused");
        }

        var actions = quest.Program?.Actions ?? [];
        if (actions.Any(action => action.Opcode == 87))
        {
            notes.Add("BuildNoteOp87");
        }

        if (actions.Any(action => action.Opcode == 65))
        {
            notes.Add("BuildNoteOp65");
        }

        return notes;
    }

    private static DocumentText? Note(DaggerfallQuestFile quest)
    {
        if (quest.Diagnostics.Count == 0)
        {
            return null;
        }

        return DocumentText.Raw(string.Join("\n",
            quest.Diagnostics.Select(diagnostic => diagnostic.Kind + ": " + diagnostic.Message)));
    }

    private static void AddPlaceLinks(List<Link> links, DaggerfallQuestView view)
    {
        foreach (var reference in view.References.Where(r => r.Kind == DaggerfallQuestReferenceKind.Place))
        {
            var label = view.Label(DaggerfallQbnSection.Place, reference.RecordIndex);
            if (reference is not { Status: DaggerfallQuestReferenceStatus.Named, Targets: [var place] } ||
                place.RegionIndex is not { } region || place.LocationIndex is not { } location)
            {
                AddLink(links, new Link(Text("LinkPlace", label, reference.Text), null));
                continue;
            }

            var formId = ClassicFormIdScheme.Compose(DaggerfallRecordSource.LocationDomain,
                DaggerfallRecordSource.LocationIndex(region, location));
            AddLink(links, new Link(Text("LinkPlace", label, reference.Text),
                DaggerfallQuestLinkTarget.Record(DaggerfallRecordSource.LocationRecordType, formId)));
            AddLink(links, new Link(Text("LinkPlaceMap", label, place.Name),
                DaggerfallQuestLinkTarget.Map(region, location, place.IsDungeon)));
        }
    }

    private static void AddPersonLinks(List<Link> links, DaggerfallQuestView view)
    {
        // FACTION.TXT entries have no record type yet (the design's Q6), so a person is shown, not linked.
        AddLinks(links, view.References
            .Where(r => r.Kind is DaggerfallQuestReferenceKind.Faction or DaggerfallQuestReferenceKind.Individual)
            .Select(r => new Link(Text(r.Kind == DaggerfallQuestReferenceKind.Faction ? "LinkFaction" : "LinkIndividual",
                view.Label(DaggerfallQbnSection.Npc, r.RecordIndex), r.Value, r.Text), null)));
    }

    /// <summary>
    ///     Each group's links, the groups in the order the Tasks sections show them
    ///     (<see cref="DaggerfallQuestView.Groups" />) and every step in file order: the quests the step starts, then
    ///     the sound it plays (whose row opens its record), the movie followed by its record, or the face it adds (a
    ///     row per candidate sheet); each label is led by its group's title (the quest view design's Q5 fallback).
    /// </summary>
    private static void AddTaskLinks(List<Link> links, DaggerfallQuestView view,
        IReadOnlyList<DaggerfallQuestFace> faces)
    {
        // Keyed by action index; a lookup keeps every use in file order should an action ever carry two.
        var starts = view.Starts.ToLookup(start => start.ActionIndex);
        var media = view.Media
            .Where(use => use.Kind is DaggerfallQuestMediaKind.Sound or DaggerfallQuestMediaKind.Movie)
            .ToLookup(use => use.RecordIndex);
        var faceActions = faces.ToLookup(face => face.ActionIndex);
        foreach (var group in view.Groups)
        {
            var title = GroupTitle(group);
            foreach (var step in group.Steps)
            {
                foreach (var start in starts[step.Index])
                {
                    AddLinks(links, StartLinks(start).Select(link => InTask(title, link)));
                }

                foreach (var use in media[step.Index])
                {
                    AddLinks(links, MediaLinks(use).Select(link => InTask(title, link)));
                }

                foreach (var face in faceActions[step.Index])
                {
                    AddLinks(links, FaceLinks(face).Select(link => InTask(title, link)));
                }
            }
        }
    }

    /// <summary>An op 8 step's links: each started quest the install holds, or the range when it holds none.</summary>
    private static List<Link> StartLinks(DaggerfallQuestStart start)
    {
        if (start.Reference is not { } reference)
        {
            return [];
        }

        if (start.Quests.Count == 0)
        {
            return [new Link(Text("LinkQuestRange", start.ActionIndex, reference.Text), null)];
        }

        return
        [
            .. start.Quests.Select(quest => new Link(Text("LinkQuestStarted", start.ActionIndex, quest),
                DaggerfallQuestLinkTarget.Record(DaggerfallRecordSource.QuestRecordType,
                    DaggerfallRecordSource.QuestFormId(quest))))
        ];
    }

    /// <summary>
    ///     A sound or movie step's links. A sound has one row, the sound itself, which opens its DSND record (where it
    ///     plays) whenever the install's data names it: a second row for the record would open the same record. A
    ///     movie has two: the movie in Assets, then its DVID record when the install's data names it.
    /// </summary>
    private static List<Link> MediaLinks(DaggerfallQuestMediaUse use)
    {
        var result = new List<Link>(2);
        if (use is { Kind: DaggerfallQuestMediaKind.Sound, Reference: { } sound })
        {
            var index = SoundIndex(sound);
            result.Add(new Link(Text("LinkSound", use.RecordIndex, use.Value ?? sound.Value, sound.Text),
                index is { } entry ? DaggerfallQuestLinkTarget.Sound(entry) : null));
        }
        else if (use is { Kind: DaggerfallQuestMediaKind.Movie, Reference: { } movie })
        {
            var named = movie is { Status: DaggerfallQuestReferenceStatus.Named, Targets: [var file] } ? file : null;
            result.Add(new Link(Text("LinkMovie", use.RecordIndex, movie.Text),
                named is null ? null : DaggerfallQuestLinkTarget.Asset(named.Name)));
            if (named is { FileIndex: { } index })
            {
                result.Add(new Link(Text("LinkMovieRecord", movie.RecordIndex,
                        Path.GetFileNameWithoutExtension(named.Name)),
                    DaggerfallQuestLinkTarget.Record(DaggerfallRecordSource.VideoRecordType,
                        ClassicFormIdScheme.Compose(DaggerfallRecordSource.VideoDomain, (uint)index))));
            }
        }

        return result;
    }

    /// <summary>A task link's label, led by its group's title: <c>Task S7 · Sound 19 (action #61): ...</c>.</summary>
    private static Link InTask(DocumentText title, Link link)
    {
        return link with { Label = Text("LinkInTask", title, link.Label) };
    }

    /// <summary>
    ///     A face action's links: one per sheet its candidates come from, in candidate order, each opening the sheet in
    ///     Explore &gt; Assets, where its images step. Whether the source holds the sheet is the host's to resolve
    ///     through the live tree (the <c>navigable</c> filter of <see cref="Build" />): a sheet it does not list stays
    ///     a display-only row, and the page's note says why.
    /// </summary>
    private static List<Link> FaceLinks(DaggerfallQuestFace face)
    {
        return
        [
            .. face.Sheets.Select(sheet => new Link(Text("LinkFace", face.ActionIndex, face.TargetLabel,
                SheetChoices(face, sheet)), DaggerfallQuestLinkTarget.Asset(sheet)))
        ];
    }

    /// <summary>
    ///     What a face may draw from one sheet, as its link says it: a FACE sheet with the sex and race byte that
    ///     select it (the person's row and the page's pictures say the random image), or the KIDS00I0 records, with the
    ///     condition the record leaves open when it does not state the person's faction.
    /// </summary>
    private static DocumentText SheetChoices(DaggerfallQuestFace face, string sheet)
    {
        var candidates = face.Candidates
            .Where(candidate => string.Equals(candidate.Sheet, sheet, StringComparison.Ordinal)).ToList();
        if (!string.Equals(sheet, DaggerfallQuestMediaUse.KidsSheet, StringComparison.Ordinal))
        {
            return SheetChoice(candidates[0]);
        }

        var records = Or(candidates.Select(candidate =>
            DocumentText.Raw(candidate.Record.ToString(CultureInfo.InvariantCulture))));
        return Text(face.Children == DaggerfallQuestFaceChildren.Yes ? "FaceKids" : "FaceKidsIf", sheet, records,
            DaggerfallQuestFaces.ChildrenFaction);
    }

    /// <summary>
    ///     A FACE sheet with the sex and race byte that select it: <c>FACE01I0.CIF (male, race byte 1)</c>.
    /// </summary>
    private static DocumentText SheetChoice(DaggerfallQuestFaceCandidate candidate)
    {
        return Text("FaceSheetChoice", candidate.Sheet, SexText(candidate.Sex), candidate.RaceByte);
    }

    /// <summary>A face sex in words.</summary>
    internal static DocumentText SexText(DaggerfallQuestFaceSex sex)
    {
        return Text(sex == DaggerfallQuestFaceSex.Female ? "FaceSexFemale" : "FaceSexMale");
    }

    /// <summary>
    ///     Every sheet a face may draw from, as its person's or foe's row and a macro naming it say it: the FACE sheets
    ///     with their sex and race byte and the random image, then KIDS00I0's records.
    /// </summary>
    private static DocumentText FaceChoices(DaggerfallQuestFace face)
    {
        var sheets = face.Sheets;
        var faceSheets = sheets.Where(sheet => !string.Equals(sheet, DaggerfallQuestMediaUse.KidsSheet,
            StringComparison.Ordinal)).ToList();
        DocumentText? choices = null;
        if (faceSheets.Count > 0)
        {
            var named = Or(faceSheets.Select(sheet =>
                SheetChoice(face.Candidates.First(candidate => string.Equals(candidate.Sheet, sheet,
                    StringComparison.Ordinal)))));
            choices = Text("FaceSheets", named, DaggerfallQuestFaces.ImagesPerSheet - 1);
        }

        if (sheets.Contains(DaggerfallQuestMediaUse.KidsSheet, StringComparer.Ordinal))
        {
            var kids = SheetChoices(face, DaggerfallQuestMediaUse.KidsSheet);
            choices = choices is null ? kids : Text("FacePart", choices, kids);
        }

        return choices ?? DocumentText.Raw(string.Empty);
    }

    /// <summary>The texts joined by the resources' "or", in order (a single text stands alone).</summary>
    private static DocumentText Or(IEnumerable<DocumentText> texts)
    {
        DocumentText? joined = null;
        foreach (var text in texts)
        {
            joined = joined is null ? text : Text("FaceOr", joined, text);
        }

        return joined ?? DocumentText.Raw(string.Empty);
    }

    /// <summary>
    ///     A person's or foe's face rows: for each face action that adds its face, the sheets it may draw from and how
    ///     the game picks among them.
    /// </summary>
    private static IEnumerable<DocumentProperty> FaceRows(
        ILookup<(DaggerfallQbnSection, int), DaggerfallQuestFace> faces, DaggerfallQbnSection section, int index)
    {
        return faces[(section, index)].Select(face => new DocumentProperty(Text("FaceRow", face.ActionIndex),
            Text("FacePart", FaceChoices(face), Text(face.Opcode == 63 ? "FaceFoeNote" : "FaceNpcNote"))));
    }

    /// <summary>
    ///     Turns each link whose target the host refuses into a display-only row with the same label, keeping the
    ///     refused target.
    /// </summary>
    private static void Admit(List<Link> links, Func<DaggerfallQuestLinkTarget, bool>? navigable,
        List<DaggerfallQuestLinkTarget> refused)
    {
        if (navigable is null)
        {
            return;
        }

        for (var index = 0; index < links.Count; index++)
        {
            if (links[index].Target is { } target && !navigable(target))
            {
                refused.Add(target);
                links[index] = links[index] with { Target = null };
            }
        }
    }

    private static int? SoundIndex(DaggerfallQuestReference reference)
    {
        return reference is { Status: DaggerfallQuestReferenceStatus.Named, Targets: [{ SoundIndex: { } index }] }
            ? (int?)index
            : null;
    }

    // Let StructuredDocument stop enumeration at its aggregate budget; do not materialize every repeated message
    // section before the aggregate limit can reject it.
    private static IEnumerable<DocumentSection> Sections(DaggerfallQuestView view,
        IReadOnlyList<DaggerfallQuestFace> faces)
    {
        // A person's or foe's faces, by the record the face action's slot 1 names.
        var byTarget = faces.Where(face => face.Target is not null)
            .ToLookup(face => (face.Target!.Section, face.Target!.Index));
        if (view.Quest.Text is not null)
        {
            yield return OfferSection(view);
        }

        if (view.Program is { } program)
        {
            yield return new DocumentSection(Text("SectionPlaces"),
                program.Places.SelectMany(place => PlaceRows(view, place)));
            yield return new DocumentSection(Text("SectionPeople"),
                program.Npcs.SelectMany(npc => NpcRows(view, npc).Concat(FaceRows(byTarget, npc.Section, npc.Index))));
            yield return new DocumentSection(Text("SectionItems"),
                program.Items.SelectMany(item => ItemRows(view, item)));
            yield return new DocumentSection(Text("SectionFoes"),
                program.Foes.SelectMany(foe => FaceRows(byTarget, foe.Section, foe.Index).Prepend(FoeRow(view, foe))));
            yield return new DocumentSection(Text("SectionTimers"),
                program.Clocks.Select(clock => TimerRow(view, clock)));
            yield return new DocumentSection(Text("SectionTasks"), [], [Text("TasksNote")]);
            foreach (var group in view.Groups)
            {
                yield return TaskSection(view, group);
            }
        }

        foreach (var message in view.Messages)
        {
            yield return MessageSection(view, message, byTarget);
        }
    }

    private static DocumentSection OfferSection(DaggerfallQuestView view)
    {
        var quest = view.Quest;
        var rows = EngineMessageIds.Select(id =>
        {
            var name = Text("EngineMessageName", id, Text(EngineRoleKey(DaggerfallQuestMessage.EngineRoleOf(id))));
            var value = quest.Text?.FindById(id) is { } record
                ? DocumentText.Raw(ClassicRecordNaming.OneLine(record.Text))
                : Text("NotInQrc", quest.Name);
            return new DocumentProperty(name, value);
        });
        return new DocumentSection(Text("SectionOffer"), rows);
    }

    private static string EngineRoleKey(DaggerfallQuestEngineMessage role)
    {
        return role switch
        {
            DaggerfallQuestEngineMessage.Offer => "EngineOffer",
            DaggerfallQuestEngineMessage.GivePc => "EngineGivePc",
            DaggerfallQuestEngineMessage.AfterLoad => "EngineAfterLoad",
            _ => "EngineEndQuest"
        };
    }

    private static DocumentProperty[] PlaceRows(DaggerfallQuestView view, DaggerfallQbnPlace place)
    {
        var label = view.Label(DaggerfallQbnSection.Place, place.Index);
        DocumentText value;
        if (place.Scope == DaggerfallQbnPlaceScope.Permanent)
        {
            value = view.ReferenceAt(DaggerfallQbnSection.Place, place.Index) switch
            {
                { Status: DaggerfallQuestReferenceStatus.Named } named =>
                    Text("PlacePermanentNamed", place.LocationId, named.Text, place.SubId),
                { } other => Text("PlacePermanentNote", place.LocationId, other.Text, place.SubId),
                null => Text("PlacePermanent", place.LocationId, place.SubId)
            };
        }
        else if (place.Scope is DaggerfallQbnPlaceScope.Local or DaggerfallQbnPlaceScope.Remote)
        {
            var scope = Text(place.Scope == DaggerfallQbnPlaceScope.Local ? "ScopeLocal" : "ScopeRemote");
            value = Text("PlaceRandom", scope, Text(place.IsDungeon ? "PlaceDungeon" : "PlaceBuilding"),
                RandomOr(place.Word6), Filter(place.Word8));
        }
        else
        {
            value = Text("PlaceScopeByte", place.ScopeByte);
        }

        return WithMessages(new DocumentProperty(DocumentText.Raw(label), value), Text("RecordMessages", label),
            place.Message1, place.Message2);
    }

    private static DocumentText RandomOr(short value)
    {
        return value == -1 ? Text("Random") : DocumentText.Raw(value.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>A non-permanent place's location filter: -1 any, 0 location flag 0x4000, 1 location flag 0x1000.</summary>
    private static DocumentText Filter(short value)
    {
        return value switch
        {
            -1 => Text("FilterAny"),
            0 => Text("FilterFlag", 0x4000),
            1 => Text("FilterFlag", 0x1000),
            _ => DocumentText.Raw(value.ToString(CultureInfo.InvariantCulture))
        };
    }

    /// <summary>A record's row, then a row for its message fields when either is set (0 means none).</summary>
    private static DocumentProperty[] WithMessages(DocumentProperty row, DocumentText messagesName, ushort first,
        ushort second)
    {
        if (first == 0 && second == 0)
        {
            return [row];
        }

        var ids = new[] { first, second }.Where(id => id != 0)
            .Select(id => id.ToString(CultureInfo.InvariantCulture));
        return [row, new DocumentProperty(messagesName, DocumentText.Raw(string.Join(", ", ids)))];
    }

    private static DocumentProperty[] NpcRows(DaggerfallQuestView view, DaggerfallQbnNpc npc)
    {
        var label = view.Label(DaggerfallQbnSection.Npc, npc.Index);
        var reference = view.ReferenceAt(DaggerfallQbnSection.Npc, npc.Index);
        var named = reference is { Status: DaggerfallQuestReferenceStatus.Named } ? reference.Text : null;
        // Kinds -7 to -3 are read (DaggerfallQuestReferenceIndex): what the index says of one, named or not, replaces
        // "not decoded"; a kind below -8 has no reference and keeps it.
        var decoded = reference is { Status: not DaggerfallQuestReferenceStatus.Unavailable } ? reference.Text : null;
        var kind = npc.KindClass switch
        {
            DaggerfallQbnNpcKind.Group when npc.Kind == DaggerfallQuestReferenceIndex.QuestorKind => Text("NpcQuestor"),
            DaggerfallQbnNpcKind.Group when named is not null => Text("NpcGroupNamed", npc.Kind, named),
            DaggerfallQbnNpcKind.Group => Text("NpcGroup", npc.Kind),
            DaggerfallQbnNpcKind.Faction when named is not null => Text("NpcFactionNamed", npc.Value, named),
            DaggerfallQbnNpcKind.Faction => Text("NpcFaction", npc.Value),
            DaggerfallQbnNpcKind.FactionType => Text("NpcFactionType", npc.Value),
            DaggerfallQbnNpcKind.Individual when named is not null => Text("NpcIndividualNamed", npc.Value, named),
            DaggerfallQbnNpcKind.Individual => Text("NpcIndividual", npc.Value),
            DaggerfallQbnNpcKind.Other when decoded is not null => Text("NpcOtherNamed", npc.Kind, npc.Value, decoded),
            _ => Text("NpcOther", npc.Kind, npc.Value)
        };
        var scope = npc.Scope switch
        {
            DaggerfallQbnNpcScope.Local => Text("ScopeLocal"),
            DaggerfallQbnNpcScope.Random => Text("ScopeRandom"),
            _ => npc.ScopeByte == 1 ? Text("ScopeRemote") : Text("ScopeRemoteByte", npc.ScopeByte)
        };
        var sex = npc.Sex switch
        {
            DaggerfallQbnSex.Female => Text((npc.Flags & 0x400) != 0 ? "SexFemaleBoth" : "SexFemale"),
            DaggerfallQbnSex.Male => Text("SexMale"),
            _ => Text("SexRandom")
        };
        var row = new DocumentProperty(DocumentText.Raw(label), NpcFlags(npc, Text("Npc", kind, scope, sex)));
        if (npc.Message1 == 0 && npc.Message2 == 0)
        {
            return [row];
        }

        return
        [
            row, new DocumentProperty(Text("RecordMessages", label), Text("NpcMessages", npc.Message1, npc.Message2))
        ];
    }

    /// <summary>
    ///     The flag bits an NPC row has not already put in words, by the names the format notes give them
    ///     (<see cref="DaggerfallQbnNpc" />): the low byte is the scope and 0x200 and 0x400 the sex, which the row words;
    ///     0x100 is the mode bit; the high nibble is the face value the game clears at load; any other bit is shown as
    ///     stored. Nothing is added for a bit that is clear.
    /// </summary>
    private static DocumentText NpcFlags(DaggerfallQbnNpc npc, DocumentText row)
    {
        const int worded = 0x00FF | 0x0100 | 0x0200 | 0x0400 | 0xF000;
        if (npc.ModeBit)
        {
            row = Text("NpcPart", row, Text("NpcModeBit"));
        }

        if (npc.RuntimeNibble != 0)
        {
            row = Text("NpcPart", row, Text("NpcFace", npc.RuntimeNibble));
        }

        var other = npc.Flags & ~worded;
        if (other != 0)
        {
            row = Text("NpcPart", row, Text("NpcOtherFlags", other));
        }

        return row;
    }

    private static DocumentProperty[] ItemRows(DaggerfallQuestView view, DaggerfallQbnItem item)
    {
        var label = view.Label(DaggerfallQbnSection.Item, item.Index);
        DocumentText value;
        if (item.IsGold)
        {
            value = item.IsLevelGold ? Text("ItemGoldLevel") : Text("ItemGoldRange", item.Word5, item.Word3);
        }
        else if (item.IsLetter)
        {
            value = Text("ItemLetter", item.Message2);
        }
        else
        {
            value = Text("ItemTemplate", RandomOr(item.Word3), RandomOr(item.Word5));
        }

        return WithMessages(new DocumentProperty(DocumentText.Raw(label), value), Text("RecordMessages", label),
            item.Message1, item.Message2);
    }

    private static DocumentProperty FoeRow(DaggerfallQuestView view, DaggerfallQbnFoe foe)
    {
        var value = foe.IsClass
            ? Text("FoeClass", foe.ClassIndex, foe.GroupSize)
            : Text("FoeCreature", foe.MonsterId, foe.GroupSize);
        return new DocumentProperty(DocumentText.Raw(view.Label(DaggerfallQbnSection.Foe, foe.Index)), value);
    }

    private static DocumentProperty TimerRow(DaggerfallQuestView view, DaggerfallQbnClock clock)
    {
        var duration = clock.Kind switch
        {
            0 => Text("TimerRandom", clock.Minutes1, clock.Minutes2, Duration(clock.Minutes1),
                Duration(clock.Minutes2)),
            1 => Text("TimerFixed", clock.Minutes1, Duration(clock.Minutes1)),
            2 => Text("TimerTravelTo", EndpointA(view, clock)),
            3 => Text("TimerTravelBetween", EndpointA(view, clock), EndpointB(view, clock)),
            4 => Text("TimerTravelToKind4", EndpointA(view, clock)),
            5 => Text("TimerTravelToThenBetween", EndpointA(view, clock), EndpointB(view, clock)),
            _ => Text("TimerKind", clock.Kind)
        };
        var doubled = clock.DoublesDuration ? Text("TimerDoubled") : DocumentText.Raw(string.Empty);

        // The clock's expiry sets the first state carrying its hash (none for 3 retail clocks).
        var sets = view.FirstStateWithHash(clock.Hash) is { } state
            ? Text("TimerSets", view.Label(DaggerfallQbnSection.State, state.Index))
            : Text("TimerSetsNothing");
        return new DocumentProperty(DocumentText.Raw(view.Label(DaggerfallQbnSection.Clock, clock.Index)),
            Text("TimerRow", duration, doubled, sets));
    }

    private static string EndpointA(DaggerfallQuestView view, DaggerfallQbnClock clock)
    {
        return view.Label(clock.EndpointASection, clock.EndpointAIndex);
    }

    private static string EndpointB(DaggerfallQuestView view, DaggerfallQbnClock clock)
    {
        return view.Label(clock.EndpointBSection, clock.EndpointBIndex);
    }

    /// <summary>Game minutes as days, hours and minutes (presentation; the game counts minutes).</summary>
    private static DocumentText Duration(int minutes)
    {
        var magnitude = Math.Abs((long)minutes);
        var sign = minutes < 0 ? "-" : string.Empty;
        return Text("Duration", sign, magnitude / 1440, magnitude % 1440 / 60, magnitude % 60);
    }

    private static DocumentSection TaskSection(DaggerfallQuestView view, DaggerfallQuestTask group)
    {
        var rows = new List<DocumentProperty>
        {
            new(Text("TaskSteps"), Text("TaskStepsValue", group.Steps.Count, group.Runs.Count,
                DaggerfallQuestRun.Join(group.Runs)))
        };
        if (group.State is { IsGlobal: true } global)
        {
            rows.Add(new DocumentProperty(Text("TaskGlobal"), Text("Number", (int)global.Value)));
        }

        if (group.Timers.Count > 0)
        {
            rows.Add(new DocumentProperty(Text("TaskTimers"), DocumentText.Raw(string.Join(", ",
                group.Timers.Select(timer => view.Label(DaggerfallQbnSection.Clock, timer.Index))))));
        }

        var setters = group.Setters.Select(StepHead).ToList();
        if (setters.Count > 0)
        {
            rows.Add(new DocumentProperty(Text("TaskSetBy"), DocumentText.Raw(string.Join(", ", setters))));
        }

        var lines = new List<DocumentText>();
        if (group.Kind != DaggerfallQuestGroupKind.Task)
        {
            lines.Add(Text(group.Kind == DaggerfallQuestGroupKind.Always ? "AlwaysNote" : "OtherNote"));
        }

        lines.AddRange(group.Steps.Select(step => StepLine(view, group, step)));
        return new DocumentSection(GroupTitle(group), rows, lines);
    }

    /// <summary>A group's title, as its Tasks section and its links show it.</summary>
    private static DocumentText GroupTitle(DaggerfallQuestTask group)
    {
        return group.Kind switch
        {
            DaggerfallQuestGroupKind.Always => Text("TaskAlways"),
            DaggerfallQuestGroupKind.Other => Text("TaskOther"),
            _ => Text("TaskTitle", group.Label)
        };
    }

    /// <summary>
    ///     A step's line on the page: its head (<see cref="StepHead" />), its slot 0 worded through
    ///     <see cref="DaggerfallQuestRoles" /> unless the section's title already says it (<see cref="SaysSlot0" />), and
    ///     the rest (<see cref="StepRest" />). The program listing (the document's text) keeps the full technical form.
    /// </summary>
    private static DocumentText StepLine(DaggerfallQuestView view, DaggerfallQuestTask group, DaggerfallQuestStep step)
    {
        var head = StepHead(step);
        var rest = StepRest(view, step);
        if (SaysSlot0(group, step))
        {
            return rest.Length == 0 ? DocumentText.Raw(head) : Text("StepLineBare", head, rest);
        }

        var role = DocumentText.Resource(DaggerfallQuestRoles.ResourceKey(step.Role), step.OwnerText);
        return rest.Length == 0 ? Text("StepLineBare", head, role) : Text("StepLine", head, role, rest);
    }

    /// <summary>
    ///     The step's action number and the action's name as the opcode table names it (<c>#6 when and</c>, with the
    ///     dispatch marker where there is one); the opcode number stays in the listing. An opcode no source names keeps
    ///     its <c>op&lt;N&gt;</c> name.
    /// </summary>
    private static string StepHead(DaggerfallQuestStep step)
    {
        return string.Create(CultureInfo.InvariantCulture, $"#{step.Index} {step.DisplayName}");
    }

    /// <summary>
    ///     Whether the section the step sits in already says what its slot 0 holds, so the neutral "owner" words would only
    ///     repeat the title: a task's own state, not negated, or the always group's absent slot. A read role (a condition
    ///     or a setter), a negated state and the other group's slot 0 are always worded.
    /// </summary>
    private static bool SaysSlot0(DaggerfallQuestTask group, DaggerfallQuestStep step)
    {
        if (step.Role != DaggerfallQuestOwnerRole.Unread || step.Owner is not { IsResidue: false } owner)
        {
            return false;
        }

        return group.Kind switch
        {
            DaggerfallQuestGroupKind.Task => owner is { IsStateReference: true, IsNegated: false } &&
                                             owner.Operand.RecordIndex == group.StateIndex,
            DaggerfallQuestGroupKind.Always => owner.Kind == DaggerfallQbnOperandKind.Absent,
            _ => false
        };
    }

    /// <summary>
    ///     The rest of a step's line: its other slots without the empty list entries (<c>~</c>, which the listing keeps),
    ///     the chance, the message quoted whole on one line, and the count note, separated by semicolons.
    /// </summary>
    private static string StepRest(DaggerfallQuestView view, DaggerfallQuestStep step)
    {
        // Retail writes -2 only as list entries, so dropping AbsentListEntry drops no fixed slot.
        var operands = string.Join(" ", step.Terms
            .Where(term => term.IsResidue || term.Kind != DaggerfallQbnOperandKind.AbsentListEntry)
            .Select(term => term.Text));
        var parts = new[] { (operands + step.ChanceText).Trim(), StepMessage(view, step), step.CountsText.Trim() };
        return string.Join("; ", parts.Where(part => part.Length > 0));
    }

    /// <summary>
    ///     A step's message: a quest message the QRC holds quoted whole on one line, else the step's own message words
    ///     (an engine text, a message without a QRC, a message the QRC lacks), else nothing.
    /// </summary>
    private static string StepMessage(DaggerfallQuestView view, DaggerfallQuestStep step)
    {
        var action = step.Action;
        if (action.MessageKind == DaggerfallQbnMessageKind.Quest &&
            view.Quest.Text?.FindById(action.MessageId) is { } message)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"message {action.MessageId} \"{ClassicRecordNaming.OneLine(message.Text)}\"");
        }

        return step.MessageText.Trim();
    }

    private static DocumentSection MessageSection(DaggerfallQuestView view, DaggerfallQuestMessage message,
        ILookup<(DaggerfallQbnSection, int), DaggerfallQuestFace> faces)
    {
        var variants = message.Variants;
        var lines = variants.Count == 1
            ? variants.Select(DocumentText.Raw)
            : variants.Select((variant, index) => Text("Variant", index + 1, variant));
        return new DocumentSection(Text("MessageTitle", message.Id), MessageRows(view, message, faces), lines);
    }

    private static IEnumerable<DocumentProperty> MessageRows(DaggerfallQuestView view, DaggerfallQuestMessage message,
        ILookup<(DaggerfallQbnSection, int), DaggerfallQuestFace> faces)
    {
        if (message.EngineRole != DaggerfallQuestEngineMessage.None)
        {
            yield return new DocumentProperty(Text("MessageEngine"), Text(EngineRoleKey(message.EngineRole)));
        }

        foreach (var use in message.Uses)
        {
            yield return new DocumentProperty(Text("MessageUse"), UseText(view, use));
        }

        if (!message.IsUsed)
        {
            yield return new DocumentProperty(Text("MessageUse"), Text("MessageNotUsed"));
        }

        if (message.IsRepeated)
        {
            yield return new DocumentProperty(Text("MessageRepeated"), Text("MessageRepeatedValue"));
        }

        if (message.Record is null)
        {
            yield return new DocumentProperty(Text("MessageQrc"), Text("MessageMissing", view.Quest.Name));
        }

        foreach (var macro in message.Macros)
        {
            yield return new DocumentProperty(DocumentText.Raw(macro.Written), MacroValue(macro, faces));
        }
    }

    /// <summary>
    ///     What a macro names: the record the game's lookup finds and, for a person or foe a face action adds a face
    ///     for, its first such action (the person a message names, pointed to the faces the game may show for them: the
    ///     action's row under the person, its links and the page's pictures name the sheets); or that the lookup finds
    ///     nothing.
    /// </summary>
    private static DocumentText MacroValue(DaggerfallQuestMacro macro,
        ILookup<(DaggerfallQbnSection, int), DaggerfallQuestFace> faces)
    {
        if (macro.TargetLabel is not { } target)
        {
            return Text("MacroUnresolved", macro.Macro.Mode);
        }

        if (macro.Target is { } record && faces[(record.Section, record.Index)].FirstOrDefault() is { } face)
        {
            return Text("MacroTargetFace", target, macro.Macro.Mode, face.ActionIndex);
        }

        return Text("MacroTarget", target, macro.Macro.Mode);
    }

    private static DocumentText UseText(DaggerfallQuestView view, DaggerfallQuestMessageUse use)
    {
        var letter = use.Source == DaggerfallQbnMessageSource.ItemMessage2 &&
                     view.Program?.Record(DaggerfallQbnSection.Item, use.RecordIndex) is
                         DaggerfallQbnItem { IsLetter: true };
        var key = use.Source switch
        {
            DaggerfallQbnMessageSource.Action => "UseAction",
            DaggerfallQbnMessageSource.LogEntry => "UseLogStep",
            DaggerfallQbnMessageSource.Prompt => "UsePrompt",
            DaggerfallQbnMessageSource.RumorMill => "UseRumor",
            DaggerfallQbnMessageSource.ItemMessage1 => "UseItemMessage1",
            DaggerfallQbnMessageSource.ItemMessage2 => letter ? "UseLetter" : "UseItemMessage2",
            DaggerfallQbnMessageSource.NpcMessage1 => "UseNpcMessage1",
            DaggerfallQbnMessageSource.NpcMessage2 => "UseNpcMessage2",
            DaggerfallQbnMessageSource.PlaceMessage1 => "UsePlaceMessage1",
            _ => "UsePlaceMessage2"
        };
        return use.Opcode is { } opcode ? Text(key, use.Subject, opcode) : Text(key, use.Subject);
    }

    private static void AddLink(List<Link> links, Link link)
    {
        if (links.Count == StructuredDocument.MaximumRows)
        {
            throw new ArgumentOutOfRangeException(nameof(links), "Quest links exceed the document row limit.");
        }

        links.Add(link);
    }

    private static void AddLinks(List<Link> links, IEnumerable<Link> additions)
    {
        foreach (var link in additions)
        {
            AddLink(links, link);
        }
    }

    /// <summary>One row of the Links or Incoming list: its label, and what it opens (null for a display-only row).</summary>
    private readonly record struct Link(DocumentText Label, DaggerfallQuestLinkTarget? Target);
}

using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Tactics;

/// <summary>What starts a speech node, or changes which node a unit starts.</summary>
internal enum TacticsSpeechReachKind
{
    /// <summary>
    ///     A unit's <c>Click Speech</c>: the node plays when the player talks to the unit (<c>FUN_004fa870</c>).
    /// </summary>
    ClickSpeech,

    /// <summary>
    ///     A unit's <c>Random Speech</c>: an idle unit barks it, Floating nodes only (<c>FUN_004facd0</c>).
    /// </summary>
    RandomSpeech,

    /// <summary>
    ///     A trigger's <c>Force Speech</c> action plays it for its units (<c>ActionForceSpeech</c>, <c>0x684e40</c>).
    /// </summary>
    ForceSpeech,

    /// <summary>A trigger's <c>Set Click Speech</c> action makes it a unit's Click Speech.</summary>
    SetClickSpeech,

    /// <summary>A trigger's <c>Set Random Speech</c> action makes it a unit's Random Speech.</summary>
    SetRandomSpeech
}

/// <summary>
///     A trigger action that names a node: <c>Force Speech</c>, <c>Set Click Speech</c>, <c>Set Random Speech</c>.
/// </summary>
/// <param name="Kind">The action.</param>
/// <param name="Unit">The unit selector as stored (a unit's <c>Tag Name</c> on retail); empty for none.</param>
/// <param name="Node">The node it names; empty for a Set Speech action that clears the unit's node.</param>
/// <param name="Blocking">The action's stored <c>blocking</c> flag.</param>
internal sealed record TacticsSpeechAction(TacticsSpeechReachKind Kind, string Unit, string Node, bool Blocking);

/// <summary>A mission's trigger as far as its speech goes, every value a copy.</summary>
/// <param name="Order">Its place in the mission's trigger list, from 1.</param>
/// <param name="Name">Its name.</param>
/// <param name="Key">Its TTRG record's key (TacticsRecordIds.TriggerKey).</param>
/// <param name="SpeechEvents">The events its <c>Speech Occured</c> conditions test, in stored order.</param>
/// <param name="OtherConditions">The class names of its other conditions, in stored order.</param>
/// <param name="Actions">Its actions that name a node, in stored order.</param>
/// <param name="OtherActions">How many other actions it holds.</param>
internal sealed record TacticsSpeechTrigger(
    int Order,
    string Name,
    string Key,
    IReadOnlyList<string> SpeechEvents,
    IReadOnlyList<string> OtherConditions,
    IReadOnlyList<TacticsSpeechAction> Actions,
    int OtherActions);

/// <summary>One way a node is reached: a unit's property, or a trigger's action.</summary>
/// <param name="Kind">How.</param>
/// <param name="Unit">The unit: a placed unit's <c>Tag Name</c> (else its <c>Display Name</c>, else its class name),
///     or the action's selector.</param>
/// <param name="Slot">The placed unit's entity slot; 0 for an action.</param>
/// <param name="Trigger">The action's trigger; null for a unit's property.</param>
/// <param name="Blocking">The action's stored <c>blocking</c> flag.</param>
internal sealed record TacticsSpeechReach(
    TacticsSpeechReachKind Kind,
    string Unit,
    int Slot,
    TacticsSpeechTrigger? Trigger,
    bool Blocking);

/// <summary>
///     A node's row as the view shows it: every slot with a key, but the editor's <c>None</c> no file defines.
/// </summary>
/// <param name="Slot">The slot, from 0 (the editor's "Random 1" is slot 0).</param>
/// <param name="Key">The key.</param>
/// <param name="Text">The line (possibly empty), or null when no file defines the key.</param>
/// <param name="Source">The file that defined the key, or null.</param>
/// <param name="Position">Its place among the rows the game chooses from, from 0; -1 when it is never chosen.</param>
/// <param name="Voice">A Windowed row's voice file when the mount holds it, else null.</param>
/// <param name="CleanVoice">A Windowed row's language-filter voice file when the mount holds it, else null.</param>
/// <param name="UnplayedVoice">A Floating row's <c>.mp3</c> the mount holds and the game never plays, else
///     null.</param>
internal sealed record TacticsSpeechLine(
    int Slot,
    string Key,
    string? Text,
    string? Source,
    int Position,
    string? Voice,
    string? CleanVoice,
    string? UnplayedVoice)
{
    /// <summary>Whether the game may choose it: its key has a non-empty line.</summary>
    public bool IsChosen => Position >= 0;
}

/// <summary>A node as its mission plays it.</summary>
/// <param name="Node">The node.</param>
/// <param name="Lines">The rows the view shows, in slot order.</param>
/// <param name="Candidates">How many rows the game chooses among.</param>
/// <param name="Reaches">Every way the mission reaches it: units first (in slot order), then trigger actions.</param>
/// <param name="Speakers">
///     The distinct unit names of <paramref name="Reaches" />, in their order, but a Random Speech's or a Set Random
///     Speech's when the node is not Floating (an idle unit barks Floating nodes only, so that unit never says it).
/// </param>
/// <param name="SpeakerDisplayNames">
///     The <c>Display Name</c> keys of the units that say it (the units of <paramref name="Speakers" />: a unit
///     property's unit, and every entity whose <c>Tag Name</c> equals an action's selector; TacticsUnitDisplayNames),
///     distinct, in order; an empty key for a unit with no Display Name. The speech window's portrait is
///     <c>gui/char/</c> and this key (TacticsSpeakerPortrait, TAC-SPEAKER-PICTURE).
/// </param>
internal sealed record TacticsSpeechPlay(
    TacticsSpeechNode Node,
    IReadOnlyList<TacticsSpeechLine> Lines,
    int Candidates,
    IReadOnlyList<TacticsSpeechReach> Reaches,
    IReadOnlyList<string> Speakers,
    IReadOnlyList<string> SpeakerDisplayNames)
{
    /// <summary>The event the game posts when it chooses <paramref name="line" />; empty when it posts none.</summary>
    /// <param name="line">One of <see cref="Lines" />.</param>
    /// <returns>The event, or empty.</returns>
    public string PostedEvent(TacticsSpeechLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return line.IsChosen ? Node.PostedEvent(line.Position) : string.Empty;
    }
}

/// <summary>What a fixed text of a mission is.</summary>
internal enum TacticsSpeechTextKind
{
    /// <summary>The mission's briefing (<c>FUN_004e8280</c>).</summary>
    Briefing,

    /// <summary>A <c>Display World Text</c> action's text (<c>FUN_00683920</c>).</summary>
    WorldText,

    /// <summary>An <c>Add text to Debrief text list</c> action's text (<c>0x687b6d</c>).</summary>
    Debrief
}

/// <summary>A fixed text of a mission: its briefing, a world text, a debrief text.</summary>
/// <param name="Kind">What it is.</param>
/// <param name="Key">Its dictionary key.</param>
/// <param name="Text">Its line (possibly empty), or null when no file defines the key.</param>
/// <param name="Source">The file that defined the key, or null.</param>
/// <param name="Voice">The voice file when the mount holds it (briefing, world text), else null.</param>
/// <param name="CleanVoice">The language-filter voice file when the mount holds it, else null.</param>
/// <param name="Trigger">The action's trigger; null for the briefing.</param>
/// <param name="Title">A world text's <c>title_KEY</c> line, or null when no file defines it.</param>
/// <param name="Position">A debrief text's stored <c>Position</c>, or null.</param>
/// <param name="Blocking">The action's stored <c>blocking</c> flag.</param>
internal sealed record TacticsSpeechText(
    TacticsSpeechTextKind Kind,
    string Key,
    string? Text,
    string? Source,
    string? Voice,
    string? CleanVoice,
    TacticsSpeechTrigger? Trigger,
    string? Title,
    int? Position,
    bool Blocking);

/// <summary>
///     One mission's speech as the game plays it (TAC-SPEECH; TestOutput/matrix-plan-20261116/TAC-SPEECH read and
///     verify): its dictionary (<see cref="TacticsSpeechDictionary" />: generic_mission.txt, then the speech file the
///     world's head names), each node of its speech list with the rows the game chooses among, the voice files and the
///     ways the mission reaches it, and its fixed texts: the briefing, the <c>Display World Text</c> and the debrief
///     texts. Every value is a copy; the world goes once this is read.
///     <para>
///         Units are named by their <c>Tag Name</c>, the name the triggers' unit selectors use (TAC-SPEECH tools/m01:
///         the selectors equal a speech unit's Tag Name on 862 of 1,175 and its Display Name, a text-table key such as
///         <c>CORE_QMOctavius</c>, on none), else by their <c>Display Name</c> as stored, else by their class name
///         (<c>Actor</c>; BMT's fallback: all 1,009 retail units with a speech property carry a Display Name, m01).
///         Class and property names are the stored ones, compared ordinally; node names are compared
///         case-sensitively, as the game compares them.
///     </para>
/// </summary>
internal sealed class TacticsMissionSpeech
{
    /// <summary>The trigger action that plays a node.</summary>
    public const string ForceSpeechClass = "Force Speech";

    /// <summary>The trigger action that sets a unit's Click Speech.</summary>
    public const string SetClickSpeechClass = "Set Click Speech";

    /// <summary>The trigger action that sets a unit's Random Speech.</summary>
    public const string SetRandomSpeechClass = "Set Random Speech";

    /// <summary>The trigger condition that tests the last posted speech event (the game's spelling).</summary>
    public const string SpeechOccuredClass = "Speech Occured";

    /// <summary>The trigger action that shows a text in the tutor-style window.</summary>
    public const string WorldTextClass = "Display World Text";

    /// <summary>The trigger action that adds a text to the debrief window's list.</summary>
    public const string DebriefTextClass = "Add text to Debrief text list";

    /// <summary>A unit's property naming the node the player's talk plays.</summary>
    public const string ClickSpeechProperty = "Click Speech";

    /// <summary>A unit's property naming the node an idle unit barks.</summary>
    public const string RandomSpeechProperty = "Random Speech";

    /// <summary>A unit's tag, the name the triggers' unit selectors use.</summary>
    public const string TagNameProperty = "Tag Name";

    /// <summary>A unit's display name: a text-table key.</summary>
    public const string DisplayNameProperty = "Display Name";

    /// <summary>The briefing is the first key holding this and <see cref="BriefingSuffix" />.</summary>
    public const string BriefingMarker = "MISSION_";

    /// <summary>The briefing's second marker, and its voice file's suffix before <c>.mp3</c>.</summary>
    public const string BriefingSuffix = "_BRIEF";

    /// <summary>A world text's title key is this and its key.</summary>
    public const string TitlePrefix = "title_";

    /// <summary>
    ///     The suffix of a voice file the language filter plays when the mount holds it, before <c>.mp3</c>.
    /// </summary>
    public const string CleanSuffix = "clean";

    private const string UnitProperty = "Unit";
    private const string NodeProperty = "will use speech node";
    private const string SetClickUnitProperty = "Set Click Speech for Unit";
    private const string SetRandomUnitProperty = "Set Random Speech for Unit";
    private const string ToProperty = "to";
    private const string EventProperty = "Speech Event was";
    private const string TextLabelProperty = "Text Label";
    private const string KeynameProperty = "Keyname";
    private const string PositionProperty = "Position";
    private const string BlockingProperty = "blocking";
    private const string VoiceExtension = ".mp3";

    private TacticsMissionSpeech(string path, string speechFile, bool speechFileRead, List<TacticsSpeechPlay> nodes,
        TacticsSpeechText? briefing, List<TacticsSpeechText> worldTexts, List<TacticsSpeechText> debriefs,
        List<TacticsSpeechTrigger> triggers)
    {
        Path = path;
        SpeechFile = speechFile;
        SpeechFileRead = speechFileRead;
        Nodes = nodes;
        Briefing = briefing;
        WorldTexts = worldTexts;
        Debriefs = debriefs;
        Triggers = triggers;
    }

    /// <summary>The mission's normalized mounted path (its TMIS record's key).</summary>
    public string Path { get; }

    /// <summary>The mission's file stem (<c>bunker01</c>).</summary>
    public string Name => FileStem(Path);

    /// <summary>The speech file the world's head names, as stored; empty for none.</summary>
    public string SpeechFile { get; }

    /// <summary>Whether the mount held the speech file.</summary>
    public bool SpeechFileRead { get; }

    /// <summary>The speech list's nodes in stored order, as the mission plays them.</summary>
    public IReadOnlyList<TacticsSpeechPlay> Nodes { get; }

    /// <summary>The briefing, or null when the dictionary holds no briefing key.</summary>
    public TacticsSpeechText? Briefing { get; }

    /// <summary>The <c>Display World Text</c> actions' texts, in trigger and action order.</summary>
    public IReadOnlyList<TacticsSpeechText> WorldTexts { get; }

    /// <summary>The <c>Add text to Debrief text list</c> actions' texts, in trigger and action order.</summary>
    public IReadOnlyList<TacticsSpeechText> Debriefs { get; }

    /// <summary>Every trigger of the mission in stored order, as far as its speech goes.</summary>
    public IReadOnlyList<TacticsSpeechTrigger> Triggers { get; }

    /// <summary>Whether the mission holds a node, a fixed text or a briefing: the Dialogue tab shows it.</summary>
    public bool HasSpeech => Nodes.Count > 0 || Briefing is not null || WorldTexts.Count > 0 || Debriefs.Count > 0;

    /// <summary>
    ///     The triggers whose <c>Speech Occured</c> condition tests <paramref name="speechEvent" />, in stored order.
    /// </summary>
    /// <param name="speechEvent">An event; empty answers nothing.</param>
    /// <returns>The triggers.</returns>
    public IEnumerable<TacticsSpeechTrigger> AnswersTo(string speechEvent)
    {
        ArgumentNullException.ThrowIfNull(speechEvent);
        if (speechEvent.Length == 0)
        {
            return [];
        }

        return Triggers.Where(trigger => trigger.SpeechEvents.Contains(speechEvent, StringComparer.Ordinal));
    }

    /// <summary>Reads one mission's speech.</summary>
    /// <param name="path">The mission's normalized mounted path.</param>
    /// <param name="world">The mission's world.</param>
    /// <param name="files">The install's mount (the speech file and the voice files).</param>
    /// <param name="generic">The dictionary of generic_mission.txt, loaded first.</param>
    /// <returns>The mission's speech.</returns>
    public static TacticsMissionSpeech Read(string path, TacticsMissionWorld world, IGameFileSystem files,
        TacticsSpeechDictionary generic)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(generic);

        var dictionary = new TacticsSpeechDictionary(generic);
        var speechFile = world.SpeechFile;
        var read = false;
        if (speechFile.Length > 0 && files.TryReadAllBytes(speechFile) is { } bytes)
        {
            dictionary.Load(bytes, speechFile);
            read = true;
        }

        var folder = FolderOf(speechFile);
        var triggers = TriggersOf(path, world.Triggers);
        var units = UnitsOf(world.Entities);
        var displayNames = TacticsUnitDisplayNames.Of(world.Entities);
        var nodes = world.SpeechNodes
            .Select(node => Play(node, dictionary, folder, files, units, triggers, displayNames)).ToList();
        var worldTexts = new List<TacticsSpeechText>();
        var debriefs = new List<TacticsSpeechText>();
        for (var i = 0; i < world.Triggers.Count; i++)
        {
            foreach (var action in world.Triggers[i].Actions)
            {
                if (string.Equals(action.ClassName, WorldTextClass, StringComparison.Ordinal))
                {
                    var key = Text(action.Properties, TextLabelProperty) ?? string.Empty;
                    var voice = Join(folder, key + VoiceExtension);
                    var clean = Join(folder, key + CleanSuffix + VoiceExtension);
                    worldTexts.Add(new TacticsSpeechText(TacticsSpeechTextKind.WorldText, key, dictionary.LineOf(key),
                        dictionary.SourceOf(key), Held(files, voice), Held(files, clean), triggers[i],
                        dictionary.LineOf(TitlePrefix + key), null, Flag(action.Properties, BlockingProperty)));
                }
                else if (string.Equals(action.ClassName, DebriefTextClass, StringComparison.Ordinal))
                {
                    var key = Text(action.Properties, KeynameProperty) ?? string.Empty;
                    debriefs.Add(new TacticsSpeechText(TacticsSpeechTextKind.Debrief, key, dictionary.LineOf(key),
                        dictionary.SourceOf(key), null, null, triggers[i], null,
                        Integer(action.Properties, PositionProperty), Flag(action.Properties, BlockingProperty)));
                }
            }
        }

        var briefing = BriefingOf(dictionary, speechFile, folder, files);
        return new TacticsMissionSpeech(path, speechFile, read, nodes, briefing, worldTexts, debriefs, triggers);
    }

    /// <summary>The folder of a speech file as stored (its text before the last separator); empty for none.</summary>
    /// <param name="speechFile">The speech file.</param>
    /// <returns>The folder.</returns>
    public static string FolderOf(string speechFile)
    {
        ArgumentNullException.ThrowIfNull(speechFile);
        var cut = Math.Max(speechFile.LastIndexOf('/'), speechFile.LastIndexOf('\\'));
        return cut < 0 ? string.Empty : speechFile[..cut];
    }

    /// <summary>
    ///     The voice file the game builds for <paramref name="stem" /> (a key, or the speech file's stem and
    ///     <c>_BRIEF</c>): the speech file's folder, '/', the stem and <c>.mp3</c> (<c>FUN_006d51b0</c>,
    ///     <c>FUN_006d57f0</c>).
    /// </summary>
    /// <param name="speechFile">The mission's speech file.</param>
    /// <param name="stem">The file's stem.</param>
    /// <returns>The path.</returns>
    public static string VoiceFile(string speechFile, string stem)
    {
        ArgumentNullException.ThrowIfNull(speechFile);
        ArgumentNullException.ThrowIfNull(stem);
        return Join(FolderOf(speechFile), stem + VoiceExtension);
    }

    /// <summary>A path's file stem: its text after the last separator, before the last dot.</summary>
    /// <param name="path">The path.</param>
    /// <returns>The stem.</returns>
    public static string FileStem(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var name = path[(Math.Max(path.LastIndexOf('/'), path.LastIndexOf('\\')) + 1)..];
        var dot = name.LastIndexOf('.');
        return dot < 0 ? name : name[..dot];
    }

    /// <summary>
    ///     The briefing (<c>FUN_004e8280</c>): the FIRST key in the dictionary's map order (ordinal) holding both
    ///     <c>MISSION_</c> and <c>_BRIEF</c>; its voice <c>&lt;folder&gt;/&lt;speech file stem&gt;_BRIEF.mp3</c> or
    ///     <c>_BRIEFclean.mp3</c>. The Pip-Boy logs it under the speaker <c>mission_Brief</c>.
    /// </summary>
    private static TacticsSpeechText? BriefingOf(TacticsSpeechDictionary dictionary, string speechFile,
        string folder, IGameFileSystem files)
    {
        var key = dictionary.KeysInMapOrder.FirstOrDefault(static key =>
            key.Contains(BriefingMarker, StringComparison.Ordinal) &&
            key.Contains(BriefingSuffix, StringComparison.Ordinal));
        if (key is null)
        {
            return null;
        }

        var stem = FileStem(speechFile);
        var voice = Join(folder, stem + BriefingSuffix + VoiceExtension);
        var clean = Join(folder, stem + BriefingSuffix + CleanSuffix + VoiceExtension);
        return new TacticsSpeechText(TacticsSpeechTextKind.Briefing, key, dictionary.LineOf(key),
            dictionary.SourceOf(key), Held(files, voice), Held(files, clean), null, null, null, false);
    }

    /// <summary>A node as the mission plays it: its rows, the candidate places, the voice files, the reaches.</summary>
    private static TacticsSpeechPlay Play(TacticsSpeechNode node, TacticsSpeechDictionary dictionary, string folder,
        IGameFileSystem files, List<(TacticsSpeechReachKind Kind, string Unit, int Slot, string Node)> units,
        List<TacticsSpeechTrigger> triggers, TacticsUnitDisplayNames displayNames)
    {
        var candidates = node.CandidateSlots(dictionary.LineOf);
        var windowed = node.Mode == TacticsSpeechMode.Windowed;
        var lines = new List<TacticsSpeechLine>(TacticsSpeechNode.RowCount);
        for (var slot = 0; slot < TacticsSpeechNode.RowCount; slot++)
        {
            var key = node.Rows[slot].Key;
            var text = dictionary.LineOf(key);
            if (key.Length == 0 || (text is null && string.Equals(key, TacticsSpeechNode.EditorNone,
                    StringComparison.Ordinal)))
            {
                continue;
            }

            var voice = Held(files, Join(folder, key + VoiceExtension));
            var clean = windowed ? Held(files, Join(folder, key + CleanSuffix + VoiceExtension)) : null;
            lines.Add(new TacticsSpeechLine(slot, key, text, dictionary.SourceOf(key), candidates.IndexOf(slot),
                windowed ? voice : null, clean, windowed ? null : voice));
        }

        var reaches = new List<TacticsSpeechReach>();
        foreach (var unit in units)
        {
            if (string.Equals(unit.Node, node.Name, StringComparison.Ordinal))
            {
                reaches.Add(new TacticsSpeechReach(unit.Kind, unit.Unit, unit.Slot, null, false));
            }
        }

        foreach (var trigger in triggers)
        {
            foreach (var action in trigger.Actions)
            {
                if (string.Equals(action.Node, node.Name, StringComparison.Ordinal))
                {
                    reaches.Add(new TacticsSpeechReach(action.Kind, action.Unit, 0, trigger, action.Blocking));
                }
            }
        }

        // An idle unit barks Floating nodes only (0x4faf3a): a Random Speech, or a Set Random Speech, naming any other
        // node never plays it, so it stays a reach (the Details say "never played") but credits no speaker.
        var floating = node.Mode == TacticsSpeechMode.Floating;
        var speaking = reaches
            .Where(reach => floating || reach.Kind is not (TacticsSpeechReachKind.RandomSpeech
                or TacticsSpeechReachKind.SetRandomSpeech))
            .Where(static reach => reach.Unit.Length > 0).ToList();
        var speakers = speaking.Select(static reach => reach.Unit).Distinct(StringComparer.Ordinal).ToList();
        return new TacticsSpeechPlay(node, lines, candidates.Count, reaches, speakers, displayNames.NamesOf(speaking));
    }

    /// <summary>Every trigger, as far as its speech goes, with its TTRG key.</summary>
    private static List<TacticsSpeechTrigger> TriggersOf(string path, IReadOnlyList<TacticsWorldTrigger> triggers)
    {
        var keys = TacticsTriggerRecords.KeysOf(path, triggers);
        var list = new List<TacticsSpeechTrigger>(triggers.Count);
        for (var i = 0; i < triggers.Count; i++)
        {
            var trigger = triggers[i];
            var events = new List<string>();
            var otherConditions = new List<string>();
            foreach (var condition in trigger.Conditions)
            {
                if (string.Equals(condition.ClassName, SpeechOccuredClass, StringComparison.Ordinal))
                {
                    events.Add(Text(condition.Properties, EventProperty) ?? string.Empty);
                }
                else
                {
                    otherConditions.Add(condition.ClassName);
                }
            }

            var actions = new List<TacticsSpeechAction>();
            var otherActions = 0;
            foreach (var action in trigger.Actions)
            {
                var properties = action.Properties;
                switch (action.ClassName)
                {
                    case ForceSpeechClass:
                        actions.Add(new TacticsSpeechAction(TacticsSpeechReachKind.ForceSpeech,
                            Text(properties, UnitProperty) ?? string.Empty,
                            Text(properties, NodeProperty) ?? string.Empty, Flag(properties, BlockingProperty)));
                        break;
                    case SetClickSpeechClass:
                        actions.Add(new TacticsSpeechAction(TacticsSpeechReachKind.SetClickSpeech,
                            Text(properties, SetClickUnitProperty) ?? string.Empty,
                            Text(properties, ToProperty) ?? string.Empty, Flag(properties, BlockingProperty)));
                        break;
                    case SetRandomSpeechClass:
                        actions.Add(new TacticsSpeechAction(TacticsSpeechReachKind.SetRandomSpeech,
                            Text(properties, SetRandomUnitProperty) ?? string.Empty,
                            Text(properties, ToProperty) ?? string.Empty, Flag(properties, BlockingProperty)));
                        break;
                    default:
                        otherActions++;
                        break;
                }
            }

            list.Add(new TacticsSpeechTrigger(i + 1, trigger.Name, keys[i].Key, events, otherConditions, actions,
                otherActions));
        }

        return list;
    }

    /// <summary>
    ///     The units whose Click Speech or Random Speech names a node (not empty, not the editor's <c>None</c>, which
    ///     the talk path compares with first, <c>0x547636</c>), in slot order: (how, name, slot, node).
    /// </summary>
    private static List<(TacticsSpeechReachKind Kind, string Unit, int Slot, string Node)> UnitsOf(
        IReadOnlyList<TacticsWorldEntity> entities)
    {
        var units = new List<(TacticsSpeechReachKind Kind, string Unit, int Slot, string Node)>();
        foreach (var entity in entities)
        {
            var click = Text(entity.Properties, ClickSpeechProperty);
            var random = Text(entity.Properties, RandomSpeechProperty);
            if (!Names(click) && !Names(random))
            {
                continue;
            }

            var name = Text(entity.Properties, TagNameProperty);
            if (string.IsNullOrEmpty(name))
            {
                name = Text(entity.Properties, DisplayNameProperty);
            }

            if (string.IsNullOrEmpty(name))
            {
                name = entity.ClassName;
            }
            if (Names(click))
            {
                units.Add((TacticsSpeechReachKind.ClickSpeech, name, entity.Slot, click!));
            }

            if (Names(random))
            {
                units.Add((TacticsSpeechReachKind.RandomSpeech, name, entity.Slot, random!));
            }
        }

        return units;
    }

    private static bool Names(string? node) =>
        node is { Length: > 0 } && !string.Equals(node, TacticsSpeechNode.EditorNone, StringComparison.Ordinal);

    /// <summary>
    ///     A text property's value (TacticsCursor.PropertyText), the first of that name; null when absent.
    /// </summary>
    private static string? Text(IReadOnlyList<TacticsProperty> properties, string name)
    {
        foreach (var property in properties)
        {
            if (string.Equals(property.Name, name, StringComparison.Ordinal))
            {
                return TacticsCursor.PropertyText(property);
            }
        }

        return null;
    }

    /// <summary>A flag property (one byte): set when it is not 0; false when absent.</summary>
    private static bool Flag(IReadOnlyList<TacticsProperty> properties, string name)
    {
        foreach (var property in properties)
        {
            if (string.Equals(property.Name, name, StringComparison.Ordinal))
            {
                return property.Value.Length > 0 && property.Value.Span[0] != 0;
            }
        }

        return false;
    }

    /// <summary>An integer property (four bytes, little-endian), or null when absent or not four bytes.</summary>
    private static int? Integer(IReadOnlyList<TacticsProperty> properties, string name)
    {
        foreach (var property in properties)
        {
            if (string.Equals(property.Name, name, StringComparison.Ordinal))
            {
                return property.Value.Length == 4 ? BinaryPrimitives.ReadInt32LittleEndian(property.Value.Span) : null;
            }
        }

        return null;
    }

    /// <summary>A file name joined to a speech file's folder with '/', as the game joins it.</summary>
    private static string Join(string folder, string file) => folder.Length == 0 ? file : folder + "/" + file;

    /// <summary>The path when the mount holds it (ignoring case, as a Windows folder does), else null.</summary>
    private static string? Held(IGameFileSystem files, string path) => files.Exists(path) ? path : null;
}

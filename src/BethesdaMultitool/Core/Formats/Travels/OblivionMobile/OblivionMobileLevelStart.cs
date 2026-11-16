using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionMobile;

/// <summary>How the start walk of a script ended (<see cref="OblivionMobileLevelStart.End" />).</summary>
internal enum OblivionMobileStartEnd
{
    /// <summary>Label 1 returned.</summary>
    Return,

    /// <summary>A LOADSCR handed control to another script; the detail is its bare name.</summary>
    LoadScript,

    /// <summary>The walk stopped; the detail says why.</summary>
    Stopped
}

/// <summary>Which script defines the actor template a SPAWN names.</summary>
internal enum OblivionMobileTemplateSource
{
    /// <summary>The script itself.</summary>
    ThisScript,

    /// <summary><c>startup.scr</c>.</summary>
    Startup,

    /// <summary>No script read defines it.</summary>
    Undefined
}

/// <summary>The instruction a placement comes from.</summary>
/// <param name="Label">The label whose code holds the instruction.</param>
/// <param name="Offset">The instruction's byte offset in the script.</param>
/// <param name="Mnemonic">The instruction's mnemonic.</param>
/// <param name="AfterPlayable">Whether a STATE0 ran before it on the walk.</param>
internal sealed record OblivionMobileStartSource(byte Label, int Offset, string Mnemonic, bool AfterPlayable);

/// <summary>A SPAWN's name operand.</summary>
/// <param name="Kind"><c>NoText</c>, <c>LangId</c> or <c>InlineText</c>.</param>
/// <param name="Value">0, the lang id, or the inline text's length.</param>
/// <param name="Text">The text: null for no text or an unresolved lang id.</param>
internal sealed record OblivionMobileStartName(OblivionMobileOperandKind Kind, int Value, string? Text);

/// <summary>What a label does when an event runs it (<see cref="OblivionMobileLevelStart.DescribeLabel" />).</summary>
/// <param name="Label">The label.</param>
/// <param name="Text">The summary.</param>
/// <param name="LoadsScript">The bare name of the script a LOADSCR on its walk loads, or null.</param>
/// <param name="FirstMessage">The text of the first MSG on its walk, or null.</param>
internal sealed record OblivionMobileLabelSummary(byte Label, string Text, string? LoadsScript, string? FirstMessage);

/// <summary>An actor the start walk leaves in a slot.</summary>
/// <param name="Slot">The slot, 0 the player.</param>
/// <param name="Spawn">The SPAWN that placed it.</param>
/// <param name="Moved">The TELEPORT or slot-0 DESPAWN that last moved it, or null.</param>
/// <param name="Name">The SPAWN's name operand.</param>
/// <param name="Template">The actor template.</param>
/// <param name="SpriteSet">The template's sprite set (key 1), or null.</param>
/// <param name="TemplateSource">Which script defines the template.</param>
/// <param name="X">The world x, engine units.</param>
/// <param name="Y">The world y, engine units.</param>
/// <param name="DeathLabel">What an ONDEATH of this walk set, or null.</param>
/// <param name="WalkTarget">The last walk target the walk set, or null.</param>
internal sealed record OblivionMobileStartActor(
    byte Slot,
    OblivionMobileStartSource Spawn,
    OblivionMobileStartSource? Moved,
    OblivionMobileStartName Name,
    byte Template,
    string? SpriteSet,
    OblivionMobileTemplateSource TemplateSource,
    int X,
    int Y,
    OblivionMobileLabelSummary? DeathLabel,
    OblivionMobileStartPoint? WalkTarget);

/// <summary>The cells one TRIGCELL or TRIGRECT left set when the walk ended.</summary>
/// <param name="Source">The instruction.</param>
/// <param name="FirstFrom">The first coordinate's start (column i).</param>
/// <param name="SecondFrom">The second coordinate's start (row j).</param>
/// <param name="FirstTo">The first coordinate's end, inclusive.</param>
/// <param name="SecondTo">The second coordinate's end, inclusive.</param>
/// <param name="Cells">The cells still set, ascending by (I, J).</param>
/// <param name="Complete">Whether every cell of the span is set and the span lies inside the rows.</param>
/// <param name="Enter">The enter label.</param>
/// <param name="Leave">The leave label.</param>
/// <param name="Action">The action key's label.</param>
internal sealed record OblivionMobileStartRegion(
    OblivionMobileStartSource Source,
    byte FirstFrom,
    byte SecondFrom,
    byte FirstTo,
    byte SecondTo,
    IReadOnlyList<(int I, int J)> Cells,
    bool Complete,
    OblivionMobileLabelSummary Enter,
    OblivionMobileLabelSummary Leave,
    OblivionMobileLabelSummary Action)
{
    /// <summary>The first script loaded by an enter, leave or runnable action label, or null.</summary>
    public string? ExitScript =>
        Enter.LoadsScript ?? Leave.LoadsScript ?? (Action.Label is > 0 and < 128 ? Action.LoadsScript : null);
}

/// <summary>A pickup the start walk places.</summary>
/// <param name="Source">The PLACELOOT.</param>
/// <param name="Occurrence">How many listed pickups came from the same instruction before this one.</param>
/// <param name="Item">The item, a row of the script's kind-6 table.</param>
/// <param name="I">The cell's column.</param>
/// <param name="J">The cell's row.</param>
/// <param name="Gives">What the row gives.</param>
internal sealed record OblivionMobileStartPickup(OblivionMobileStartSource Source, int Occurrence, byte Item, int I,
    int J, string Gives);

/// <summary>A world point an instruction sets.</summary>
/// <param name="Source">The instruction.</param>
/// <param name="X">The world x, engine units.</param>
/// <param name="Y">The world y, engine units.</param>
internal sealed record OblivionMobileStartPoint(OblivionMobileStartSource Source, int X, int Y);

/// <summary>
///     What one Oblivion mobile <c>.scr</c> script places on a level when it starts, read from its bytes without running
///     anything: the actors, the trigger regions with their labels, the pickups and the respawn point.
/// </summary>
/// <remarks>
///     <para>
///         <b>The walk.</b> The game's loader CALLs label 1; CALL transfers at once and RET resumes after it; a push past
///         depth 8 is skipped; only RET, CALL and LOADSCR move the read position (no opcode is a jump or a condition), so
///         label 1's walk through the labels it CALLs, depth first, is what the engine runs at start and in that order
///         (Read in the javap listings; corpus Measured). From a STATE0 on, a player event can run a whole label first:
///         every placement after it says so (<see cref="OblivionMobileStartSource.AfterPlayable" />). The walk ends at
///         label 1's RET or a LOADSCR, or stops: a CALL to a missing label, a chunk without RET, more than
///         <see cref="MaximumSteps" /> instructions, a cell write past the level.
///     </para>
///     <para>
///         <b>Placements.</b> LOADMAP sets the map in force and empties the triggers and pickups (actors stay); GENLEVEL
///         builds a random level, so nothing after it is placed on the <c>.jtm</c>. A cell operand pair (first, second)
///         indexes <c>first * H + second</c> (H = header byte 1, no range check in the engine), cell
///         (m / H, m mod H) in BMT's (column i, row j). SPAWN creates the actor in a slot (slot 0 re-places the
///         player), TELEPORT moves it, DESPAWN of slot 0 revives the player at the respawn point, ONDEATH names its death
///         label, PLACELOOT lists a pickup (at most <see cref="MaximumPickups" />), SETRESPAWN sets the respawn point;
///         MOVETO, MOVEX, MOVEY and WALKTO set a walk target, a fact of the actor and not its position. These are BMT's
///         rules for following a script, founded on the reading above; they are not the interpreter. All of it is
///         BIG-endian (Java <c>DataInputStream</c>), decoded by <see cref="OblivionMobileScript" />.
///     </para>
/// </remarks>
internal sealed class OblivionMobileLevelStart
{
    /// <summary>Frames the engine's call stack holds; a CALL with this many open is skipped.</summary>
    public const int MaximumDepth = 8;

    /// <summary>Instructions a walk executes before it stops.</summary>
    public const int MaximumSteps = 100_000;

    /// <summary>Actor slots, 0 to 24.</summary>
    public const int SlotCount = 25;

    /// <summary>Pickups the engine's list admits.</summary>
    public const int MaximumPickups = 24;

    /// <summary>The base table's id of the word "Gold".</summary>
    public const int GoldLangId = 38;

    private const byte Say = 3;
    private const byte State0 = 12;
    private const byte Spawn = 15;
    private const byte TrigCell = 16;
    private const byte MoveTo = 17;
    private const byte SetTile = 18;
    private const byte Despawn = 20;
    private const byte SetBlock = 22;
    private const byte CamCenter = 25;
    private const byte CamFollow = 26;
    private const byte TrigCellClear = 27;
    private const byte OnDeath = 32;
    private const byte Teleport = 36;
    private const byte Message = 39;
    private const byte MessageClear = 40;
    private const byte MoveX = 41;
    private const byte MoveY = 42;
    private const byte GenLevel = 47;
    private const byte PlaceLoot = 49;
    private const byte TrigRect = 50;
    private const byte TrigRectClear = 51;
    private const byte WalkTo = 52;
    private const byte SayAt = 53;
    private const byte Effect = 68;
    private const byte EffectLoop = 69;
    private const byte EffectClear = 70;
    private const byte SetRespawn = 71;

    private OblivionMobileLevelStart(string scriptName, string tileMap, OblivionMobileStartEnd end, string? endDetail,
        bool generated, bool onLevel, IReadOnlyList<OblivionMobileStartActor> actors,
        IReadOnlyList<OblivionMobileStartRegion> regions, IReadOnlyList<OblivionMobileStartPickup> pickups,
        OblivionMobileStartPoint? respawn, IReadOnlyList<KeyValuePair<string, int>> notDrawn)
    {
        ScriptName = scriptName;
        TileMap = tileMap;
        End = end;
        EndDetail = endDetail;
        Generated = generated;
        OnLevel = onLevel;
        Actors = actors;
        Regions = regions;
        Pickups = pickups;
        Respawn = respawn;
        NotDrawn = notDrawn;
    }

    /// <summary>The script's name.</summary>
    public string ScriptName { get; }

    /// <summary>The level's tile map, as given.</summary>
    public string TileMap { get; }

    /// <summary>How the walk ended.</summary>
    public OblivionMobileStartEnd End { get; }

    /// <summary>Null for a return; the loaded script's bare name; or why the walk stopped.</summary>
    public string? EndDetail { get; }

    /// <summary>Whether a GENLEVEL ran after the last LOADMAP.</summary>
    public bool Generated { get; }

    /// <summary>Whether the map in force at the end is the level's and no GENLEVEL ran after its LOADMAP.</summary>
    public bool OnLevel { get; }

    /// <summary>The actors, ascending by slot; empty when not <see cref="OnLevel" />.</summary>
    public IReadOnlyList<OblivionMobileStartActor> Actors { get; }

    /// <summary>The trigger regions, ascending by source offset; empty when not <see cref="OnLevel" />.</summary>
    public IReadOnlyList<OblivionMobileStartRegion> Regions { get; }

    /// <summary>The pickups in the order they were listed; empty when not <see cref="OnLevel" />.</summary>
    public IReadOnlyList<OblivionMobileStartPickup> Pickups { get; }

    /// <summary>The respawn point; null when none is set or not <see cref="OnLevel" />.</summary>
    public OblivionMobileStartPoint? Respawn { get; }

    /// <summary>What the walk ran and the map does not draw, by key, in the order each key was first met.</summary>
    public IReadOnlyList<KeyValuePair<string, int>> NotDrawn { get; }

    /// <summary>Whether the walk places anything on the level.</summary>
    public bool PlacesAnything => Actors.Count > 0 || Regions.Count > 0 || Pickups.Count > 0 || Respawn is not null;

    /// <summary>Follows a script's start and keeps what it places on one level (see the type remarks).</summary>
    /// <param name="script">The parsed script.</param>
    /// <param name="tileMap">The level's <c>.jtm</c> file name, compared with each LOADMAP's bare name ignoring case.</param>
    /// <param name="width">The level's width (header byte 0).</param>
    /// <param name="height">The level's height (header byte 1).</param>
    /// <param name="startup">The parsed <c>startup.scr</c>, or null.</param>
    /// <param name="lang">The text tables in force: a lang id to its text, or null.</param>
    /// <returns>The placements.</returns>
    public static OblivionMobileLevelStart Read(OblivionMobileScript script, string tileMap, int width, int height,
        OblivionMobileScript? startup, Func<int, string?> lang)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentNullException.ThrowIfNull(tileMap);
        ArgumentNullException.ThrowIfNull(lang);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        var walk = new StartWalk(script, OblivionMobileAtlasPairing.FileNameOf(tileMap), width, height, startup, lang);
        var first = script.FindChunk(1);
        var end = first is null
            ? new WalkEnd(OblivionMobileStartEnd.Stopped, "the script has no label 1", 0)
            : Walk(script, first, walk.Visit);
        return walk.Finish(tileMap, end);
    }

    /// <summary>
    ///     What a label does when an event runs it: its own walk (CALLs followed, depth 8, stop at LOADSCR), as up to three
    ///     parts and a count of the instructions it runs.
    /// </summary>
    /// <param name="script">The parsed script.</param>
    /// <param name="label">The label.</param>
    /// <param name="lang">The text tables in force.</param>
    /// <returns>The summary; 0, 254 and 255 are their number, a missing label says so.</returns>
    public static OblivionMobileLabelSummary DescribeLabel(OblivionMobileScript script, byte label,
        Func<int, string?> lang)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentNullException.ThrowIfNull(lang);
        var culture = CultureInfo.InvariantCulture;
        if (label is 0 or 254 or 255)
        {
            return new OblivionMobileLabelSummary(label, label.ToString(culture), null, null);
        }

        if (script.FindChunk(label) is not { } chunk)
        {
            return new OblivionMobileLabelSummary(label, string.Create(culture, $"label {label} is not in the script"),
                null, null);
        }

        var parts = new List<string>();
        var kinds = new HashSet<byte>();
        string? firstMessage = null;
        var messageSeen = false;
        var end = Walk(script, chunk, (_, instruction, skipped) =>
        {
            if (skipped)
            {
                return null;
            }

            if (Part(instruction, lang) is { } part && kinds.Add(instruction.Opcode))
            {
                parts.Add(part);
            }

            if (instruction.Opcode == Message && !messageSeen)
            {
                messageSeen = true;
                var text = TextOf(instruction.Operands[0], lang);
                firstMessage = text.Length > 0 ? text : null;
            }

            return null;
        });

        string? loads = null;
        if (end.End == OblivionMobileStartEnd.LoadScript)
        {
            loads = end.Detail;
            parts.Insert(0, "loads " + loads);
        }

        var kept = parts.Take(3).ToList();
        var tail = end.Executed == 1
            ? "1 instruction"
            : string.Create(culture, $"{end.Executed} instructions");
        if (end.End == OblivionMobileStartEnd.Stopped)
        {
            tail += "; then " + end.Detail;
        }

        kept.Add(tail);
        return new OblivionMobileLabelSummary(label, string.Join("; ", kept), loads, firstMessage);
    }

    /// <summary>The part of a label summary one instruction gives, or null for a kind that gives none.</summary>
    private static string? Part(OblivionMobileScriptInstruction instruction, Func<int, string?> lang)
    {
        var culture = CultureInfo.InvariantCulture;
        var o = instruction.Operands;
        return instruction.Opcode switch
        {
            Message => "shows \"" + TextOf(o[0], lang) + "\"",
            Say => "says \"" + TextOf(o[0], lang) + "\"",
            SayAt => string.Create(culture, $"slot {o[0].Value} says \"{TextOf(o[2], lang)}\""),
            WalkTo => string.Create(culture, $"walks slot {o[0].Value} to ({o[2].Value}, {o[3].Value})"),
            MoveTo => string.Create(culture, $"moves slot {o[0].Value} to ({o[1].Value}, {o[2].Value})"),
            Teleport => string.Create(culture, $"teleports slot {o[0].Value} to ({o[1].Value}, {o[2].Value})"),
            MessageClear => "clears the message",
            GenLevel => "builds a random level",
            _ => null
        };
    }

    /// <summary>A text operand's text: the lang id's text (<c>lang N</c> when unresolved), the inline text, or empty.</summary>
    private static string TextOf(OblivionMobileScriptOperand operand, Func<int, string?> lang)
    {
        return operand.Kind switch
        {
            OblivionMobileOperandKind.LangId => lang(operand.Value) ??
                                                string.Create(CultureInfo.InvariantCulture, $"lang {operand.Value}"),
            OblivionMobileOperandKind.InlineText => operand.Text ?? string.Empty,
            _ => string.Empty
        };
    }

    /// <summary>
    ///     Walks a script from one chunk under the engine's flow (rules W2 to W6): every instruction but RET, CALL and
    ///     LOADSCR goes to <paramref name="visit" />, which returns a reason to stop or null; a CALL skipped at depth 8
    ///     goes to it with <c>skipped</c> true.
    /// </summary>
    private static WalkEnd Walk(OblivionMobileScript script, OblivionMobileScriptChunk start,
        Func<byte, OblivionMobileScriptInstruction, bool, string?> visit)
    {
        var culture = CultureInfo.InvariantCulture;
        var frames = new Stack<(OblivionMobileScriptChunk Chunk, int Next)>();
        frames.Push((start, 0));
        var steps = 0;
        var executed = 0;
        while (true)
        {
            var (chunk, next) = frames.Pop();
            if (next >= chunk.Instructions.Count)
            {
                return new WalkEnd(OblivionMobileStartEnd.Stopped,
                    string.Create(culture, $"label {chunk.Label} ends without RET"), executed);
            }

            var instruction = chunk.Instructions[next];
            steps++;
            if (steps > MaximumSteps)
            {
                return new WalkEnd(OblivionMobileStartEnd.Stopped, "more than 100,000 instructions", executed);
            }

            if (instruction.Opcode == OblivionMobileScriptOpcodes.Return)
            {
                if (frames.Count == 0)
                {
                    return new WalkEnd(OblivionMobileStartEnd.Return, null, executed);
                }

                continue;
            }

            executed++;
            if (instruction.Opcode == OblivionMobileScriptOpcodes.LoadScript)
            {
                return new WalkEnd(OblivionMobileStartEnd.LoadScript,
                    OblivionMobileAtlasPairing.FileNameOf(instruction.Operands[0].Text ?? string.Empty), executed);
            }

            frames.Push((chunk, next + 1));
            if (instruction.Opcode != OblivionMobileScriptOpcodes.Call)
            {
                if (visit(chunk.Label, instruction, false) is { } stop)
                {
                    return new WalkEnd(OblivionMobileStartEnd.Stopped, stop, executed);
                }

                continue;
            }

            var target = (byte)instruction.Operands[0].Value;
            if (script.FindChunk(target) is not { } called)
            {
                return new WalkEnd(OblivionMobileStartEnd.Stopped,
                    string.Create(culture, $"CALL to label {target}, which the script lacks"), executed);
            }

            if (frames.Count >= MaximumDepth)
            {
                _ = visit(chunk.Label, instruction, true);
                continue;
            }

            frames.Push((called, 0));
        }
    }

    /// <summary>How a walk ended and how many instructions it executed (RET not counted).</summary>
    private readonly record struct WalkEnd(OblivionMobileStartEnd End, string? Detail, int Executed);

    /// <summary>The operands and labels of one TRIGCELL or TRIGRECT.</summary>
    private sealed record RegionWrite(
        OblivionMobileStartSource Source,
        byte FirstFrom,
        byte SecondFrom,
        byte FirstTo,
        byte SecondTo,
        byte Enter,
        byte Leave,
        byte Action);

    /// <summary>The state of one start walk (rules P1 to P11).</summary>
    private sealed class StartWalk
    {
        private readonly OblivionMobileStartActor?[] _actors = new OblivionMobileStartActor?[SlotCount];
        private readonly Dictionary<int, int> _cells = new();
        private readonly int _height;
        private readonly Func<int, string?> _lang;
        private readonly Dictionary<string, int> _notDrawn = new(StringComparer.Ordinal);
        private readonly List<string> _notDrawnOrder = [];
        private readonly List<OblivionMobileStartPickup> _pickups = [];
        private readonly OblivionMobileScript _script;
        private readonly OblivionMobileScript? _startup;
        private readonly string _tileMap;
        private readonly int _width;
        private readonly Dictionary<int, RegionWrite> _writes = new();
        private bool _afterPlayable;
        private bool _generated;
        private string? _map;
        private OblivionMobileStartPoint? _respawn;

        public StartWalk(OblivionMobileScript script, string tileMap, int width, int height,
            OblivionMobileScript? startup, Func<int, string?> lang)
        {
            _script = script;
            _tileMap = tileMap;
            _width = width;
            _height = height;
            _startup = startup;
            _lang = lang;
        }

        /// <summary>Whether a map is in force: a LOADMAP's or a generated one.</summary>
        private bool MapInForce => _map is not null || _generated;

        /// <summary>Whether the map in force is the level's own.</summary>
        private bool IsOnLevel => !_generated && string.Equals(_map, _tileMap, StringComparison.OrdinalIgnoreCase);

        public string? Visit(byte label, OblivionMobileScriptInstruction instruction, bool skipped)
        {
            var source = new OblivionMobileStartSource(label, instruction.Offset, instruction.Mnemonic, _afterPlayable);
            if (skipped)
            {
                Count("CALL past depth 8");
                return null;
            }

            var o = instruction.Operands;
            switch (instruction.Opcode)
            {
                case OblivionMobileScriptOpcodes.LoadMap:
                    _map = OblivionMobileAtlasPairing.FileNameOf(o[0].Text ?? string.Empty);
                    _generated = false;
                    ClearLevel();
                    break;
                case GenLevel:
                    _generated = true;
                    ClearLevel();
                    break;
                case TrigCell:
                    return Cells(source, o[0].Value, o[1].Value, o[0].Value, o[1].Value, (o[2].Value, o[3].Value,
                        o[4].Value));
                case TrigRect:
                    return Cells(source, o[0].Value, o[1].Value, o[2].Value, o[3].Value, (o[4].Value, o[5].Value,
                        o[6].Value));
                case TrigCellClear:
                    return Cells(source, o[0].Value, o[1].Value, o[0].Value, o[1].Value, null);
                case TrigRectClear:
                    return Cells(source, o[0].Value, o[1].Value, o[2].Value, o[3].Value, null);
                case Spawn:
                    SpawnActor(source, o);
                    break;
                case Teleport:
                    Move(source, o[0].Value, o[1].Value, o[2].Value);
                    break;
                case Despawn:
                    DespawnActor(source, o[0].Value);
                    break;
                case OnDeath:
                    SetDeathLabel(o[0].Value, (byte)o[2].Value);
                    break;
                case PlaceLoot:
                    PlacePickup(source, (byte)o[0].Value, o[1].Value, o[2].Value);
                    break;
                case SetRespawn:
                    _respawn = new OblivionMobileStartPoint(source, o[0].Value, o[1].Value);
                    break;
                case State0:
                    _afterPlayable = true;
                    break;
                case MoveTo:
                    Count(instruction.Mnemonic);
                    Target(source, o[0].Value, o[1].Value, o[2].Value);
                    break;
                case MoveX:
                    Count(instruction.Mnemonic);
                    Target(source, o[0].Value, o[1].Value, null);
                    break;
                case MoveY:
                    Count(instruction.Mnemonic);
                    Target(source, o[0].Value, null, o[1].Value);
                    break;
                case WalkTo:
                    Count(instruction.Mnemonic);
                    Target(source, o[0].Value, o[2].Value, o[3].Value);
                    break;
                case SetTile:
                case SetBlock:
                case CamCenter:
                case CamFollow:
                case Effect:
                case EffectLoop:
                case EffectClear:
                    Count(instruction.Mnemonic);
                    break;
            }

            return null;
        }

        public OblivionMobileLevelStart Finish(string tileMap, WalkEnd end)
        {
            var onLevel = IsOnLevel;
            var notDrawn = _notDrawnOrder.Select(key => new KeyValuePair<string, int>(key, _notDrawn[key])).ToArray();
            if (!onLevel)
            {
                return new OblivionMobileLevelStart(_script.Name, tileMap, end.End, end.Detail, _generated, false, [],
                    [], [], null, notDrawn);
            }

            var regions = new List<OblivionMobileStartRegion>();
            foreach (var group in _cells.GroupBy(static cell => cell.Value).OrderBy(static group => group.Key))
            {
                var write = _writes[group.Key];
                var cells = group.Select(cell => (I: cell.Key / _height, J: cell.Key % _height))
                    .OrderBy(static cell => cell.I).ThenBy(static cell => cell.J).ToArray();
                var span = (write.FirstTo - write.FirstFrom + 1) * (write.SecondTo - write.SecondFrom + 1);
                regions.Add(new OblivionMobileStartRegion(write.Source, write.FirstFrom, write.SecondFrom, write.FirstTo,
                    write.SecondTo, cells, write.SecondTo < _height && cells.Length == span,
                    DescribeLabel(_script, write.Enter, _lang), DescribeLabel(_script, write.Leave, _lang),
                    DescribeLabel(_script, write.Action, _lang)));
            }

            var actors = _actors.OfType<OblivionMobileStartActor>().ToArray();
            return new OblivionMobileLevelStart(_script.Name, tileMap, end.End, end.Detail, _generated, true, actors,
                regions, _pickups.ToArray(), _respawn, notDrawn);
        }

        private static bool IsLabel(int value)
        {
            return value is >= 1 and <= 254;
        }

        private void ClearLevel()
        {
            _cells.Clear();
            _writes.Clear();
            _pickups.Clear();
        }

        private void Count(string key)
        {
            if (_notDrawn.TryGetValue(key, out var count))
            {
                _notDrawn[key] = count + 1;
                return;
            }

            _notDrawn[key] = 1;
            _notDrawnOrder.Add(key);
        }

        /// <summary>Rule P3: sets (labels given) or clears (null) the cells of a span on the level in force.</summary>
        private string? Cells(OblivionMobileStartSource source, int firstFrom, int secondFrom, int firstTo, int secondTo,
            (int Enter, int Leave, int Action)? labels)
        {
            if (!MapInForce)
            {
                Count(source.Mnemonic + " before LOADMAP");
                return null;
            }

            if (!IsOnLevel)
            {
                return null;
            }

            // The write is recorded before any cell, so that a stop part way through still finds the region of the
            // cells it wrote.
            if (labels is { } written)
            {
                _writes[source.Offset] = new RegionWrite(source, (byte)firstFrom, (byte)secondFrom, (byte)firstTo,
                    (byte)secondTo, (byte)written.Enter, (byte)written.Leave, (byte)written.Action);
            }

            var total = _width * _height;
            var size = total == 1 ? "1 cell" : string.Create(CultureInfo.InvariantCulture, $"{total} cells");
            for (var first = firstFrom; first <= firstTo; first++)
            {
                for (var second = secondFrom; second <= secondTo; second++)
                {
                    var index = first * _height + second;
                    if (index >= total)
                    {
                        return string.Create(CultureInfo.InvariantCulture,
                            $"{source.Mnemonic} at byte {source.Offset} writes cell ({first}, {second}), " +
                            $"past the level's {size}");
                    }

                    if (labels is { } set && (IsLabel(set.Enter) || IsLabel(set.Leave) || IsLabel(set.Action)))
                    {
                        _cells[index] = source.Offset;
                    }
                    else
                    {
                        _cells.Remove(index);
                    }
                }
            }

            return null;
        }

        /// <summary>Rule P4.</summary>
        private void SpawnActor(OblivionMobileStartSource source, IReadOnlyList<OblivionMobileScriptOperand> o)
        {
            var slot = o[1].Value;
            if (slot >= SlotCount)
            {
                Count("SPAWN (slot past 24)");
                return;
            }

            var template = (byte)o[2].Value;
            var (spriteSet, definedBy) = Template(template);
            var death = slot == 0 ? _actors[0]?.DeathLabel : null;
            _actors[slot] = new OblivionMobileStartActor((byte)slot, source, null, Name(o[0]), template, spriteSet,
                definedBy, o[3].Value, o[4].Value, death, null);
        }

        /// <summary>Rule P5.</summary>
        private void Move(OblivionMobileStartSource source, int slot, int x, int y)
        {
            if (slot < SlotCount && _actors[slot] is { } actor)
            {
                _actors[slot] = actor with { X = x, Y = y, Moved = source };
                return;
            }

            Count("TELEPORT (empty slot)");
        }

        /// <summary>Rule P6.</summary>
        private void DespawnActor(OblivionMobileStartSource source, int slot)
        {
            if (slot != 0)
            {
                if (slot < SlotCount)
                {
                    _actors[slot] = null;
                }

                return;
            }

            if (_actors[0] is { } player && _respawn is { } point)
            {
                _actors[0] = player with { X = point.X, Y = point.Y, Moved = source, WalkTarget = null };
                return;
            }

            Count("DESPAWN 0");
        }

        /// <summary>Rule P7.</summary>
        private void SetDeathLabel(int slot, byte label)
        {
            if (slot < SlotCount && _actors[slot] is { } actor)
            {
                _actors[slot] = actor with { DeathLabel = DescribeLabel(_script, label, _lang) };
                return;
            }

            Count("ONDEATH (empty slot)");
        }

        /// <summary>Rule P11: a walk target of an occupied slot; a missing axis keeps the actor's placed one.</summary>
        private void Target(OblivionMobileStartSource source, int slot, int? x, int? y)
        {
            if (slot < SlotCount && _actors[slot] is { } actor)
            {
                _actors[slot] = actor with
                {
                    WalkTarget = new OblivionMobileStartPoint(source, x ?? actor.X, y ?? actor.Y)
                };
            }
        }

        /// <summary>Rule P8.</summary>
        private void PlacePickup(OblivionMobileStartSource source, byte item, int first, int second)
        {
            if (!MapInForce)
            {
                Count("PLACELOOT before LOADMAP");
                return;
            }

            if (!IsOnLevel)
            {
                return;
            }

            var index = first * _height + second;
            if (index >= _width * _height || _pickups.Count >= MaximumPickups)
            {
                Count("PLACELOOT (refused)");
                return;
            }

            var occurrence = _pickups.Count(pickup => pickup.Source.Offset == source.Offset);
            _pickups.Add(new OblivionMobileStartPickup(source, occurrence, item, index / _height, index % _height,
                Gives(item)));
        }

        /// <summary>What a kind-6 row gives (rule P8).</summary>
        private string Gives(byte item)
        {
            var culture = CultureInfo.InvariantCulture;
            var row = _script.Blocks.LastOrDefault(block =>
                block.Kind == OblivionMobileBlockKind.TileAttribute && block.Slot == item);
            if (row is null)
            {
                return string.Create(culture, $"item {item}: this script defines no row {item}");
            }

            if (Field(row, 2) is > 0 and var gold)
            {
                var word = _lang(GoldLangId) ?? "Gold";
                return string.Create(culture, $"{gold} {word}");
            }

            if (Field(row, 4) is > 0 and var armor)
            {
                return ItemText(OblivionMobileBlockKind.Armor, armor) ?? string.Create(culture, $"armor row {armor}");
            }

            if (Field(row, 3) is > 0 and var weapon)
            {
                return ItemText(OblivionMobileBlockKind.Weapon, weapon) ?? string.Create(culture, $"weapon row {weapon}");
            }

            if (Field(row, 5) is > 0 and var potion)
            {
                return ItemText(OblivionMobileBlockKind.Potion, potion) ?? string.Create(culture, $"potion row {potion}");
            }

            return string.Create(culture, $"item {item}: its row gives nothing");
        }

        /// <summary>The key-1 text of a row of <c>startup.scr</c>'s table of one kind, or null.</summary>
        private string? ItemText(OblivionMobileBlockKind kind, int row)
        {
            var block = _startup?.Blocks.LastOrDefault(candidate => candidate.Kind == kind && candidate.Slot == row);
            var field = block?.Fields.LastOrDefault(static candidate => candidate.Key == 1);
            if (field is null)
            {
                return null;
            }

            if (field.ValueKind == OblivionMobileValueKind.LangId)
            {
                return field.LangId is { } id ? _lang(id) : null;
            }

            return field.ValueKind == OblivionMobileValueKind.InlineText ? field.Text : null;
        }

        /// <summary>The template's sprite set: this script's last template row of that slot, else startup.scr's.</summary>
        private (string? SpriteSet, OblivionMobileTemplateSource From) Template(byte template)
        {
            if (SpriteSetOf(_script, template) is { } own)
            {
                return (own, OblivionMobileTemplateSource.ThisScript);
            }

            return SpriteSetOf(_startup, template) is { } shared
                ? (shared, OblivionMobileTemplateSource.Startup)
                : (null, OblivionMobileTemplateSource.Undefined);
        }

        private OblivionMobileStartName Name(OblivionMobileScriptOperand operand)
        {
            return operand.Kind switch
            {
                OblivionMobileOperandKind.LangId => new OblivionMobileStartName(operand.Kind, operand.Value,
                    _lang(operand.Value)),
                OblivionMobileOperandKind.InlineText => new OblivionMobileStartName(operand.Kind, operand.Value,
                    operand.Text),
                _ => new OblivionMobileStartName(OblivionMobileOperandKind.NoText, 0, null)
            };
        }

        private static string? SpriteSetOf(OblivionMobileScript? script, byte template)
        {
            var block = script?.Blocks.LastOrDefault(candidate =>
                candidate.Kind == OblivionMobileBlockKind.ActorTemplate && candidate.Slot == template);
            return block?.Fields.LastOrDefault(static field => field.Key == 1)?.Text;
        }

        /// <summary>A row's value of a key: its last field with that key, 0 when absent.</summary>
        private static int Field(OblivionMobileScriptBlock row, byte key)
        {
            return row.Fields.LastOrDefault(field => field.Key == key)?.Value ?? 0;
        }
    }
}

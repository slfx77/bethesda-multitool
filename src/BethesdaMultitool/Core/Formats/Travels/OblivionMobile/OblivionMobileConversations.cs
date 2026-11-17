using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionMobile;

/// <summary>
///     The conversations of an Oblivion mobile <c>.scr</c> script, read from its bytes without running anything
///     (docs/formats/reference/travels-mobile.md, "Oblivion mobile: conversations"): every start of the script (label 1,
///     and every label an executed TRIGCELL, TRIGRECT, ONDEATH, GENLEVEL or BINDKEY names), its walk in play order with
///     the speaker of each dialog line, how the start runs and whether it repeats, and the speaker note of every SAY and
///     SAYAT line of the listing. This class is the facade: the walk is <see cref="OblivionMobileConversationWalk" />,
///     the arming lines <see cref="OblivionMobileConversationArmings" />, the speaker words
///     <see cref="OblivionMobileSpeakerText" /> and the rules over a whole script
///     <see cref="OblivionMobileConversationReader" />.
///     <para>
///         The walk is the engine's flow (CALL transfers at once, RET returns after the CALL, a CALL with 8 labels open
///         is skipped, LOADSCR ends the walk): no opcode is a jump or a condition. It is an iterative walk over an
///         explicit frame stack, in the form of <see cref="OblivionMobileLevelStart" />'s, with its stop rule and its
///         instruction count (<see cref="WalkSummary" />); it also stops at a CALL to a missing label (a defect), after
///         <see cref="MaximumLines" /> text entries and past <see cref="MaximumWalkRecords" /> records. An event start
///         is walked from the slot table at the end of the level start's walk; what other starts change is named, not
///         applied.
///     </para>
///     <para>
///         Bounds: <see cref="MaximumSteps" /> instructions, <see cref="MaximumLines" /> text entries and
///         <see cref="MaximumWalkRecords" /> armings, slot changes, SPAWNs and defects per walk; one walk per label (at
///         most 255); each list a text prints is cut at its named constant with the number left out. Every defect is a
///         string, never an exception.
///     </para>
/// </summary>
internal static class OblivionMobileConversations
{
    /// <summary>Frames the engine's call stack holds; a CALL with this many open is skipped.</summary>
    public const int MaximumDepth = OblivionMobileLevelStart.MaximumDepth;

    /// <summary>Instructions one walk executes before it stops.</summary>
    public const int MaximumSteps = OblivionMobileLevelStart.MaximumSteps;

    /// <summary>Actor slots, 0 to 24.</summary>
    public const int SlotCount = OblivionMobileLevelStart.SlotCount;

    /// <summary>Text entries of one walk; the next one stops it.</summary>
    public const int MaximumLines = 1_000;

    /// <summary>Trigger writes one walk records; past it the repeat test of its start is not computed.</summary>
    public const int MaximumCellWrites = 10_000;

    /// <summary>
    ///     Armings, slot changes, SPAWNs and defects one walk records; the walk stops at the first instruction it meets
    ///     with more than this many recorded (one instruction records at most 26).
    /// </summary>
    public const int MaximumWalkRecords = 4_096;

    /// <summary>Cells of one arming span the repeat test examines.</summary>
    public const int MaximumSpanCells = 4_096;

    /// <summary>Cell tests (span cells times recorded writes) one script may spend on repeat and undo tests.</summary>
    public const int MaximumRepeatCellTests = 1_000_000;

    /// <summary>
    ///     Passes of the fixed point of the starts that can run more than once; each pass that changes anything adds a
    ///     start, so 255 starts settle within it, and a pass past it is a script defect.
    /// </summary>
    public const int MaximumRepeatPasses = 255;

    /// <summary>Cells, or clearing instructions, named in one repeat phrase.</summary>
    public const int MaximumListedCells = 16;

    /// <summary>Arming lines printed in the Starts field.</summary>
    public const int MaximumArmingsListed = 32;

    /// <summary>Starts named in one list of changing, placing or arming starts.</summary>
    public const int MaximumChangers = 8;

    /// <summary>Defects kept per conversation.</summary>
    public const int MaximumDefects = 100;

    /// <summary>Defects kept per script.</summary>
    public const int MaximumScriptDefects = 100;

    /// <summary>Instructions named in one label's unreached string.</summary>
    public const int MaximumUnreachedLines = 64;

    /// <summary>Entries of one listing note.</summary>
    public const int MaximumSpeakerEntries = 4;

    /// <summary>The script a new game loads; its level start names the player.</summary>
    public const string NewGameScript = "l01_1.scr";

    /// <summary>The slot name 2007-9-10 replaces.</summary>
    public const string AkatoshName = "Akatosh";

    /// <summary>The text of the ending page.</summary>
    public const int EndingLangId = 547;

    /// <summary>The text of the credits page.</summary>
    public const int CreditsLangId = 548;

    private const string AuditEnglish =
        "Read (docs/formats/reference/travels-mobile.md, Oblivion mobile: conversations): no jump or condition exists, "
        + "so these lines come in this order whenever the start runs; SAY and SAYAT wait for FIRE, MSG does not; the "
        + "speaker rules of SAY and SAYAT. Inferred: that one start's lines are one exchange; a speaker taken from level "
        + "start or from another start (play decides which runs first); the join \": \" between a name and its text.";

    private const string AuditChina =
        " In 2007-9-20 and 2007-9-10 the dialog layout and its colon rule were read; the box draw, its close key, "
        + "CAMFOLLOW, CAMCENTER and the text page were not, and are taken as 2006-7-14's "
        + "(docs/formats/reference/travels-mobile.md, Oblivion mobile: conversations).";

    private const string AuditUnknown = " The build is not recognized: the 2006-7-14 rules are used.";

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>The code points of <see cref="AkatoshReplacement" />: U+963F U+5361 U+6258 U+4EC0 U+795E.</summary>
    private static readonly char[] AkatoshReplacementChars =
        [(char)0x963F, (char)0x5361, (char)0x6258, (char)0x4EC0, (char)0x795E];

    private static readonly string[] ChinaMessages =
        ["Jump", "Pull Lever", "Talk", "To Goblin Nest", "To Prison Sewers", "To Surface", "Key Acquired", "To Temple"];

    private static readonly string[] China0910Messages = ["BUY", "SELL"];

    /// <summary>
    ///     The fixed five-character name 2007-9-10 draws in place of <see cref="AkatoshName" />, slot names only. Built from
    ///     its code points so that the source stays ASCII.
    /// </summary>
    public static string AkatoshReplacement { get; } = new(AkatoshReplacementChars);

    /// <summary>The eight MSG texts both China builds replace at draw time by a fixed Chinese text (not decoded).</summary>
    public static IReadOnlyList<string> ChinaReplacedMessages => ChinaMessages;

    /// <summary>The two more MSG texts 2007-9-10 alone replaces.</summary>
    public static IReadOnlyList<string> China20070910OnlyReplacedMessages => China0910Messages;

    /// <summary>The script's conversations, its listing notes, its unreached dialog lines and its defects.</summary>
    /// <param name="script">The parsed script.</param>
    /// <param name="context">What the listing resolves through (the text in force, the build, the player's name).</param>
    /// <returns>What the script holds; <see cref="OblivionMobileScriptConversations.Empty" /> above the listing's size bound.</returns>
    public static OblivionMobileScriptConversations Read(OblivionMobileScript script,
        OblivionMobileListingContext context)
    {
        ArgumentNullException.ThrowIfNull(script);
        ArgumentNullException.ThrowIfNull(context);
        if (script.Size > OblivionMobileScriptListing.MaximumScriptBytes)
        {
            return OblivionMobileScriptConversations.Empty;
        }

        return new OblivionMobileConversationReader(script, context).Run();
    }

    /// <summary>
    ///     The player's name by the new-game rule: the name of the FIRST SPAWN of slot 0 that label 1's walk of the
    ///     new-game script executes (walk order, not file order).
    /// </summary>
    /// <param name="newGame">The parsed new-game script.</param>
    /// <param name="text">A lang id to the text in force for it.</param>
    /// <returns>The name; null for a zero word, an id with no text, no such SPAWN or no label 1.</returns>
    public static string? NewGamePlayerName(OblivionMobileScript newGame, Func<int, string?> text)
    {
        ArgumentNullException.ThrowIfNull(newGame);
        ArgumentNullException.ThrowIfNull(text);
        if (newGame.FindChunk(1) is not { } first)
        {
            return null;
        }

        var walk = OblivionMobileConversationWalk.Run(newGame, first, OblivionMobileConversationWalk.EmptyTable(), true,
            text, OblivionMobileInterpreter.English20060714, null);
        foreach (var spawn in walk.Spawns)
        {
            if (spawn.Slot != 0)
            {
                continue;
            }

            return spawn.Name.Kind switch
            {
                OblivionMobileOperandKind.LangId => text(spawn.Name.Value),
                OblivionMobileOperandKind.InlineText => spawn.Name.Text,
                _ => null
            };
        }

        return null;
    }

    /// <summary>
    ///     One label's walk with an empty slot table, in <see cref="OblivionMobileLevelStart.DescribeLabel" />'s terms:
    ///     the instructions executed (RET not counted, a CALL counted, a skipped one too), how it ends, and the detail (the
    ///     loaded bare name, or why it stopped). For the parity of the two walkers; its two own stops, the text entries
    ///     and the records, are not the level start walker's.
    /// </summary>
    /// <param name="script">The parsed script.</param>
    /// <param name="label">The label.</param>
    /// <returns>The count, the end and the detail.</returns>
    public static (int Executed, OblivionMobileStartEnd End, string? Detail) WalkSummary(OblivionMobileScript script,
        byte label)
    {
        ArgumentNullException.ThrowIfNull(script);
        if (script.FindChunk(label) is not { } chunk)
        {
            return (0, OblivionMobileStartEnd.Stopped, string.Create(Invariant, $"label {label} is not in the script"));
        }

        var walk = OblivionMobileConversationWalk.Run(script, chunk, OblivionMobileConversationWalk.EmptyTable(), false,
            static _ => null, OblivionMobileInterpreter.English20060714, null);
        return (walk.Executed, walk.End, walk.Detail);
    }

    /// <summary>The Starts field: one line per arming line, at most <see cref="MaximumArmingsListed" />, then a count.</summary>
    /// <param name="conversation">The conversation.</param>
    /// <returns>The lines joined by "\n".</returns>
    public static string StartsText(OblivionMobileConversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        var lines = conversation.Starts.Take(MaximumArmingsListed).Select(static start => start.Text).ToList();
        if (conversation.Starts.Count > MaximumArmingsListed)
        {
            lines.Add(string.Create(Invariant,
                $"and {conversation.Starts.Count - MaximumArmingsListed} more armings"));
        }

        return string.Join("\n", lines);
    }

    /// <summary>The Repeatable field.</summary>
    /// <param name="conversation">The conversation.</param>
    /// <returns>Its words.</returns>
    public static string RepeatableText(OblivionMobileConversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        return conversation.Repeatable;
    }

    /// <summary>
    ///     The Speakers field: the distinct names shown on its dialog lines in first-line order, without "(no name)" and
    ///     "(not known)", joined by "; "; "(none)" when none.
    /// </summary>
    /// <param name="conversation">The conversation.</param>
    /// <returns>The names.</returns>
    public static string SpeakersText(OblivionMobileConversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        var names = new List<string>();
        foreach (var line in conversation.Lines)
        {
            if (line.Speaker is not { } speaker)
            {
                continue;
            }

            var shown = OblivionMobileSpeakerText.Shown(speaker);
            if (shown is "(no name)" or "(not known)" || names.Contains(shown, StringComparer.Ordinal))
            {
                continue;
            }

            names.Add(shown);
        }

        return names.Count == 0 ? "(none)" : string.Join("; ", names);
    }

    /// <summary>The Lines field: one line per entry, joined by "\n"; dialog, prompts and pages numbered in one sequence.</summary>
    /// <param name="conversation">The conversation.</param>
    /// <returns>The lines.</returns>
    public static string LinesText(OblivionMobileConversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        var reachedAgain = conversation.Lines.Where(static line => line.Channel != OblivionMobileTextChannel.Marker)
            .GroupBy(static line => line.Offset).Where(static group => group.Count() > 1)
            .Select(static group => group.Key).ToHashSet();
        var lines = new List<string>(conversation.Lines.Count);
        var number = 0;
        foreach (var line in conversation.Lines)
        {
            if (line.Channel == OblivionMobileTextChannel.Marker)
            {
                lines.Add(string.Create(Invariant,
                    $"   (STATE0 at {line.Offset}, label {line.Label}: from here on another start of this script can run whole between two lines)"));
                continue;
            }

            number++;
            var site = string.Create(Invariant, $"{line.Mnemonic} at {line.Offset}, label {line.Label}");
            if (line.LangId is { } id)
            {
                site += string.Create(Invariant, $", lang {id}");
            }

            if (reachedAgain.Contains(line.Offset))
            {
                site += string.Create(Invariant, $", reach {line.Reach}");
            }

            var text = line.Text is null
                ? OblivionMobileScriptListing.NoTextInForce
                : OblivionMobileScriptListing.QuoteResolved(line.Text);
            var head = number.ToString(Invariant) + ". ";
            switch (line.Channel)
            {
                case OblivionMobileTextChannel.Dialog when line.Speaker is { } speaker:
                    var note = OblivionMobileSpeakerText.RecordNote(speaker);
                    if (line.NotDrawn is { } notDrawn)
                    {
                        note += "; " + notDrawn;
                    }

                    lines.Add(head + OblivionMobileSpeakerText.Shown(speaker) + ": " + text + "  [" + site + "; " + note
                              + "]");
                    break;
                case OblivionMobileTextChannel.Prompt:
                    var detail = line.Detail ?? string.Empty;
                    if (line.ChinaNote is { } china)
                    {
                        detail += "; " + china;
                    }

                    lines.Add(head + "(prompt) " + text + "  [" + site + "; " + detail + "]");
                    break;
                default:
                    lines.Add(head + "(page) " + text + "  [" + site + "; " + line.Detail + "]");
                    break;
            }
        }

        return string.Join("\n", lines);
    }

    /// <summary>The Labels field: the labels the walk enters, in first-entry order, joined by ", ".</summary>
    /// <param name="conversation">The conversation.</param>
    /// <returns>The labels.</returns>
    public static string LabelsText(OblivionMobileConversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        return string.Join(", ", conversation.Labels.Select(static label => label.ToString(Invariant)));
    }

    /// <summary>
    ///     The first dialog line as the game shows it: "Name: text" for a named, placed or player speaker (<c>(the
    ///     player)</c> when no name is known), else the text alone; "(no text in force)" for an id with no text.
    /// </summary>
    /// <param name="conversation">The conversation.</param>
    /// <returns>The line, unescaped; null when it has no dialog line.</returns>
    public static string? ShownFirstLine(OblivionMobileConversation conversation)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        var line = conversation.Lines.FirstOrDefault(static candidate =>
            candidate.Channel == OblivionMobileTextChannel.Dialog);
        if (line?.Speaker is not { } speaker)
        {
            return null;
        }

        var text = line.Text ?? "(no text in force)";
        return speaker.Kind switch
        {
            OblivionMobileSpeakerKind.Named => speaker.Name + ": " + text,
            OblivionMobileSpeakerKind.PlacedElsewhere => string.Join(" or ",
                speaker.PlacedBy.Select(static placement => placement.Name ?? "an unnamed actor")
                    .Distinct(StringComparer.Ordinal).Take(MaximumChangers)) + ": " + text,
            OblivionMobileSpeakerKind.Player => (speaker.Name ?? "(the player)") + ": " + text,
            _ => text
        };
    }

    /// <summary>The AuditConfidence field for a build.</summary>
    /// <param name="interpreter">The build.</param>
    /// <returns>Its words.</returns>
    public static string AuditConfidence(OblivionMobileInterpreter interpreter)
    {
        return interpreter switch
        {
            OblivionMobileInterpreter.English20060714 => AuditEnglish,
            OblivionMobileInterpreter.Unknown => AuditEnglish + AuditUnknown,
            _ => AuditEnglish + AuditChina
        };
    }
}

using System.Globalization;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Esm.Script;

/// <summary>What one recognized line of a quest stage's script does, by its command and arguments.</summary>
internal enum StageCommandKind
{
    /// <summary>SetObjectiveDisplayed quest n 1.</summary>
    ShowsObjective,

    /// <summary>SetObjectiveDisplayed quest n 0.</summary>
    HidesObjective,

    /// <summary>SetObjectiveCompleted quest n 1.</summary>
    CompletesObjective,

    /// <summary>SetObjectiveCompleted quest n 0.</summary>
    ReopensObjective,

    /// <summary>CompleteAllObjectives quest.</summary>
    CompletesAllObjectives,

    /// <summary>SetStage quest n.</summary>
    SetsStage,

    /// <summary>CompleteQuest quest.</summary>
    CompletesQuest
}

/// <summary>
///     One recognized line: what it does, the quest it names as written, its objective or stage number (null for the
///     commands that take none), and whether it sits inside an if block of the script (so it runs only when that
///     block's condition holds).
/// </summary>
internal sealed record StageCommand(StageCommandKind Kind, string Quest, int? Number, bool InsideIf);

/// <summary>
///     Reads what a quest stage's result script does to quests and objectives from its SOURCE TEXT (SCTX), line by
///     line; it reads text and runs nothing, so the compiled script (SCDA) can differ. A line is recognized only when
///     its first word is one of five commands, in any letter case (the masters store them so: FalloutNV.esm spells
///     SetObjectiveDisplayed four ways), followed by exactly its arguments as literals: SetObjectiveDisplayed and
///     SetObjectiveCompleted quest, integer, then 1 or 0; SetStage quest, integer; CompleteQuest and
///     CompleteAllObjectives quest. Every other line (a comment after ';', a reference call such as ref.SetStage, a
///     variable or an expression as an argument, another command) gives nothing and is not mentioned. An if, elseif,
///     else and endif nest blocks (an if opens one as the word "if" or as "if(..."); a command between them is
///     marked InsideIf. A bare return outside every block ends the read: what follows it is not stated as done.
///     <para>
///         Per game, a command is recognized only when the game's own command table names it at its opcode
///         (<see cref="ScriptFunctionTables" />): Oblivion has SetStage and CompleteQuest (it has no objectives);
///         Fallout 3 and New Vegas have all five. Every other game stores no stage script text in its QUST records
///         (their stages name Papyrus fragments), so nothing is recognized for it.
///     </para>
/// </summary>
internal static class StageObjectiveCommands
{
    private const string SetObjectiveDisplayed = "SetObjectiveDisplayed";
    private const string SetObjectiveCompleted = "SetObjectiveCompleted";
    private const string CompleteAllObjectives = "CompleteAllObjectives";
    private const string SetStage = "SetStage";
    private const string CompleteQuest = "CompleteQuest";

    /// <summary>The five commands, each with the opcode at which a game's command table holds it.</summary>
    private static readonly (ushort Opcode, string Name)[] Commands =
    [
        (0x11A3, SetObjectiveDisplayed),
        (0x11A2, SetObjectiveCompleted),
        (0x11AD, CompleteAllObjectives),
        (0x1039, SetStage),
        (0x1071, CompleteQuest)
    ];

    private static readonly string[] LineBreaks = ["\r\n", "\r", "\n"];
    private static readonly char[] WordBreaks = [' ', '\t'];

    /// <summary>
    ///     The commands recognized for a game, in a fixed order: each of the five that the game's own command table
    ///     names at its opcode; none for a game other than Oblivion, Fallout 3 and New Vegas.
    /// </summary>
    internal static IReadOnlyList<string> Recognized(BethesdaGame game)
    {
        if (game is not (BethesdaGame.Oblivion or BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas))
        {
            return [];
        }

        var table = ScriptFunctionTables.For(game);
        return Commands
            .Where(command => string.Equals(table.Get(command.Opcode)?.Name, command.Name, StringComparison.Ordinal))
            .Select(command => command.Name)
            .ToList();
    }

    /// <summary>The recognized lines of one stage script's source text, in their order; empty for none.</summary>
    internal static IReadOnlyList<StageCommand> Read(string? sourceText, BethesdaGame game)
    {
        if (string.IsNullOrWhiteSpace(sourceText))
        {
            return [];
        }

        var known = Recognized(game);
        if (known.Count == 0)
        {
            return [];
        }

        var commands = new List<StageCommand>();
        var depth = 0;
        foreach (var line in sourceText.Split(LineBreaks, StringSplitOptions.None))
        {
            var comment = line.IndexOf(';');
            var code = (comment >= 0 ? line[..comment] : line).Trim();
            if (code.Length == 0)
            {
                continue;
            }

            var words = code.Split(WordBreaks, StringSplitOptions.RemoveEmptyEntries);
            var first = words[0];
            if (StartsBlock(first, "if"))
            {
                depth++;
                continue;
            }

            if (string.Equals(first, "endif", StringComparison.OrdinalIgnoreCase))
            {
                depth = Math.Max(0, depth - 1);
                continue;
            }

            if (depth == 0 && words.Length == 1 && string.Equals(first, "return", StringComparison.OrdinalIgnoreCase))
            {
                // A bare return outside every block ends the script: nothing after it is read as what it does.
                break;
            }

            if (StartsBlock(first, "elseif") || string.Equals(first, "else", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (Command(words, known, depth > 0) is { } command)
            {
                commands.Add(command);
            }
        }

        return commands;
    }

    /// <summary>"if" or "elseif" as a word, or followed by an opening parenthesis ("if(GetStage ...").</summary>
    private static bool StartsBlock(string word, string keyword) =>
        string.Equals(word, keyword, StringComparison.OrdinalIgnoreCase) ||
        (word.Length > keyword.Length && word[keyword.Length] == '(' &&
         word.StartsWith(keyword, StringComparison.OrdinalIgnoreCase));

    private static StageCommand? Command(string[] words, IReadOnlyList<string> known, bool insideIf)
    {
        var name = known.FirstOrDefault(candidate =>
            string.Equals(candidate, words[0], StringComparison.OrdinalIgnoreCase));
        if (name is null || words.Length < 2)
        {
            return null;
        }

        var quest = words[1];
        switch (name)
        {
            case SetObjectiveDisplayed when words.Length == 4 && Integer(words[2]) is { } shown:
                return State(words[3]) switch
                {
                    true => new StageCommand(StageCommandKind.ShowsObjective, quest, shown, insideIf),
                    false => new StageCommand(StageCommandKind.HidesObjective, quest, shown, insideIf),
                    null => null
                };
            case SetObjectiveCompleted when words.Length == 4 && Integer(words[2]) is { } completed:
                return State(words[3]) switch
                {
                    true => new StageCommand(StageCommandKind.CompletesObjective, quest, completed, insideIf),
                    false => new StageCommand(StageCommandKind.ReopensObjective, quest, completed, insideIf),
                    null => null
                };
            case CompleteAllObjectives when words.Length == 2:
                return new StageCommand(StageCommandKind.CompletesAllObjectives, quest, null, insideIf);
            case SetStage when words.Length == 3 && Integer(words[2]) is { } stage:
                return new StageCommand(StageCommandKind.SetsStage, quest, stage, insideIf);
            case CompleteQuest when words.Length == 2:
                return new StageCommand(StageCommandKind.CompletesQuest, quest, null, insideIf);
            default:
                return null;
        }
    }

    private static int? Integer(string word) =>
        int.TryParse(word, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>The state argument: "1" true, "0" false, anything else null (not recognized).</summary>
    private static bool? State(string word) => word switch
    {
        "1" => true,
        "0" => false,
        _ => null
    };
}

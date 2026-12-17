using System.Globalization;
using System.Text.RegularExpressions;
using BethesdaMultitool.Core.Formats.Classic;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     Finds the conversation menus of a Redguard object's script and reads what each answer leads to. Every menu of
///     the shipped maps has one form, 150 in the game and 46 in the demo:
///     <code>
/// menuNew()
/// if after_iszara = 0
///     menuAddItem('?isz', local31, 0)
/// endif
/// menuProc()
/// local29 = menuSelection()
/// if local29 = 0
///     local31 = 1
///     goto label12
/// endif
///     </code>
///     An item stands in an <c>if</c> of its own or in none, and each item's number has its own arm after the
///     selection. A menu of another form is not listed. <see cref="RedguardTalkWalk" /> follows an answer from its arm.
/// </summary>
internal static partial class RedguardTalkScript
{
    // The functions conversations are made of, by their number in RG.EXE (its table at 0x3AB4B7).
    private static readonly (int Number, string Name)[] Functions =
    [
        (34, "lockoutPlayer"), (35, "menuNew"), (36, "menuProc"), (37, "menuAddItem"), (38, "menuSelection"),
        (39, "RTX"), (40, "rtxAnim"), (41, "RTXpAnim"), (42, "RTXp")
    ];

    /// <summary>The call that starts a menu, as <see cref="RedguardScriptReader" /> writes it.</summary>
    public const string MenuNew = "menuNew()";

    private const string MenuProcess = "menuProc()";

    /// <summary>Whether the definitions give the conversation functions the numbers the game has them under.</summary>
    /// <param name="names">The names read from SOUP386.DEF.</param>
    /// <returns>True when all nine agree.</returns>
    internal static bool SupportsFunctions(RedguardScriptNames names)
    {
        ArgumentNullException.ThrowIfNull(names);
        return Functions.All(function => names.Functions.Count >= function.Number &&
                                         names.Functions[function.Number - 1] == function.Name);
    }

    /// <summary>Reads the menus of one object's script.</summary>
    /// <param name="source">Whose script it is, and what its words stand for.</param>
    /// <param name="instructions">The object's script.</param>
    /// <param name="start">The offset of its main part (<see cref="RedguardRgmObject.ScriptStart" />).</param>
    /// <param name="cancellationToken">Stops the reading.</param>
    /// <returns>The menus in stored order.</returns>
    internal static List<RedguardTalkMenu> Read(RedguardTalkSource source,
        IReadOnlyList<RedguardScriptInstruction> instructions, int start, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(instructions);
        cancellationToken.ThrowIfCancellationRequested();
        var menus = new List<RedguardTalkMenu>();
        RedguardTalkWalk? walk = null;
        for (var i = 0; i < instructions.Count; i++)
        {
            if (instructions[i].Text != MenuNew || ReadOffers(instructions, i) is not { } offers)
            {
                continue;
            }

            walk ??= new RedguardTalkWalk(instructions, start);
            var choices = new List<RedguardTalkChoice>(offers.Count);
            foreach (var offer in offers)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var reply = walk.Follow(offer.Arm);
                var (text, record, _) = Line(offer.Tag, source);
                choices.Add(new RedguardTalkChoice(offer.Answer, offer.Tag, text, record,
                    offer.Condition is null ? null : NameItems(offer.Condition, source),
                    [.. reply.Lines.Select(line => Spoken(line, source))])
                {
                    Ends = reply.Complete ? EndsOf(reply.Ends, source) : [],
                    ReplyComplete = reply.Complete
                });
            }

            menus.Add(new RedguardTalkMenu(source.Map, source.Actor, instructions[i].Offset, choices));
        }

        return menus;
    }

    private static List<Offer>? ReadOffers(IReadOnlyList<RedguardScriptInstruction> instructions, int menu)
    {
        var offers = new List<(int Answer, string Tag, string? Condition)>();
        var at = menu + 1;
        while (At(instructions, at) is { } step && step.Text != MenuProcess)
        {
            var guarded = step.Flow == RedguardScriptFlow.If;
            at += guarded ? 1 : 0;
            if (At(instructions, at++) is not { } item || AddItem().Match(item.Text) is not { Success: true } added ||
                (guarded && step.Target != item.NextOffset))
            {
                return null;
            }

            offers.Add((Number(added), added.Groups["tag"].Value, guarded ? step.Text["if ".Length..] : null));
        }

        if (At(instructions, at + 1) is not { } selection ||
            Selection().Match(selection.Text) is not { Success: true } selected)
        {
            return null;
        }

        var arms = new Dictionary<int, int>();
        var prefix = "if " + selected.Groups["local"].Value + " = ";
        var arm = selection.NextOffset;
        foreach (var step in instructions.Skip(at + 2))
        {
            if (step.Offset != arm)
            {
                continue; // Inside the arm before.
            }

            if (step.Flow != RedguardScriptFlow.If || !step.Text.StartsWith(prefix, StringComparison.Ordinal) ||
                !int.TryParse(step.Text.AsSpan(prefix.Length), NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture, out var answer) ||
                !arms.TryAdd(answer, step.NextOffset))
            {
                break;
            }

            arm = step.Target.GetValueOrDefault();
        }

        return offers.Count > 0 && offers.Count == arms.Count &&
               offers.TrueForAll(offer => arms.ContainsKey(offer.Answer))
            ? offers.ConvertAll(offer => new Offer(offer.Answer, offer.Tag, offer.Condition, arms[offer.Answer]))
            : null;
    }

    // One place: every way leads there, so it has no condition. Several: each has the ways that lead to it.
    private static List<RedguardTalkEnd> EndsOf(IReadOnlyList<RedguardTalkWalkEnd> ends, RedguardTalkSource source)
    {
        var places = ends.GroupBy(static end => end.MenuOffset).ToList();
        return places.ConvertAll(place =>
        {
            var ways = place.Select(static end => end.Conditions).ToList();
            IReadOnlyList<string> conditions = ways.Count == 1 ? ways[0] : [string.Join(" or ", ways.Select(Way))];
            return new RedguardTalkEnd(place.Key, places.Count == 1 ? [] : NameItems(conditions, source));
        });
    }

    private static string Way(IReadOnlyList<string> conditions)
    {
        return conditions.Count == 1
            ? conditions[0]
            : "(" + string.Join(" and ", conditions.Select(static condition =>
                condition.Contains(" or ", StringComparison.Ordinal) &&
                !condition.StartsWith("not (", StringComparison.Ordinal)
                    ? "(" + condition + ")"
                    : condition)) + ")";
    }

    private static RedguardTalkLine Spoken(RedguardTalkWalkLine line, RedguardTalkSource source)
    {
        var (text, record, voiced) = Line(line.Tag, source);
        return new RedguardTalkLine(line.Tag, text, record, voiced, line.Player, line.Offset)
        {
            Speaker = line.Speaker is null ? null : source.NameObject(line.Speaker),
            Conditions = NameItems(line.Conditions, source)
        };
    }

    // The game uses two tags its text database does not have (?kjr, d2dc): such a line reads as its tag.
    private static (string Text, uint? Record, bool Voiced) Line(string tag, RedguardTalkSource source)
    {
        return source.FindLine(tag) is { } entry
            ? (entry.Text, RedguardTextRecordSource.TextFormId(entry.Tag), entry.IsVoiced)
            : (tag, null, false);
    }

    private static List<string> NameItems(IReadOnlyList<string> conditions, RedguardTalkSource source)
    {
        return [.. conditions.Select(condition => NameItems(condition, source))];
    }

    private static string NameItems(string condition, RedguardTalkSource source)
    {
        return HaveItem().Replace(condition, match => source.Items.TryGetValue(Number(match), out var name)
            ? "HaveItem(" + match.Groups["number"].Value + ", " + name + ")"
            : match.Value);
    }

    private static RedguardScriptInstruction? At(IReadOnlyList<RedguardScriptInstruction> instructions, int index)
    {
        return index < instructions.Count ? instructions[index] : null;
    }

    private static int Number(Match match) =>
        int.Parse(match.Groups["number"].ValueSpan, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^menuAddItem\('(?<tag>[^']{4})', local\d+, (?<number>-?\d+)\)$", RegexOptions.ExplicitCapture)]
    private static partial Regex AddItem();

    [GeneratedRegex(@"^(?<local>local\d+) = menuSelection\(\)$", RegexOptions.ExplicitCapture)]
    private static partial Regex Selection();

    [GeneratedRegex(@"HaveItem\((?<number>\d+)\)", RegexOptions.ExplicitCapture)]
    private static partial Regex HaveItem();

    private sealed record Offer(int Answer, string Tag, string? Condition, int Arm);
}

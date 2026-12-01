using BethesdaMultitool.Core.Formats.Battlespire;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>How a CHECK cell reads when BMT holds no game state.</summary>
internal enum BattlespireCheckKind
{
    /// <summary>True whatever any flag holds.</summary>
    Always,

    /// <summary>False whatever any flag holds: the game never offers what it guards.</summary>
    Never,

    /// <summary>Its value depends on flags BMT cannot know.</summary>
    DependsOnFlags,

    /// <summary>The game reads it from past the end of the loaded file.</summary>
    NotKnown
}

/// <summary>A CHECK cell in words: what it is, and its short words (a never cell's reason).</summary>
/// <param name="Kind">What the cell is.</param>
/// <param name="Words">"Mad is set", "always"; for <see cref="BattlespireCheckKind.Never" /> the reason.</param>
internal sealed record BattlespireCheckReading(BattlespireCheckKind Kind, string Words);

/// <summary>
///     Every word the Dialogue tab draws up front for a Battlespire conversation (BS-TALK-VIEW-2), from the catalog: a
///     step's title, a row's note in place of text the game does not draw as a line, a start's condition in short and
///     whole words, a reply button's words, the end line of a row that offers no reply, the count line and its note.
///     Minimal up front: a reply the game always offers draws no words; its checks, SET1, action and GoTo are in its
///     Details (BattlespireDialogueDetails). The game's defects are said as the game behaves, never repaired.
/// </summary>
internal static class BattlespireDialoguePane
{
    /// <summary>SkelServe alone held at 0: a cell never true with only it fixed is never true for its own reason.</summary>
    private static readonly Dictionary<uint, bool> ForcedOffOnly =
        new() { [BattlespireTalkText.Hash(BattlespireTalkInstall.ForcedOffFlag)] = false };

    /// <summary>
    ///     The flags whose value BMT knows in an install, all 0: SkelServe, which every refresh forces to 0
    ///     (0x5AF5A..0x5AF6F), and every flag of the install's census that nothing writes (no reply's SET1, no level
    ///     object, no built-in: doc 7.3, "so they are always false"). A condition is read with them fixed: a reply
    ///     whose CHECK needs one is never shown, and a flag that cannot decide drops out of the short words.
    /// </summary>
    /// <param name="install">The install's talk.</param>
    /// <returns>The fixed flags by hash.</returns>
    internal static IReadOnlyDictionary<uint, bool> FixedFlagsOf(BattlespireTalkInstall install)
    {
        ArgumentNullException.ThrowIfNull(install);
        var fixedFlags = new Dictionary<uint, bool>
        {
            [BattlespireTalkText.Hash(BattlespireTalkInstall.ForcedOffFlag)] = false
        };
        foreach (var flag in install.Flags.Values)
        {
            if (flag.Sources.Count == 0)
            {
                fixedFlags.TryAdd(flag.Hash, false);
            }
        }

        return fixedFlags;
    }

    /// <summary>
    ///     The verbs the install's offered replies run (each call's dispatch): the talk copies only these into
    ///     GAME.EXE's unterminated verb buffer (0x1111C4, doc 9.1), so a shorter verb is said to read as a longer one
    ///     only when the longer one is here. No retail cell runs COMMANDALL, so no retail COMMAND says it.
    /// </summary>
    /// <param name="install">The install.</param>
    /// <returns>The verbs.</returns>
    internal static IReadOnlySet<BattlespireTalkVerb> RunVerbsOf(BattlespireTalkInstall install)
    {
        ArgumentNullException.ThrowIfNull(install);
        var verbs = new HashSet<BattlespireTalkVerb>();
        foreach (var call in install.Conversations.SelectMany(static conversation => conversation.Steps)
                     .SelectMany(static step => step.Replies).SelectMany(static reply => reply.Action.Calls))
        {
            if (call.Verb is { } verb)
            {
                verbs.Add(verb);
            }
        }

        return verbs;
    }

    /// <summary>A step's title in the picker and the header: its NPC line, or "No line holds SK1A99".</summary>
    /// <param name="step">The step.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The title.</returns>
    internal static string StepTitle(BattlespireTalkStep step, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(strings);
        return step.NpcLine.Length > 0
            ? step.NpcLine
            : strings.Format("Dialogue_Battlespire_NoLine", step.Code);
    }

    /// <summary>
    ///     What a row draws besides its text, or in its place: an end ("The conversation ends: ..."), a status start, a
    ///     start or a step whose code no line holds, a step whose drawing never ends, a narration line; null otherwise.
    /// </summary>
    /// <param name="line">The row.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The note, or null.</returns>
    internal static string? Note(BattlespireLineDetail line, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(strings);
        switch (line.Kind)
        {
            case BattlespireLineKind.End:
                return strings.GetString("Dialogue_Battlespire_Note_End");
            case BattlespireLineKind.RandomEntry when line.Entry is { End: true }:
                return strings.GetString("Dialogue_Battlespire_Note_End");
            case BattlespireLineKind.Start when line.Start is { Outcome: BattlespireTalkStartOutcome.StatusLine }:
                return strings.GetString("Dialogue_Battlespire_Note_Status");
            case BattlespireLineKind.Start when line.Start is { Outcome: BattlespireTalkStartOutcome.Missing } start:
                return strings.Format("Dialogue_Battlespire_Note_Missing", start.Code);
            default:
                return StepNote(line.Step, strings);
        }
    }

    /// <summary>
    ///     The end line of a row that offers no reply: "No reply is offered here.", or that the walk read past the end
    ///     of the table; null for a row whose note says what happens (an end, a status start, a missing line, a step
    ///     that hangs) and for a row with replies.
    /// </summary>
    /// <param name="line">The row.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The end line, or null.</returns>
    internal static string? EndLine(BattlespireLineDetail line, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(strings);
        if (line.Kind == BattlespireLineKind.End || line.Step is not { } step || step.Replies.Count > 0)
        {
            return null;
        }

        return step.End switch
        {
            BattlespireTalkStepEnd.Normal => strings.GetString("Dialogue_Battlespire_End_NoReply"),
            BattlespireTalkStepEnd.PastFile => strings.GetString("Dialogue_Battlespire_End_PastFile"),
            _ => null
        };
    }

    /// <summary>
    ///     The header's count line by the first shown row's kind: "7 ways to start", "1 line", "2 lines, one chosen at
    ///     random"; empty for an end.
    /// </summary>
    /// <param name="kind">The first shown row's kind.</param>
    /// <param name="count">How many rows are shown.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The count line, or empty.</returns>
    internal static string CountLine(BattlespireLineKind kind, int count, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        var number = count.ToString(strings.Culture);
        return kind switch
        {
            BattlespireLineKind.Start when count == 1 => strings.GetString("Dialogue_Battlespire_Count_StartOne"),
            BattlespireLineKind.Start => strings.Format("Dialogue_Battlespire_Count_Starts", number),
            BattlespireLineKind.RandomEntry => strings.Format("Dialogue_Battlespire_Count_Random", number),
            BattlespireLineKind.Step => strings.GetString("Dialogue_Battlespire_Count_Line"),
            _ => string.Empty
        };
    }

    /// <summary>The count line's Info note: how the game orders the rows of this kind; null for an end.</summary>
    /// <param name="kind">The first shown row's kind.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The note, or null.</returns>
    internal static string? OrderNote(BattlespireLineKind kind, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return kind switch
        {
            BattlespireLineKind.Start => strings.GetString("Dialogue_Battlespire_Order_Starts"),
            BattlespireLineKind.Step => strings.GetString("Dialogue_Battlespire_Order_Step"),
            BattlespireLineKind.RandomEntry => strings.GetString("Dialogue_Battlespire_Order_Random"),
            _ => null
        };
    }

    /// <summary>
    ///     A start's condition as one line: its whole words ("talkcheck line 2: &amp;Mad AND NOT &amp;Calm", "talktable
    ///     First: first talk with a monster of this kind on this level, ...") and, where shorter, its short words
    ///     ("Mad is set", "never (nothing sets TalchelmDone)", "first talk", "random 01-40 (40 in 100)"). No truth and
    ///     no mark.
    /// </summary>
    /// <param name="start">The start.</param>
    /// <param name="fixedFlags">The install's fixed flags (<see cref="FixedFlagsOf" />).</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The line.</returns>
    internal static ConditionLine StartLine(BattlespireTalkStart start, IReadOnlyDictionary<uint, bool> fixedFlags,
        IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(strings);
        string whole;
        string shortWords;
        switch (start.Kind)
        {
            case BattlespireTalkStartKind.Talkcheck:
                whole = strings.Format("Dialogue_Battlespire_When_TalkcheckLine",
                    start.Order.ToString(strings.Culture), start.Label);
                shortWords = whole;
                if (start.Condition is { } condition)
                {
                    shortWords = ShortWords(ReadCheck(condition, fixedFlags, strings), strings);
                }

                break;
            case BattlespireTalkStartKind.TalkTable:
                whole = strings.Format("Dialogue_Battlespire_When_TalkTable", start.Label,
                    CounterWords(start.Order, strings));
                shortWords = CounterShort(start.Order, strings);
                break;
            default:
                var chances = (start.Range?.Chances ?? 0).ToString(strings.Culture);
                whole = strings.Format("Dialogue_Battlespire_When_Random", CounterWords(start.Order, strings),
                    start.Label, chances);
                shortWords = strings.Format("Dialogue_Battlespire_When_RandomShort", start.Label, chances);
                break;
        }

        return Line(whole, shortWords);
    }

    /// <summary>A random entry's range as one line: "random 01-50 (50 in 100)".</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The line.</returns>
    internal static ConditionLine RangeLine(BattlespireTalkRandomEntry entry, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(strings);
        var words = strings.Format("Dialogue_Battlespire_When_RandomShort", entry.Range,
            entry.Chances.ToString(strings.Culture));
        return Line(words, words);
    }

    /// <summary>
    ///     The words a reply button draws after its text: why the game never offers it ("Never shown (the game reads no
    ///     flag in "PCFemale")", "Never shown (nothing sets Journal)"), or its checks' short words ("When: Mad is set",
    ///     "When: 3 flags"), then where its GoTo
    ///     leads when it is no step ("ends the conversation", "leads to one of 2 lines at random", "leads to no line");
    ///     null for a reply the game always offers whose GoTo opens a step.
    /// </summary>
    /// <param name="topic">The reply's topic.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The words, or null.</returns>
    internal static string? ReplyWords(BattlespireTopicDetail topic, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(topic);
        ArgumentNullException.ThrowIfNull(strings);
        if (topic.Reply is not { } reply)
        {
            return null;
        }

        var fixedFlags = topic.Talker.FixedFlags;
        var readings = reply.Checks.Select(check => ReadCheck(check, fixedFlags, strings)).ToList();
        string? when = null;
        if (readings.Find(static reading => reading.Kind == BattlespireCheckKind.Never) is { } never)
        {
            when = strings.Format("Dialogue_Battlespire_NeverShown", never.Words);
        }
        else if (readings.Find(static reading => reading.Kind == BattlespireCheckKind.NotKnown) is { } notKnown)
        {
            when = strings.Format("Dialogue_LineName", strings.GetString("Dialogue_When"), notKnown.Words);
        }
        else
        {
            var depends = readings.Where(static reading => reading.Kind == BattlespireCheckKind.DependsOnFlags)
                .ToList();
            if (depends.Count == 1)
            {
                when = strings.Format("Dialogue_LineName", strings.GetString("Dialogue_When"), depends[0].Words);
            }
            else if (depends.Count > 1)
            {
                var flags = reply.Checks.SelectMany(static check => check.Flags).Select(static flag => flag.Hash)
                    .Where(hash => !fixedFlags.ContainsKey(hash)).Distinct().Count();
                when = strings.Format("Dialogue_LineName", strings.GetString("Dialogue_When"),
                    strings.Format("Dialogue_Battlespire_When_Flags", flags.ToString(strings.Culture)));
            }
        }

        var goTo = GoToShort(topic, strings);
        if (when is null)
        {
            return goTo;
        }

        return goTo is null ? when : strings.Format("Dialogue_Battlespire_Joined", when, goTo);
    }

    /// <summary>
    ///     A CHECK cell as BMT can read it with no game state, its fixed flags held at 0: always, never (with the
    ///     reason: no flag the game reads, a flag nothing sets, SkelServe, which the game keeps at 0), not known (read
    ///     past the file), or the flags that decide it in short words ("Mad is set", "Mad is set and Calm is not set",
    ///     "3 flags"; a fixed flag drops out).
    /// </summary>
    /// <param name="check">The cell.</param>
    /// <param name="fixedFlags">The install's fixed flags (<see cref="FixedFlagsOf" />).</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The reading.</returns>
    internal static BattlespireCheckReading ReadCheck(BattlespireTalkCheck check,
        IReadOnlyDictionary<uint, bool> fixedFlags, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(check);
        ArgumentNullException.ThrowIfNull(fixedFlags);
        ArgumentNullException.ThrowIfNull(strings);
        if (check.ReadsPastFile)
        {
            return new BattlespireCheckReading(BattlespireCheckKind.NotKnown,
                strings.GetString("Dialogue_Battlespire_When_PastFile"));
        }

        return check.Verdict(fixedFlags) switch
        {
            BattlespireTalkVerdict.Always => new BattlespireCheckReading(BattlespireCheckKind.Always,
                strings.GetString("Dialogue_Battlespire_When_Always")),
            BattlespireTalkVerdict.Never => new BattlespireCheckReading(BattlespireCheckKind.Never,
                NeverReason(check, fixedFlags, strings)),
            _ => new BattlespireCheckReading(BattlespireCheckKind.DependsOnFlags, FlagWords(check, fixedFlags, strings))
        };
    }

    /// <summary>A reading's short words for a condition line: "never (the reason)" for a never cell, else its words.</summary>
    /// <param name="reading">The reading.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The words.</returns>
    internal static string ShortWords(BattlespireCheckReading reading, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(reading);
        ArgumentNullException.ThrowIfNull(strings);
        return reading.Kind == BattlespireCheckKind.Never
            ? strings.Format("Dialogue_Battlespire_When_Never", reading.Words)
            : reading.Words;
    }

    /// <summary>A talktable counter's whole words: "first talk with a monster of this kind on this level, ...".</summary>
    /// <param name="counter">The counter value (0 First to 3 Fourth +).</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The words.</returns>
    internal static string CounterWords(int counter, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return strings.GetString(counter switch
        {
            0 => "Dialogue_Battlespire_When_First",
            1 => "Dialogue_Battlespire_When_Second",
            2 => "Dialogue_Battlespire_When_Third",
            _ => "Dialogue_Battlespire_When_Fourth"
        });
    }

    /// <summary>A talktable counter's short words: "first talk" to "fourth talk or later".</summary>
    /// <param name="counter">The counter value (0 First to 3 Fourth +).</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The words.</returns>
    internal static string CounterShort(int counter, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return strings.GetString(counter switch
        {
            0 => "Dialogue_Battlespire_When_FirstShort",
            1 => "Dialogue_Battlespire_When_SecondShort",
            2 => "Dialogue_Battlespire_When_ThirdShort",
            _ => "Dialogue_Battlespire_When_FourthShort"
        });
    }

    /// <summary>A step's note: its line missing, its drawing never ending, or narration; null for none.</summary>
    private static string? StepNote(BattlespireTalkStep? step, IStringCatalog strings)
    {
        if (step is null)
        {
            return null;
        }

        if (step.End == BattlespireTalkStepEnd.Missing)
        {
            return strings.Format("Dialogue_Battlespire_Note_Missing", step.Code);
        }

        if (step.End == BattlespireTalkStepEnd.Hang)
        {
            return strings.GetString("Dialogue_Battlespire_Note_Hang");
        }

        return step.Narration ? strings.GetString("Dialogue_Battlespire_Note_Narration") : null;
    }

    /// <summary>Where a reply's GoTo leads, in short, when it is no step the button opens; null for a step.</summary>
    private static string? GoToShort(BattlespireTopicDetail topic, IStringCatalog strings)
    {
        var goTo = topic.Reply!.GoTo;
        return goTo.Kind switch
        {
            BattlespireTalkGoToKind.End => strings.GetString("Dialogue_Battlespire_GoTo_EndShort"),
            BattlespireTalkGoToKind.Random => strings.Format("Dialogue_Battlespire_GoTo_RandomShort",
                goTo.Entries.Count.ToString(strings.Culture)),
            _ => topic.Step is { End: not BattlespireTalkStepEnd.Missing }
                ? null
                : strings.GetString("Dialogue_Battlespire_GoTo_NoLineShort")
        };
    }

    /// <summary>
    ///     Why a never cell is never true: no flag the game reads; SkelServe kept at 0, or its fold, when the cell is
    ///     never true with SkelServe alone fixed; else a flag nothing sets, named (the unwritten flags the cell reads
    ///     without a NOT before them, as a NOT one reads 1).
    /// </summary>
    private static string NeverReason(BattlespireTalkCheck check, IReadOnlyDictionary<uint, bool> fixedFlags,
        IStringCatalog strings)
    {
        if (!check.Tokens.Any(static token =>
                token.Kind is BattlespireTalkTokenKind.Flag or BattlespireTalkTokenKind.True))
        {
            return strings.Format("Dialogue_Battlespire_Reason_NoFlag", check.Cell);
        }

        var skelServe = BattlespireTalkText.Hash(BattlespireTalkInstall.ForcedOffFlag);
        if (check.Verdict(ForcedOffOnly) != BattlespireTalkVerdict.Never)
        {
            return strings.Format("Dialogue_Battlespire_Reason_NoWriter",
                string.Join(", ", Unwritten(check, fixedFlags, skelServe)));
        }

        return check.Flags.Any(flag => flag.Hash == skelServe)
            ? strings.GetString("Dialogue_Battlespire_Reason_SkelServe")
            : strings.GetString("Dialogue_Battlespire_Reason_False");
    }

    /// <summary>
    ///     The flags nothing sets that a cell reads as 0: each fixed flag but SkelServe with no NOT before it, in cell
    ///     order, once; every fixed one but SkelServe when each stands after a NOT.
    /// </summary>
    private static List<string> Unwritten(BattlespireTalkCheck check, IReadOnlyDictionary<uint, bool> fixedFlags,
        uint skelServe)
    {
        var names = new List<string>();
        var negate = false;
        foreach (var token in check.Tokens)
        {
            if (token.Kind == BattlespireTalkTokenKind.Not)
            {
                negate = true;
                continue;
            }

            if (token.Kind == BattlespireTalkTokenKind.Flag && !negate && token.Hash != skelServe &&
                fixedFlags.ContainsKey(token.Hash) && !names.Contains(token.Text))
            {
                names.Add(token.Text);
            }

            if (token.Kind is BattlespireTalkTokenKind.Flag or BattlespireTalkTokenKind.True)
            {
                negate = false;
            }
        }

        if (names.Count == 0)
        {
            names.AddRange(check.Flags.Where(flag => flag.Hash != skelServe && fixedFlags.ContainsKey(flag.Hash))
                .Select(static flag => flag.Text));
        }

        return names;
    }

    /// <summary>
    ///     A check that depends on flags, in short words: one flag ("Mad is set", "Calm is not set"), two joined only by
    ///     AND or only by OR, else the count of its flags. A NOT applies to the next operand, as the game reads it; TRUE,
    ///     skipped words and fixed flags (0 whatever happens, so they cannot decide a cell that depends on the others)
    ///     add nothing.
    /// </summary>
    private static string FlagWords(BattlespireTalkCheck check, IReadOnlyDictionary<uint, bool> fixedFlags,
        IStringCatalog strings)
    {
        var terms = new List<string>();
        var ands = false;
        var ors = false;
        var negate = false;
        foreach (var token in check.Tokens)
        {
            switch (token.Kind)
            {
                case BattlespireTalkTokenKind.And:
                    ands = true;
                    break;
                case BattlespireTalkTokenKind.Or:
                    ors = true;
                    break;
                case BattlespireTalkTokenKind.Not:
                    negate = true;
                    break;
                case BattlespireTalkTokenKind.Flag:
                    if (!fixedFlags.ContainsKey(token.Hash))
                    {
                        var key = negate ? "Dialogue_Battlespire_When_NotSet" : "Dialogue_Battlespire_When_Set";
                        terms.Add(strings.Format(key, token.Text));
                    }

                    negate = false;
                    break;
                case BattlespireTalkTokenKind.True:
                    negate = false;
                    break;
                default:
                    // A skipped word has no value and changes nothing.
                    break;
            }
        }

        if (terms.Count == 1)
        {
            return terms[0];
        }

        if (terms.Count == 2 && ands != ors)
        {
            return strings.Format(ands ? "Dialogue_Battlespire_When_And" : "Dialogue_Battlespire_When_Or", terms[0],
                terms[1]);
        }

        var free = check.Flags.Count(flag => !fixedFlags.ContainsKey(flag.Hash));
        return strings.Format("Dialogue_Battlespire_When_Flags", free.ToString(strings.Culture));
    }

    /// <summary>A condition line of whole words, with the short words when they differ.</summary>
    private static ConditionLine Line(string whole, string shortWords)
    {
        IReadOnlyList<PhrasePart>? shortParts = null;
        if (!string.Equals(whole, shortWords, StringComparison.Ordinal))
        {
            shortParts = [new PhrasePart(shortWords)];
        }

        return new ConditionLine([new PhrasePart(whole)], null) { ShortParts = shortParts };
    }
}

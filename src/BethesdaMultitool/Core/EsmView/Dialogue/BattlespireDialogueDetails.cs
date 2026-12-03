using BethesdaMultitool.Core.Formats.Battlespire;
using Slfx77.Multitool.Core.Localization;
using DetailRow = BethesdaMultitool.Core.EsmView.Dialogue.DialogueRecordDetailBuilder.DetailRow;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     The folded Details rows of a Battlespire row, topic and reply (BS-TALK-VIEW-2), in the catalog the talker's words
///     were built in: everything GAME.EXE reads that the rows do not say up front (docs/formats/
///     battlespire-game-exe-talk-20261201.md). The talker and its two files, each file linked to its BTXT record in the
///     Records tab; a step's Saycode and line, its voice, how many replies the walk offers and how it ends, and the
///     replies the table's rows hold that the game never offers there; a start's line in the talkcheck file, its whole
///     condition and what it opens; a reply's three checks as stored and as the game reads them, each flag with what
///     writes it, SET1 as a click reads it, the action verb by verb with its effect, the GoTo, and SET2 and SET3, which
///     the game never reads. Nothing is repaired: a defect is said as the game behaves.
/// </summary>
internal static class BattlespireDialogueDetails
{
    /// <summary>The placed talkers a start list names; the rest are counted.</summary>
    internal const int ShownTalkers = 12;

    /// <summary>The stored chunk tag of a level object that is a flat (the other is OBJD).</summary>
    private const string FlatOwner = "FLAD";

    /// <summary>The rows of one row ("This response").</summary>
    /// <param name="line">The row.</param>
    /// <returns>The rows.</returns>
    internal static List<DetailRow> Row(BattlespireLineDetail line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var talker = line.Talker;
        var s = talker.Strings;
        var rows = new List<DetailRow> { TalkerRow(talker) };
        if (talker.Animation.Words(s) is { } animation)
        {
            rows.Add(new DetailRow(s.GetString("Dialogue_Battlespire_Detail_Animation"), animation));
        }

        switch (line.Kind)
        {
            case BattlespireLineKind.Start when line.Start is { } start:
                AddStart(rows, talker, start);
                break;
            case BattlespireLineKind.End when line.Reply is { } reply:
                rows.Add(new DetailRow(s.GetString("Dialogue_Battlespire_Detail_Reply"),
                    LineValue(reply.Replycode, reply.Line, s)));
                rows.Add(new DetailRow(s.GetString("Dialogue_Battlespire_Detail_GoTo"),
                    s.GetString("Dialogue_Battlespire_GoTo_End")));
                break;
            case BattlespireLineKind.RandomEntry when line.Reply is { } reply && line.Entry is { } entry:
                rows.Add(new DetailRow(s.GetString("Dialogue_Battlespire_Detail_Reply"),
                    LineValue(reply.Replycode, reply.Line, s)));
                rows.Add(new DetailRow(s.GetString("Dialogue_Battlespire_Detail_Range"),
                    s.Format("Dialogue_Battlespire_GoTo_Entry", entry.Range, EntryCode(talker, entry),
                        entry.Chances.ToString(s.Culture))));
                break;
            default:
                break;
        }

        if (line.Step is { } step)
        {
            AddStep(rows, talker, step);
        }

        return rows;
    }

    /// <summary>
    ///     The rows of a topic shown as a step ("This step"): the start list's talker, files, local flags and placed
    ///     talkers; a step's own rows; a reply's rows, then those of the step it opens.
    /// </summary>
    /// <param name="topic">The topic.</param>
    /// <returns>The rows.</returns>
    internal static List<DetailRow> Topic(BattlespireTopicDetail topic)
    {
        ArgumentNullException.ThrowIfNull(topic);
        var talker = topic.Talker;
        if (topic.Kind == BattlespireTopicKind.Start)
        {
            return StartList(talker);
        }

        List<DetailRow> rows = topic.Kind == BattlespireTopicKind.Reply ? Reply(topic) : [TalkerRow(talker)];
        if (topic.Step is { } step)
        {
            AddStep(rows, talker, step);
        }

        return rows;
    }

    /// <summary>
    ///     The rows of a reply as a click reads it ("Reply: ..."): its line, each non-empty check as stored and as the
    ///     game reads it, every flag the checks name with its writers, SET1, the action verb by verb, the GoTo, and the
    ///     SET2 and SET3 cells the game never reads.
    /// </summary>
    /// <param name="topic">The reply's topic.</param>
    /// <returns>The rows.</returns>
    internal static List<DetailRow> Reply(BattlespireTopicDetail topic)
    {
        ArgumentNullException.ThrowIfNull(topic);
        var talker = topic.Talker;
        var s = talker.Strings;
        var rows = new List<DetailRow> { TalkerRow(talker), TableRow(talker) };
        if (topic.Reply is not { } reply)
        {
            return rows;
        }

        rows.Add(new DetailRow(s.GetString("Dialogue_Battlespire_Detail_Reply"),
            LineValue(reply.Replycode, reply.Line, s)));
        var read = false;
        for (var i = 0; i < reply.Checks.Count; i++)
        {
            var check = reply.Checks[i];
            if (check.IsEmpty)
            {
                continue;
            }

            read = true;
            rows.Add(new DetailRow(s.Format("Dialogue_Battlespire_Detail_CheckN", (i + 1).ToString(s.Culture)),
                s.Format("Dialogue_Battlespire_CheckValue", check.Cell, BattlespireDialoguePane.ShortWords(
                    BattlespireDialoguePane.ReadCheck(check, talker.FixedFlags, s), s))));
        }

        if (read)
        {
            rows.Add(new DetailRow(s.GetString("Dialogue_Battlespire_Detail_Reading"),
                s.GetString("Dialogue_Battlespire_Reading")));
        }

        AddFlags(rows, talker, reply.Checks);
        rows.Add(new DetailRow(s.GetString("Dialogue_Battlespire_Detail_Set"), SetWords(reply, s)));
        AddAction(rows, reply, talker.RunVerbs, s);
        rows.Add(new DetailRow(s.GetString("Dialogue_Battlespire_Detail_GoTo"), GoToWords(topic, s)));
        if (reply.Unread.Count > 0)
        {
            rows.Add(new DetailRow(s.GetString("Dialogue_Battlespire_Detail_Unread"),
                s.Format("Dialogue_Battlespire_Unread_Value", string.Join(", ", reply.Unread))));
        }

        return rows;
    }

    /// <summary>
    ///     A verb call in words: the verb's name and what its handler does ("COMMAND: the talker's AI state becomes
    ///     4"), "does nothing", or that no verb takes the word; a call the chain ran from text after the action cell
    ///     says so, and a word whose letters a longer verb left in the game's unterminated buffer would read as that
    ///     verb says that too (the Details pass only a stale verb the install runs, <see cref="Shown" />: in retail
    ///     DROP may read as DROPREADYWEAPON, while COMMAND never reads as COMMANDALL, which no retail cell runs).
    /// </summary>
    /// <param name="call">The call.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The words.</returns>
    internal static string VerbWords(BattlespireTalkVerbCall call, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(call);
        ArgumentNullException.ThrowIfNull(strings);
        string text;
        if (call.Verb is not { } verb)
        {
            text = strings.Format("Dialogue_Battlespire_Verb_Unknown", call.Word);
        }
        else
        {
            var effect = BattlespireTalkVerbs.DoesNothing(verb)
                ? strings.GetString("Dialogue_Battlespire_Verb_Nothing")
                : Effect(verb, call, strings);
            text = strings.Format("Dialogue_Battlespire_Verb_Value", BattlespireTalkVerbs.NameOf(verb), effect);
        }

        if (call.StaleVerb is { } stale)
        {
            var name = BattlespireTalkVerbs.NameOf(stale);
            text = strings.Format("Dialogue_Battlespire_Verb_Stale", text, name);
        }

        return call.InActionCell
            ? text
            : strings.Format("Dialogue_Battlespire_Verb_Later", text, call.Line.ToString(strings.Culture));
    }

    /// <summary>The talker row.</summary>
    private static DetailRow TalkerRow(BattlespireDialogueTalker talker) =>
        new(talker.Strings.GetString("Dialogue_Battlespire_Detail_Talker"), talker.DisplayName);

    /// <summary>The table row, linked to the table's BTXT record when known.</summary>
    private static DetailRow TableRow(BattlespireDialogueTalker talker) =>
        new(talker.Strings.GetString("Dialogue_Battlespire_Detail_Table"), talker.Conversation.TableName,
            talker.TableRecordFormId != 0 ? talker.TableRecordFormId : null);

    /// <summary>The talkcheck file row, linked to its BTXT record when known.</summary>
    private static DetailRow CheckRow(BattlespireDialogueTalker talker) =>
        new(talker.Strings.GetString("Dialogue_Battlespire_Detail_Check"), talker.Conversation.CheckName,
            talker.CheckRecordFormId != 0 ? talker.CheckRecordFormId : null);

    /// <summary>The start list's rows: the talker, its files, its local flags, its placed talkers.</summary>
    private static List<DetailRow> StartList(BattlespireDialogueTalker talker)
    {
        var s = talker.Strings;
        var conversation = talker.Conversation;
        var rows = new List<DetailRow> { TalkerRow(talker), CheckRow(talker), TableRow(talker) };
        if (conversation.TalkcheckMissing)
        {
            rows.Add(new DetailRow(s.GetString("Dialogue_Battlespire_Detail_Walk"),
                s.GetString("Dialogue_Battlespire_Walk_NoTalkcheck")));
        }

        if (conversation.Declared.Count > 0)
        {
            rows.Add(new DetailRow(s.GetString("Dialogue_Battlespire_Detail_Locals"),
                s.Format("Dialogue_Battlespire_Locals_Value", string.Join(", ", conversation.Declared))));
        }

        var placed = talker.Install.Talkers
            .Where(placedTalker =>
                string.Equals(placedTalker.Prefix, talker.Prefix, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (placed.Count > 0)
        {
            var shown = placed.Take(ShownTalkers).Select(placedTalker => PlacedWords(placedTalker, s)).ToList();
            if (placed.Count > ShownTalkers)
            {
                shown.Add(s.Format("Dialogue_Battlespire_Talker_More",
                    (placed.Count - ShownTalkers).ToString(s.Culture)));
            }

            rows.Add(new DetailRow(s.GetString("Dialogue_Battlespire_Detail_Talkers"), string.Join("; ", shown)));
        }

        return rows;
    }

    /// <summary>A placed talker: "L1.BS6 flat 579 (scamp)".</summary>
    private static string PlacedWords(BattlespireTalker talker, IStringCatalog strings)
    {
        var owner = OwnerWords(talker.Owner, talker.Id, strings);
        return talker.Sprite is { Length: > 0 } sprite
            ? strings.Format("Dialogue_Battlespire_Talker_LevelSprite", talker.Level, owner, sprite)
            : strings.Format("Dialogue_Battlespire_Talker_Level", talker.Level, owner);
    }

    /// <summary>
    ///     A level object by its IDNB, as the Records view names it (BS-RECORDS-POLISH, look 114 ticket B5): a FLAD
    ///     "flat 579", an OBJD "object 450". The IDNB is the id the game finds an object by (talk doc 9.2,
    ///     DIALOGLINK); FLAD and OBJD are the level file's chunk tags, no word the game shows.
    /// </summary>
    private static string OwnerWords(string owner, int id, IStringCatalog strings)
    {
        var key = owner == FlatOwner ? "Dialogue_Battlespire_Owner_Flat" : "Dialogue_Battlespire_Owner_Object";
        return strings.Format(key, id.ToString(strings.Culture));
    }

    /// <summary>A start's rows: its file, its line, its whole condition with its flags, what it opens.</summary>
    private static void AddStart(List<DetailRow> rows, BattlespireDialogueTalker talker, BattlespireTalkStart start)
    {
        var s = talker.Strings;
        var file = talker.Conversation.CheckName;
        var line = start.Line.ToString(s.Culture);
        rows.Add(CheckRow(talker));
        rows.Add(new DetailRow(s.GetString("Dialogue_Battlespire_Detail_Start"), start.Kind switch
        {
            BattlespireTalkStartKind.Talkcheck => s.Format("Dialogue_Battlespire_Start_Talkcheck",
                start.Order.ToString(s.Culture), line, file),
            BattlespireTalkStartKind.TalkTable => s.Format("Dialogue_Battlespire_Start_TalkTable", start.Label, line,
                file),
            _ => s.Format("Dialogue_Battlespire_Start_Random", start.Label, line, file)
        }));
        if (start.Condition is { } condition)
        {
            rows.Add(new DetailRow(s.GetString("Dialogue_Battlespire_Detail_Condition"),
                s.Format("Dialogue_Battlespire_CheckValue", condition.Cell, BattlespireDialoguePane.ShortWords(
                    BattlespireDialoguePane.ReadCheck(condition, talker.FixedFlags, s), s))));
            rows.Add(new DetailRow(s.GetString("Dialogue_Battlespire_Detail_Reading"),
                s.GetString("Dialogue_Battlespire_Reading")));
            AddFlags(rows, talker, [condition]);
        }

        rows.Add(new DetailRow(s.GetString("Dialogue_Battlespire_Detail_Opens"), start.Outcome switch
        {
            BattlespireTalkStartOutcome.Conversation => s.Format("Dialogue_Battlespire_Start_Conversation", start.Code),
            BattlespireTalkStartOutcome.StatusLine => s.Format("Dialogue_Battlespire_Start_Status", start.Status ?? ""),
            _ => s.Format("Dialogue_Battlespire_Start_Missing", start.Code)
        }));
    }

    /// <summary>
    ///     A step's rows: its table, its Saycode and line (and the code it was found by, when the find matched a longer
    ///     Saycode by prefix), its voice, the replies the walk offers and how it ends, and the replies the table's rows
    ///     hold that the walk never offers.
    /// </summary>
    private static void AddStep(List<DetailRow> rows, BattlespireDialogueTalker talker, BattlespireTalkStep step)
    {
        var s = talker.Strings;
        rows.Add(TableRow(talker));
        string saycode;
        if (step.Line == 0)
        {
            saycode = step.Code;
        }
        else if (string.Equals(step.Saycode, step.Code, StringComparison.OrdinalIgnoreCase))
        {
            saycode = LineValue(step.Saycode, step.Line, s);
        }
        else
        {
            saycode = s.Format("Dialogue_Battlespire_FoundValue", step.Code, step.Saycode,
                step.Line.ToString(s.Culture));
        }

        rows.Add(new DetailRow(s.GetString("Dialogue_Battlespire_Detail_Saycode"), saycode));
        if (step.End != BattlespireTalkStepEnd.Missing)
        {
            rows.Add(new DetailRow(s.GetString("Dialogue_Battlespire_Detail_Voice"), VoiceWords(step, s)));
            rows.Add(new DetailRow(s.GetString("Dialogue_Battlespire_Detail_Replies"),
                step.Replies.Count.ToString(s.Culture)));
        }

        var walk = step.End switch
        {
            BattlespireTalkStepEnd.Hang => "Dialogue_Battlespire_Walk_Hang",
            BattlespireTalkStepEnd.PastFile => "Dialogue_Battlespire_Walk_PastFile",
            BattlespireTalkStepEnd.Missing => "Dialogue_Battlespire_Walk_Missing",
            _ => null
        };
        if (walk is not null)
        {
            rows.Add(new DetailRow(s.GetString("Dialogue_Battlespire_Detail_Walk"), s.GetString(walk)));
        }

        // The replies the stored rows hold that the walk never offers: lost to a line break, and the reply row with no
        // Replycode that ends the walk; one row, as both are what the game never offers here.
        var never = new List<string>();
        if (talker.LostReplies(step) is { Count: > 0 } lost)
        {
            never.Add(s.Format("Dialogue_Battlespire_Lost", string.Join(", ", lost)));
        }

        if (talker.NoCodeReply(step) is { } noCode)
        {
            never.Add(s.Format("Dialogue_Battlespire_Lost_NoCode", noCode.Cell(7), noCode.Line.ToString(s.Culture)));
        }

        if (never.Count > 0)
        {
            rows.Add(new DetailRow(s.GetString("Dialogue_Battlespire_Detail_Lost"), string.Join("; ", never)));
        }
    }

    /// <summary>The voice the game plays for a step, or why it plays none (the speaker box names it so too).</summary>
    /// <param name="step">The step.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The file name, or the words.</returns>
    internal static string VoiceWords(BattlespireTalkStep step, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(strings);
        if (step.Voice is { } voice)
        {
            return voice;
        }

        if (step.Narration)
        {
            return strings.GetString("Dialogue_Battlespire_Voice_Narration");
        }

        var silent = BattlespireTalkStep.SilentCodes.Any(code =>
            step.Code.StartsWith(code, StringComparison.OrdinalIgnoreCase));
        return silent
            ? strings.GetString("Dialogue_Battlespire_Voice_Silent")
            : strings.GetString("Dialogue_Battlespire_Voice_None");
    }

    /// <summary>One row per flag the checks name, each once, with what writes it and whether it is local.</summary>
    private static void AddFlags(List<DetailRow> rows, BattlespireDialogueTalker talker,
        IReadOnlyList<BattlespireTalkCheck> checks)
    {
        var s = talker.Strings;
        var seen = new HashSet<uint>();
        foreach (var flag in checks.SelectMany(static check => check.Flags))
        {
            if (!seen.Add(flag.Hash))
            {
                continue;
            }

            var writers = WriterWords(talker, flag.Hash, s);
            if (talker.Conversation.Declared.Any(name => BattlespireTalkText.Hash(name) == flag.Hash))
            {
                writers = s.Format("Dialogue_Battlespire_Flag_Local", writers);
            }

            rows.Add(new DetailRow(s.GetString("Dialogue_Battlespire_Detail_Flag"),
                s.Format("Dialogue_Battlespire_Flag_Value", flag.Text, writers)));
        }
    }

    /// <summary>What writes a flag: each writer the census found, or that nothing does.</summary>
    private static string WriterWords(BattlespireDialogueTalker talker, uint hash, IStringCatalog strings)
    {
        if (!talker.Install.Flags.TryGetValue(hash, out var flag) || flag.Sources.Count == 0)
        {
            return strings.GetString("Dialogue_Battlespire_Writer_None");
        }

        return string.Join("; ", flag.Sources.Select(source => source.Kind switch
        {
            BattlespireTalkFlagSourceKind.Reply => strings.Format("Dialogue_Battlespire_Writer_Reply", source.Name,
                source.File),
            BattlespireTalkFlagSourceKind.UnofferedReply => strings.Format("Dialogue_Battlespire_Writer_Unoffered",
                source.Name, source.File),
            BattlespireTalkFlagSourceKind.LevelObject => strings.Format("Dialogue_Battlespire_Writer_Object",
                OwnerWords(source.Name, source.Id, strings), source.File),
            BattlespireTalkFlagSourceKind.BuiltIn => strings.GetString("Dialogue_Battlespire_Writer_BuiltIn"),
            _ => strings.GetString("Dialogue_Battlespire_Writer_ForcedOff")
        }));
    }

    /// <summary>SET1 as a click reads it: the flag set, another line's first word, the later names never set.</summary>
    private static string SetWords(BattlespireTalkReply reply, IStringCatalog strings)
    {
        if (reply.SetPastFile)
        {
            return strings.GetString("Dialogue_Battlespire_Set_PastFile");
        }

        if (reply.Set is not { } set)
        {
            return strings.GetString("Dialogue_Battlespire_Set_None");
        }

        var words = set.FlagLine != set.Line
            ? strings.Format("Dialogue_Battlespire_Set_Other", set.Flag, set.FlagLine.ToString(strings.Culture))
            : strings.Format("Dialogue_Battlespire_Set_Flag", set.Flag);
        return set.Ignored.Count == 0
            ? words
            : strings.Format("Dialogue_Battlespire_Joined", words,
                strings.Format("Dialogue_Battlespire_Set_Ignored", string.Join(", ", set.Ignored)));
    }

    /// <summary>
    ///     A call as the Details say it: its stale verb kept only when the install's offered replies run that verb
    ///     (<paramref name="runVerbs" />, BattlespireDialoguePane.RunVerbsOf), since only then can the talk have left
    ///     its letters in the buffer; otherwise the call without it.
    /// </summary>
    /// <param name="call">The call.</param>
    /// <param name="runVerbs">The verbs the install's offered replies run.</param>
    /// <returns>The call to say.</returns>
    internal static BattlespireTalkVerbCall Shown(BattlespireTalkVerbCall call,
        IReadOnlySet<BattlespireTalkVerb> runVerbs)
    {
        ArgumentNullException.ThrowIfNull(call);
        ArgumentNullException.ThrowIfNull(runVerbs);
        return call.StaleVerb is { } stale && !runVerbs.Contains(stale) ? call with { StaleVerb = null } : call;
    }

    /// <summary>The action as a click runs it: the cell the game reads and its line, then each verb call.</summary>
    private static void AddAction(List<DetailRow> rows, BattlespireTalkReply reply,
        IReadOnlySet<BattlespireTalkVerb> runVerbs, IStringCatalog strings)
    {
        var action = reply.Action;
        var label = strings.GetString("Dialogue_Battlespire_Detail_Action");
        if (action.ReadsPastFile && action.Calls.Count == 0)
        {
            rows.Add(new DetailRow(label, strings.GetString("Dialogue_Battlespire_Action_PastFile")));
            return;
        }

        if (action.Calls.Count == 0 && action.Cell.Length == 0)
        {
            rows.Add(new DetailRow(label, strings.GetString("Dialogue_Battlespire_Action_None")));
            return;
        }

        var cell = strings.Format("Dialogue_Battlespire_Action_Cell", action.Cell,
            action.CellLine.ToString(strings.Culture));
        if (action.CellLine != reply.Line)
        {
            cell = strings.Format("Dialogue_Battlespire_Joined", cell,
                strings.Format("Dialogue_Battlespire_Action_Moved", action.CellLine.ToString(strings.Culture)));
        }

        rows.Add(new DetailRow(label, cell));
        foreach (var call in action.Calls)
        {
            rows.Add(new DetailRow(strings.GetString("Dialogue_Battlespire_Detail_Verb"),
                VerbWords(Shown(call, runVerbs), strings)));
        }

        // The rest of the cell where the chain stopped: a verb a one-word argument swallowed stands here, the verb
        // before it having read the AND as its second number (Teleport_0 AND Summon VM_2 never summons; doc 6.4).
        if (action.NotRun.Length > 0)
        {
            rows.Add(new DetailRow(strings.GetString("Dialogue_Battlespire_Detail_NotRun"),
                strings.Format("Dialogue_Battlespire_Action_NeverRun", action.NotRun)));
        }
    }

    /// <summary>Where the GoTo leads: END, a Saycode (or that no line holds it), or a random list with its chances.</summary>
    private static string GoToWords(BattlespireTopicDetail topic, IStringCatalog strings)
    {
        var goTo = topic.Reply!.GoTo;
        switch (goTo.Kind)
        {
            case BattlespireTalkGoToKind.End:
                return strings.GetString("Dialogue_Battlespire_GoTo_End");
            case BattlespireTalkGoToKind.Random:
                {
                    var entries = string.Join("; ", goTo.Entries.Select(entry => strings.Format(
                        "Dialogue_Battlespire_GoTo_Entry", entry.Range, EntryCode(topic.Talker, entry),
                        entry.Chances.ToString(strings.Culture))));
                    return goTo.Uncovered.Count == 0
                        ? entries
                        : strings.Format("Dialogue_Battlespire_Joined", entries,
                            strings.Format("Dialogue_Battlespire_GoTo_Uncovered",
                                goTo.Uncovered.Count.ToString(strings.Culture)));
                }

            default:
                return topic.Step is { End: not BattlespireTalkStepEnd.Missing }
                    ? goTo.Cell
                    : strings.Format("Dialogue_Battlespire_GoTo_NoLine", goTo.Cell);
        }
    }

    /// <summary>A random entry's code as the game copies it, or END.</summary>
    private static string EntryCode(BattlespireDialogueTalker talker, BattlespireTalkRandomEntry entry)
    {
        if (entry.End)
        {
            return "END";
        }

        return talker.Table.WordAt(entry.Code) is { } word ? System.Text.Encoding.Latin1.GetString(word) : "?";
    }

    /// <summary>What a verb's handler does with the call's arguments (READ 9.2).</summary>
    private static string Effect(BattlespireTalkVerb verb, BattlespireTalkVerbCall call, IStringCatalog strings)
    {
        var first = Argument(call.First, strings);
        var second = Argument(call.Second, strings);
        return verb switch
        {
            BattlespireTalkVerb.DropReadyWeapon => strings.GetString("Dialogue_Battlespire_Effect_DropReadyWeapon"),
            BattlespireTalkVerb.MonsterAttack or BattlespireTalkVerb.MonsterSeek =>
                strings.Format("Dialogue_Battlespire_Effect_State", 8.ToString(strings.Culture)),
            BattlespireTalkVerb.MonsterWander or BattlespireTalkVerb.MonsterFlee =>
                strings.Format("Dialogue_Battlespire_Effect_State", 14.ToString(strings.Culture)),
            BattlespireTalkVerb.MonsterWait =>
                strings.Format("Dialogue_Battlespire_Effect_State", 13.ToString(strings.Culture)),
            BattlespireTalkVerb.MonsterRally => strings.GetString("Dialogue_Battlespire_Effect_Rally"),
            BattlespireTalkVerb.HealthHalf => strings.GetString("Dialogue_Battlespire_Effect_HealthHalf"),
            BattlespireTalkVerb.Kill => strings.GetString("Dialogue_Battlespire_Effect_Kill"),
            BattlespireTalkVerb.PcTeam => strings.GetString("Dialogue_Battlespire_Effect_PcTeam"),
            BattlespireTalkVerb.PcTeamAll => strings.GetString("Dialogue_Battlespire_Effect_PcTeamAll"),
            BattlespireTalkVerb.Summon => strings.Format("Dialogue_Battlespire_Effect_Summon", first, second),
            BattlespireTalkVerb.CommandAll => strings.Format("Dialogue_Battlespire_Effect_CommandAll", first, second),
            BattlespireTalkVerb.Command => strings.Format("Dialogue_Battlespire_Effect_State", second),
            BattlespireTalkVerb.Put => strings.Format("Dialogue_Battlespire_Effect_Put", first, second),
            BattlespireTalkVerb.Drop => strings.Format("Dialogue_Battlespire_Effect_Drop", first, second),
            BattlespireTalkVerb.Take => strings.Format("Dialogue_Battlespire_Effect_Take", first, second),
            BattlespireTalkVerb.DialogLink => strings.Format("Dialogue_Battlespire_Effect_DialogLink", first),
            BattlespireTalkVerb.EndFrame => strings.GetString("Dialogue_Battlespire_Effect_EndFrame"),
            BattlespireTalkVerb.Teleport => TeleportWords(call.First, first, strings),
            _ => strings.GetString("Dialogue_Battlespire_Verb_Nothing")
        };
    }

    /// <summary>TELEPORT: hidden (arg1 0), hidden and back after arg1 seconds, or hidden with arg1 not known.</summary>
    private static string TeleportWords(BattlespireTalkArgument argument, string words, IStringCatalog strings)
    {
        if (argument.Kind != BattlespireTalkArgumentKind.Number)
        {
            return strings.Format("Dialogue_Battlespire_Effect_TeleportUnknown", words);
        }

        return argument.Value == 0
            ? strings.GetString("Dialogue_Battlespire_Effect_Teleport")
            : strings.Format("Dialogue_Battlespire_Effect_TeleportBack", words);
    }

    /// <summary>An argument as the parser leaves it: a number, a kind's two letters, a leftover, or past the file.</summary>
    private static string Argument(BattlespireTalkArgument argument, IStringCatalog strings)
    {
        return argument.Kind switch
        {
            BattlespireTalkArgumentKind.Number => argument.Value.ToString(strings.Culture),
            BattlespireTalkArgumentKind.KindCode when argument.Value >= 0 &&
                                                      argument.Value < BattlespireTalkVerbs.KindCodes.Count =>
                BattlespireTalkVerbs.KindCodes[argument.Value],
            BattlespireTalkArgumentKind.KindCode => argument.Value.ToString(strings.Culture),
            BattlespireTalkArgumentKind.Leftover => strings.GetString("Dialogue_Battlespire_Arg_Leftover"),
            _ => strings.GetString("Dialogue_Battlespire_Arg_PastFile")
        };
    }

    /// <summary>"SK1A1B, line 4".</summary>
    private static string LineValue(string code, int line, IStringCatalog strings) =>
        strings.Format("Dialogue_Battlespire_LineValue", code, line.ToString(strings.Culture));
}

using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Classic;
using Slfx77.Multitool.Core.Localization;
using DetailRow = BethesdaMultitool.Core.EsmView.Dialogue.DialogueRecordDetailBuilder.DetailRow;

namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>
///     The words of a Van Buren Dialogue view (VB-SCRIPTS): a row's note, conditions, count line and Details, a
///     topic's Details and a reply button's words. Conditions and actions are the script's own functions, named with
///     the calls their bodies make (<c>RC1_N2: IsDumbPC(), GetGlobal("04_Marie_Talk")</c>), never evaluated; a
///     function that only returns a constant is left out where it changes nothing (VanBurenDialogueCall).
/// </summary>
internal static class VanBurenDialogueWords
{
    /// <summary>The natives whose argument at a place is a string in the data block (measured on retail).</summary>
    private static readonly Dictionary<string, int[]> StringArguments = new(StringComparer.Ordinal)
    {
        ["GetGlobal"] = [0],
        ["SetGlobal"] = [0],
        ["SetCurrentNodeName"] = [0],
        ["SetNodeTextFunction"] = [0],
        ["RegisterReply"] = [2, 3]
    };

    /// <summary>The natives whose argument at a place is a one-based English.stf id (READ 1.5 and 1.6).</summary>
    private static readonly Dictionary<string, int[]> StringIdArguments = new(StringComparer.Ordinal)
    {
        ["A_FloatingSpeechText"] = [1],
        ["AddEntry"] = [0, 1],
        ["CloseTask"] = [0],
        ["DisplayStringRef"] = [0],
        ["FloatingSpeechText"] = [1],
        ["OpenTask"] = [0],
        ["RegisterNodeText"] = [0],
        ["RegisterReply"] = [1]
    };

    /// <summary>
    ///     A string as the view draws it: the color, italic, bold and underline codes (<c>{c255}</c>, <c>{i}</c>,
    ///     <c>{}</c>, <c>{ic255}</c>: a brace, lower-case letters, digits, a brace) left out; tokens such as
    ///     <c>&lt;CHARNAME&gt;</c> kept. Null stays null. Details keep the stored text.
    /// </summary>
    /// <param name="stored">The stored text, or null.</param>
    /// <returns>The shown text, or null.</returns>
    public static string? Shown(string? stored)
    {
        if (stored is null || !stored.Contains('{', StringComparison.Ordinal))
        {
            return stored;
        }

        var builder = new StringBuilder(stored.Length);
        var i = 0;
        while (i < stored.Length)
        {
            if (stored[i] == '{' && CodeEnd(stored, i) is { } end)
            {
                i = end + 1;
                continue;
            }

            builder.Append(stored[i]);
            i++;
        }

        return builder.ToString();
    }

    /// <summary>
    ///     A function named with the calls its body makes, in script terms ("RC1_N2: IsDumbPC()"), or its name alone
    ///     when it makes none.
    /// </summary>
    /// <param name="conversation">The conversation.</param>
    /// <param name="function">The function's name.</param>
    /// <returns>The words.</returns>
    public static string Describe(VanBurenDialogueConversation conversation, string function)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        ArgumentNullException.ThrowIfNull(function);
        var calls = conversation.Dialogue.CallsIn(function);
        if (calls.Count == 0)
        {
            return function;
        }

        var texts = calls.Select(call => CallText(conversation, call));
        return conversation.Strings.Format("Dialogue_VanBuren_Calls", function, string.Join(", ", texts));
    }

    /// <summary>
    ///     One call in script terms: <c>GetGlobal("04_Marie_Talk")</c>, <c>FloatingSpeechText(?, 950 "I like
    ///     dogs!", 5000)</c>; an argument that is no constant is "?", a string argument quoted, an id followed by its
    ///     shown text in one pair of quotes (<see cref="Unquoted" />: a line English.stf stores in its own pair, as it
    ///     stores 950, is not quoted twice).
    /// </summary>
    /// <param name="conversation">The conversation.</param>
    /// <param name="call">The call.</param>
    /// <returns>The words.</returns>
    public static string CallText(VanBurenDialogueConversation conversation, VanBurenSmallCall call)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        ArgumentNullException.ThrowIfNull(call);
        var textPlaces = call.Native ? StringArguments.GetValueOrDefault(call.Name) : null;
        var idPlaces = call.Native ? StringIdArguments.GetValueOrDefault(call.Name) : null;
        var parts = new List<string>(call.Arguments.Count);
        for (var i = 0; i < call.Arguments.Count; i++)
        {
            if (call.Arguments[i] is not { } value)
            {
                parts.Add("?");
                continue;
            }

            var number = value.ToString(CultureInfo.InvariantCulture);
            if (textPlaces is not null && Array.IndexOf(textPlaces, i) >= 0 &&
                conversation.Dialogue.Script.ReadString(value) is { } text)
            {
                parts.Add("\"" + text + "\"");
            }
            else if (idPlaces is not null && Array.IndexOf(idPlaces, i) >= 0 &&
                     Shown(conversation.Text(value)) is { Length: > 0 } line)
            {
                parts.Add(number + " \"" + ClassicRecordNaming.Summarize(Unquoted(line), 40) + "\"");
            }
            else
            {
                parts.Add(number);
            }
        }

        return call.Name + "(" + string.Join(", ", parts) + ")";
    }

    /// <summary>
    ///     A shown line on one line, without the pair of quote marks that wraps it whole, so that a call's own pair is
    ///     not drawn twice (look 147's A2): English.stf stores 495 of its 3,281 lines so, 950 <c>"I like dogs!"</c>
    ///     among them (measured 2026-12-03). The pair comes off before the line is cut to 40 characters, so a long
    ///     line is cut inside the call's quotes and still closes with one; a line that only starts or only ends with a
    ///     quote keeps it.
    /// </summary>
    /// <param name="line">The shown line.</param>
    /// <returns>The line without its wrapping quotes.</returns>
    private static string Unquoted(string line)
    {
        var one = ClassicRecordNaming.OneLine(line);
        return one.Length >= 2 && one[0] == '"' && one[^1] == '"' ? one[1..^1] : one;
    }

    /// <summary>
    ///     An event's condition lines: "Otherwise" first when it lies in an else part, then each condition that does
    ///     not always hold, in script terms, or saying it never holds.
    /// </summary>
    /// <param name="happening">The event.</param>
    /// <param name="conversation">The conversation.</param>
    /// <returns>The lines.</returns>
    public static List<ConditionLine> ConditionLines(VanBurenDialogueEvent happening,
        VanBurenDialogueConversation conversation)
    {
        ArgumentNullException.ThrowIfNull(happening);
        ArgumentNullException.ThrowIfNull(conversation);
        var strings = conversation.Strings;
        var lines = new List<ConditionLine>();
        if (happening.Otherwise)
        {
            lines.Add(new ConditionLine([new PhrasePart(strings.GetString("Dialogue_VanBuren_When_Otherwise"))],
                null));
        }

        foreach (var condition in happening.ShownConditions)
        {
            lines.Add(condition.NeverHolds
                ? new ConditionLine(
                    [new PhrasePart(strings.Format("Dialogue_VanBuren_When_Never", condition.Name))], null)
                : new ConditionLine([new PhrasePart(Describe(conversation, condition.Name), null, true)], null));
        }

        return lines;
    }

    /// <summary>A row's note: a line whose text is missing, a node with no line, where a link leads.</summary>
    /// <param name="line">The row.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The note, or null.</returns>
    public static string? Note(VanBurenDialogueLine line, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(strings);
        var conversation = line.Conversation;
        switch (line.Kind)
        {
            case VanBurenLineKind.Line when line.Event is { } happening:
                return TextNote(conversation, happening.StringId, strings);
            case VanBurenLineKind.Empty:
                return strings.GetString("Dialogue_VanBuren_Note_NoLine");
            case VanBurenLineKind.Link or VanBurenLineKind.End when line.Event is { } way:
                return WayNote(conversation, line.Node, way, strings);
            case VanBurenLineKind.Missing:
                return MissingNote(conversation, line.Link, strings);
            default:
                return null;
        }
    }

    /// <summary>The count line over the shown rows of one kind.</summary>
    /// <param name="kind">The first shown row's kind.</param>
    /// <param name="count">How many rows are shown.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The count line, or empty.</returns>
    public static string CountLine(VanBurenLineKind kind, int count, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        var number = count.ToString(strings.Culture);
        return kind switch
        {
            VanBurenLineKind.Line when count == 1 => strings.GetString("Dialogue_VanBuren_Count_LineOne"),
            VanBurenLineKind.Line => strings.Format("Dialogue_VanBuren_Count_Lines", number),
            VanBurenLineKind.Link or VanBurenLineKind.End when count == 1 =>
                strings.GetString("Dialogue_VanBuren_Count_LinkOne"),
            VanBurenLineKind.Link or VanBurenLineKind.End => strings.Format("Dialogue_VanBuren_Count_Links", number),
            _ => string.Empty
        };
    }

    /// <summary>The count line's Info note: how the rows were read and ordered.</summary>
    /// <param name="kind">The first shown row's kind.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The note, or null.</returns>
    public static string? OrderNote(VanBurenLineKind kind, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return kind switch
        {
            VanBurenLineKind.Line or VanBurenLineKind.Empty => strings.GetString("Dialogue_VanBuren_Order_Lines"),
            VanBurenLineKind.Link or VanBurenLineKind.End => strings.GetString("Dialogue_VanBuren_Order_Links"),
            _ => null
        };
    }

    /// <summary>A row's Details.</summary>
    /// <param name="line">The row.</param>
    /// <returns>The rows.</returns>
    public static List<DetailRow> LineRows(VanBurenDialogueLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var conversation = line.Conversation;
        var strings = conversation.Strings;
        var rows = new List<DetailRow> { ConversationRow(conversation) };
        switch (line.Kind)
        {
            case VanBurenLineKind.Line or VanBurenLineKind.Empty:
                if (line.Node is { } node)
                {
                    rows.Add(new DetailRow(strings.GetString("Dialogue_VanBuren_Detail_Node"), NodeWords(node,
                        strings)));
                }

                if (line.Event is { } happening)
                {
                    AddString(rows, conversation, happening.StringId);
                    AddEvent(rows, conversation, happening);
                }

                if (line.Node is { } owner)
                {
                    foreach (var action in owner.Actions.Where(static call => !call.DoesNothing))
                    {
                        rows.Add(new DetailRow(strings.GetString("Dialogue_VanBuren_Detail_NodeAction"),
                            Describe(conversation, action.Name)));
                    }
                }

                break;
            case VanBurenLineKind.Link or VanBurenLineKind.End:
                rows.Add(new DetailRow(strings.GetString("Dialogue_VanBuren_Detail_Way"),
                    line.Place.ToString(strings.Culture)));
                if (line.Link is { } link)
                {
                    rows.Add(new DetailRow(strings.GetString("Dialogue_VanBuren_Detail_Link"), link.Function));
                }

                if (line.Event is { } way)
                {
                    rows.Add(new DetailRow(strings.GetString("Dialogue_VanBuren_Detail_LeadsTo"),
                        WayWords(conversation, line.Node, way)));
                    AddEvent(rows, conversation, way);
                }

                break;
            default:
                if (line.Link is { Function.Length: > 0 } missing)
                {
                    rows.Add(new DetailRow(strings.GetString("Dialogue_VanBuren_Detail_Link"), missing.Function));
                }

                break;
        }

        return rows;
    }

    /// <summary>A topic's Details: its conversation, its templates, and what the start or the node is.</summary>
    /// <param name="topic">The topic.</param>
    /// <returns>The rows.</returns>
    public static List<DetailRow> TopicRows(VanBurenDialogueTopic topic)
    {
        ArgumentNullException.ThrowIfNull(topic);
        if (topic.Kind == VanBurenTopicKind.Reply)
        {
            return ReplyRows(topic);
        }

        var conversation = topic.Conversation;
        var strings = conversation.Strings;
        var dialogue = conversation.Dialogue;
        var rows = new List<DetailRow> { ConversationRow(conversation) };
        foreach (var template in conversation.Templates)
        {
            rows.Add(new DetailRow(strings.GetString("Dialogue_VanBuren_Detail_Template"), template.EditorId,
                template.FormId));
        }

        if (topic.Kind == VanBurenTopicKind.Start)
        {
            rows.Add(new DetailRow(strings.GetString("Dialogue_VanBuren_Detail_EnteredBy"),
                dialogue.HasStart
                    ? strings.Format("Dialogue_VanBuren_Detail_EnteredByValue", string.Join(", ", dialogue.StartCalls))
                    : strings.GetString("Dialogue_VanBuren_Note_NoStart")));
            if (dialogue.NodeNumbered(1) is not null && !dialogue.IsCalled(1))
            {
                rows.Add(new DetailRow(strings.GetString("Dialogue_VanBuren_Detail_StartNode"),
                    strings.GetString("Dialogue_VanBuren_Detail_StartNodeValue")));
            }

            return rows;
        }

        if (topic.Node is not { } node)
        {
            return rows;
        }

        rows.Add(new DetailRow(strings.GetString("Dialogue_VanBuren_Detail_Node"), NodeWords(node, strings)));
        if (node.ReplyFunction is { } replyFunction)
        {
            rows.Add(new DetailRow(strings.GetString("Dialogue_VanBuren_Detail_ReplyFunction"), replyFunction));
        }

        rows.Add(new DetailRow(strings.GetString("Dialogue_VanBuren_Detail_Lines"),
            node.Lines.Count.ToString(strings.Culture)));
        rows.Add(new DetailRow(strings.GetString("Dialogue_VanBuren_Detail_Replies"),
            node.Replies.Count.ToString(strings.Culture)));
        foreach (var action in node.Actions.Where(static call => !call.DoesNothing))
        {
            rows.Add(new DetailRow(strings.GetString("Dialogue_VanBuren_Detail_NodeAction"),
                Describe(conversation, action.Name)));
        }

        return rows;
    }

    /// <summary>
    ///     A reply's Details: the node offering it, its number, string, conditions, action and link, the link's own
    ///     actions when the reply steps straight into its node, and where it leads.
    /// </summary>
    /// <param name="topic">The reply's topic.</param>
    /// <returns>The rows.</returns>
    public static List<DetailRow> ReplyRows(VanBurenDialogueTopic topic)
    {
        ArgumentNullException.ThrowIfNull(topic);
        var conversation = topic.Conversation;
        var strings = conversation.Strings;
        var rows = new List<DetailRow> { ConversationRow(conversation) };
        if (topic.Node is { } node)
        {
            rows.Add(new DetailRow(strings.GetString("Dialogue_VanBuren_Detail_OfferedBy"), NodeWords(node,
                strings)));
        }

        if (topic.Reply is not { } reply)
        {
            return rows;
        }

        var registration = reply.Registration;
        if (registration.ReplyNumber is { } number)
        {
            rows.Add(new DetailRow(strings.GetString("Dialogue_VanBuren_Detail_Reply"),
                number.ToString(strings.Culture)));
        }

        AddString(rows, conversation, registration.StringId);
        foreach (var condition in registration.ShownConditions)
        {
            rows.Add(new DetailRow(strings.GetString("Dialogue_VanBuren_Detail_Condition"),
                condition.NeverHolds
                    ? strings.Format("Dialogue_VanBuren_When_Never", condition.Name)
                    : Describe(conversation, condition.Name)));
        }

        if (reply.Action is { DoesNothing: false } action)
        {
            rows.Add(new DetailRow(strings.GetString("Dialogue_VanBuren_Detail_Action"),
                Describe(conversation, action.Name)));
            AddRefusals(rows, conversation, [action]);
        }

        if (reply.Link.Function.Length > 0)
        {
            rows.Add(new DetailRow(strings.GetString("Dialogue_VanBuren_Detail_Link"), reply.Link.Function));
        }

        var opened = reply.Link.DirectNode is { } direct ? conversation.Dialogue.NodeNumbered(direct) : null;

        // A reply that steps straight into its node shows no row of its link, so the link's own actions are here
        // (retail: 1 of 992, 00 Frank's LA1_R1_N2 sets 00_Talked_Frank).
        if (opened is not null && reply.Link.Alternatives is [var step])
        {
            var linkActions = step.ShownActions.ToList();
            foreach (var linkAction in linkActions)
            {
                rows.Add(new DetailRow(strings.GetString("Dialogue_VanBuren_Detail_Action"),
                    Describe(conversation, linkAction.Name)));
            }

            AddRefusals(rows, conversation, linkActions);
        }

        string leads;
        if (opened is not null)
        {
            leads = NodeWords(opened, strings);
        }
        else if (reply.Link.AlwaysEnds)
        {
            leads = strings.GetString("Dialogue_VanBuren_Ends");
        }
        else
        {
            leads = strings.Format("Dialogue_VanBuren_Choice_Ways",
                reply.Link.Alternatives.Count.ToString(strings.Culture));
        }

        rows.Add(new DetailRow(strings.GetString("Dialogue_VanBuren_Detail_LeadsTo"), leads));
        return rows;
    }

    /// <summary>
    ///     The words a reply button draws after its text: the names of its conditions that do not always hold, and
    ///     where it leads when that is no single node ("When: RC1_N2; ends the conversation"); null for none.
    /// </summary>
    /// <param name="topic">The reply's topic.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The words, or null.</returns>
    public static string? ReplyWords(VanBurenDialogueTopic topic, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(topic);
        ArgumentNullException.ThrowIfNull(strings);
        if (topic.Reply is not { } reply)
        {
            return null;
        }

        var names = reply.Registration.ShownConditions.Select(static call => call.Name).ToList();
        var when = names.Count > 0 ? strings.Format("Dialogue_VanBuren_Choice_When", string.Join(", ", names)) : null;
        string? where = null;
        if (reply.Link.AlwaysEnds)
        {
            where = strings.GetString("Dialogue_VanBuren_Choice_Ends");
        }
        else if (reply.Link.DirectNode is null)
        {
            where = strings.Format("Dialogue_VanBuren_Choice_Ways",
                reply.Link.Alternatives.Count.ToString(strings.Culture));
        }

        if (when is not null && where is not null)
        {
            return strings.Format("Dialogue_VanBuren_Choice_Join", when, where);
        }

        return when ?? where;
    }

    /// <summary>
    ///     The calls among <paramref name="actions" /> (one level: the natives their bodies call) that F3.exe refuses
    ///     for their argument count (VanBurenSmallNatives).
    /// </summary>
    /// <param name="conversation">The conversation.</param>
    /// <param name="actions">The actions.</param>
    /// <returns>The refused calls.</returns>
    public static List<VanBurenSmallCall> Refusals(VanBurenDialogueConversation conversation,
        IEnumerable<VanBurenDialogueCall> actions)
    {
        ArgumentNullException.ThrowIfNull(conversation);
        ArgumentNullException.ThrowIfNull(actions);
        var refused = new List<VanBurenSmallCall>();
        foreach (var action in actions)
        {
            refused.AddRange(conversation.Dialogue.CallsIn(action.Name).Where(VanBurenSmallNatives.IsRefused));
        }

        return refused;
    }

    /// <summary>The end of a code at <paramref name="start" />: lower-case letters, digits, a brace; or null.</summary>
    private static int? CodeEnd(string text, int start)
    {
        var i = start + 1;
        while (i < text.Length && char.IsAsciiLetterLower(text[i]))
        {
            i++;
        }

        while (i < text.Length && char.IsAsciiDigit(text[i]))
        {
            i++;
        }

        return i < text.Length && text[i] == '}' ? i : null;
    }

    private static string? TextNote(VanBurenDialogueConversation conversation, int? id, IStringCatalog strings)
    {
        if (id is not { } value)
        {
            return strings.GetString("Dialogue_VanBuren_Note_NoId");
        }

        var text = conversation.Text(value);
        var number = value.ToString(strings.Culture);
        if (text is null)
        {
            return strings.Format("Dialogue_VanBuren_Note_PastTable", number);
        }

        return Shown(text) is { Length: > 0 } ? null : strings.Format("Dialogue_VanBuren_Note_EmptyString", number);
    }

    /// <summary>A way on's note: where it leads, and that the game refuses a call its actions make.</summary>
    private static string WayNote(VanBurenDialogueConversation conversation, VanBurenDialogueNode? target,
        VanBurenDialogueEvent way, IStringCatalog strings)
    {
        string where;
        if (way.Kind == VanBurenDialogueEventKind.End)
        {
            where = strings.GetString("Dialogue_VanBuren_Note_Ends");
        }
        else if (target is not null)
        {
            where = strings.Format("Dialogue_VanBuren_Note_LeadsTo", target.Function, conversation.NodeTitle(target));
        }
        else
        {
            where = strings.Format("Dialogue_VanBuren_Note_LeadsToMissing",
                "N" + (way.Node ?? 0).ToString(CultureInfo.InvariantCulture));
        }

        return Refusals(conversation, way.ShownActions).Count > 0
            ? strings.Format("Dialogue_VanBuren_Note_WithRefused", where)
            : where;
    }

    private static string MissingNote(VanBurenDialogueConversation conversation, VanBurenDialogueLink? link,
        IStringCatalog strings)
    {
        if (link is null)
        {
            return strings.GetString(conversation.Dialogue.HasStart
                ? "Dialogue_VanBuren_Note_StartCallsNothing"
                : "Dialogue_VanBuren_Note_NoStart");
        }

        return link.Exists
            ? strings.Format("Dialogue_VanBuren_Note_EmptyLink", link.Function)
            : strings.Format("Dialogue_VanBuren_Note_NoLinkFunction", link.Function);
    }

    private static DetailRow ConversationRow(VanBurenDialogueConversation conversation)
    {
        return new DetailRow(conversation.Strings.GetString("Dialogue_VanBuren_Detail_Conversation"),
            conversation.Key, conversation.RecordFormId);
    }

    private static string NodeWords(VanBurenDialogueNode node, IStringCatalog strings)
    {
        return node.Label is { Length: > 0 } label
            ? strings.Format("Dialogue_VanBuren_Value_Node", node.Function, label)
            : node.Function;
    }

    private static string WayWords(VanBurenDialogueConversation conversation, VanBurenDialogueNode? node,
        VanBurenDialogueEvent way)
    {
        var strings = conversation.Strings;
        if (way.Kind == VanBurenDialogueEventKind.End)
        {
            return strings.GetString("Dialogue_VanBuren_Ends");
        }

        return node is not null
            ? NodeWords(node, strings)
            : "N" + (way.Node ?? 0).ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>A string id's row (linked to its VSTF record when there is one) and its stored text.</summary>
    private static void AddString(List<DetailRow> rows, VanBurenDialogueConversation conversation, int? id)
    {
        if (id is not { } value)
        {
            return;
        }

        var strings = conversation.Strings;
        var text = conversation.Text(value);
        rows.Add(new DetailRow(strings.GetString("Dialogue_VanBuren_Detail_String"),
            value.ToString(strings.Culture), conversation.StringFormId(value)));
        if (text is { Length: > 0 } && !string.Equals(text, Shown(text), StringComparison.Ordinal))
        {
            rows.Add(new DetailRow(strings.GetString("Dialogue_VanBuren_Detail_Stored"), text));
        }
    }

    /// <summary>An event's conditions and actions, and the calls of its actions the game refuses.</summary>
    private static void AddEvent(List<DetailRow> rows, VanBurenDialogueConversation conversation,
        VanBurenDialogueEvent happening)
    {
        var strings = conversation.Strings;
        foreach (var condition in happening.ShownConditions)
        {
            rows.Add(new DetailRow(strings.GetString("Dialogue_VanBuren_Detail_Condition"),
                condition.NeverHolds
                    ? strings.Format("Dialogue_VanBuren_When_Never", condition.Name)
                    : Describe(conversation, condition.Name)));
        }

        var actions = happening.ShownActions.ToList();
        foreach (var action in actions)
        {
            rows.Add(new DetailRow(strings.GetString("Dialogue_VanBuren_Detail_Action"),
                Describe(conversation, action.Name)));
        }

        AddRefusals(rows, conversation, actions);
    }

    private static void AddRefusals(List<DetailRow> rows, VanBurenDialogueConversation conversation,
        IEnumerable<VanBurenDialogueCall> actions)
    {
        var strings = conversation.Strings;
        foreach (var call in Refusals(conversation, actions))
        {
            var expected = VanBurenSmallNatives.CheckedArgumentCount(call.Name) ?? 0;
            rows.Add(new DetailRow(strings.GetString("Dialogue_VanBuren_Detail_Refused"),
                strings.Format("Dialogue_VanBuren_Detail_RefusedValue", CallText(conversation, call),
                    expected.ToString(strings.Culture), (call.ArgumentCount ?? 0).ToString(strings.Culture))));
        }
    }
}

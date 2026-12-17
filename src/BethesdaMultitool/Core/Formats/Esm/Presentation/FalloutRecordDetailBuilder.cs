using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Fallout.Dialogue;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Utils;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation;

/// <summary>
///     The Records panel's and <c>show</c>'s view of a Fallout (1997) or Fallout 2 (1998) install's script
///     (<c>FSCR</c>), message-file (<c>FMSG</c>) and prototype (<c>FPRO</c>) records (F12-SCRIPT-RECORDS). It gets the
///     record, the collection and the resolver, and no mount: what it needs of the install it reads back from the
///     records (<see cref="FalloutRecordListingContext" />).
///     <list type="bullet">
///         <item>
///             A SCRIPT: Identity (its file, layer and size, or that no layer ships it; its <c>SCRIPTS.LST</c> lines as
///             stored, or that none names it; its message files as links, by the list rule); Conversation (the
///             conversation reader's reading of its one script: an "Open in the Dialogue tab" row when a reply or
///             option is reached, which is when the Dialogue tab shows it, its steps, its procedures with a line and
///             how many are reached, those nothing reaches by name, its floating lines outside steps and its
///             message-window lines; or why it has none); Carried by (the prototypes whose script word names one of its
///             lines, as links; placed objects are named in the Dialogue tab, which reads the maps); Procedures (each
///             by name: handler, a line reached or not, its arguments, a shared or missing body); Messages (each
///             constant list and message its reply, option, float and message-window calls name, once, in code order,
///             with its text by the list rule: none for a script no line names); Listing (the statement listing
///             <c>export scripts</c> writes, cut at <see cref="ListingLines" /> lines with a line saying how many
///             more). The script is decoded HERE, once per view, from the bytes its record keeps; the install's load
///             reads those bytes and decodes nothing. COST: the Records panel builds the view on the UI thread when the
///             record is selected (its property factory, cached per tree node); the opt-in benchmark
///             FalloutInstallRecordsRetailTests.TheViewCostOfTheScripts times it for every script of the Fallout 2 CD,
///             the largest (BHRNDDST, 485,492 bytes) by name, and no figure is measured yet.
///         </item>
///         <item>
///             A MESSAGE FILE: Identity (file, folder, layer, size, entries, repeated numbers, entries with a speech
///             field, and for a DIALOG file the scripts whose list it is, as links), then Lines: every entry in file
///             order: its number (a repeated number's later copies <c>113 (2nd)</c>) and, for an entry with a speech
///             field, that field beside the number (<c>101, speech tw_101</c>), never in the text, since 142 Fallout
///             and 331 Fallout 2 texts begin with a bracket themselves; its text on one line. The model holds every
///             entry and <c>show</c> prints them all; the Records panel draws a list 100 rows a page, with a filter
///             over the whole list: 4 Fallout and 9 Fallout 2 files pass 1,000 (COMBATAI 4,587, NCPROSTI 1,273).
///         </item>
///         <item>
///             A PROTOTYPE: Identity (its stored fields as <c>FalloutRecordSource</c> keeps them, under their own
///             names, the kind and the material by theirs), then an item's or a critter's statistics
///             (<see cref="FalloutPrototypeStatSections" />), then Script: the script its word's low 24 bits name
///             (a 0-based <c>SCRIPTS.LST</c> line) as a link to its record, and the stored word with its type byte and
///             line.
///         </item>
///     </list>
///     Every word is a catalog entry (Records_Fallout_*); the Records model's words are English, as <c>show</c>
///     resolves them with no preference (<see cref="QuestStageFlagNames" />'s rule).
/// </summary>
internal static class FalloutRecordDetailBuilder
{
    /// <summary>The most lines of a statement listing the view holds; the rest are counted.</summary>
    internal const int ListingLines = 2_000;

    /// <summary>The prototype's stored script word (<c>FalloutRecordSource</c>'s field).</summary>
    internal const string PrototypeScriptField = "Script";

    private static readonly Lazy<IStringCatalog> RecordModelWords =
        new(() => ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US")));

    /// <summary>
    ///     The <c>show</c> lookup: the Fallout record of one of the three types with the FormID, or else the EditorID
    ///     (ignoring case). False for any other game, and when no such record matches.
    /// </summary>
    /// <param name="records">The loaded records.</param>
    /// <param name="resolver">The names of the records.</param>
    /// <param name="formId">The FormID, or null.</param>
    /// <param name="editorId">The EditorID, or null.</param>
    /// <param name="model">The view.</param>
    /// <returns>True when a record was built.</returns>
    internal static bool TryBuildForLookup(
        RecordCollection records, FormIdResolver resolver, uint? formId, string? editorId,
        out RecordDetailModel? model)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(resolver);
        model = null;
        if (!IsFallout(records))
        {
            return false;
        }

        var record = records.GenericRecords.FirstOrDefault(candidate => IsViewed(candidate) &&
            ((formId.HasValue && candidate.FormId == formId.Value) ||
             (!string.IsNullOrEmpty(editorId) &&
              string.Equals(candidate.EditorId, editorId, StringComparison.OrdinalIgnoreCase))));
        return record is not null && TryBuild(record, records, resolver, out model);
    }

    /// <summary>The view of a record, in the Records model's words; false for another game or type.</summary>
    /// <param name="record">The record.</param>
    /// <param name="records">The collection it was loaded in.</param>
    /// <param name="resolver">The names of the records.</param>
    /// <param name="model">The view.</param>
    /// <returns>True when the record is one of the three types of a Fallout or Fallout 2 install.</returns>
    internal static bool TryBuild(
        GenericEsmRecord record, RecordCollection? records, FormIdResolver resolver, out RecordDetailModel? model)
    {
        return TryBuild(record, records, resolver, RecordModelWords.Value, out model);
    }

    /// <summary>The view of a record in a given catalog's words; false for another game or type.</summary>
    /// <param name="record">The record.</param>
    /// <param name="records">The collection it was loaded in.</param>
    /// <param name="resolver">The names of the records.</param>
    /// <param name="strings">The catalog of the words.</param>
    /// <param name="model">The view.</param>
    /// <returns>True when the record is one of the three types of a Fallout or Fallout 2 install.</returns>
    internal static bool TryBuild(
        GenericEsmRecord record, RecordCollection? records, FormIdResolver resolver, IStringCatalog strings,
        out RecordDetailModel? model)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(strings);
        model = null;
        if (records is null || !IsFallout(records) || !IsViewed(record))
        {
            return false;
        }

        var context = FalloutRecordListingContext.Of(records);
        var sections = record.RecordType switch
        {
            FalloutScriptRecordSource.RecordType => ScriptSections(record, records, context, resolver, strings),
            FalloutMessageRecordSource.RecordType => MessageSections(record, context, resolver, strings),
            _ => PrototypeSections(record, records.Game, context, resolver, strings)
        };
        model = new RecordDetailModel
        {
            RecordSignature = record.RecordType,
            FormId = record.FormId,
            EditorId = record.EditorId,
            DisplayName = record.FullName,
            Sections = sections
        };
        return true;
    }

    /// <summary>
    ///     A statement listing cut at <paramref name="maximumLines" /> lines, then one comment line saying how many
    ///     more there are and that <c>export scripts</c> writes them all; a listing within the bound, unchanged.
    /// </summary>
    /// <param name="listing">The listing (LF line ends, a final LF).</param>
    /// <param name="maximumLines">The most lines kept.</param>
    /// <param name="strings">The catalog of the words.</param>
    /// <returns>The listing as shown.</returns>
    internal static string Cut(string listing, int maximumLines, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(listing);
        ArgumentNullException.ThrowIfNull(strings);
        var lines = listing.Split('\n');
        var total = lines.Length > 0 && lines[^1].Length == 0 ? lines.Length - 1 : lines.Length;
        if (total <= maximumLines)
        {
            return listing;
        }

        var more = (total - maximumLines).ToString("N0", strings.Culture);
        return string.Join('\n', lines.Take(maximumLines)) + "\n" +
               strings.Format("Records_Fallout_ListingCut", more) + "\n";
    }

    private static bool IsFallout(RecordCollection records)
    {
        return records.Game is BethesdaGame.Fallout1 or BethesdaGame.Fallout2;
    }

    private static bool IsViewed(GenericEsmRecord record)
    {
        return record.RecordType is FalloutScriptRecordSource.RecordType or FalloutMessageRecordSource.RecordType
            or FalloutRecordSource.PrototypeRecordType;
    }

    private static List<RecordDetailSection> ScriptSections(
        GenericEsmRecord record, RecordCollection records, FalloutRecordListingContext context,
        FormIdResolver resolver, IStringCatalog s)
    {
        var sections = new List<RecordDetailSection>();
        var lines = FalloutScriptRecordSource.ListLinesOf(record)
            .Select(line => context.List.Entries[line.Line])
            .ToList();
        var path = record.Fields.GetValueOrDefault(FalloutScriptRecordSource.FileField) as string ?? "";
        var identity = new List<RecordDetailEntry>
        {
            RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_File"),
                record.Fields.GetValueOrDefault(FalloutScriptRecordSource.ShippedField) is false
                    ? s.Format("Records_Fallout_NotShipped", path)
                    : path)
        };
        AddLayerAndSize(identity, record, FalloutScriptRecordSource.LayerField, FalloutScriptRecordSource.BytesField,
            s);
        if (lines.Count == 0)
        {
            identity.Add(RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_ListLines"),
                s.GetString("Records_Fallout_Unlisted")));
        }
        else
        {
            identity.Add(ListEntry(s.GetString("Records_Fallout_ListLines"), [
                .. lines.Select(line => new RecordDetailListItem
                {
                    Label = s.Format("Records_Fallout_ListLine", line.Line.ToString(s.Culture),
                        line.ListNumber.ToString(s.Culture)),
                    Value = line.Text.Trim()
                })
            ]));
            identity.Add(ListEntry(s.GetString("Records_Fallout_MessageFiles"), [
                .. lines.Select(line => MessageFileItem(context, line.ListNumber, s))
            ]));
        }

        if (record.Fields.GetValueOrDefault(FalloutScriptRecordSource.IdCollidesWithField) is string other)
        {
            identity.Add(RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_IdNote"),
                s.Format("Records_Fallout_IdNoteValue", other)));
        }

        if (record.Fields.GetValueOrDefault(FalloutScriptRecordSource.CodeOmittedField) is string omitted)
        {
            identity.Add(RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_Code"), OmittedWords(omitted, s)));
        }

        sections.Add(Section(s.GetString("Records_Fallout_Section_Identity"), identity));

        var code = FalloutScriptRecordSource.CodeOf(record);
        FalloutScriptFile? file = null;
        string? listing = null;
        if (code is not null)
        {
            var name = EnginePath.FileName(path);
            if (FalloutScriptFile.TryParse(code, name, records.Game, out var parsed, out var error))
            {
                file = parsed;
                listing = FalloutScriptListing.Write(parsed, context.ListingContext);
            }
            else
            {
                listing = FalloutScriptListing.WriteUnread(name, records.Game, code.Length, error);
            }
        }

        FalloutConversation? conversation = null;
        if (file is not null && FalloutScriptRecordSource.StemOf(record) is { Length: > 0 } stem)
        {
            try
            {
                conversation = FalloutConversationReader.Read(file, stem, context.ConversationContext(s));
            }
            catch (Exception failure) when (failure is InvalidDataException or InvalidOperationException
                                                 or ArgumentException)
            {
                sections.Add(Section(s.GetString("Records_Fallout_Section_Conversation"),
                [
                    RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_Conversation"),
                        s.Format("Records_Fallout_ConversationNotRead", failure.Message))
                ]));
            }
        }

        if (conversation is not null)
        {
            sections.Add(Section(s.GetString("Records_Fallout_Section_Conversation"),
                ConversationEntries(record, conversation, s)));
        }

        if (lines.Count > 0)
        {
            sections.Add(Section(s.GetString("Records_Fallout_Section_CarriedBy"),
                CarrierEntries(records, lines, resolver, s)));
        }

        if (file is not null)
        {
            sections.Add(Section(s.GetString("Records_Fallout_Section_Procedures"),
            [
                ListEntry(s.GetString("Records_Fallout_Section_Procedures"), ProcedureItems(file, conversation, s))
            ]));
            var messages = MessageItems(file, lines.Count > 0, context, s);
            if (messages.Count > 0)
            {
                sections.Add(Section(s.GetString("Records_Fallout_Section_Messages"),
                    [ListEntry(s.GetString("Records_Fallout_Section_Messages"), messages)]));
            }
        }

        if (listing is not null)
        {
            sections.Add(Section(s.GetString("Records_Fallout_Section_Listing"),
            [
                new RecordDetailEntry
                {
                    Kind = RecordDetailEntryKind.CodeBlock,
                    Label = s.GetString("Records_Fallout_Listing"),
                    Value = Cut(listing, ListingLines, s)
                }
            ]));
        }

        return sections;
    }

    private static List<RecordDetailEntry> ConversationEntries(
        GenericEsmRecord record, FalloutConversation conversation, IStringCatalog s)
    {
        var entries = new List<RecordDetailEntry>();
        if (conversation.HasConversation)
        {
            // The Dialogue tab shows exactly the scripts with a reached reply or option (FalloutDialogueView), and
            // registers this link for the script's first step when it is built.
            entries.Add(new RecordDetailEntry
            {
                Kind = RecordDetailEntryKind.Scalar,
                Label = s.GetString("Quest_OpenInDialogue"),
                LinkedFormId = FalloutScriptRecordIds.DialogueLinkOf(record.FormId),
                OpensInDialogue = true
            });
            entries.Add(RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_Steps"),
                s.Format("Records_Fallout_StepsValue", conversation.Steps.Count.ToString(s.Culture))));
        }
        else
        {
            entries.Add(RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_Conversation"),
                s.GetString(conversation.HasReplyOrOption
                    ? "Records_Fallout_NoConversationReached"
                    : "Records_Fallout_NoConversationCalls")));
        }

        if (conversation.ProceduresWithLine.Count > 0)
        {
            var withLine = conversation.ProceduresWithLine.Count;
            entries.Add(RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_LineProcedures"),
                s.Format("Records_Fallout_LineProceduresValue", withLine.ToString(s.Culture),
                    (withLine - conversation.NotReached.Count).ToString(s.Culture))));
            if (conversation.NotReached.Count > 0)
            {
                entries.Add(RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_NotReached"),
                    string.Join(", ", conversation.NotReached)));
            }
        }

        if (conversation.FloatsOutsideSteps > 0)
        {
            entries.Add(RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_Floats"),
                conversation.FloatsOutsideSteps.ToString(s.Culture)));
        }

        if (conversation.MessageWindowLines > 0)
        {
            entries.Add(RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_MessageWindow"),
                conversation.MessageWindowLines.ToString(s.Culture)));
        }

        return entries;
    }

    private static List<RecordDetailEntry> CarrierEntries(
        RecordCollection records, IReadOnlyList<FalloutScriptListEntry> lines, FormIdResolver resolver,
        IStringCatalog s)
    {
        var named = lines.Select(static line => line.Line).ToHashSet();
        var prototypes = records.GenericRecords
            .Where(candidate => candidate.RecordType == FalloutRecordSource.PrototypeRecordType &&
                                candidate.Fields.GetValueOrDefault(PrototypeScriptField) is uint word &&
                                named.Contains((int)(word & ClassicFormIdScheme.MaxIndex)))
            .OrderBy(static prototype => prototype.FormId)
            .Select(prototype => new RecordDetailListItem
            {
                Label = NameOf(prototype, resolver),
                Value = $"0x{prototype.FormId:X8}",
                LinkedFormId = prototype.FormId
            })
            .ToList();
        var entries = new List<RecordDetailEntry>();
        if (prototypes.Count > 0)
        {
            entries.Add(ListEntry(s.GetString("Records_Fallout_Prototypes"), prototypes));
        }
        else
        {
            entries.Add(RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_Prototypes"),
                s.GetString("Records_Fallout_NoPrototypes")));
        }

        entries.Add(RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_PlacedObjects"),
            s.GetString("Records_Fallout_PlacedObjectsValue")));
        return entries;
    }

    private static List<RecordDetailListItem> ProcedureItems(
        FalloutScriptFile file, FalloutConversation? conversation, IStringCatalog s)
    {
        HashSet<int> withLine = conversation is null ? [] : [.. conversation.ProceduresWithLine];
        var items = new List<RecordDetailListItem>(file.Procedures.Count);
        foreach (var procedure in file.Procedures)
        {
            var words = new List<string>();
            if (FalloutScriptReach.IsHandler(file, procedure.Name))
            {
                words.Add(s.GetString("Records_Fallout_Procedure_Handler"));
            }

            if (procedure.SharesBodyWith is { } owner)
            {
                words.Add(s.Format("Records_Fallout_Procedure_Shares", file.ProcedureName(owner)));
            }
            else if (!procedure.HasBody)
            {
                words.Add(s.GetString("Records_Fallout_Procedure_NoBody"));
            }

            if (procedure.ArgumentCount > 0)
            {
                words.Add(s.Format("Records_Fallout_Procedure_Arguments", procedure.ArgumentCount.ToString(s.Culture)));
            }

            if (conversation is not null && withLine.Contains(procedure.Index))
            {
                words.Add(s.GetString(conversation.Reach.Reached.Contains(procedure.Index)
                    ? "Records_Fallout_Procedure_LineReached"
                    : "Records_Fallout_Procedure_LineNotReached"));
            }

            items.Add(new RecordDetailListItem
            {
                Label = file.ProcedureName(procedure.Index),
                Value = string.Join(", ", words)
            });
        }

        return items;
    }

    /// <summary>
    ///     The messages a script names with constants, each (list, number) once, in procedure and code order: its
    ///     gsay_reply and gsay_message (list, message), gsay_option (list, message), giq_option (list and message after
    ///     the Intelligence gate), and the message_str(list, message) of a float_msg's or display_msg's text. A text is
    ///     given only for a script SCRIPTS.LST names, by the list rule, as the listing gives it: an unlisted script's
    ///     list numbers name other scripts' files.
    /// </summary>
    private static List<RecordDetailListItem> MessageItems(
        FalloutScriptFile file, bool listed, FalloutRecordListingContext context, IStringCatalog s)
    {
        var seen = new HashSet<(int List, int Number)>();
        var items = new List<RecordDetailListItem>();
        for (var index = 1; index < file.Procedures.Count; index++)
        {
            if (!FalloutScriptEvents.OwnsBody(file, index))
            {
                continue;
            }

            foreach (var scriptEvent in FalloutScriptEvents.Of(file, file.Procedures[index]))
            {
                if (MessageArguments(scriptEvent) is not { } pair || pair.List is not { } listArgument ||
                    pair.Number is not { } numberArgument || !listArgument.TryGetInteger(out var list) ||
                    !numberArgument.TryGetInteger(out var number) || !seen.Add((list, number)))
                {
                    continue;
                }

                items.Add(new RecordDetailListItem
                {
                    Label = s.Format("Records_Fallout_MessageRef", list.ToString(s.Culture),
                        number.ToString(s.Culture)),
                    Value = MessageText(list, number, listed, context, s)
                });
            }
        }

        return items;
    }

    /// <summary>The list and message expressions of an event that names a message, or null.</summary>
    private static (FalloutScriptExpression? List, FalloutScriptExpression? Number)? MessageArguments(
        FalloutScriptEvent scriptEvent)
    {
        switch (scriptEvent.Kind)
        {
            case FalloutScriptEventKind.Line:
            case FalloutScriptEventKind.Option:
                // giq_option pushes the Intelligence gate first; the other three calls start with the list.
                var first = scriptEvent.Value == FalloutScriptEvents.IntelligenceOptionValue ? 1 : 0;
                return (FalloutScriptEvents.ArgumentOf(scriptEvent, first),
                    FalloutScriptEvents.ArgumentOf(scriptEvent, first + 1));
            case FalloutScriptEventKind.Float:
            case FalloutScriptEventKind.MessageWindow:
                // float_msg (object, text, type) and display_msg (text): the text as message_str(list, message).
                var text = FalloutScriptEvents.ArgumentOf(scriptEvent,
                    scriptEvent.Kind == FalloutScriptEventKind.Float ? 1 : 0);
                if (text is not { Kind: FalloutScriptExpressionKind.Opcode, Arguments.Count: 2 } ||
                    text.Value != FalloutScriptEvents.MessageStringValue)
                {
                    return null;
                }

                return (text.Arguments[0], text.Arguments[1]);
            default:
                return null;
        }
    }

    private static string MessageText(
        int list, int number, bool listed, FalloutRecordListingContext context, IStringCatalog s)
    {
        if (!listed)
        {
            return s.GetString("Records_Fallout_MessageUnlisted");
        }

        if (context.MessagesFor(list) is not { } messages)
        {
            return s.Format("Records_Fallout_MessageNoFile", list.ToString(s.Culture));
        }

        return messages.Find(number) is { } text
            ? ClassicRecordNaming.OneLine(text)
            : s.Format("Records_Fallout_MessageNotInFile", EnginePath.FileName(messages.Name));
    }

    private static List<RecordDetailSection> MessageSections(
        GenericEsmRecord record, FalloutRecordListingContext context, FormIdResolver resolver, IStringCatalog s)
    {
        var identity = new List<RecordDetailEntry>
        {
            RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_File"),
                record.Fields.GetValueOrDefault(FalloutMessageRecordSource.FileField) as string),
            RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_Folder"),
                record.Fields.GetValueOrDefault(FalloutMessageRecordSource.FolderField) as string)
        };
        AddLayerAndSize(identity, record, FalloutMessageRecordSource.LayerField,
            FalloutMessageRecordSource.BytesField, s);
        if (record.Fields.GetValueOrDefault(FalloutMessageRecordSource.EntriesField) is int count)
        {
            identity.Add(RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_Entries"), count.ToString(s.Culture)));
        }

        if (record.Fields.GetValueOrDefault(FalloutMessageRecordSource.RepeatedNumbersField) is string repeated)
        {
            identity.Add(RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_Repeated"),
                s.Format("Records_Fallout_RepeatedValue", repeated)));
        }

        if (record.Fields.GetValueOrDefault(FalloutMessageRecordSource.SpeechEntriesField) is int speech)
        {
            identity.Add(RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_SpeechEntries"),
                speech.ToString(s.Culture)));
        }

        if (record.Fields.GetValueOrDefault(FalloutMessageRecordSource.IdCollidesWithField) is string other)
        {
            identity.Add(RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_IdNote"),
                s.Format("Records_Fallout_IdNoteValue", other)));
        }

        var scripts = ScriptsOfMessageFile(record, context, resolver, s);
        if (scripts.Count > 0)
        {
            identity.Add(ListEntry(s.GetString("Records_Fallout_MessageListOf"), scripts));
        }

        var lines = new List<RecordDetailListItem>();
        foreach (var (key, value) in record.Fields)
        {
            if (key.Length == 0 || !char.IsAsciiDigit(key[0]) || value is not string text ||
                key.EndsWith(FalloutMessageRecordSource.SpeechSuffix, StringComparison.Ordinal))
            {
                continue;
            }

            // The speech field goes beside the number, never into the text: a text may begin with a bracket itself.
            var speechValue = record.Fields.GetValueOrDefault(key + FalloutMessageRecordSource.SpeechSuffix);
            lines.Add(new RecordDetailListItem
            {
                Label = speechValue is string { Length: > 0 } speechName
                    ? s.Format("Records_Fallout_SpeechLabel", key, speechName)
                    : key,
                Value = ClassicRecordNaming.OneLine(text)
            });
        }

        return
        [
            Section(s.GetString("Records_Fallout_Section_Identity"), identity),
            Section(s.GetString("Records_Fallout_Section_Lines"),
                [ListEntry(s.GetString("Records_Fallout_Section_Lines"), lines)])
        ];
    }

    /// <summary>
    ///     The scripts whose message list a DIALOG file is (each <c>SCRIPTS.LST</c> line naming its stem), as links
    ///     with their list numbers; none for another folder's file.
    /// </summary>
    private static List<RecordDetailListItem> ScriptsOfMessageFile(
        GenericEsmRecord record, FalloutRecordListingContext context, FormIdResolver resolver, IStringCatalog s)
    {
        var items = new List<RecordDetailListItem>();
        if (record.Fields.GetValueOrDefault(FalloutMessageRecordSource.FolderField) is not string folder ||
            !string.Equals(folder, "DIALOG", StringComparison.OrdinalIgnoreCase) ||
            record.FullName is not { Length: > 4 } name)
        {
            return items;
        }

        var stem = name[..^FalloutMessageRecordSource.Extension.Length];
        foreach (var line in context.List.LinesOf(stem))
        {
            if (context.ScriptRecordForLine(line.Line) is not { } script)
            {
                continue;
            }

            items.Add(new RecordDetailListItem
            {
                Label = NameOf(script, resolver),
                Value = s.Format("Records_Fallout_MessageListItem", line.ListNumber.ToString(s.Culture)),
                LinkedFormId = script.FormId
            });
        }

        return items;
    }

    private static List<RecordDetailSection> PrototypeSections(
        GenericEsmRecord record, BethesdaGame game, FalloutRecordListingContext context, FormIdResolver resolver,
        IStringCatalog s)
    {
        var identity = new List<RecordDetailEntry>();
        var family = record.Fields.GetValueOrDefault("Family");
        foreach (var (key, value) in record.Fields)
        {
            if (key == "ExtendedFlags")
            {
                identity.Add(PrototypeExtendedFlags(record, value, s));
            }
            else if (key is not (PrototypeScriptField or FalloutRecordSource.StatisticsField
                     or FalloutRecordSource.AiPacketNameField))
            {
                identity.Add(FalloutPrototypeStatSections.KindOrMaterial(key, value, family, context) ??
                             RecordDetailHelpers.Scalar(key, Convert.ToString(value, CultureInfo.InvariantCulture)));
            }
        }

        var sections = new List<RecordDetailSection>
        {
            Section(s.GetString("Records_Fallout_Section_Identity"), identity)
        };
        sections.AddRange(FalloutPrototypeStatSections.Of(record, game, context, s));
        if (!record.Fields.TryGetValue(PrototypeScriptField, out var stored))
        {
            // Tiles and misc carry no script field at all (FalloutRecordSource keeps the absence).
            return sections;
        }

        var label = s.GetString("Records_Fallout_Script");
        if (stored is not uint word)
        {
            sections.Add(Section(s.GetString("Records_Fallout_Section_Script"),
                [RecordDetailHelpers.Scalar(label, s.GetString("Records_Fallout_ScriptNone"))]));
            return sections;
        }

        var line = (int)(word & ClassicFormIdScheme.MaxIndex);
        var script = context.ScriptRecordForLine(line);
        sections.Add(Section(s.GetString("Records_Fallout_Section_Script"),
        [
            script is not null
                ? new RecordDetailEntry
                {
                    Kind = RecordDetailEntryKind.Link,
                    Label = label,
                    Value = NameOf(script, resolver),
                    LinkedFormId = script.FormId
                }
                : RecordDetailHelpers.Scalar(label,
                    s.Format("Records_Fallout_ScriptLineUnnamed", line.ToString(s.Culture))),
            RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_ScriptWord"),
                s.Format("Records_Fallout_ScriptWordValue", $"0x{word:X8}",
                    (word >> 24).ToString(s.Culture), line.ToString(s.Culture)))
        ]));
        return sections;
    }

    private static RecordDetailEntry PrototypeExtendedFlags(GenericEsmRecord record, object? value, IStringCatalog s)
    {
        var label = s.GetString("Records_Fallout_ExtendedFlags");
        var code = Convert.ToString(value, CultureInfo.InvariantCulture);
        // FalloutRecordSource preserves the prototype's big-endian word as an eight-digit hex string.
        // The separate subtype-2 action is implicit and supplies no stored flag to label.
        const uint useOnTarget = 0x00001000;
        if (record.Fields.GetValueOrDefault("Family") is not "Item" || code is not { Length: 10 } ||
            !code.StartsWith("0x", StringComparison.Ordinal) ||
            !uint.TryParse(code.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var flags) ||
            (flags & useOnTarget) == 0)
        {
            return RecordDetailHelpers.Scalar(label, code);
        }

        var remaining = flags & ~useOnTarget;
        var meaning = remaining == 0 ? s.GetString("Records_Fallout_UseOnTarget")
            : s.Format("Records_Fallout_UseOnTargetOtherBits", ClassicRecordViewBuilder.Hex(remaining));
        return RecordDetailHelpers.CodedScalar(label, code, meaning);
    }

    private static RecordDetailListItem MessageFileItem(
        FalloutRecordListingContext context, int listNumber, IStringCatalog s)
    {
        var label = s.Format("Records_Fallout_MessageList", listNumber.ToString(s.Culture));
        if (context.MessageRecordFor(listNumber) is { } file)
        {
            return new RecordDetailListItem
            {
                Label = label,
                Value = file.FullName ?? $"0x{file.FormId:X8}",
                LinkedFormId = file.FormId
            };
        }

        var path = context.List.MessageFileFor(listNumber);
        return new RecordDetailListItem
        {
            Label = label,
            Value = s.Format("Records_Fallout_MessageFileMissing", path is null ? "" : EnginePath.FileName(path))
        };
    }

    /// <summary>
    ///     A record's name as a link shows it: its own name, else its EditorID (a classic install's resolver holds no
    ///     names of its synthesized records), else what the resolver knows, else its FormID.
    /// </summary>
    private static string NameOf(GenericEsmRecord record, FormIdResolver resolver)
    {
        return record.FullName ?? record.EditorId ?? resolver.GetBestNameWithRefChain(record.FormId) ??
            $"0x{record.FormId:X8}";
    }

    private static void AddLayerAndSize(
        List<RecordDetailEntry> identity, GenericEsmRecord record, string layerField, string bytesField,
        IStringCatalog s)
    {
        if (record.Fields.GetValueOrDefault(layerField) is string layer)
        {
            identity.Add(RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_Layer"), layer));
        }

        if (record.Fields.GetValueOrDefault(bytesField) is int bytes)
        {
            identity.Add(RecordDetailHelpers.Scalar(s.GetString("Records_Fallout_Size"),
                s.Format("Records_Fallout_SizeValue", bytes.ToString("N0", s.Culture))));
        }
    }

    private static string OmittedWords(string omitted, IStringCatalog s)
    {
        return omitted switch
        {
            nameof(FalloutScriptRecordSource.CodeOmission.ScriptBound) => s.Format("Records_Fallout_CodeScriptBound",
                FalloutScriptFile.MaximumFileBytes.ToString("N0", s.Culture)),
            nameof(FalloutScriptRecordSource.CodeOmission.InstallBound) => s.Format("Records_Fallout_CodeInstallBound",
                FalloutScriptRecordSource.MaximumCodeBytes.ToString("N0", s.Culture)),
            _ => s.GetString("Records_Fallout_CodeUnreadable")
        };
    }

    private static RecordDetailSection Section(string title, List<RecordDetailEntry> entries)
    {
        return new RecordDetailSection { Title = title, Entries = entries };
    }

    private static RecordDetailEntry ListEntry(string label, List<RecordDetailListItem> items)
    {
        return new RecordDetailEntry
        {
            Kind = RecordDetailEntryKind.List,
            Label = label,
            Items = items,
            ExpandByDefault = items.Count <= 8
        };
    }
}

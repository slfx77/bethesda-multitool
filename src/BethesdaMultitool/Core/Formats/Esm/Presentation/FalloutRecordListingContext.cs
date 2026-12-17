using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Formats.Fallout.Dialogue;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.Formats.Esm.Presentation;

/// <summary>
///     What a Fallout or Fallout 2 install's records know of its scripts, read back from the records alone (the record
///     view gets the record, the collection and the resolver, and no mount): its <c>SCRIPTS.LST</c>, rebuilt from the
///     lines its script records keep (<see cref="FalloutScriptRecordSource.ListLinesOf(RecordCollection)" />; every
///     line that names a script stands on a record, shipped or not, so the list answers as the file does), and its
///     message files by the list rule, rebuilt from their records
///     (<see cref="FalloutMessageRecordSource.MessagesOf" />). A listing written with <see cref="ListingContext" /> is
///     the one <c>export scripts</c> writes with the install's context
///     (<see cref="FalloutScriptInstall.ListingContext" />); a conversation read with
///     <see cref="ConversationContext" /> has the steps, reach and counts the Dialogue tab's has (only the condition
///     words' names, read from the game's files there, stay numbers here: counts do not depend on them). The
///     prototypes' statistics take their names from the game's own message files the same way
///     (<see cref="GameMessage" />), and the ammunition of a weapon its record (<see cref="PrototypeRecord" />).
/// </summary>
internal sealed class FalloutRecordListingContext
{
    private readonly Dictionary<string, GenericEsmRecord> _messageRecords;
    private readonly Dictionary<string, FalloutMessageFile?> _gameMessages = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, FalloutMessageFile?> _messages = [];
    private readonly Dictionary<uint, GenericEsmRecord> _prototypeRecords;
    private readonly Dictionary<uint, GenericEsmRecord> _scriptRecords;

    private FalloutRecordListingContext(
        FalloutScriptList list, Dictionary<string, GenericEsmRecord> messageRecords,
        Dictionary<uint, GenericEsmRecord> scriptRecords, Dictionary<uint, GenericEsmRecord> prototypeRecords)
    {
        List = list;
        _messageRecords = messageRecords;
        _scriptRecords = scriptRecords;
        _prototypeRecords = prototypeRecords;
    }

    /// <summary>The install's <c>SCRIPTS.LST</c>, read back from its script records.</summary>
    public FalloutScriptList List { get; }

    /// <summary>What a listing knows: the list and the message files.</summary>
    public FalloutScriptListingContext ListingContext => new() { List = List, Messages = MessagesFor };

    /// <summary>The context of a collection's Fallout records.</summary>
    /// <param name="records">The records of a Fallout or Fallout 2 install.</param>
    /// <returns>The context.</returns>
    public static FalloutRecordListingContext Of(RecordCollection records)
    {
        ArgumentNullException.ThrowIfNull(records);
        var messageRecords = new Dictionary<string, GenericEsmRecord>(StringComparer.OrdinalIgnoreCase);
        var scriptRecords = new Dictionary<uint, GenericEsmRecord>();
        var prototypeRecords = new Dictionary<uint, GenericEsmRecord>();
        foreach (var record in records.GenericRecords)
        {
            if (record.RecordType == FalloutMessageRecordSource.RecordType &&
                record.Fields.GetValueOrDefault(FalloutMessageRecordSource.FileField) is string path)
            {
                messageRecords.TryAdd(path, record);
            }
            else if (record.RecordType == FalloutScriptRecordSource.RecordType)
            {
                scriptRecords.TryAdd(record.FormId, record);
            }
            else if (record.RecordType == FalloutRecordSource.PrototypeRecordType)
            {
                prototypeRecords.TryAdd(record.FormId, record);
            }
        }

        // One install's records give each line once; a collection holding two installs' records keeps the first.
        var lines = FalloutScriptRecordSource.ListLinesOf(records)
            .GroupBy(static line => line.Line)
            .Select(static group => group.First());
        return new FalloutRecordListingContext(FalloutScriptList.FromLines(lines), messageRecords, scriptRecords,
            prototypeRecords);
    }

    /// <summary>
    ///     What the conversation reader knows here: the list and the message files; the names from the game's files are
    ///     not read (the condition words keep their numbers) and no map is known.
    /// </summary>
    /// <param name="strings">The catalog of the reader's words.</param>
    /// <returns>The context.</returns>
    public FalloutConversationContext ConversationContext(IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return new FalloutConversationContext
        {
            List = List,
            Messages = MessagesFor,
            Strings = strings
        };
    }

    /// <summary>
    ///     The message file of a list number by the list rule, from its record; null when none is shipped.
    /// </summary>
    /// <param name="listNumber">A message list number, 1-based.</param>
    /// <returns>The file.</returns>
    public FalloutMessageFile? MessagesFor(int listNumber)
    {
        if (_messages.TryGetValue(listNumber, out var cached))
        {
            return cached;
        }

        var messages = MessageRecordFor(listNumber) is { } record
            ? FalloutMessageRecordSource.MessagesOf(record)
            : null;
        _messages[listNumber] = messages;
        return messages;
    }

    /// <summary>A message of one of the game's own files, from its record; null when there is none.</summary>
    /// <param name="file">The file's name under <c>TEXT\ENGLISH\GAME</c>, such as <c>PROTO.MSG</c>.</param>
    /// <param name="number">The message's number.</param>
    /// <returns>The text.</returns>
    public string? GameMessage(string file, int number)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (!_gameMessages.TryGetValue(file, out var messages))
        {
            messages = _messageRecords.GetValueOrDefault(
                FalloutMessageRecordSource.TextDirectory + @"\GAME\" + file) is { } record
                ? FalloutMessageRecordSource.MessagesOf(record)
                : null;
            _gameMessages[file] = messages;
        }

        return messages?.Find(number);
    }

    /// <summary>The record of a prototype, or null when the install ships none.</summary>
    /// <param name="protoId">The prototype id as another prototype stores it: family byte, then list line.</param>
    /// <returns>The record.</returns>
    public GenericEsmRecord? PrototypeRecord(uint protoId)
    {
        var domain = FalloutRecordSource.PrototypeDomainBase + (protoId >> 24);
        return _prototypeRecords.GetValueOrDefault((domain << 24) | (protoId & ClassicFormIdScheme.MaxIndex));
    }

    /// <summary>The message-file record of a list number by the list rule, or null when none is shipped.</summary>
    /// <param name="listNumber">A message list number, 1-based.</param>
    /// <returns>The record.</returns>
    public GenericEsmRecord? MessageRecordFor(int listNumber)
    {
        return List.MessageFileFor(listNumber) is { } path ? _messageRecords.GetValueOrDefault(path) : null;
    }

    /// <summary>
    ///     The script record a 0-based <c>SCRIPTS.LST</c> line names (a prototype's or a map's script word), or null
    ///     when the line names none: its stem's record, whose FormID is the stem's FIRST line's list number.
    /// </summary>
    /// <param name="line">A 0-based line.</param>
    /// <returns>The record.</returns>
    public GenericEsmRecord? ScriptRecordForLine(int line)
    {
        if (line < 0 || line >= List.Entries.Count || List.Entries[line].Stem.Length == 0)
        {
            return null;
        }

        var first = List.LinesOf(List.Entries[line].Stem)[0];
        return _scriptRecords.GetValueOrDefault(FalloutScriptRecordIds.Listed(first.ListNumber));
    }
}

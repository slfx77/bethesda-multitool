using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;

/// <summary>
///     Where a memory dump's INFO and DIAL came from: the runtime structs, the TESConversationData pointer, the topic's
///     runtime name string and the INFO's result scripts recovered from the plugin file bytes mapped in the dump. It
///     reads only a <see cref="DumpMemoryView" />, so the CLI (a parse's context) and the Dialogue tab (the session it
///     keeps) inspect the same way.
/// </summary>
internal sealed class DialogueProvenanceInspector
{
    private readonly DumpMemoryView _view;

    internal DialogueProvenanceInspector(
        RecordParserContext context,
        IEnumerable<DialogueRecord> dialogues)
        : this(DumpMemoryView.From(context), dialogues)
    {
    }

    /// <summary>
    ///     An inspector over <paramref name="view" />, its TES-file segments calibrated from
    ///     <paramref name="dialogues" /> (every INFO with both a raw-record and a TES-file offset).
    /// </summary>
    internal DialogueProvenanceInspector(
        DumpMemoryView view,
        IEnumerable<DialogueRecord> dialogues)
    {
        ArgumentNullException.ThrowIfNull(view);
        _view = view;
        TesFileSegments = DialogueTesFileScriptRecovery.CalibrateSegments(
            dialogues,
            view.MinidumpInfo);
    }

    internal IReadOnlyList<DialogueTesFileMappingSegment> TesFileSegments { get; }

    internal DialogueInfoProvenanceReport InspectInfo(DialogueRecord dialogue, bool includeHex = false)
    {
        var runtimeStructBytes = ReadBytes(
            dialogue.RuntimeStructOffset > 0 ? dialogue.RuntimeStructOffset : null,
            RuntimeDialogueLayouts.InfoLayout.StructSize);

        uint? conversationDataPointer = null;
        long? conversationDataOffset = null;
        byte[]? conversationDataBytes = null;

        if (runtimeStructBytes is { Length: >= 76 })
        {
            var pointer =
                BinaryUtils.ReadUInt32BE(runtimeStructBytes, RuntimeDialogueLayouts.InfoConversationDataPtrOffset);
            if (pointer != 0)
            {
                conversationDataPointer = pointer;
                conversationDataOffset = _view.MinidumpInfo?.VirtualAddressToFileOffset(pointer);
                conversationDataBytes = includeHex ? ReadBytes(conversationDataOffset, 24) : null;
            }
        }

        return new DialogueInfoProvenanceReport
        {
            Dialogue = dialogue,
            TesFileSegments = TesFileSegments,
            ResultScriptRecovery = DialogueTesFileScriptRecovery.TryRecover(
                _view,
                TesFileSegments,
                dialogue.TesFileOffset,
                dialogue.FormId,
                dialogue.EditorId,
                includeHex),
            RuntimeStructBytes = runtimeStructBytes,
            ConversationDataPointer = conversationDataPointer,
            ConversationDataOffset = conversationDataOffset,
            ConversationDataBytes = conversationDataBytes
        };
    }

    internal DialogTopicProvenanceReport InspectTopic(DialogTopicRecord topic, bool _includeHex = false)
    {
        var runtimeStructBytes = ReadBytes(
            topic.RuntimeStructOffset > 0 ? topic.RuntimeStructOffset : null,
            RuntimeDialogueLayouts.DialStructSize);
        uint? stringPointer = null;
        ushort? stringLength = null;
        long? stringOffset = null;
        byte[]? stringBytes = null;
        var decodedText = topic.FullName;

        if (runtimeStructBytes is { Length: >= 50 })
        {
            stringPointer = BinaryUtils.ReadUInt32BE(runtimeStructBytes, RuntimeDialogueLayouts.DialFullNameOffset);
            stringLength = BinaryUtils.ReadUInt16BE(runtimeStructBytes, RuntimeDialogueLayouts.DialFullNameOffset + 4);

            if (stringPointer is > 0 && stringLength is > 0)
            {
                stringOffset = _view.MinidumpInfo?.VirtualAddressToFileOffset(stringPointer.Value);
                stringBytes = ReadBytes(stringOffset, stringLength.Value);
                if (stringBytes is { Length: > 0 })
                {
                    decodedText = EsmStringUtils.ValidateAndDecodeAscii(stringBytes, stringBytes.Length) ?? decodedText;
                }
            }
        }

        return new DialogTopicProvenanceReport
        {
            Topic = topic,
            RuntimeStructBytes = runtimeStructBytes,
            StringPointer = stringPointer,
            StringLength = stringLength,
            StringOffset = stringOffset,
            StringBytes = stringBytes,
            DecodedText = decodedText
        };
    }

    private byte[]? ReadBytes(long? fileOffset, int count)
    {
        var accessor = _view.Accessor;
        if (fileOffset is not >= 0 || accessor == null || fileOffset.Value + count > _view.FileSize)
        {
            return null;
        }

        var bytes = new byte[count];
        try
        {
            accessor.ReadArray(fileOffset.Value, bytes, 0, count);
            return bytes;
        }
        catch
        {
            return null;
        }
    }
}

using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>Identity within the opened Dialogue view. PartIndex is an ordinal, regardless of stored voice numbers.</summary>
internal readonly record struct DialogueLineKey(uint Row, int PartIndex, uint? ChosenSpeaker);

internal enum DialogueSpeakerTitleKind { Name, Role, Unknown }

internal sealed record DialogueSpeakerCard(DialogueLineKey Key, DialogueSpeakerTitleKind Kind, DocumentText Title,
    uint? SpeakerRecordFormId);

internal static class DialogueSpeakerCards
{
    /// <summary>Projects the identity independently of the availability or preparation of any media.</summary>
    internal static DialogueSpeakerCard For(DialogueRecord info, ResponseRow row, int partIndex,
        IStringCatalog strings, Func<uint, bool> canOpenRecord)
    {
        var key = new DialogueLineKey(info.FormId, partIndex, null);
        if (info.Classic?.SpeakerRoleKey is { } role)
        {
            return new(key, DialogueSpeakerTitleKind.Role, DocumentText.Resource(role), null);
        }

        uint? record = row.SpeakerFormId is { } id && canOpenRecord(id) ? id : null;
        var title = row.Speaker;
        return info.Classic is { HasSpeakerIdentity: false } || string.IsNullOrWhiteSpace(title) ||
               title == strings.GetString("Dialogue_Speaker_Unnamed") ||
               (info.SpeakerFormId is { } raw && title == $"0x{raw:X8}")
            ? new(key, DialogueSpeakerTitleKind.Unknown, DocumentText.Resource("Dialogue_Speaker_Unnamed"), record)
            : new(key, DialogueSpeakerTitleKind.Name, DocumentText.Raw(title), record);
    }
}

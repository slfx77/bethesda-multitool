using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using Slfx77.Multitool.Core.Localization;
using DetailRow = BethesdaMultitool.Core.EsmView.Dialogue.DialogueRecordDetailBuilder.DetailRow;

namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>
///     One TEMPLATE.DAT entry a town conversation menu answers with (<c>DialogTopicRecord.Classic</c>; ArenaTownTalk).
///     Public so the public record can hold it; its members are internal and it has no constructor parameters, as
///     ArenaDialogueTopic.
/// </summary>
public sealed class ArenaTownTalkTopic : ClassicDialogueTopic
{
    /// <summary>The menu the entry answers.</summary>
    internal ArenaTownTalkMenu Menu { get; init; }

    /// <summary>The entry and when the game chooses it.</summary>
    internal ArenaTownTalkEntry Entry { get; init; } = null!;

    /// <summary>The catalog the topic's rows are written in.</summary>
    internal IStringCatalog Strings { get; init; } = null!;

    /// <summary>The entry's key as TEMPLATE.DAT writes it.</summary>
    internal string EntryKey => $"#{Entry.Key:D4}";

    internal string Title => Entry switch
    {
        { NameKey: { } name } => Strings.Format(Entry.TitleKey, Strings.GetString(name)),
        { Number: { } number } => Strings.Format(Entry.TitleKey, number),
        _ => Strings.GetString(Entry.TitleKey)
    };

    /// <summary>When the game chooses the entry.</summary>
    internal string When => Entry.Number is { } number
        ? Strings.Format(Entry.WhenKey, number)
        : Strings.GetString(Entry.WhenKey);

    internal override bool PlayerSpeaks => false;
    internal override string? PickerDetail() => null;

    internal override List<DetailRow> StepDetails() =>
    [
        new(Strings.GetString("ClassicRecord_Source"), ArenaTemplateDat.FileName),
        new(Strings.GetString("Dialogue_Arena_Town_Entry"), EntryKey),
        new(Strings.GetString("Dialogue_Arena_Town_Asked"), Strings.GetString(ArenaTownTalk.MenuKey(Menu))),
        new(Strings.GetString("Dialogue_Arena_Town_When"), When)
    ];

    internal override List<DetailRow> ChoiceDetails(ClassicDialogueLine? source) => [];

    internal override string? ChoiceWords(TopicDialogueNode linked, InfoDialogueNode source, IStringCatalog strings) =>
        null;
}

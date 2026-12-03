using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using Slfx77.Multitool.Core.Localization;
using DetailRow = BethesdaMultitool.Core.EsmView.Dialogue.DialogueRecordDetailBuilder.DetailRow;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     A listed script menu or the answer reached by one of its options (<c>DialogTopicRecord.Classic</c>). Public so
///     the public record can hold it; its members are internal and it has no constructor parameters, so the reflective
///     walkers and the model-graph populator, which build every concrete ClassicDialogueTopic, neither read its members
///     nor need its arguments (as DaggerfallDialogueTopic and ArenaDialogueTopic).
/// </summary>
public sealed class RedguardDialogueTopic : ClassicDialogueTopic
{
    /// <summary>The script menu the topic lists, or the menu whose option it answers.</summary>
    internal RedguardTalkMenu Menu { get; init; } = null!;

    /// <summary>The option the topic answers; null for the listed menu itself.</summary>
    internal RedguardTalkChoice? Choice { get; init; }

    /// <summary>The catalog the topic's rows are written in.</summary>
    internal IStringCatalog Strings { get; init; } = null!;

    internal bool ReturnsToMenu { get; set; }

    // The displayed option is a menu caption. Only a player-line instruction identifies spoken player text.
    internal override bool PlayerSpeaks => false;
    internal override string? PickerDetail() => null;

    internal override List<DetailRow> StepDetails()
    {
        List<DetailRow> rows =
        [
            new(Strings.GetString("Dialogue_Redguard_Map"), Menu.Map),
            new(Strings.GetString("Dialogue_Redguard_Actor"), Menu.Actor, Menu.ActorRecordId),
            new(Strings.GetString("Dialogue_Redguard_MenuOffset"), Offset(Menu.Offset))
        ];
        rows.AddRange(ChoiceDetails(null));
        return rows;
    }

    internal override List<DetailRow> ChoiceDetails(ClassicDialogueLine? source)
    {
        if (Choice is null)
        {
            return [];
        }
        List<DetailRow> rows =
        [
            new(Strings.GetString("Dialogue_Redguard_OptionTag"), Choice.Tag, Choice.RecordId),
            new(Strings.GetString("Dialogue_Redguard_Selection"), Choice.Answer.ToString(Strings.Culture))
        ];
        if (Choice.Condition is { Length: > 0 } condition)
        {
            rows.Add(new DetailRow(Strings.GetString("Dialogue_Redguard_Condition"), condition));
        }
        return rows;
    }

    internal override string? ChoiceWords(TopicDialogueNode linked, InfoDialogueNode source, IStringCatalog catalog) =>
        Choice?.Condition is { Length: > 0 } condition
            ? catalog.Format("Dialogue_Redguard_OptionWhen", condition)
            : null;

    internal string Offset(int value) => "0x" + value.ToString("X", Strings.Culture);
}

using BethesdaMultitool.Core.EsmView.Dialogue;
using Slfx77.Multitool.Core.Localization;
using DetailRow = BethesdaMultitool.Core.EsmView.Dialogue.DialogueRecordDetailBuilder.DetailRow;

namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>
///     One stored slot, including variants the informant deal selector skips at 1194:840B..8430
///     (<c>DialogueRecord.Classic</c>). Public so the public record can hold it; its members are internal and it has
///     no constructor parameters, as ArenaDialogueTopic.
/// </summary>
public sealed class ArenaDialogueLine : ClassicDialogueLine
{
    /// <summary>The situation the slot belongs to.</summary>
    internal ArenaDialogueTopic Topic { get; init; } = null!;

    /// <summary>The slot's stored string index in its table (the row's number).</summary>
    internal int StringIndex { get; init; }

    /// <summary>
    ///     The slot's place among its situation's rows: a shop's merchant band times ArenaHaggleText.VariantCount plus
    ///     its variant; an informant's variant.
    /// </summary>
    internal int Slot { get; init; }

    /// <summary>The stored text, its CR and LF as stored.</summary>
    internal string Stored { get; init; } = string.Empty;

    // 1194:84CB..84E3 maps each CR and each LF to a space for display.
    internal string DisplayText => Stored.Replace('\r', ' ').Replace('\n', ' ');
    internal override string Label => StringIndex.ToString(Topic.Strings.Culture);
    private int Variant => Slot % ArenaHaggleText.VariantCount;

    internal override string SpeakerWords(uint? speakerFormId, Func<uint?, string> speakerName, IStringCatalog strings) =>
        string.Empty;

    internal override string? Note(IStringCatalog strings) =>
        Topic.IsInformantDeal && Variant != 0 ? strings.GetString("Dialogue_Arena_UnusedDealVariant") : null;

    internal override ResponseWhen Conditions() => ResponseWhen.None;
    internal override string? EndLine(IStringCatalog strings) => null;

    internal override string CountLine(IReadOnlyList<ClassicDialogueLine> shown, IStringCatalog strings) =>
        shown.Count == 1
            ? strings.GetString("Dialogue_Arena_OneLine")
            : strings.Format("Dialogue_Arena_LineCount", shown.Count);

    internal override string OrderNote(IStringCatalog strings) => strings.GetString(
        Topic.IsInformant ? "Dialogue_Arena_InformantOrder" : "Dialogue_Arena_ShopOrder");

    internal override List<DetailRow> Details()
    {
        var strings = Topic.Strings;
        var rows = Topic.StepDetails();
        rows.Add(new DetailRow(strings.GetString("Dialogue_Arena_StringIndex"), Label));
        if (!Topic.IsInformant)
        {
            rows.Add(new DetailRow(strings.GetString("Dialogue_Arena_MerchantBand"),
                (Slot / ArenaHaggleText.VariantCount).ToString(strings.Culture)));
        }
        rows.Add(new DetailRow(strings.GetString("ClassicRecord_Variant"), Variant.ToString(strings.Culture)));
        if (Stored.Contains('\r') || Stored.Contains('\n'))
        {
            rows.Add(new DetailRow(strings.GetString("Dialogue_Arena_StoredText"), Stored));
        }
        foreach (var code in ArenaHaggleText.Codes(Stored))
        {
            // Informants call the TEMPLATE formatter at 1194:84B3, which reads each code as ArenaTemplateCodes
            // matches it. Only the shop path at 1194:84F1..8573 establishes these four substitutions.
            if (Topic.IsInformant)
            {
                rows.Add(new DetailRow(strings.GetString("Dialogue_Arena_TemplateCode"),
                    strings.Format("ClassicRecord_PairValue", code,
                        strings.GetString(ArenaTemplateCodes.MeaningKey(code, null)))));
                continue;
            }

            var key = code switch
            {
                "%i" => "Dialogue_Arena_ItemCode",
                "%mm" => "Dialogue_Arena_PriceCode",
                "%n" => "Dialogue_Arena_NameCode",
                "%c" => "Dialogue_Arena_ClassCode",
                _ => "Dialogue_Arena_ShopCode"
            };
            rows.Add(new DetailRow(strings.GetString(key), code));
        }

        return rows;
    }
}

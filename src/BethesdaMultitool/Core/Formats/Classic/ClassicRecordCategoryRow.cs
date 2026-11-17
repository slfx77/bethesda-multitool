namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     Where one synthesized record type of a classic game sits: the record tree's category (one of the names
///     <c>EsmBrowserTreeBuilder.BuildTree</c> adds), the label of the type's node under it, and the heading
///     <c>stats</c> prints it under (one of <c>StatsCommand.BuildCategories</c>' headings). The grouping is ours: the
///     classic games have no record categories of their own.
/// </summary>
/// <param name="RecordType">The synthesized signature, for example <c>DQST</c>.</param>
/// <param name="TreeCategory">The record tree's category, for example <c>Quests &amp; Dialogue</c>.</param>
/// <param name="TypeName">The label of the type's node, for example <c>Quests</c>.</param>
/// <param name="StatsCategory">The <c>stats</c> heading, for example <c>World</c>.</param>
internal sealed record ClassicRecordCategoryRow(
    string RecordType,
    string TreeCategory,
    string TypeName,
    string StatsCategory);

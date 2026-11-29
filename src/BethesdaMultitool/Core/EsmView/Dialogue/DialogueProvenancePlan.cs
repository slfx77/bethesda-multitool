namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     What the Dialogue tab's "Where this came from in the dump" shows for a memory dump's response, or for a topic
///     without responses (DUMP-PROVENANCE-GUI): the sentence saying what the record was read from, then one section per
///     record asked for.
/// </summary>
/// <param name="ReadFrom">
///     The status line: what the first record asked for (the response, else the topic) was read from, or that the
///     dump's records do not hold it.
/// </param>
/// <param name="Sections">The response's section, then its topic's, as asked for.</param>
internal sealed record DialogueProvenancePlan(string ReadFrom, IReadOnlyList<DialogueProvenanceSection> Sections);

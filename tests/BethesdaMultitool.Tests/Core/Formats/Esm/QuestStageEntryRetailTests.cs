using BethesdaMultitool.Core.Formats.Esm.Analysis.ScriptDiagnostics;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm;

/// <summary>
///     QUEST-BROWSE, retail: every stage log entry the Records view shows with a result script is one the
///     <c>esm diagnose-scripts</c> reader (EsmQuestScriptReader over EsmScriptBlockReader spans, independent code that
///     never calls QuestStageEntryReader) finds, and the stored source is the same text. The counts it writes are the
///     matrix's numbers.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class QuestStageEntryRetailTests
{
    private const int MaxReported = 5;

    [Theory]
    [InlineData("FalloutNV")]
    [InlineData("Fallout3")]
    [InlineData("Oblivion")]
    public async Task Stage_entries_agree_with_the_diagnose_scripts_reader(string master)
    {
        var path = master switch
        {
            "FalloutNV" => RealAssetPaths.Masters.FalloutNv(),
            "Fallout3" => RealAssetPaths.Masters.Fallout3(),
            _ => RealAssetPaths.Masters.Oblivion()
        };
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage($"{master}.esm"));

        // Never disposed: RealAssetEsmCache owns the result and shares it across this collection.
        var result = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);
        var records = result.Records;
        var quests = master == "Oblivion"
            ? records.GenericRecords
                .Where(record => record.RecordType == "QUST")
                .Select(record => (record.FormId, Entries: QuestStageEntryReader.Read(record.ReadSubrecords() ?? [],
                    record.IsBigEndian, records.Game, record.EditorId, record.FormId, _ => null)))
                .ToList()
            : records.Quests
                .Select(quest => (quest.FormId, Entries: quest.StageEntries))
                .ToList();
        Assert.NotEmpty(quests);

        var entries = new Dictionary<(uint FormId, short Stage, int Entry), QuestStageEntry>();
        foreach (var (formId, questEntries) in quests)
        {
            foreach (var entry in questEntries.Where(candidate => candidate.ResultScripts.Count > 0))
            {
                entries.TryAdd((formId, (short)entry.StageIndex, entry.EntryOrdinal), entry);
            }
        }

        var questIds = quests.Select(quest => quest.FormId).ToHashSet();
        var oracle = EsmScriptDiagnosticsAnalyzer.AnalyzeFile(path, [], questIds).QuestScripts
            .Where(fragment => fragment is { StageIndex: not null, EntryOrdinal: not null } &&
                               (fragment.SourceState == "recovered" ||
                                fragment.BytecodeState is "recovered" or "partial"))
            .ToList();
        var oracleKeys = oracle
            .Select(fragment => (fragment.FormId, (short)fragment.StageIndex!.Value, fragment.EntryOrdinal!.Value))
            .ToHashSet();

        var missing = oracleKeys.Where(key => !entries.ContainsKey(key)).ToList();
        var extra = entries.Keys.Where(key => !oracleKeys.Contains(key)).ToList();
        Assert.True(missing.Count == 0 && extra.Count == 0,
            $"{missing.Count} stage entries hold a script only diagnose-scripts finds, {extra.Count} only the stage "
            + $"reader finds. Only diagnose-scripts: {Describe(missing)}. Only the stage reader: {Describe(extra)}.");

        // Fragment by index: the i-th script block of an entry, in stored order, against the entry's i-th script, so a
        // reader that swaps two scripts of one entry fails.
        var countMismatches = new List<string>();
        var sourceMismatches = new List<string>();
        var byKey = oracle.GroupBy(fragment =>
            (fragment.FormId, Stage: (short)fragment.StageIndex!.Value, Entry: fragment.EntryOrdinal!.Value));
        foreach (var group in byKey)
        {
            var key = group.Key;
            var fragments = group.OrderBy(fragment => fragment.StartSubrecordIndex).ToList();
            var scripts = entries[key].ResultScripts;
            if (fragments.Count != scripts.Count)
            {
                if (countMismatches.Count < MaxReported)
                {
                    countMismatches.Add($"0x{key.FormId:X8} stage {key.Stage} entry {key.Entry}: "
                                        + $"{fragments.Count} fragments, {scripts.Count} scripts");
                }

                continue;
            }

            for (var i = 0; i < fragments.Count; i++)
            {
                if (fragments[i] is not { SourceState: "recovered", StoredSource: { } stored })
                {
                    continue;
                }

                var expected = EsmStringUtils.ReadNullTermString(stored);
                if (!string.Equals(expected, scripts[i].SourceText, StringComparison.Ordinal)
                    && sourceMismatches.Count < MaxReported)
                {
                    sourceMismatches.Add($"0x{key.FormId:X8} stage {key.Stage} entry {key.Entry} script {i + 1}");
                }
            }
        }

        Assert.True(countMismatches.Count == 0,
            $"Script counts differ from diagnose-scripts at: {string.Join("; ", countMismatches)}");
        Assert.True(sourceMismatches.Count == 0,
            $"Stored source differs from diagnose-scripts at: {string.Join(", ", sourceMismatches)}");

        var allEntries = quests.SelectMany(quest => quest.Entries.Select(entry => (quest.FormId, entry))).ToList();
        var stages = allEntries.Select(pair => (pair.FormId, pair.entry.StageIndex)).Distinct().Count();
        var scriptedStages = allEntries.Where(pair => pair.entry.ResultScripts.Count > 0)
            .Select(pair => (pair.FormId, pair.entry.StageIndex)).Distinct().Count();
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{master}: {stages:N0} stages, {scriptedStages:N0} with a result script, "
            + $"{entries.Count:N0} log entries with one ({quests.Count:N0} quests).");
    }

    private static string Describe(IEnumerable<(uint FormId, short Stage, int Entry)> keys) =>
        string.Join(", ", keys.Take(MaxReported)
            .Select(key => $"0x{key.FormId:X8} stage {key.Stage} entry {key.Entry}"));
}

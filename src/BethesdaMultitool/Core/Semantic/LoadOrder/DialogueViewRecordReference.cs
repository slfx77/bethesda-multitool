namespace BethesdaMultitool.Core.Semantic.LoadOrder;

/// <summary>Resolves a sidecar's exact FormID when the opened plugin occupies a different slot in the selected view.</summary>
internal static class DialogueViewRecordReference
{
    /// <summary>Accepts a physical record from the open file or an unambiguous record from an explicit load order.</summary>
    internal static uint? Resolve(PluginLoadOrder order, LoadOrderRecordIndex index, string primaryPath, uint authored)
    {
        var mapped = order.Map(primaryPath, authored);
        if (!mapped.WasClamped && index.Records.TryGetValue(mapped.LoadOrderFormId, out var physical) &&
            physical.Versions.Any(version => version.FileLocalFormId == authored &&
                version.FilePath.Equals(primaryPath, StringComparison.OrdinalIgnoreCase)))
        {
            // A sidecar can also contain an author's load-order ID. Two different records are ambiguous.
            if (mapped.LoadOrderFormId != authored && index.Records.ContainsKey(authored)) { return null; }
            return IsVisible(physical) ? mapped.LoadOrderFormId : null;
        }

        // In a lone plugin, a matching low 24 bits cannot establish the original file's record.
        return order.Entries.Count > 1 && index.Records.TryGetValue(authored, out var direct) && IsVisible(direct)
            ? authored : null;
    }

    private static bool IsVisible(LoadOrderRecordIdentity identity) =>
        !identity.DeletedByWinner && !identity.TypeConflict && !identity.HasAmbiguousWinningRecords && !identity.Winner.WasClamped;
}

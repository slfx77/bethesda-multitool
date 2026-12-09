using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Semantic.LoadOrder;

namespace BethesdaMultitool.Core.Actors;

/// <summary>Caller-supplied identity context; file-local and merged FormIDs must never be conflated.</summary>
internal sealed record ActorSourceIdentity
{
    internal string? PrimaryFileName { get; init; }
    internal IReadOnlyList<ActorMasterStatus> Masters { get; init; } = [];
    internal bool IsPartialCapture { get; init; }
    internal Func<uint, string?>? ResolveDefiningPlugin { get; init; }
    internal Func<uint, string?>? ResolveWinningPlugin { get; init; }
    internal Func<uint, string?>? ResolveMissingReason { get; init; }
    /// <summary>The exact selected physical winner, when a merged source view is available.</summary>
    internal Func<uint, LoadOrderRecordVersion?>? ResolveWinningRecord { get; init; }
    /// <summary>Maps an opaque actor/inventory schema reference through its declaring record's exact winning source; null refuses an unproved namespace.</summary>
    internal Func<uint, uint, uint?>? MapSchemaReference { get; init; }

    /// <summary>Uses the same physical-winner index as the selected typed record collection.</summary>
    /// <param name="selected">The completed selected view whose records the inspector receives.</param>
    /// <returns>Independent defining and winning callbacks, without file-local owner guesses.</returns>
    internal static ActorSourceIdentity FromSelectedView(LoadOrderSelectionView selected)
        => FromSelectedRecords(selected.Order, selected.Index);

    /// <summary>Resolves actor and schema references from the winning records in the supplied load order.</summary>
    internal static ActorSourceIdentity FromSelectedRecords(PluginLoadOrder order, LoadOrderRecordIndex index) => new()
    {
        ResolveDefiningPlugin = order.GetOwner,
        ResolveWinningPlugin = id => index.Records.GetValueOrDefault(id)?.Winner.Plugin,
        ResolveWinningRecord = id => index.Records.TryGetValue(id, out var record) &&
            !record.DeletedByWinner && !record.TypeConflict && !record.HasAmbiguousWinningRecords &&
            !record.Winner.WasClamped ? record.Winner : null,
        MapSchemaReference = (actorId, fileLocalId) =>
        {
            if (!index.Records.TryGetValue(actorId, out var actor) || actor.DeletedByWinner ||
                actor.TypeConflict || actor.HasAmbiguousWinningRecords || actor.Winner.WasClamped ||
                actor.Winner.Signature is not ("NPC_" or "LVLI" or "GLOB" or "FACT" or "OTFT")) return null;
            var mapped = order.Map(actor.Winner.FilePath, fileLocalId);
            return mapped.WasClamped ? null : mapped.LoadOrderFormId;
        }
    };

    /// <summary>Adds a standalone plugin's actual source only for physically present record IDs.</summary>
    /// <param name="sourceScan">Headers retained from that same plugin parse, not a capture or another source.</param>
    /// <returns>This identity with a membership-bound callback; partial captures and missing evidence stay unchanged.</returns>
    /// <remarks>Defining ownership remains independent. An explicit existing winner callback takes precedence.</remarks>
    internal ActorSourceIdentity WithPluginRecordSource(EsmRecordScanResult? sourceScan)
    {
        if (IsPartialCapture || ResolveWinningPlugin is not null || sourceScan is null ||
            PrimaryFileName is not { } sourceName) { return this; }
        var recordIds = sourceScan.MainRecords.Where(record => record.FormId != 0)
            .Select(record => record.FormId).ToHashSet();
        return this with { ResolveWinningPlugin = id => recordIds.Contains(id) ? sourceName : null };
    }

    /// <summary>Resolves file-local ownership unless a merged load-order callback was supplied.</summary>
    internal string? Owner(uint formId)
    {
        if (ResolveDefiningPlugin is not null) return ResolveDefiningPlugin(formId);
        if (IsPartialCapture || formId < 0x800) return null;
        var slot = formId >> 24;
        return slot < Masters.Count ? Masters[(int)slot].Name
            : slot == Masters.Count ? PrimaryFileName : null;
    }

    /// <summary>Distinguishes a missing master from a dangling reference or incomplete memory capture.</summary>
    internal string MissingReason(uint formId)
    {
        if (IsPartialCapture) return "NotInCapture";
        if (ResolveMissingReason?.Invoke(formId) is { } reason) return reason;
        if (formId < 0x800) return "TemplateMissing";
        var slot = formId >> 24;
        return slot < Masters.Count && !Masters[(int)slot].Loaded ? "MasterNotLoaded" : "TemplateMissing";
    }

    /// <summary>The winning source of a supplied record; distinct from the plugin owning its FormID.</summary>
    internal string? SourcePlugin(uint formId) => ResolveWinningPlugin?.Invoke(formId) ?? Owner(formId);
}

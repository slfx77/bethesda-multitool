using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;

namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>Explicit preview policy; a source NPC is not evidence of the runtime player's base-pointer identity.</summary>
internal enum ActorSpeechHeadContext
{
    Unspecified,
    NonPlayerPreview,
    RuntimePlayer
}

/// <summary>An exact selected BPTD IK target bound to one assembled source skeleton and generation.</summary>
internal sealed class ActorSpeechHeadTarget
{
    private readonly BethesdaViewerScene _scene;

    private ActorSpeechHeadTarget(BethesdaViewerScene scene, long sourceGeneration, uint npcFormId,
        LoadOrderRecordVersion npcSource, LoadOrderRecordVersion source, BodyPartDataPart part, int nodeIndex)
    {
        _scene = scene;
        SourceGeneration = sourceGeneration;
        NpcFormId = npcFormId;
        NpcSource = npcSource;
        Source = source;
        PartType = part.PartType;
        NodeName = part.IkStartNodeName;
        NodeIndex = nodeIndex;
        SourceBlockIndex = scene.Nodes[nodeIndex].SourceBlockIndex!.Value;
    }

    internal long SourceGeneration { get; }
    internal uint NpcFormId { get; }
    internal LoadOrderRecordVersion NpcSource { get; }
    internal LoadOrderRecordVersion Source { get; }
    internal sbyte PartType { get; }
    internal string NodeName { get; }
    internal int NodeIndex { get; }
    internal int SourceBlockIndex { get; }

    /// <summary>
    /// Resolves the FNV PC 1.4 non-player preview rule: selected BPTD 0x1D, then the highest
    /// HasIKData/headtracking slot. An unusable winner never falls back to a lower slot or older record.
    /// </summary>
    internal static ActorSpeechHeadTarget ResolveNewVegasPc14(RecordCollection records, ActorSourceIdentity identity,
        uint npcFormId, long sourceGeneration, BethesdaViewerScene scene, ActorSpeechHeadContext context,
        CancellationToken cancellationToken = default) =>
        Resolve(records, identity, npcFormId, sourceGeneration, scene, context, BethesdaGame.FalloutNewVegas,
            cancellationToken);

    /// <summary>Resolves the FO3 PC 1.7.0.4 non-player preview's selected BPTD 0x1D and highest qualifying IK slot.</summary>
    /// <remarks>The explicit preview policy does not infer the runtime player's BPTD branch or repair an unusable winner.</remarks>
    internal static ActorSpeechHeadTarget ResolveFallout3Pc1704(RecordCollection records, ActorSourceIdentity identity,
        uint npcFormId, long sourceGeneration, BethesdaViewerScene scene, ActorSpeechHeadContext context,
        CancellationToken cancellationToken = default) =>
        Resolve(records, identity, npcFormId, sourceGeneration, scene, context, BethesdaGame.Fallout3,
            cancellationToken);

    /// <summary>Binds the selected game's physical records and highest qualifying slot to one original skeleton node.</summary>
    private static ActorSpeechHeadTarget Resolve(RecordCollection records, ActorSourceIdentity identity,
        uint npcFormId, long sourceGeneration, BethesdaViewerScene scene, ActorSpeechHeadContext context,
        BethesdaGame game, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(scene);
        if (context != ActorSpeechHeadContext.NonPlayerPreview || records.Game != game ||
            scene.Game != game || scene.Purpose != BethesdaViewerScenePurpose.NpcAppearance ||
            identity.IsPartialCapture || identity.Masters.Any(master => !master.Loaded))
        {
            throw new NotSupportedException("Head IK binding requires the explicit game's PC non-player preview and complete plugin sources.");
        }

        var npcs = records.Npcs.Where(npc => npc.FormId == npcFormId).ToArray();
        if (npcs.Length != 1 || npcs[0].IsBigEndian)
        {
            throw new InvalidDataException("Head IK binding requires one selected PC NPC record.");
        }
        var npcSource = RequireWinner(identity, npcFormId, "NPC_", npcs[0].Offset);

        // Default BPTD initializers: FNV 0x005E53D1 and FO3 0x0058EE53 use literal 0x1D.
        // This explicit non-player preview policy does not infer the runtime-player pointer branch.
        const uint defaultBodyPartFormId = 0x1D;
        var source = RequireWinner(identity, defaultBodyPartFormId, "BPTD", null);
        var candidates = records.BodyPartData.Where(record => record.FormId == defaultBodyPartFormId).ToArray();
        if (candidates.Length != 1 || candidates[0].Offset != source.Offset || candidates[0].IsBigEndian ||
            !candidates[0].HasCompleteOrderedParts)
        {
            throw new InvalidDataException("The selected default BPTD has no complete, unambiguous authored parts.");
        }

        var slots = new BodyPartDataPart?[15];
        foreach (var part in candidates[0].OrderedParts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (part.PartType is < 0 or >= 15 || slots[part.PartType] is not null)
            {
                throw new InvalidDataException("The selected BPTD has invalid or duplicate part slots.");
            }
            slots[part.PartType] = part;
        }
        // FNV 0x005E5320/0x005AE3D0 and FO3 0x0058ED20 insert qualifying slots 0..14 at the head.
        // The head-first consumer therefore chooses the highest slot with both flags, not the first serialized part.
        var selected = slots.LastOrDefault(part => part is not null && (part.Flags & 0x22) == 0x22);
        if (selected is null || string.IsNullOrWhiteSpace(selected.IkStartNodeName))
        {
            throw new InvalidDataException("The selected BPTD has no authored HasIKData/headtracking BPNI target.");
        }

        var nodeIndex = -1;
        for (var index = 0; index < scene.Nodes.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var node = scene.Nodes[index];
            if (node.Role != BethesdaViewerNodeRole.Skeleton ||
                !string.Equals(node.LookupName, selected.IkStartNodeName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (nodeIndex >= 0 || node.SourceBlockIndex is null or < 0)
            {
                throw new InvalidDataException("The authored BPNI target is ambiguous or has no original skeleton node identity.");
            }
            nodeIndex = index;
        }
        if (nodeIndex < 0)
        {
            throw new InvalidDataException("The authored BPNI target is absent from the assembled source skeleton.");
        }
        cancellationToken.ThrowIfCancellationRequested();
        return new ActorSpeechHeadTarget(scene, sourceGeneration, npcFormId, npcSource, source, selected, nodeIndex);
    }

    /// <summary>Rejects reuse after source replacement or against a different assembled scene.</summary>
    internal void ValidateSource(BethesdaViewerScene scene, long sourceGeneration, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!ReferenceEquals(scene, _scene) || sourceGeneration != SourceGeneration)
        {
            throw new InvalidOperationException("The head IK binding belongs to a different scene or source generation.");
        }
    }

    private static LoadOrderRecordVersion RequireWinner(ActorSourceIdentity identity, uint id, string signature, long? offset)
    {
        var winner = identity.ResolveWinningRecord?.Invoke(id);
        if (winner is null || winner.LoadOrderFormId != id || winner.Signature != signature ||
            winner.WasClamped || (winner.Flags & 0x20) != 0 || winner.Offset < 0 ||
            (offset is not null && winner.Offset != offset) || !Path.IsPathFullyQualified(winner.FilePath))
        {
            throw new InvalidDataException("Head IK binding requires the exact selected physical record source.");
        }
        return winner;
    }
}

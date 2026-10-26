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
    /// Resolves only the witnessed PC 1.4 non-player preview rule: selected BPTD 0x1D, then the first
    /// HasIKData/headtracking part in engine slot order. Missing source evidence never selects an older record.
    /// </summary>
    internal static ActorSpeechHeadTarget ResolveNewVegasPc14(RecordCollection records, ActorSourceIdentity identity,
        uint npcFormId, long sourceGeneration, BethesdaViewerScene scene, ActorSpeechHeadContext context,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(identity);
        ArgumentNullException.ThrowIfNull(scene);
        if (context != ActorSpeechHeadContext.NonPlayerPreview || records.Game != BethesdaGame.FalloutNewVegas ||
            scene.Game != BethesdaGame.FalloutNewVegas || scene.Purpose != BethesdaViewerScenePurpose.NpcAppearance ||
            identity.IsPartialCapture || identity.Masters.Any(master => !master.Loaded))
        {
            throw new NotSupportedException("Head IK binding requires the explicit FNV PC 1.4 non-player preview and complete plugin sources.");
        }

        var npcs = records.Npcs.Where(npc => npc.FormId == npcFormId).ToArray();
        if (npcs.Length != 1 || npcs[0].IsBigEndian)
        {
            throw new InvalidDataException("Head IK binding requires one selected PC NPC record.");
        }
        var npcSource = RequireWinner(identity, npcFormId, "NPC_", npcs[0].Offset);

        // 0x005F0F80 returns the default global initialized from literal 0x1D at 0x005E53D1.
        // The separate runtime-player pointer branch is deliberately outside this preview context.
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
        // Load 0x005E5220 indexes by BPND+5; BuildIKPartList walks slots 0..14, not file occurrence order.
        var selected = slots.FirstOrDefault(part => part is not null && (part.Flags & 0x22) == 0x22);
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

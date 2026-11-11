using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.WorldData.ObjectLod;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     Expands Fallout 76's stored distant-object transforms through retained mesh companions. Each source occurrence
///     is read once and its immutable geometry is shared by every placement. Texture arrays and unknown instance
///     fields remain native; the referenced mesh's own materials are preserved without claiming array semantics.
/// </summary>
internal sealed class NifDistantObjectInstances
{
    /// <summary>The maximum distinct requested resource IDs in one block.</summary>
    public const int MaximumUniqueResources = 256;

    /// <summary>The placement allowance after retaining the block's original graph.</summary>
    public const int MaximumInstances = ModelSceneComposer.MaximumPlacements - 1;

    /// <summary>The diagnostic reporting exact placed and unresolved transform counts.</summary>
    public const string ExpansionDiagnostic = "bmt.nif.object-lod-instances";

    /// <summary>A resource whose name lookup is absent or ambiguous, and whose transforms were not emitted.</summary>
    public const string UnresolvedDiagnostic = "bmt.nif.object-lod-unresolved";

    /// <summary>A stored node/root fact differing from the measured retail block convention.</summary>
    public const string WarningDiagnostic = "bmt.nif.object-lod-source-warning";

    private readonly List<ModelScenePlacement> _placements = [];

    private NifDistantObjectInstances(int blockIndex)
    {
        BlockIndex = blockIndex;
    }

    /// <summary>The independently censused instanced node, whose untyped fields remain native.</summary>
    public int BlockIndex { get; }

    /// <summary>The partial coverage statement; it never counts unresolved instances as drawn.</summary>
    public string CoverageReason { get; private set; } = string.Empty;

    /// <summary>Reads bounded companions for one reachable, fully decoded instanced node, if one is present.</summary>
    /// <param name="state">The original block's single decode.</param>
    /// <param name="graph">The original graph, used to avoid expanding unreachable native blocks.</param>
    /// <param name="animations">The decoded clips, checked for controllers targeting the original placement ancestors.</param>
    /// <param name="context">The retained resolver, source options and purpose.</param>
    /// <param name="cache">The caller-owned cache that retains all temporary companion cursors and child scopes.</param>
    /// <param name="reader">The same reader and texture codec used for the block.</param>
    /// <param name="cancellationToken">Cancels before resolution, reads and placements.</param>
    /// <returns>The expansion, or null when no instanced node is placed.</returns>
    internal static NifDistantObjectInstances? Read(NifModelReadState state, NifModelNodeGraph graph,
        IReadOnlyList<SceneAnimation> animations,
        ModelReadContext context, NifModelReadCache cache, NifModelReader reader,
        CancellationToken cancellationToken)
    {
        var blockIndex = -1;
        for (var i = 0; i < state.Blocks.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (state.Blocks[i].Type == ObjectLodInstancedBlock.InstancedNodeType &&
                graph.OccurrencesByBlock[i].Count > 0)
            {
                if (blockIndex >= 0)
                {
                    throw new NotSupportedException("A distant-object model must contain one instanced node.");
                }

                blockIndex = i;
            }
        }

        if (blockIndex < 0)
        {
            return null;
        }

        if (!NifModelProbe.IsFallout76Key(state.Info.BinaryVersion, state.Info.UserVersion, state.Info.BsVersion,
                state.Info.IsBigEndian))
        {
            throw new NotSupportedException("Distant-object instance expansion requires the Fallout 76 NIF key.");
        }

        RequireMeasuredLayout(state, graph, animations, blockIndex, cancellationToken);
        var key = ReadKey(state);
        if (!ObjectLodInstancedBlock.TryReadDecoded(state, key, ObjectLodSettings.SmallestLevel, 4096f,
                out var block, out var refusal))
        {
            throw new InvalidDataException("The distant-object instance payload is invalid: " + refusal);
        }

        if (block.TransformCount > MaximumInstances)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"The distant-object block's {block.TransformCount} transforms exceed the {MaximumInstances}-instance budget."));
        }

        var resourceCount = block.Instances.Where(static instance => instance.TransformCount > 0)
            .Select(static instance => instance.ResourceId).Distinct().Count();
        if (resourceCount > MaximumUniqueResources)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"The distant-object block's {resourceCount} resources exceed the {MaximumUniqueResources}-resource budget."));
        }

        // Validate every placement before opening companions. Stored translation is already included by this rule;
        // instances become independent scene roots, not children of the translated InstancedShapes helper.
        foreach (var instance in block.Instances)
        {
            for (var t = 0; t < instance.TransformCount; t++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!SceneAffineTransform.IsFiniteAffine(
                        ObjectLodInstanceExpansion.ComposeWorldMatrix(instance.Transform(t), block.NodeTranslation)))
                {
                    throw new InvalidDataException("A distant-object instance has a non-finite world transform.");
                }
            }
        }

        var result = new NifDistantObjectInstances(blockIndex);
        var requested = new Dictionary<ObjectLodResourceId, ModelDocument?>();
        var decoded = new List<(ModelSourceItem Item, ModelDocument Document)>();
        var skipped = 0;
        for (var i = 0; i < block.Instances.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var instance = block.Instances[i];
            if (instance.TransformCount == 0)
            {
                continue;
            }

            if (!requested.TryGetValue(instance.ResourceId, out var model))
            {
                var matches = context.CompanionResolver(state.Item,
                        BethesdaObjectLodCompanionRequest.Format(instance.ResourceId), cancellationToken)
                    .AsTask().GetAwaiter().GetResult();
                cancellationToken.ThrowIfCancellationRequested();
                if (matches.Count != 1)
                {
                    state.Diagnostics.Add(new SceneDiagnostic(UnresolvedDiagnostic, DocumentText.Raw(
                        string.Create(CultureInfo.InvariantCulture,
                            $"Distant-object resource {instance.ResourceId} resolved to {matches.Count} occurrences; its transforms are not drawn."))));
                    model = null;
                }
                else
                {
                    var companion = matches[0];
                    if (SameOccurrence(companion, state.Item))
                    {
                        throw new InvalidDataException("A distant-object resource resolves to its own source occurrence.");
                    }

                    model = decoded.FirstOrDefault(entry => SameOccurrence(entry.Item, companion)).Document;
                    if (model is null)
                    {
                        model = ReadCompanion(companion, context, cache, reader, cancellationToken);
                        decoded.Add((companion, model));
                    }
                }

                requested.Add(instance.ResourceId, model);
            }

            if (model is null)
            {
                skipped += instance.TransformCount;
                continue;
            }

            for (var t = 0; t < instance.TransformCount; t++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                result._placements.Add(new ModelScenePlacement(
                    string.Create(CultureInfo.InvariantCulture, $"bmt.nif.object-lod/{i}/{t}"), model,
                    ObjectLodInstanceExpansion.ComposeWorldMatrix(instance.Transform(t), block.NodeTranslation)));
            }
        }

        result.CoverageReason = string.Create(CultureInfo.InvariantCulture,
            $"Expanded {result._placements.Count} of {block.TransformCount} distant-object transforms; {skipped} unresolved transforms are not drawn. ") +
            "Referenced mesh materials are retained; texture arrays and unknown instance fields remain native.";
        state.Diagnostics.Add(new SceneDiagnostic(ExpansionDiagnostic, DocumentText.Raw(result.CoverageReason)));
        foreach (var warning in block.Warnings)
        {
            state.Diagnostics.Add(new SceneDiagnostic(WarningDiagnostic, DocumentText.Raw(warning)));
        }

        return result;
    }

    /// <summary>Composes the original graph and every resolved transform without duplicating mesh buffers.</summary>
    internal ModelDocument Compose(ModelDocument original, CancellationToken cancellationToken)
    {
        if (_placements.Count == 0)
        {
            return original;
        }

        var placements = new List<ModelScenePlacement>(_placements.Count + 1)
        {
            new("bmt.nif.object-lod/base", original, Matrix4x4.Identity)
        };
        placements.AddRange(_placements);
        var composed = ModelSceneComposer.Compose(original.Name, placements,
            original.Units ?? throw new InvalidOperationException("The NIF units were not resolved."),
            original.SourceBasis, original.SourceIdentity, cancellationToken).Document;
        return new ModelDocument(original.SourceFormat, composed.Name, composed.Scenes, composed.Nodes,
            composed.Meshes, composed.Materials, composed.Images, composed.Samplers, composed.Animations,
            composed.DefaultSceneIndex, original.SourceIdentity, composed.ExtrasJson, composed.Skins,
            composed.Diagnostics, composed.Units, composed.SourceBasis, composed.NativeStates, composed.LayerSets,
            composed.Palettes, composed.Cameras)
        {
            SourceProvenance = original.SourceProvenance,
            ReflectedFaces = original.ReflectedFaces
        };
    }

    private static ModelDocument ReadCompanion(ModelSourceItem item, ModelReadContext context,
        NifModelReadCache cache, NifModelReader reader, CancellationToken cancellationToken)
    {
        if (item.Length > NifModelReader.MaximumSourceBytes)
        {
            throw new NotSupportedException("The distant-object mesh exceeds the NIF source-byte budget.");
        }

        var read = cache.ReadCompanion(item, cancellationToken, NifModelReader.MaximumSourceBytes);
        if (read.Bytes is not { } bytes)
        {
            throw new NotSupportedException("The distant-object mesh could not be read: " + read.FailureReason);
        }

        var child = cache.CreateChild();
        using var input = new MemoryStream(bytes, false);
        var childContext = new ModelReadContext(item, input, child, context.NativeDetail, context.AppOptions,
            context.CompanionResolver, context.Purpose);
        var result = reader.ReadObjectLodCompanion(item, childContext, cancellationToken);
        cache.CompleteChild(child);
        if (!result.Document.Nodes.Any(static node => node.MeshIndex is not null))
        {
            throw new NotSupportedException("The distant-object mesh has no placed geometry; no substitute is emitted.");
        }

        return result.Document;
    }

    private static bool SameOccurrence(ModelSourceItem left, ModelSourceItem right)
    {
        return ReferenceEquals(left.Source, right.Source) && left.Reference == right.Reference;
    }

    private static void RequireMeasuredLayout(NifModelReadState state, NifModelNodeGraph graph,
        IReadOnlyList<SceneAnimation> animations, int blockIndex, CancellationToken cancellationToken)
    {
        if (state.Footer.Roots.Count != 1 || graph.OccurrencesByBlock[blockIndex].Count != 1)
        {
            throw new NotSupportedException(
                "Distant-object expansion requires one root and one occurrence of the instanced node.");
        }

        var rootIndex = state.Footer.Roots[0];
        var root = graph.FactsByBlock[rootIndex];
        var instance = graph.FactsByBlock[blockIndex];
        if (root.TypeName != "BSMultiBoundNode" || !root.IsIdentityTransform ||
            graph.OccurrencesByBlock[rootIndex].Count != 1 ||
            root.ChildBlocks.Count(index => index == blockIndex) != 1 || instance.ChildSlotCount != 0 ||
            instance.Scale != 1f || instance.RowMajorRotation.Where((value, index) =>
                value != (index % 4 == 0 ? 1f : 0f)).Any())
        {
            throw new NotSupportedException(
                "Distant-object expansion requires an identity BSMultiBoundNode root with the instanced node as " +
                "one direct child, and identity instanced rotation/scale with no children. Other ancestry and transforms " +
                "are not qualified for independent world-space placement.");
        }

        if (root.IsHidden || instance.IsHidden ||
            state.Blocks[rootIndex].Root.Get<NifRefValue>("Controller").Index >= 0 ||
            state.Blocks[blockIndex].Root.Get<NifRefValue>("Controller").Index >= 0)
        {
            throw new NotSupportedException(
                "Hidden or controller-bearing distant-object roots and instanced nodes cannot be expanded independently.");
        }

        var rootNode = graph.OccurrencesByBlock[rootIndex][0];
        var instanceNode = graph.OccurrencesByBlock[blockIndex][0];
        bool IsPlacementAncestor(int node) => node == rootNode || node == instanceNode;
        foreach (var animation in animations)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (animation.TransformTracks.Any(track => IsPlacementAncestor(track.NodeIndex)) ||
                animation.MatrixTracks.Any(track => IsPlacementAncestor(track.NodeIndex)) ||
                animation.EulerRotationTracks.Any(track => IsPlacementAncestor(track.NodeIndex)) ||
                animation.TransformBases.Any(basis => IsPlacementAncestor(basis.NodeIndex)) ||
                animation.PropertyTracks.Any(track => track.Target.Kind == ScenePropertyKind.NodeVisibility &&
                    IsPlacementAncestor(track.Target.Index)) ||
                animation.SourcePolicy?.AccumulationRoot?.NodeIndex is { } accumulated &&
                IsPlacementAncestor(accumulated))
            {
                throw new NotSupportedException(
                    "Animation targets a distant-object placement ancestor; independent static placement is not qualified.");
            }
        }
    }

    private static ObjectLodBlockKey ReadKey(NifModelReadState state)
    {
        var path = state.Item.Reference.Path.Replace('\\', '/');
        var fileName = path[(path.LastIndexOf('/') + 1)..];
        var separator = fileName.IndexOf('.');
        if (separator > 0)
        {
            var world = fileName[..separator];
            if (ObjectLodBlockKey.TryParseEntryName(world,
                    $"meshes/terrain/{world}/objects/{fileName}", out var key))
            {
                return key;
            }
        }

        // Renaming an extracted .bto must not require a fabricated grid or change the stored instance transforms.
        // The authored root name carries the same block coordinates as the archive name.
        if (state.Footer.Roots.Count == 1)
        {
            var root = state.Blocks[state.Footer.Roots[0]].Root;
            if (root.TryGet("Name", out var name) &&
                name is NifStringValue text && text.Text is { } label)
            {
                var fields = label.Split('_');
                if (fields.Length == 5 && fields[0] == "DistantLOD" && fields[3] == "DIM" &&
                    int.TryParse(fields[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var x) &&
                    int.TryParse(fields[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var y) &&
                    int.TryParse(fields[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out var level) &&
                    ObjectLodSettings.IsNodeLevel(level))
                {
                    return new ObjectLodBlockKey(level, x, y);
                }
            }
        }

        throw new NotSupportedException("The distant-object source and root names do not identify a block key.");
    }
}

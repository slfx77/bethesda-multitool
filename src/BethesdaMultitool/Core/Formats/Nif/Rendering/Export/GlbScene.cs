using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Export;

/// <summary>
///     An in-progress glTF/GLB scene graph: the node hierarchy and mesh parts being assembled for export,
///     plus a name index for resolving bone/node references.
/// </summary>
internal sealed class GlbScene
{
    private readonly Dictionary<string, int> _namedNodes =
        new(StringComparer.OrdinalIgnoreCase);

    public GlbScene()
    {
        Nodes.Add(new GlbNode
        {
            Name = "SceneRoot",
            ParentIndex = null,
            LocalTransform = Matrix4x4.Identity,
            WorldTransform = Matrix4x4.Identity,
            Kind = GlbNodeKind.Root
        });
    }

    public List<GlbNode> Nodes { get; } = [];

    public List<GlbMeshPart> MeshParts { get; } = [];
    internal IReadOnlyList<BethesdaMultitool.Core.Assets.AssetSelectionReceipt> AssetReadReceipts { get; set; } = [];
    internal BethesdaMultitool.Core.Assets.AssetUseGraph AssetUses { get; set; } = BethesdaMultitool.Core.Assets.AssetUseGraph.Empty;

    /// <summary>The glow over a ghost and the opacity of its body, for a viewer; no file writer reads it.</summary>
    internal BethesdaGhostLook? GhostLook { get; set; }

    /// <summary>What the scene lacks or replaces, in words for the viewer's source notes.</summary>
    internal List<string> SourceNotes { get; } = [];

    public static int RootNodeIndex => 0;

    /// <summary>
    ///     Appends a node to the scene graph and returns its index; registers <paramref name="lookupName" /> for later
    ///     resolution.
    /// </summary>
    public int AddNode(
        string name,
        int? parentIndex,
        Matrix4x4 localTransform,
        Matrix4x4 worldTransform,
        GlbNodeKind kind,
        string? lookupName = null,
        int? sourceBlockIndex = null)
    {
        var nodeIndex = Nodes.Count;
        Nodes.Add(new GlbNode
        {
            Name = name,
            ParentIndex = parentIndex,
            LocalTransform = localTransform,
            WorldTransform = worldTransform,
            Kind = kind,
            LookupName = lookupName,
            SourceBlockIndex = sourceBlockIndex
        });

        if (!string.IsNullOrWhiteSpace(lookupName) && !_namedNodes.ContainsKey(lookupName))
        {
            _namedNodes.Add(lookupName, nodeIndex);
        }

        return nodeIndex;
    }

    /// <summary>
    ///     Takes out the baked clouds of particles before the scene goes into a file: only a viewer can turn their cards to
    ///     the eye, and in a file they would all lie flat.
    /// </summary>
    /// <returns>This scene.</returns>
    internal GlbScene WithoutParticleClouds()
    {
        MeshParts.RemoveAll(static part => part.Submesh.IsParticleCloud);
        return this;
    }

    /// <summary>Adds one piece completely or not at all: a piece that cannot be prepared is left out with a note.</summary>
    /// <param name="piece">The piece, as the note names it.</param>
    /// <param name="add">Adds nodes and mesh parts to this scene.</param>
    /// <returns>Whether the piece was added.</returns>
    internal bool TryAdd(string piece, Action add)
    {
        var nodeCount = Nodes.Count;
        var partCount = MeshParts.Count;
        try
        {
            add();
            return true;
        }
        catch (Exception error) when (error is NotSupportedException or InvalidDataException)
        {
            Nodes.RemoveRange(nodeCount, Nodes.Count - nodeCount);
            MeshParts.RemoveRange(partCount, MeshParts.Count - partCount);
            foreach (var name in _namedNodes.Where(pair => pair.Value >= nodeCount).Select(static pair => pair.Key).ToArray())
            {
                _namedNodes.Remove(name);
            }
            SourceNotes.Add($"Left out: {piece}. {error.Message}");
            return false;
        }
    }

    /// <summary>Looks up a previously registered node by its lookup name.</summary>
    public bool TryGetNodeIndex(string nodeName, out int nodeIndex)
    {
        return _namedNodes.TryGetValue(nodeName, out nodeIndex);
    }
}

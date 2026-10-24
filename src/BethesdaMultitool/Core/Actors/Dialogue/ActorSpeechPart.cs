using System.Numerics;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;

namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>One supplied part after binding: its source identities, its geometry proof and its 33 channel rows.</summary>
/// <remarks>
///     A part that is not <see cref="ActorSpeechPartStatus.Bound" /> keeps its identities, its reason and (when its
///     TRI was readable) its channel rows, so a report shows what it would have carried; it contributes no pose.
/// </remarks>
public sealed class ActorSpeechPart
{
    private readonly Vector3[] _rest;
    private readonly Vector3[]? _restOffsets;

    /// <summary>Creates one part row; the arrays are owned by this instance.</summary>
    internal ActorSpeechPart(ActorSpeechPartKind kind, ActorSpeechPartStatus status, string reason,
        string nifLocator, string nifSha256, string triLocator, string triSha256, TriDocument? document,
        TriGeometryBinding? binding, IReadOnlyList<int> matchingBlocks, IReadOnlyList<int> triedBlocks,
        IReadOnlyList<ActorSpeechChannelBinding> channels, IReadOnlyList<string> undrivenMorphs, string? shapeProvenance,
        Vector3[] rest, Vector3[]? restOffsets, ActorSpeechPartSource source)
    {
        Source = source;
        Kind = kind;
        Status = status;
        Reason = reason;
        NifLocator = nifLocator;
        NifSha256 = nifSha256;
        TriLocator = triLocator;
        TriSha256 = triSha256;
        Document = document;
        Binding = binding;
        MatchingBlocks = matchingBlocks;
        TriedBlocks = triedBlocks;
        Channels = channels;
        UndrivenMorphs = undrivenMorphs;
        ShapeProvenance = shapeProvenance;
        _rest = rest;
        _restOffsets = restOffsets;
    }

    /// <summary>The face part.</summary>
    public ActorSpeechPartKind Kind { get; }

    /// <summary>Whether the part was bound to exactly one geometry block.</summary>
    public ActorSpeechPartStatus Status { get; }

    /// <summary>A short explanation of the status, for reports.</summary>
    public string Reason { get; }

    /// <summary>The caller's NIF locator.</summary>
    public string NifLocator { get; }

    /// <summary>Uppercase SHA-256 of the complete NIF bytes.</summary>
    public string NifSha256 { get; }

    /// <summary>The caller's TRI locator.</summary>
    public string TriLocator { get; }

    /// <summary>Uppercase SHA-256 of the complete TRI bytes.</summary>
    public string TriSha256 { get; }

    /// <summary>The read TRI document, or null when it was unreadable.</summary>
    public TriDocument? Document { get; }

    /// <summary>The bound geometry-data block, or null when the part is not bound.</summary>
    public int? GeometryBlockIndex => Binding?.GeometryBlockIndex;

    /// <summary>The exact topology accounting of the bound block, or null when the part is not bound.</summary>
    public TriTopologyMatch? Topology => Binding?.Topology;

    /// <summary>Every geometry-data block that carried the TRI's exact topology; one for a bound part.</summary>
    public IReadOnlyList<int> MatchingBlocks { get; }

    /// <summary>Every geometry-data block a binding was attempted on, in source order.</summary>
    public IReadOnlyList<int> TriedBlocks { get; }

    /// <summary>The 33 channel rows in LIP track order; empty when the TRI was unreadable.</summary>
    public IReadOnlyList<ActorSpeechChannelBinding> Channels { get; }

    /// <summary>Source morph labels, as family:label, that no channel drives (expressions, conflicts and the like).</summary>
    public IReadOnlyList<string> UndrivenMorphs { get; }

    /// <summary>The caller's shape provenance, or null when the TRI's unshaped coordinates were used.</summary>
    public string? ShapeProvenance { get; }

    /// <summary>The neutral pose this part returns to, in the bound block's local frame; empty when not bound.</summary>
    public ReadOnlyMemory<Vector3> RestPose => _rest;

    /// <summary>The source triangle indices of the bound topology, in TRI facet order; empty when not bound.</summary>
    public ReadOnlyMemory<int> Triangles => Binding is null || Document is null ? ReadOnlyMemory<int>.Empty : Document.Triangles;

    /// <summary>The binding used for evaluation, when bound.</summary>
    internal TriGeometryBinding? Binding { get; }

    /// <summary>The exact immutable source opening supplied to this rig, including its authored record when present.</summary>
    internal ActorSpeechPartSource Source { get; }

    /// <summary>Evaluates the part's pre-skin pose for the selected weights, adding any shape displacements.</summary>
    internal Vector3[] Evaluate(ReadOnlySpan<TriMorphWeight> weights, CancellationToken cancellationToken)
    {
        if (Binding is null)
        {
            throw new InvalidOperationException("An unbound part has no pose.");
        }

        var pose = Binding.Evaluate(weights, cancellationToken);
        if (_restOffsets is not null)
        {
            for (var vertex = 0; vertex < pose.Length; vertex++)
            {
                pose[vertex] += _restOffsets[vertex];
            }
        }

        return pose;
    }
}

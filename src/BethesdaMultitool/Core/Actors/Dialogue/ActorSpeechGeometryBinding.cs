using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;

namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>Proves one destination layout belongs to an exact actor part, source shape and original vertex domain.</summary>
/// <remarks>
///     This is a pre-skin position adapter. The scene owner must retain its source generation, and must rebuild
///     normals/tangents and apply skinning/stitch policy before publishing a live mesh. Names and counts are not proof.
/// </remarks>
internal sealed class ActorSpeechGeometryBinding
{
    private readonly ActorSpeechRig _rig;
    private readonly int[] _destinationToSource;

    private ActorSpeechGeometryBinding(ActorSpeechRig rig, long sourceGeneration, ActorSpeechPartKind kind, int shapeBlockIndex,
        int[] destinationToSource)
    {
        _rig = rig;
        SourceGeneration = sourceGeneration;
        Kind = kind;
        ShapeBlockIndex = shapeBlockIndex;
        _destinationToSource = destinationToSource;
    }

    internal ActorSpeechPartKind Kind { get; }
    internal int ShapeBlockIndex { get; }
    internal long SourceGeneration { get; }

    /// <summary>Checks original NIF identity, shape-to-data ownership, mapped rest pose and complete oriented topology.</summary>
    internal static ActorSpeechGeometryBinding Create(ActorSpeechRig rig, long sourceGeneration, ActorSpeechPartKind kind, byte[] nifBytes,
        string nifLocator, int shapeBlockIndex, ReadOnlySpan<Vector3> destinationRest,
        ReadOnlySpan<int> destinationTriangles, ReadOnlySpan<int> destinationToSource,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rig);
        ArgumentNullException.ThrowIfNull(nifBytes);
        cancellationToken.ThrowIfCancellationRequested();
        var part = rig.Parts.SingleOrDefault(candidate => candidate.Kind == kind);
        if (part?.Binding is not { } binding)
        {
            throw new InvalidOperationException("The actor has no bound speech part of the requested kind.");
        }
        if (nifBytes.Length > TriNifBinding.MaximumNifBytes ||
            !string.Equals(nifLocator, part.NifLocator, StringComparison.Ordinal) ||
            !string.Equals(Convert.ToHexString(SHA256.HashData(nifBytes)), part.NifSha256, StringComparison.Ordinal))
        {
            throw new InvalidDataException("Speech destination does not belong to the original bound NIF source.");
        }
        var nif = NifParser.Parse(nifBytes) ?? throw new InvalidDataException("Speech destination source is not a NIF.");
        var children = new Dictionary<int, List<int>>();
        var geometry = new Dictionary<int, int>();
        NifSceneGraphWalker.ClassifyBlocks(nifBytes, nif, children, geometry);
        if (!geometry.TryGetValue(shapeBlockIndex, out var dataBlock) || dataBlock != binding.GeometryBlockIndex)
        {
            throw new InvalidDataException("Speech destination shape does not own the bound geometry-data block.");
        }
        binding.ValidateDestination(destinationRest, destinationTriangles, destinationToSource, part.RestPose.Span,
            cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return new ActorSpeechGeometryBinding(rig, sourceGeneration, kind, shapeBlockIndex, destinationToSource.ToArray());
    }

    /// <summary>Maps an owned frame from the exact same rig into fresh destination positions, including duplicate fan-out.</summary>
    internal Vector3[] GetPose(ActorSpeechFrame frame, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(frame);
        cancellationToken.ThrowIfCancellationRequested();
        if (!ReferenceEquals(frame.Rig, _rig) || frame.SourceGeneration != SourceGeneration)
        {
            throw new InvalidOperationException("Speech frame belongs to a different actor rig or source preparation.");
        }
        var source = frame.GetPose(Kind).Span;
        var result = new Vector3[_destinationToSource.Length];
        for (var vertex = 0; vertex < result.Length; vertex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            result[vertex] = source[_destinationToSource[vertex]];
        }
        return result;
    }
}

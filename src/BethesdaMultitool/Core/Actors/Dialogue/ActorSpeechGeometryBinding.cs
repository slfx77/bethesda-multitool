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
    private readonly ActorSpeechRigidProjection? _rigidProjection;

    private ActorSpeechGeometryBinding(ActorSpeechRig rig, long sourceGeneration, ActorSpeechPart part, int shapeBlockIndex,
        int[] destinationToSource, ActorSpeechRigidProjection? rigidProjection = null)
    {
        _rig = rig;
        SourceGeneration = sourceGeneration;
        Part = part;
        ShapeBlockIndex = shapeBlockIndex;
        _destinationToSource = destinationToSource;
        _rigidProjection = rigidProjection;
    }

    internal ActorSpeechPart Part { get; }
    internal ActorSpeechPartKind Kind => Part.Kind;
    internal int ShapeBlockIndex { get; }
    internal long SourceGeneration { get; }

    /// <summary>Rejects playback prepared for another actor or another source opening.</summary>
    internal void ValidatePlayback(ActorSpeechPlayback playback)
    {
        ArgumentNullException.ThrowIfNull(playback);
        if (!ReferenceEquals(playback.Rig, _rig) || playback.SourceGeneration != SourceGeneration)
        {
            throw new InvalidOperationException("Speech playback belongs to another actor rig or source preparation.");
        }
    }

    /// <summary>Rechecks the actual renderer destination before attaching it, without accepting a count-only match.</summary>
    internal void ValidateDestination(ReadOnlySpan<Vector3> rest, ReadOnlySpan<int> triangles,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (_rigidProjection is not null)
        {
            if (!_rigidProjection.MatchesDestination(rest, triangles))
            {
                throw new InvalidDataException("Speech destination differs from the captured actor assembly.");
            }
            return;
        }
        var part = Part;
        part.Binding!.ValidateDestination(rest, triangles, _destinationToSource, part.RestPose.Span,
            cancellationToken);
    }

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
        if (part is null) throw new InvalidOperationException("The actor has no bound speech part of the requested kind.");
        return Create(rig, sourceGeneration, part, nifBytes, nifLocator, shapeBlockIndex, destinationRest,
            destinationTriangles, destinationToSource, cancellationToken);
    }

    /// <summary>Uses the exact rig carrier when several authored head parts share the same generic kind.</summary>
    internal static ActorSpeechGeometryBinding Create(ActorSpeechRig rig, long sourceGeneration, ActorSpeechPart part,
        byte[] nifBytes, string nifLocator, int shapeBlockIndex, ReadOnlySpan<Vector3> destinationRest,
        ReadOnlySpan<int> destinationTriangles, ReadOnlySpan<int> destinationToSource,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rig);
        ArgumentNullException.ThrowIfNull(nifBytes);
        cancellationToken.ThrowIfCancellationRequested();
        if (!rig.Parts.Contains(part) || part.Binding is not { } binding)
        {
            throw new InvalidOperationException("The requested immutable carrier is not bound in this rig.");
        }
        if (part.Source.ShapeBlockIndex is { } selectedShape && selectedShape != shapeBlockIndex)
        {
            throw new InvalidDataException("Speech destination is not the HDPT's exact authored-name child.");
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
        NifSceneGraphWalker.ClassifyBlocks(nifBytes, nif, children, geometry,
            preserveDismemberPartitions: rig.UsesBakedNeutral);
        if (!geometry.TryGetValue(shapeBlockIndex, out var dataBlock) || dataBlock != binding.GeometryBlockIndex)
        {
            throw new InvalidDataException("Speech destination shape does not own the bound geometry-data block.");
        }
        binding.ValidateDestination(destinationRest, destinationTriangles, destinationToSource, part.RestPose.Span,
            cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return new ActorSpeechGeometryBinding(rig, sourceGeneration, part, shapeBlockIndex, destinationToSource.ToArray());
    }

    /// <summary>Binds the identity vertex domain retained by the actual legacy rigid-part extraction, with its
    /// captured neutral and authored skin/attachment matrices. No coordinate fitting or name-only match is used.</summary>
    internal static ActorSpeechGeometryBinding CreateCapturedRigid(ActorSpeechRig rig, long sourceGeneration,
        ActorSpeechPartSource source, ActorSpeechRigidProjection projection, ReadOnlySpan<Vector3> destinationRest,
        ReadOnlySpan<int> destinationTriangles, CancellationToken cancellationToken = default)
    {
        var part = rig.Parts.Single(candidate => ReferenceEquals(candidate.Source, source));
        var map = Enumerable.Range(0, part.RestPose.Length).ToArray();
        _ = Create(rig, sourceGeneration, part, source.NifArray, source.NifLocator,
            projection.ShapeBlockIndex, part.RestPose.Span, destinationTriangles, map, cancellationToken);
        if (!string.Equals(projection.NifHash, part.NifSha256, StringComparison.Ordinal) ||
            projection.DataBlockIndex != part.GeometryBlockIndex ||
            !projection.MatchesDestination(destinationRest, destinationTriangles))
        {
            throw new InvalidDataException("Rigid speech destination was not captured from the bound source assembly.");
        }
        return new ActorSpeechGeometryBinding(rig, sourceGeneration, part, projection.ShapeBlockIndex, map,
            projection);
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
        var source = frame.GetPose(Part).Span;
        if (_rigidProjection is not null)
        {
            var part = Part;
            return _rigidProjection.GetPose(source, part.RestPose.Span, cancellationToken);
        }
        var result = new Vector3[_destinationToSource.Length];
        for (var vertex = 0; vertex < result.Length; vertex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            result[vertex] = source[_destinationToSource[vertex]];
        }
        return result;
    }
}

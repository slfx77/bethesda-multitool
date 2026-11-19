using System.Numerics;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Skinning;

namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>Retains the original Skyrim baked-face vertex domain across LE data blocks and SE dynamic shapes.</summary>
internal static class SkyrimSpeechGeometry
{
    internal static bool SupportsProfile(NifInfo nif) => !nif.IsBigEndian &&
        nif.BinaryVersion == 0x14020007 && nif.UserVersion == 12 && nif.BsVersion is 83 or 100;

    /// <summary>Reads the SE shape through the same strict partition decoder used by actor composition.
    /// Dynamic XYZ supplies the baked neutral; partition triangle order may differ from the TRI, but every
    /// indexed oriented facet must match. No base-head coordinates, vertex fitting or remapping are substituted.</summary>
    internal static TriGeometryBinding BindSpecialEdition(ActorSpeechPartSource source, NifInfo nif,
        string sourceHash, int shapeIndex, TriDocument document, ReadOnlySpan<Vector3> referenceDomain,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (source.NifBytes.Length > TriNifBinding.MaximumNifBytes)
        {
            throw new NotSupportedException("The Skyrim SE expression source exceeds the bounded NIF byte limit.");
        }
        if (!SupportsProfile(nif) || nif.BsVersion != 100 ||
            (uint)shapeIndex >= (uint)nif.Blocks.Count || nif.Blocks[shapeIndex].TypeName != "BSDynamicTriShape")
        {
            throw new NotSupportedException("Skyrim SE speech requires an original partition-backed dynamic face shape.");
        }
        var children = new Dictionary<int, List<int>>();
        var shapes = new Dictionary<int, int>();
        NifSceneGraphWalker.ClassifyBlocks(source.NifArray, nif, children, shapes,
            preserveDismemberPartitions: true);
        if (!shapes.ContainsKey(shapeIndex))
        {
            throw new InvalidDataException("The selected Skyrim SE expression shape is not drawable source geometry.");
        }
        var worlds = new Dictionary<int, Matrix4x4>();
        NifSceneGraphWalker.ComputeWorldTransforms(source.NifArray, nif, children, worlds);
        var decoded = new SkyrimSePartitionMeshReader(source.NifArray, nif).Read(shapeIndex, worlds) ??
            throw new NotSupportedException("The Skyrim SE expression shape has no complete original partition binding.");
        cancellationToken.ThrowIfCancellationRequested();
        var positions = ActorSpeechScenePreparation.Positions(decoded.Geometry.Positions);
        var triangles = decoded.Geometry.Triangles.Select(value => (int)value).ToArray();
        return TriGeometryBinding.Create(document, source.NifLocator, sourceHash, shapeIndex, positions,
            triangles, referenceDomain, cancellationToken);
    }
}

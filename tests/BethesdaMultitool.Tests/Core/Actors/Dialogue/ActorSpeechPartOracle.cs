using System.Numerics;
using BethesdaMultitool.Core.Actors.Dialogue;

namespace BethesdaMultitool.Tests.Core.Actors.Dialogue;

/// <summary>
///     One shipped face part's independent expectations, read off the Python scan receipts (the head-part scan and the
///     rest-pose scan; see ActorSpeechRigRetailTests).
/// </summary>
/// <param name="Kind">The rig part kind.</param>
/// <param name="Stem">The part's file stem under meshes\characters\head.</param>
/// <param name="NifSha256">Uppercase SHA-256 of the NIF.</param>
/// <param name="TriSha256">Uppercase SHA-256 of the TRI.</param>
/// <param name="Block">The one geometry-data block whose oriented triangle multiset equals the TRI's.</param>
/// <param name="Vertices">The TRI's base vertex count V.</param>
/// <param name="StatisticalVertices">The TRI's statistical target count K.</param>
/// <param name="FirstVertex">The NIF block's first vertex, exact in single precision.</param>
/// <param name="BoundsMin">The per-axis minimum over the NIF block's stored vertices, exact in single precision.</param>
/// <param name="BoundsMax">The per-axis maximum over the NIF block's stored vertices, exact in single precision.</param>
/// <param name="PositionsSha256">
///     Lowercase SHA-256 of the NIF block's stored vertex array (V x three little-endian float32, in source order).
/// </param>
/// <param name="TriTriangles">The TRI's triangle count, degenerate facets included.</param>
/// <param name="TriDegenerates">The TRI's repeated-index degenerate facets.</param>
/// <param name="DifferentialLabels">The TRI's differential morph labels, in source order.</param>
/// <param name="StatisticalLabels">The TRI's statistical morph labels, in source order.</param>
/// <param name="Undriven">Differential labels no LIP channel names, in source order.</param>
internal sealed record ActorSpeechPartOracle(ActorSpeechPartKind Kind, string Stem, string NifSha256, string TriSha256,
    int Block, int Vertices, int StatisticalVertices, Vector3 FirstVertex, Vector3 BoundsMin, Vector3 BoundsMax,
    string PositionsSha256, int TriTriangles, int TriDegenerates, string[] DifferentialLabels,
    string[] StatisticalLabels, string[] Undriven);

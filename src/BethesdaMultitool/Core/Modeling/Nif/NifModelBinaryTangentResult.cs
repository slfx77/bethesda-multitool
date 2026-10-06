using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>The exact attachment identities, retained vector arrays and optional typed tangent for one shape.</summary>
/// <param name="Blocks">Directly attached matching extra-data blocks, in attachment order.</param>
/// <param name="Tangents">The raw +U direction with glTF handedness, or null when interpretation was refused.</param>
/// <param name="Attributes">Both exact source vector arrays; empty when their vertex domain is unproved.</param>
/// <param name="Facts">Source layout, provenance and refusal facts for the primitive row.</param>
/// <param name="Reason">A native-only reason, or null when typed.</param>
internal sealed record NifModelBinaryTangentResult(
    IReadOnlyList<int> Blocks,
    SceneTangents? Tangents,
    IReadOnlyList<SceneAttributeStream> Attributes,
    JsonObject Facts,
    string? Reason);

using System.Text.Json.Nodes;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The outcome of <see cref="NifModelTextureSource.ReadStarfieldMesh" /> (cut-2 package K10): the external
///     <c>.mesh</c> a Starfield <c>BSGeometry</c> names, read through the read's companion resolver and budgeted cache,
///     or why it was not: <c>missing</c> or <c>ambiguous</c> (the resolver's answer) or <c>unread</c> (the companion
///     read failed, for example over the budget). <see cref="Facts" /> (the authored text, the lookup path, the
///     resolved occurrence, its size and SHA-256) goes into the primitive's native row; the read is shared by every
///     shape that names the same path, so a caller copies the facts (<see cref="JsonNode.DeepClone" />) before adding
///     them to its own JSON.
/// </summary>
internal sealed class NifStarfieldMeshRead
{
    /// <summary>The outcome of a read that returned the bytes.</summary>
    public const string ResolvedOutcome = "resolved";

    private NifStarfieldMeshRead(string outcome, byte[]? bytes, string? sha256, string? detail, JsonObject facts)
    {
        Outcome = outcome;
        Bytes = bytes;
        Sha256 = sha256;
        Detail = detail;
        Facts = facts;
    }

    /// <summary><see cref="ResolvedOutcome" />, <c>missing</c>, <c>ambiguous</c> or <c>unread</c>.</summary>
    public string Outcome { get; }

    /// <summary>The <c>.mesh</c> bytes, or null when the read failed.</summary>
    public byte[]? Bytes { get; }

    /// <summary>The lowercase SHA-256 of <see cref="Bytes" />, or null when the read failed.</summary>
    public string? Sha256 { get; }

    /// <summary>Why the read failed, or null when it returned the bytes.</summary>
    public string? Detail { get; }

    /// <summary>The resolution facts (shared: copy before reuse).</summary>
    public JsonObject Facts { get; }

    /// <summary>A read that returned the bytes.</summary>
    public static NifStarfieldMeshRead Succeeded(byte[] bytes, string sha256, JsonObject facts)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentException.ThrowIfNullOrWhiteSpace(sha256);
        ArgumentNullException.ThrowIfNull(facts);
        facts["outcome"] = ResolvedOutcome;
        return new NifStarfieldMeshRead(ResolvedOutcome, bytes, sha256, null, facts);
    }

    /// <summary>A read that failed with an outcome other than <see cref="ResolvedOutcome" />.</summary>
    public static NifStarfieldMeshRead Failed(string outcome, string detail, JsonObject facts)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outcome);
        ArgumentException.ThrowIfNullOrWhiteSpace(detail);
        ArgumentNullException.ThrowIfNull(facts);
        facts["outcome"] = outcome;
        facts["detail"] = detail;
        return new NifStarfieldMeshRead(outcome, null, null, detail, facts);
    }
}

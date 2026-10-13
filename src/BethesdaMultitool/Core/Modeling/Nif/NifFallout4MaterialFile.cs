using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Materials;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The outcome of reading the material file a Fallout 4 shader's Name names (cut-2 package K6): the parsed
///     <see cref="BgsmMaterial" /> when the .bgsm or .bgem resolved through the read's companion resolver, was read
///     within the companion budget and parsed, else the reason it was not. <see cref="Facts" /> records the authored
///     name, the lookup key, the outcome and, when read, the occurrence, byte count, SHA-256, kind and version.
/// </summary>
internal sealed class NifFallout4MaterialFile
{
    /// <summary>The outcome of a material file that resolved, was read and parsed.</summary>
    public const string Resolved = "resolved";

    private NifFallout4MaterialFile(string authored, string outcome, string? reason, BgsmMaterial? material,
        JsonObject facts)
    {
        Authored = authored;
        Outcome = outcome;
        Reason = reason;
        Material = material;
        Facts = facts;
    }

    /// <summary>The shader's Name, exactly as stored.</summary>
    public string Authored { get; }

    /// <summary>resolved, missing, ambiguous, unread or unparsed.</summary>
    public string Outcome { get; }

    /// <summary>Why the file was not read, or null when it was.</summary>
    public string? Reason { get; }

    /// <summary>The parsed material, or null.</summary>
    public BgsmMaterial? Material { get; }

    /// <summary>The native facts (a copy is taken by each material that records them).</summary>
    public JsonObject Facts { get; }

    /// <summary>A file that resolved, was read and parsed.</summary>
    public static NifFallout4MaterialFile Read(string authored, BgsmMaterial material, JsonObject facts)
    {
        ArgumentNullException.ThrowIfNull(authored);
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(facts);
        facts["outcome"] = Resolved;
        facts["kind"] = material.IsEffect ? "BGEM" : "BGSM";
        facts["version"] = material.Version;
        return new NifFallout4MaterialFile(authored, Resolved, null, material, facts);
    }

    /// <summary>A file that was not read, with the outcome and the reason.</summary>
    public static NifFallout4MaterialFile Failed(string authored, string outcome, string reason, JsonObject facts)
    {
        ArgumentNullException.ThrowIfNull(authored);
        ArgumentException.ThrowIfNullOrWhiteSpace(outcome);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        ArgumentNullException.ThrowIfNull(facts);
        facts["outcome"] = outcome;
        facts["reason"] = reason;
        return new NifFallout4MaterialFile(authored, outcome, reason, null, facts);
    }
}

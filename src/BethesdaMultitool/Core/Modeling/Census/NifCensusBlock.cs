using System.Text.Json.Nodes;

namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     One <c>bmt.nif.block</c> row as the census reads it: the block's index and type, and its decoded fields unless the
///     row is opaque. A row is opaque when it carries a summarization marker over its whole field set: the document
///     budget cut it to its minimal form (<c>summarized</c>), its decoded fields exceeded 64 Ki characters
///     (<c>fields.summarized</c>), or its decode stopped short (<c>decode.complete</c> false). The independent probe tags
///     only blocks it parsed whole, so an opaque row feeds no field-derived tag; its tag families are undecidable for the
///     file instead (plan section 5.4).
/// </summary>
internal sealed class NifCensusBlock
{
    private NifCensusBlock(int index, string type, JsonObject? fields, string? opaqueReason)
    {
        Index = index;
        Type = type;
        Fields = fields;
        OpaqueReason = opaqueReason;
    }

    /// <summary>The block index.</summary>
    public int Index { get; }

    /// <summary>The block type from the header block table.</summary>
    public string Type { get; }

    /// <summary>The decoded fields, or null when the row is opaque.</summary>
    public JsonObject? Fields { get; }

    /// <summary>Why the row is opaque, or null.</summary>
    public string? OpaqueReason { get; }

    /// <summary>True when no field of the block can be read (see the type summary).</summary>
    public bool IsOpaque => Fields is null;

    /// <summary>Reads one block row payload.</summary>
    /// <param name="payload">The parsed <c>bmt.nif.block</c> payload.</param>
    /// <returns>The block, or null when the payload names no index or type.</returns>
    public static NifCensusBlock? FromRow(JsonObject payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        var index = MeshCensusJson.Int64(payload, "index");
        var type = MeshCensusJson.String(payload, "type");
        if (index is not { } blockIndex || blockIndex < 0 || blockIndex > int.MaxValue || type is null)
        {
            return null;
        }

        if (payload.ContainsKey("summarized"))
        {
            return new NifCensusBlock((int)blockIndex, type, null,
                "the document native-state budget cut the row to its minimal form");
        }

        payload.TryGetPropertyValue("decode", out var decode);
        if (MeshCensusJson.Boolean(decode, "complete") == false)
        {
            return new NifCensusBlock((int)blockIndex, type, null, "the block decoded only partially");
        }

        if (!payload.TryGetPropertyValue("fields", out var node) || node is not JsonObject fields)
        {
            return new NifCensusBlock((int)blockIndex, type, null, "the row carries no decoded fields");
        }

        return fields.ContainsKey("summarized")
            ? new NifCensusBlock((int)blockIndex, type, null, "the decoded fields exceed 64 Ki characters")
            : new NifCensusBlock((int)blockIndex, type, fields, null);
    }

    /// <summary>An opaque placeholder for a block index the rows do not cover.</summary>
    /// <param name="index">The block index.</param>
    /// <param name="type">The block type, when known from the coverage census.</param>
    /// <returns>The placeholder.</returns>
    public static NifCensusBlock Missing(int index, string type)
    {
        return new NifCensusBlock(index, type, null, "the document carries no row for the block");
    }

    /// <summary>True when the block's fields hold the named field.</summary>
    /// <param name="name">The nif.xml field name.</param>
    /// <returns>Whether the field was decoded.</returns>
    public bool Has(string name)
    {
        return Fields is not null && Fields.ContainsKey(name);
    }

    /// <summary>The integer field, or null.</summary>
    /// <param name="name">The nif.xml field name.</param>
    /// <returns>The integer, or null.</returns>
    public long? Int(string name)
    {
        return NifCensusBlockFields.Int(Fields, name);
    }

    /// <summary>The float field, or null.</summary>
    /// <param name="name">The nif.xml field name.</param>
    /// <returns>The single, or null.</returns>
    public float? Float(string name)
    {
        return NifCensusBlockFields.Float(Fields, name);
    }

    /// <summary>The nested struct field, or null.</summary>
    /// <param name="name">The nif.xml field name.</param>
    /// <returns>The struct's fields, or null.</returns>
    public JsonObject? Struct(string name)
    {
        return NifCensusBlockFields.Struct(Fields, name);
    }

    /// <summary>A reference field's block index (-1 for none), or null when the field is missing.</summary>
    /// <param name="name">The nif.xml field name.</param>
    /// <returns>The reference, or null.</returns>
    public long? Ref(string name)
    {
        return NifCensusBlockFields.Int(Fields, name);
    }
}

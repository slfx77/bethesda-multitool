using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     Reads the decoded, directly attached Oblivion tangent ByteArray without re-reading block offsets. Storage is
///     all +V vectors followed by all +U vectors. Each shape owns its binding even when geometry data is shared.
///     Both complete arrays remain exact source attributes; no normalization or cross-product reconstruction occurs.
/// </summary>
internal static class NifModelBinaryTangentReader
{
    /// <summary>The exact authored extra-data name; similar names do not establish tangent semantics.</summary>
    public const string AttachmentName = "Tangent space (binormal & tangent vectors)";

    /// <summary>Diagnostic for a matching attachment that cannot supply a proved tangent basis.</summary>
    public const string NativeOnlyDiagnostic = "bmt.nif.binary-tangent-native";

    /// <summary>Reads the directly attached legacy basis, or null when no matching attachment exists.</summary>
    public static NifModelBinaryTangentResult? Read(NifModelReadState state, NifDecodedBlock shape,
        NifModelGeometryData data, NifModelDiagnosticSink diagnostics, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(diagnostics);
        if (state.Info.BinaryVersion is not (0x14000004 or 0x14000005) || state.Info.BsVersion != 11 ||
            !shape.Root.TryGet("Extra Data List", out var value) || value is not NifArrayValue links)
        {
            return null;
        }

        var matches = new List<int>();
        foreach (var item in links.Items)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (item is not NifRefValue { IsNone: false } link)
            {
                continue;
            }

            var block = state.Blocks[link.Index];
            if (block.Type == "NiBinaryExtraData" &&
                string.Equals(NifModelPropertyFields.Name(block), AttachmentName, StringComparison.Ordinal))
            {
                matches.Add(link.Index);
            }
        }

        if (matches.Count == 0)
        {
            return null;
        }

        NifModelBinaryTangentResult result;
        if (matches.Count != 1)
        {
            result = Refused(matches, "multiple matching tangent attachments have no established precedence");
        }
        else if (state.Info.IsBigEndian || state.Info.UserVersion != 11)
        {
            result = Refused(matches, "the opaque tangent byte order is established only for little-endian user 11");
        }
        else if (data.Packed is not null || data.HasTangentArrays)
        {
            result = Refused(matches, "inline or packed tangent data takes precedence; extra-data precedence is unproved");
        }
        else
        {
            var block = state.Blocks[matches[0]];
            NifModelPropertyFields.RequireComplete(block);
            var payload = block.Root.Get<NifStructValue>("Binary Data").Get<NifByteArrayValue>("Data").Bytes;
            result = ReadPayload(payload.Span, data.Vertices, data.NormalsAuthored, matches[0], cancellationToken);
        }

        if (result.Reason is { } reason)
        {
            diagnostics.Add(NativeOnlyDiagnostic, string.Create(CultureInfo.InvariantCulture,
                $"Shape block {shape.Index}: {reason}; original attachment values remain source state."));
        }

        return result;
    }

    /// <summary>
    ///     Interprets a little-endian payload with an established vertex domain. Raw source attributes preserve
    ///     every float bit, including nonfinite values for which no typed basis can be declared.
    /// </summary>
    public static NifModelBinaryTangentResult ReadPayload(ReadOnlySpan<byte> payload,
        IReadOnlyList<SceneVertex> vertices, bool normalsAuthored, int sourceBlock,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(vertices);
        cancellationToken.ThrowIfCancellationRequested();
        var count = vertices.Count;
        if (count is <= 0 or > ushort.MaxValue || payload.Length != checked(count * 24))
        {
            return Refused([sourceBlock], "tangent payload length does not equal 24 bytes per source vertex");
        }

        var arrayBytes = count * 12;
        var attributes = new[]
        {
            new SceneAttributeStream("bmt.nif.tangent-extra.v", "bmt.nif.authored-v-direction",
                SceneAttributeDomain.Vertex, SceneAttributeComponentType.UInt32, 3, count, payload[..arrayBytes]),
            new SceneAttributeStream("bmt.nif.tangent-extra.u", "bmt.nif.authored-u-direction",
                SceneAttributeDomain.Vertex, SceneAttributeComponentType.UInt32, 3, count, payload[arrayBytes..])
        };
        var normals = new float[count * 3];
        var u = new float[count * 3];
        var v = new float[count * 3];
        var finite = true;
        for (var vertex = 0; vertex < count; vertex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var axis = 0; axis < 3; axis++)
            {
                var component = vertex * 3 + axis;
                v[component] = BinaryPrimitives.ReadSingleLittleEndian(payload[(component * 4)..]);
                u[component] = BinaryPrimitives.ReadSingleLittleEndian(payload[(arrayBytes + component * 4)..]);
                normals[component] = vertices[vertex].Normal[axis];
                finite &= float.IsFinite(u[component]) && float.IsFinite(v[component]) && float.IsFinite(normals[component]);
            }
        }

        var facts = Facts([sourceBlock]);
        if (!normalsAuthored || !finite)
        {
            var reason = !normalsAuthored ? "no authored normals establish tangent handedness" :
                "a tangent or normal component is nonfinite; raw bits retained without a typed basis";
            facts["reason"] = reason;
            return new NifModelBinaryTangentResult([sourceBlock], null, attributes, facts, reason);
        }

        var (tangents, handedness) = NifModelGeometryData.BuildTangents(normals, u, v, count);
        facts["typed"] = true;
        facts["handednessPositive"] = handedness.Item1;
        facts["handednessNegative"] = handedness.Item2;
        facts["handednessUndetermined"] = handedness.Item3;
        return new NifModelBinaryTangentResult([sourceBlock], tangents, attributes, facts, null);
    }

    private static NifModelBinaryTangentResult Refused(IReadOnlyList<int> blocks, string reason)
    {
        var facts = Facts(blocks);
        facts["reason"] = reason;
        return new NifModelBinaryTangentResult(blocks, null, [], facts, reason);
    }

    private static JsonObject Facts(IReadOnlyList<int> blocks)
    {
        return new JsonObject
        {
            ["blocks"] = NifModelNativeValues.Integers(blocks),
            ["typed"] = false,
            ["storage"] = "all +V vectors, then all +U vectors; little-endian float32 bits",
            ["mapping"] = NifModelGeometryData.TangentMappingRule,
            ["evidence"] = "PC Oblivion: existing digest-pinned NifOblivionTangentExtraRetailTests literal storage oracle",
            ["normalization"] = "none; both original vector arrays are retained as UInt32 source attributes"
        };
    }
}

// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.Numerics;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>Draw settings and frame-zero billboard geometry for the hardware renderer's MPSF rows.</summary>
internal sealed class RedguardFxSceneBillboards
{
    internal const string SizeSource = "TEXBSI BHDR";
    private static readonly SceneBillboard Facing = new(SceneBillboardAim.CameraPlane, null, true,
        Vector3.Zero, Vector3.Zero, null, Vector3.UnitZ, Vector3.UnitY, SceneBillboardRoll.Camera, lockedAxisFrame: null,
        facingProvenance: SceneValueProvenance.ReverseEngineered,
        facingEvidence: "RGFX DBCAD..DBDB7 transposes the full camera basis for the centered MPSF quad.");
    // RGFX uses point sampling for MPSF sprites (draw flags at DBC77, filter at E4549).
    private static readonly SceneSampler Sampler = new(SceneTextureWrap.ClampToEdge, SceneTextureWrap.ClampToEdge,
        SceneTextureFilter.Nearest, SceneTextureFilter.Nearest);
    private readonly RedguardFxSceneArt _art;
    private readonly Dictionary<int, (byte Flags, byte Alpha)> _settings = [];
    private readonly string? _invalid;

    internal RedguardFxSceneBillboards(RedguardFxSceneArt art, RedguardSceneSource map, CancellationToken token)
    {
        _art = art;
        var tables = map.Chunks.Where(chunk => chunk.Tag == "FLAT").ToArray();
        if (tables.Length == 1)
        {
            var table = tables[0];
            _invalid = ReadSettings(map.Bytes.Span.Slice(table.Offset, table.Length), token);
        }
        else if (tables.Length > 1)
        {
            _invalid = "multiple RGM FLAT tables";
        }
    }

    internal RedguardSceneFlat Read(int archive, int record, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (_invalid is not null)
        {
            return Missing(_invalid);
        }
        var listed = _settings.TryGetValue(128 * archive + record, out var settings);
        if (listed && settings.Flags != 0)
        {
            return Missing($"unsupported RGFX FLAT flags 0x{settings.Flags:X2}");
        }
        var (source, image, note) = _art.ReadBillboardImage(archive, record, token);
        if (source is null || image is null)
        {
            return Missing(note);
        }
        var units = source.BillboardScale == 0 ? 256 : source.BillboardScale;
        var halfWidth = source.Width * (float)units * .5f;
        var halfHeight = source.Height * (float)units * .5f;
        var opacity = listed ? Math.Min(255, settings.Alpha + 1) : 255;
        var primitive = new ScenePrimitive(source.Name, RedguardSceneFlats.CenteredQuad(halfWidth, halfHeight),
            RedguardSceneFlats.QuadIndices, materialIndex: 0, normalMode: SceneNormalMode.Flat)
        {
            NormalProvenance = new SceneNormalProvenance(SceneNormalProvenanceKind.Flat)
        };
        var node = new SceneNode(source.Name, Matrix4x4.Identity, meshIndex: 0)
        {
            Role = SceneNodeRole.Transform,
            Billboard = Facing
        };
        var material = new SceneMaterial(source.Name, new Vector4(1f, 1f, 1f, opacity / 255f),
            new SceneTextureBinding(0, 0), opacity == 255 ? SceneAlphaMode.Mask : SceneAlphaMode.Blend,
            alphaCutoff: .5f, doubleSided: true, unlit: true);
        var row = new JsonObject
        {
            ["archive"] = archive,
            ["record"] = record,
            ["name"] = source.Name,
            ["palette"] = note,
            ["width"] = source.Width,
            ["height"] = source.Height,
            ["sizeSource"] = SizeSource,
            ["scaleWord"] = source.BillboardScale,
            ["nativeUnitsPerTexel"] = units,
            ["halfWidth"] = halfWidth,
            ["halfHeight"] = halfHeight,
            ["anchor"] = "centered",
            ["frame"] = 0,
            ["frameCount"] = source.FrameCount,
            ["flatEntry"] = listed,
            ["opacity"] = opacity
        };
        var document = new ModelDocument(RedguardSceneFlats.FlatFormat, source.Name,
            [new SceneDefinition(source.Name, [0])], [node], [new SceneMesh(source.Name, [primitive])],
            materials: [material], images: [image], samplers: [Sampler],
            units: RedguardSceneUnits.Units, sourceBasis: RedguardSceneUnits.Basis,
            nativeStates: [new SceneNativeState(new SceneElementRef(SceneElementKind.Document),
                RedguardSceneFlats.FlatKind, 1, row.ToJsonString())]);
        return new RedguardSceneFlat(archive, record, document, RedguardSceneMeshes.PlacementShape(document),
            source.Width, source.Height, 0, SizeSource, null);

        RedguardSceneFlat Missing(string reason) => new(archive, record, null, null, 0, 0, 0, SizeSource, reason);
    }

    private string? ReadSettings(ReadOnlySpan<byte> bytes, CancellationToken token)
    {
        const int setCount = 512;
        var pos = setCount * 2;
        if (bytes.Length < pos)
        {
            return "truncated RGM FLAT counts";
        }
        for (var set = 0; set < setCount; set++)
        {
            token.ThrowIfCancellationRequested();
            var count = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(2 * set)..]);
            if (count > (bytes.Length - pos) / 3)
            {
                return "truncated RGM FLAT records";
            }
            for (var i = 0; i < count; i++, pos += 3)
            {
                var record = bytes[pos];
                if (record > 127 || !_settings.TryAdd(128 * set + record, (bytes[pos + 1], bytes[pos + 2])))
                {
                    return "ambiguous RGM FLAT record";
                }
            }
        }
        return pos == bytes.Length ? null : "unexpected RGM FLAT trailer";
    }
}

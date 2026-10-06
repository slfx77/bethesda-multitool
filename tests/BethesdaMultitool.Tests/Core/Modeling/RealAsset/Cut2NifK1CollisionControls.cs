using System.Numerics;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Twenty-two geometry/material/source controls, plus the inherited native-identity and TRS controls.</summary>
internal static class Cut2NifK1CollisionControls
{
    public static void AssertAll(ModelReadResult result, JsonObject expected)
    {
        var document = result.Document;
        var mesh = Assert.Single(document.Meshes);
        var primitive = Assert.Single(mesh.Primitives);
        var material = Assert.Single(document.Materials);
        Reject(Copy(document, meshes: []), expected, "membership");
        Reject(Copy(document, materials: []), expected, "membership");
        Reject(WithPrimitive(document, Copy(primitive, vertices: primitive.Vertices.Skip(1))), expected, "vertices/triangles");

        var vertices = primitive.Vertices.ToArray();
        var first = vertices[0];
        vertices[0] = first with { Position = first.Position with { X = float.BitIncrement(first.Position.X) } };
        Reject(WithPrimitive(document, Copy(primitive, vertices: vertices)), expected, "position bits");
        vertices[0] = first with { Normal = first.Normal with { X = float.BitIncrement(first.Normal.X) } };
        Reject(WithPrimitive(document, Copy(primitive, vertices: vertices)), expected, "normal bits");
        vertices = primitive.Vertices.ToArray();
        Assert.NotEqual(vertices[0].Position, vertices[1].Position);
        (vertices[0], vertices[1]) = (vertices[1], vertices[0]);
        Reject(WithPrimitive(document, Copy(primitive, vertices: vertices)), expected, "position bits");

        var indices = primitive.Indices.ToArray();
        Assert.NotEqual(indices[1], indices[2]);
        (indices[1], indices[2]) = (indices[2], indices[1]);
        Reject(WithPrimitive(document, Copy(primitive, indices: indices)), expected, "vertices/triangles");
        Reject(WithPrimitive(document, Copy(primitive, indices: primitive.Indices.Skip(3))), expected, "vertices/triangles");
        Reject(WithPrimitive(document, Copy(primitive, removeMaterial: true)), expected, "material identity");
        var nodes = document.Nodes.Select((node, index) => Copy(node, index == 3 ? 0 : null)).ToArray();
        Reject(Copy(document, nodes: nodes), expected, "mesh/skin binding");

        var source = Assert.IsType<SceneMaterialSource>(material.Source);
        Reject(Copy(document, materials: [SceneMaterial.FromSource(material.Name,
            Copy(source, baseColor: source.BaseColor with { X = float.BitIncrement(source.BaseColor.X) }), material.RenderState)]),
            expected, "factor bits");
        var emission = Assert.IsType<Vector3>(source.EmissiveColor);
        Reject(Copy(document, materials: [SceneMaterial.FromSource(material.Name,
            Copy(source, emission: emission with { X = float.BitIncrement(emission.X) }), material.RenderState)]),
            expected, "factor bits");
        Reject(Copy(document, materials: [new SceneMaterial(material.Name, source.BaseColor)]), expected, "source material missing");

        var provenance = Assert.Single(document.NativeStates, static row => row.Kind == "bmt.nif.primitive");
        Reject(Copy(document, native: document.NativeStates.Where(row => row != provenance)), expected, "provenance membership");
        var payload = JsonNode.Parse(provenance.PayloadJson)!.AsObject();
        payload["dataBlock"] = 6;
        Reject(WithProvenance(document, provenance, payload), expected, "provenance identities");
        payload = JsonNode.Parse(provenance.PayloadJson)!.AsObject();
        var ordinals = payload["triangles"]!["droppedOrdinals"]!.AsArray();
        var firstOrdinal = ordinals[0]!.GetValue<int>();
        Assert.NotEqual(firstOrdinal, ordinals[1]!.GetValue<int>());
        ordinals[0] = ordinals[1]!.GetValue<int>();
        ordinals[1] = firstOrdinal;
        Reject(WithProvenance(document, provenance, payload), expected, "omitted strip ordinals");

        CoverageControls(result.Coverage, expected);
        SourceControls(expected);
        Cut2NifK1RetainedControls.AssertNativeAndComponents(document, expected);
    }

    private static void CoverageControls(ModelSourceCoverage coverage, JsonObject expected)
    {
        var typed = coverage.Classifications.Single(static row => row.ElementIdentity == "block:7");
        var native = coverage.Classifications.Single(static row => row.ElementIdentity == "block:10");
        var changed = new ModelSourceCoverage(coverage.Source, coverage.CensusEvidence, coverage.Elements,
            coverage.Classifications.Select(row => row == typed
                ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.NativeOnly, native.Reason)
                : row == native ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.Typed) : row));
        Assert.Equal(coverage.TypedCount, changed.TypedCount);
        Assert.Equal(2, Cut2NifK1CollisionComparisons.Classifications(changed, expected).Count);
        changed = new ModelSourceCoverage(coverage.Source, coverage.CensusEvidence, coverage.Elements,
            coverage.Classifications.Select(row => row == native
                ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.NativeOnly, "other extra data") : row));
        Assert.Single(Cut2NifK1CollisionComparisons.Classifications(changed, expected));
    }

    private static void SourceControls(JsonObject expected)
    {
        var changed = expected.DeepClone().AsObject();
        changed["sourceFields"]!["5"]!["fields"]!["data"] = 6;
        Assert.Throws<InvalidDataException>(() => Cut2NifK1CollisionComparisons.Derive(changed));
        changed = expected.DeepClone().AsObject();
        changed["sourceFields"]!["5"]!["fields"]!["properties"] = new JsonArray();
        Assert.Throws<InvalidDataException>(() => Cut2NifK1CollisionComparisons.Derive(changed));
        changed = expected.DeepClone().AsObject();
        changed["sourceFields"]!["7"]!["fields"]!["payload"]!["strips"]![0]![0] = 48;
        Assert.Throws<InvalidDataException>(() => Cut2NifK1CollisionComparisons.Derive(changed));
        changed = expected.DeepClone().AsObject();
        changed["sourceFields"]!["7"]!["fields"]!["payload"]!["strips"]![0]!.AsArray().RemoveAt(0);
        Assert.Throws<InvalidDataException>(() => Cut2NifK1CollisionComparisons.Derive(changed));
    }

    private static void Reject(ModelDocument changed, JsonObject expected, string category) =>
        Assert.Contains(Cut2NifK1CollisionComparisons.Content(changed, expected),
            difference => difference.Contains(category, StringComparison.Ordinal));

    private static ModelDocument WithPrimitive(ModelDocument source, ScenePrimitive primitive)
    {
        var mesh = source.Meshes[0];
        return Copy(source, meshes: [new SceneMesh(mesh.Name, [primitive], mesh.ExtrasJson, mesh.MorphWeights)]);
    }

    private static ModelDocument WithProvenance(ModelDocument source, SceneNativeState row, JsonObject payload) =>
        Copy(source, native: source.NativeStates.Select(item => item == row
            ? new SceneNativeState(row.Target, row.Kind, row.Version, payload.ToJsonString(), row.SourceLocation, row.CopyRawContent())
            : item));

    private static ModelDocument Copy(ModelDocument source, IEnumerable<SceneNode>? nodes = null,
        IEnumerable<SceneMesh>? meshes = null, IEnumerable<SceneMaterial>? materials = null,
        IEnumerable<SceneNativeState>? native = null) =>
        new(source.SourceFormat, source.Name, source.Scenes, nodes ?? source.Nodes, meshes ?? source.Meshes,
            materials ?? source.Materials, source.Images, source.Samplers, source.Animations, source.DefaultSceneIndex,
            source.SourceIdentity, source.ExtrasJson, source.Skins, source.Diagnostics, source.Units, source.SourceBasis,
            native ?? source.NativeStates, source.LayerSets, source.Palettes, source.Cameras);

    private static ScenePrimitive Copy(ScenePrimitive source, IEnumerable<SceneVertex>? vertices = null,
        IEnumerable<int>? indices = null, bool removeMaterial = false) =>
        new(source.Name, vertices ?? source.Vertices, indices ?? source.Indices, removeMaterial ? null : source.MaterialIndex,
            source.ColorEncoding, source.MorphTargets, source.ExtrasJson, source.SkinInfluences, source.Tangents,
            source.AdditionalTextureCoordinates, source.NormalMode)
        {
            Faces = source.Faces, PointIndices = source.PointIndices, Attributes = source.Attributes,
            PrimaryColorAttributeIndex = source.PrimaryColorAttributeIndex, Purpose = source.Purpose,
            NormalProvenance = source.NormalProvenance
        };

    private static SceneNode Copy(SceneNode source, int? mesh) =>
        new(source.Name, source.LocalTrs!.Value, source.Children, mesh, source.ExtrasJson, source.SkinIndex,
            source.Presentation, source.MorphWeights, source.CameraIndex)
        {
            Role = source.Role, Visible = source.Visible, WorldComposition = source.WorldComposition,
            RestPoseProvenance = source.RestPoseProvenance, RigidSkinBinding = source.RigidSkinBinding
        };

    private static SceneMaterialSource Copy(SceneMaterialSource source, Vector4? baseColor = null, Vector3? emission = null) =>
        new(baseColor ?? source.BaseColor, source.Unlit, source.LightingModel, source.Layers, source.AmbientColor,
            source.SpecularColor, source.Glossiness, emission ?? source.EmissiveColor, source.EmissiveMultiplier,
            source.IndexOfRefraction, source.MetallicFactor, source.RoughnessFactor, source.SpecularFactor,
            source.NormalScale, source.OcclusionStrength, source.NormalGreen, source.RequiredPreparation,
            source.TransmissionFactor);
}

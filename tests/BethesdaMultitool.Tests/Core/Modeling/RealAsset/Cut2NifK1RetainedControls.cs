using System.Numerics;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Mutations of measured inputs and returned objects that must discriminate before a K1 row is migrated.</summary>
internal static class Cut2NifK1RetainedControls
{
    /// <summary>Same-count classification, reason, native-byte and compensated-TRS controls on every qualified source.</summary>
    public static void AssertAll(ModelReadResult result, JsonObject expected)
    {
        var coverage = result.Coverage;
        var node = coverage.Classifications.First(static row => row.Kind == ModelSourceCoverageKind.Typed);
        var havok = coverage.Classifications.First(static row => row.Reason == "Havok (later-cut 2)");
        var swapped = Change(coverage, coverage.Classifications.Select(row => row == node
            ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.NativeOnly, havok.Reason)
            : row == havok ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.Typed) : row));
        Assert.Equal(coverage.TypedCount, swapped.TypedCount);
        Assert.Equal(2, Cut2NifK1RetainedComparisons.Classifications(swapped, expected).Count);

        var wrongReason = Change(coverage, coverage.Classifications.Select(row => row == havok
            ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.NativeOnly, "other extra data")
            : row));
        Assert.Single(Cut2NifK1RetainedComparisons.Classifications(wrongReason, expected));
        var dropped = Change(coverage, coverage.Classifications.Select(row => row == havok
            ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.Dropped, "control") : row));
        Assert.Single(Cut2NifK1RetainedComparisons.Classifications(dropped, expected));

        var altered = expected.DeepClone().AsObject();
        var controller = altered["sourceFields"]!.AsObject().First(static pair =>
            pair.Value!["fields"]!["type"]!.GetValue<string>() == "NiTransformController").Value!["fields"]!;
        controller["managerControlled"] = true;
        Assert.Throws<InvalidDataException>(() => Cut2NifK1RetainedComparisons.Classifications(coverage, altered));
        altered = expected.DeepClone().AsObject();
        altered["sourceFields"]!["0"]!["fields"]!["type"] = "UnreviewedNode";
        Assert.Throws<InvalidDataException>(() => Cut2NifK1RetainedComparisons.Classifications(coverage, altered));
        altered = expected.DeepClone().AsObject();
        altered["sourceFields"]!["0"]!["fields"]!["extraData"] = new JsonArray();
        Assert.Throws<InvalidDataException>(() => Cut2NifK1RetainedComparisons.Classifications(coverage, altered));

        AssertNativeAndComponents(result.Document, expected);
    }

    /// <summary>Raw-retention, exact native identity and component controls, independent of the twenty-pin classifier.</summary>
    public static void AssertNativeAndComponents(ModelDocument document, JsonObject expected)
    {
        NativeControls(document, expected);
        Cut2NifK1NativeIdentityControls.AssertAll(document, expected);
        ComponentControls(document, expected);
    }

    private static ModelSourceCoverage Change(ModelSourceCoverage original, IEnumerable<ModelSourceClassification> rows)
    {
        return new ModelSourceCoverage(original.Source, original.CensusEvidence, original.Elements, rows);
    }

    private static void NativeControls(ModelDocument document, JsonObject expected)
    {
        var rows = document.NativeStates.Where(static row => row.Kind == "bmt.nif.block").ToArray();
        Assert.True(rows.Length >= 2);
        Assert.Single(Cut2NifK1RetainedComparisons.NativeRows(rows.Skip(1), expected));
        var changed = rows.ToArray();
        var first = rows[0];
        var bytes = first.CopyRawContent();
        Assert.NotEmpty(bytes);
        bytes[0] ^= 1;
        changed[0] = WithRaw(first, bytes);
        Assert.Single(Cut2NifK1RetainedComparisons.NativeRows(changed, expected));
        changed[0] = WithRaw(first, null);
        Assert.Single(Cut2NifK1RetainedComparisons.NativeRows(changed, expected));

        // Swap different raw blocks while preserving the count, original row identities and recorded extents.
        var second = Array.FindIndex(rows, 1, row => !first.CopyRawContent().AsSpan().SequenceEqual(row.CopyRawContent()));
        Assert.True(second > 0, "A native swap control requires distinct source bytes.");
        changed[0] = WithRaw(first, rows[second].CopyRawContent());
        changed[second] = WithRaw(rows[second], first.CopyRawContent());
        Assert.Equal(2, Cut2NifK1RetainedComparisons.NativeRows(changed, expected).Count);
    }

    private static SceneNativeState WithRaw(SceneNativeState row, ReadOnlyMemory<byte>? bytes)
    {
        return new SceneNativeState(row.Target, row.Kind, row.Version, row.PayloadJson, row.SourceLocation, bytes);
    }

    private static void ComponentControls(ModelDocument document, JsonObject expected)
    {
        static ModelDocument Changed(ModelDocument source, IEnumerable<SceneNode> nodes)
        {
            return new ModelDocument("nif", "retained K1 component control", source.Scenes, nodes, []);
        }

        var nodes = document.Nodes.ToArray();
        var index = Array.FindIndex(nodes, static node => node.LocalTrs is { } value &&
            value.Scale.X != 0 && value.Scale.Y != 0);
        Assert.True(index >= 0, "The TRS controls require a measured nonzero component node.");
        var original = nodes[index];
        var components = original.LocalTrs!.Value;
        nodes[index] = new SceneNode(original.Name, original.LocalTransform, original.Children);
        Assert.Contains(Cut2NifK3SkeletonComparisons.Compare(Changed(document, nodes), expected),
            static difference => difference.Contains(": TRS representation", StringComparison.Ordinal));

        var alternate = components with
        {
            Scale = new Vector3(-components.Scale.X, -components.Scale.Y, components.Scale.Z),
            Rotation = Quaternion.Concatenate(new Quaternion(0, 0, 1, 0), components.Rotation)
        };
        nodes[index] = new SceneNode(original.Name, alternate, original.Children);
        var differences = Cut2NifK3SkeletonComparisons.Compare(Changed(document, nodes), expected);
        Assert.DoesNotContain(differences, static difference => difference.Contains(": linear[", StringComparison.Ordinal));
        Assert.Contains(differences, static difference => difference.Contains(": TRS scale[", StringComparison.Ordinal));
        Assert.NotEqual((components with { Rotation = Quaternion.Identity }).ToMatrix(),
            (alternate with { Rotation = Quaternion.Identity }).ToMatrix());
    }
}

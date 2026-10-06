using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>Same-byte, same-count mutations distinguish native binding and input identity from retained payload content.</summary>
internal static class Cut2NifK1NativeIdentityControls
{
    /// <summary>Ten added controls on node/document graphs, twelve on the collision graph with mesh/material resources.</summary>
    public static void AssertAll(ModelDocument document, JsonObject expected)
    {
        var rows = document.NativeStates.Where(static row => row.Kind == "bmt.nif.block").ToArray();
        Assert.Empty(Cut2NifK1RetainedComparisons.NativeRows(rows, expected));
        var nodes = rows.Select(static (row, index) => (row, index))
            .Where(static pair => pair.row.Target.Kind == SceneElementKind.Node).ToArray();
        Assert.True(nodes.Length >= 2, "The native identity controls require two distinct placed nodes.");
        var first = nodes[0];
        var second = nodes.First(pair => pair.row.Target != first.row.Target);

        // Change one representative of every independently expected target domain to another valid document element.
        // This includes Mesh and Material on collisionboxstatic without depending on the order of returned rows.
        foreach (var group in rows.Select(static (row, index) => (row, index)).GroupBy(static pair => pair.row.Target.Kind))
        {
            var selected = group.First();
            var target = selected.row.Target.Kind == SceneElementKind.Document
                ? first.row.Target : new SceneElementRef(SceneElementKind.Document);
            RequireOne(rows, selected.index, Copy(selected.row, target, selected.row.Version, selected.row.SourceLocation!),
                expected);
        }

        RequireOne(rows, first.index, Copy(first.row, second.row.Target, first.row.Version, first.row.SourceLocation!),
            expected);
        var swapped = rows.ToArray();
        swapped[first.index] = Copy(first.row, second.row.Target, first.row.Version, first.row.SourceLocation!);
        swapped[second.index] = Copy(second.row, first.row.Target, second.row.Version, second.row.SourceLocation!);
        Assert.Equal(2, Cut2NifK1RetainedComparisons.NativeRows(swapped, expected).Count);

        RequireOne(rows, first.index, Copy(first.row, first.row.Target, first.row.Version + 1, first.row.SourceLocation!),
            expected);
        var location = first.row.SourceLocation!;
        var reference = Cut2NifK1NativeIdentity.Reference(expected);
        RequireOne(rows, first.index, WithLocation(first.row, location.SourceIdentity + "-changed", reference), expected);
        RequireOne(rows, first.index, WithLocation(first.row, location.SourceIdentity, null), expected);
        RequireOne(rows, first.index, WithLocation(first.row, location.SourceIdentity,
            new AssetReference(reference.SourceId + "-changed", reference.Path)), expected);
        RequireOne(rows, first.index, WithLocation(first.row, location.SourceIdentity,
            new AssetReference(reference.SourceId, reference.Path + ".changed")), expected);
        RequireOne(rows, first.index, WithLocation(first.row, location.SourceIdentity,
            new AssetReference(reference.SourceId, reference.Path, "other-occurrence")), expected);
    }

    private static void RequireOne(SceneNativeState[] rows, int index, SceneNativeState replacement, JsonObject expected)
    {
        var changed = rows.ToArray();
        changed[index] = replacement;
        Assert.Equal(rows.Length, changed.Length);
        Assert.Equal(rows[index].CopyRawContent(), replacement.CopyRawContent());
        Assert.Single(Cut2NifK1RetainedComparisons.NativeRows(changed, expected));
    }

    private static SceneNativeState WithLocation(SceneNativeState row, string sourceIdentity, AssetReference? reference)
    {
        var original = row.SourceLocation!;
        return Copy(row, row.Target, row.Version, new SceneSourceLocation(sourceIdentity, original.ElementIdentity,
            original.ByteOffset, original.ByteLength, reference));
    }

    private static SceneNativeState Copy(SceneNativeState row, SceneElementRef target, int version, SceneSourceLocation location)
    {
        return new SceneNativeState(target, row.Kind, version, row.PayloadJson, location, row.CopyRawContent());
    }
}

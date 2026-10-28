using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Worlds.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The scene reader's split into parts and composition (bos-level-instances, design 3.B.1 and 4.B.3) over the world
///     adapter's synthetic tree with placed objects and an armed actor (<see cref="BosLevelWorldInstancesTestData" />): one
///     decode path, the part documents declaring no layer set, the view documents one each, the composition declaring each
///     set exactly once.
/// </summary>
public sealed class BosLevelScenePartsTests
{
    private const string MarkersSet = "scene.markers";

    private const string CollisionSet = "scene.collision";

    /// <summary>
    ///     ⚑ The parts' own documents (the world, every object document and the ground) declare no layer set; the world's
    ///     view document declares scene.markers alone (its markers node) and the ground's scene.collision alone (its root,
    ///     node 0, default-off); <see cref="BosLevelSceneModelReader.Compose" /> over the parts gives the document
    ///     <c>Read</c> returns, with exactly one scene.collision and one scene.markers set, the same node, mesh and
    ///     material counts. ⛔ Near miss: composing the VIEW documents (sets declared on the parts too) carries each
    ///     part's set under its placement's scoped id, which the restatement would then declare a second time; composing
    ///     the parts' own documents carries none.
    /// </summary>
    [Fact]
    public void Parts_DeclareNoSet_AndTheCompositionDeclaresEachOnce()
    {
        var token = TestContext.Current.CancellationToken;
        var files = BosLevelWorldInstancesTestData.Files();

        var (parts, composed, read) = ReadBoth(files, token);

        Assert.Empty(parts.World.Document.LayerSets);
        Assert.NotNull(parts.Ground.Document);
        Assert.Empty(parts.Ground.Document.LayerSets);
        Assert.All(parts.Objects.Documents.Where(static document => document.Document is not null),
            static document => Assert.Empty(document.Document!.LayerSets));
        var markers = Assert.Single(parts.WorldDocumentForView.LayerSets);
        Assert.Equal(MarkersSet, markers.Id);
        Assert.Equal([parts.World.MarkersNode], markers.Members);
        Assert.NotNull(parts.GroundDocumentForView);
        var collision = Assert.Single(parts.GroundDocumentForView.LayerSets);
        Assert.Equal(CollisionSet, collision.Id);
        Assert.Equal([0], collision.Members);
        Assert.False(collision.DefaultOn);
        Assert.Equal(parts.World.Document.Nodes.Count, parts.WorldDocumentForView.Nodes.Count);

        Assert.Single(composed.LayerSets, static set => set.Id == CollisionSet);
        Assert.Single(composed.LayerSets, static set => set.Id == MarkersSet);
        Assert.Equal(read.Nodes.Count, composed.Nodes.Count);
        Assert.Equal(read.Meshes.Count, composed.Meshes.Count);
        Assert.Equal(read.Materials.Count, composed.Materials.Count);
        Assert.Equal(read.LayerSets.Select(static set => set.Id), composed.LayerSets.Select(static set => set.Id));
        Assert.True(parts.Objects.Placed.Count() >= 2, "the tree places the crate and the gunslinger");
        Assert.Equal(2, parts.Objects.DrawnWeapons.Count());

        var raw = BosLevelSceneComposition.Compose(parts.Inputs.Name, parts.World.Document, parts.Objects,
            parts.Ground.Document, "raw", token);
        Assert.Empty(raw.Document.LayerSets);
        var doubled = BosLevelSceneComposition.Compose(parts.Inputs.Name, parts.WorldDocumentForView, parts.Objects,
            parts.GroundDocumentForView, "doubled", token);
        Assert.Single(doubled.Document.LayerSets, static set =>
            set.Id != MarkersSet && set.Id.EndsWith(MarkersSet, StringComparison.Ordinal));
        Assert.Single(doubled.Document.LayerSets, static set =>
            set.Id != CollisionSet && set.Id.EndsWith(CollisionSet, StringComparison.Ordinal));
    }

    /// <summary>Reads the tree's level once into parts and composes them, and once through <c>Read</c>.</summary>
    private static (BosLevelSceneParts Parts, ModelDocument Composed, ModelDocument Read) ReadBoth(
        IReadOnlyDictionary<string, byte[]> files, CancellationToken token)
    {
        var source = new InMemoryAssetSource("bos-level-parts", StringComparer.OrdinalIgnoreCase);
        byte[]? held = null;
        AssetEntry? entry = null;
        foreach (var (path, bytes) in files)
        {
            var added = source.Add(path, bytes);
            if (string.Equals(path, BosLevelSceneFixture.DataFilePath, StringComparison.OrdinalIgnoreCase))
            {
                entry = added;
                held = bytes;
            }
        }

        Assert.NotNull(entry);
        Assert.NotNull(held);
        var item = new ModelSourceItem(source, entry);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var reader = new BosLevelSceneModelReader();
            using var partsStream = new MemoryStream(held, false);
            var partsContext = new ModelReadContext(item, partsStream, cache, ModelNativeDetail.Metadata, null, null,
                ModelReadPurpose.Conversion);
            var parts = reader.ReadParts(item, partsContext, token);
            var composed = BosLevelSceneModelReader.Compose(item, partsContext, parts, token);
            using var readStream = new MemoryStream(held, false);
            var readContext = new ModelReadContext(item, readStream, cache, ModelNativeDetail.Metadata, null, null,
                ModelReadPurpose.Conversion);
            var read = reader.Read(item, readContext, token).Document;
            return (parts, composed, read);
        }
        finally
        {
            cache.DisposeAsync().AsTask().GetAwaiter().GetResult();
            source.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }
}

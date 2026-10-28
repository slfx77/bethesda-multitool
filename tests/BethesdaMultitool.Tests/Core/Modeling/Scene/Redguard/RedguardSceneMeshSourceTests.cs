using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;

/// <summary>
///     The scene serves a selected segment from memory under facts it builds itself
///     (<see cref="ClassicContainerFacts.ForRobSegment" />); they must equal what the production virtual file system answers
///     for the same entry of the opened ROB, and the XnGine document read either way must agree.
/// </summary>
public sealed class RedguardSceneMeshSourceTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-redguard-mesh-source-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_directory, true);
    }

    /// <summary>
    ///     The segment facts serialize exactly as the opened ROB's (kind, container, entry, index, count, stored offset and
    ///     size, type word, 80-byte header), and the two documents share every vertex, index, material and palette. The
    ///     fixture puts an EMPTY segment (a placeholder, size 0) between GR_COMP and WALL, so WALL's directory index (2 of
    ///     3) differs from its index among the nonempty segments (1): both the production VFS and the scene's directory
    ///     read must answer 2. The controls, the header offset given as the stored offset (the plausible off-by-80) and the
    ///     nonempty-segment index, serialize differently.
    /// </summary>
    [Fact]
    public async Task SegmentFacts_EqualTheOpenedRobEntryFacts_AndTheDocumentsAgree()
    {
        var token = TestContext.Current.CancellationToken;
        using var fixture = new ClassicContainerFixture();
        var art = Directory.CreateDirectory(Path.Combine(_directory, "3dart")).FullName;
        var robPath = Path.Combine(art, "TEST.ROB");
        File.Copy(fixture.WriteRob(("GR_COMP", 0u, RedguardSceneTestInstall.Door()), ("ACTOR", 512u, []),
            ("WALL", 256u, RedguardSceneTestInstall.Wall())), robPath);
        await File.WriteAllBytesAsync(Path.Combine(art, "TEXTURE.352"), RedguardSceneTestInstall.Texture(), token);
        await File.WriteAllBytesAsync(Path.Combine(art, "TEST.COL"),
            XnGineTestTextureBuilder.ColFile(XnGineTestTextureBuilder.Rgb768(static i => ((byte)i, 3, 4))), token);

        var opened = fixture.OpenArchive(robPath);
        var entry = await ClassicContainerFixture.FindEntryAsync(opened, "WALL.3D");
        var expected = ClassicContainerFacts.TryQuery(opened, entry.Reference);
        Assert.NotNull(expected);
        Assert.Equal((2, 3), (expected.EntryIndex, expected.EntryCount));

        RedguardSceneMeshBytes segment;
        await using (var stream = new FileStream(robPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            segment = RedguardSceneRob.ReadDirectory(stream, ["WALL"], token).Selected["WALL"];
        }

        Assert.Equal((2, 3), (segment.Index, segment.EntryCount));
        var facts = ClassicContainerFacts.ForRobSegment("3dart/TEST.ROB", segment.Name, segment.Index,
            segment.EntryCount, segment.PayloadOffset, segment.Payload.Length, segment.TypeWord, segment.Header);
        Assert.Equal(XnGineModelNativeState.ContainerPayload(expected).ToJsonString(),
            XnGineModelNativeState.ContainerPayload(facts).ToJsonString());
        var offByHeader = ClassicContainerFacts.ForRobSegment("3dart/TEST.ROB", segment.Name, segment.Index,
            segment.EntryCount, segment.HeaderOffset, segment.Payload.Length, segment.TypeWord, segment.Header);
        Assert.NotEqual(XnGineModelNativeState.ContainerPayload(expected).ToJsonString(),
            XnGineModelNativeState.ContainerPayload(offByHeader).ToJsonString());
        var nonemptyIndex = ClassicContainerFacts.ForRobSegment("3dart/TEST.ROB", segment.Name, 1,
            segment.EntryCount, segment.PayloadOffset, segment.Payload.Length, segment.TypeWord, segment.Header);
        Assert.NotEqual(XnGineModelNativeState.ContainerPayload(expected).ToJsonString(),
            XnGineModelNativeState.ContainerPayload(nonemptyIndex).ToJsonString());

        await using var companions = ClassicModelCompanions.OpenDataRoots([art]);
        var vfs = await ReadAsync(new ModelSourceItem(opened, entry), companions);
        var source = new RedguardSceneMeshSource("TEST.ROB");
        var served = source.Add("rob/WALL.3D", segment.Payload.ToArray(), facts, "test");
        var scene = await ReadAsync(new ModelSourceItem(source, served), companions);
        Assert.Equal(vfs.Meshes[0].Primitives.Count, scene.Meshes[0].Primitives.Count);
        for (var k = 0; k < vfs.Meshes[0].Primitives.Count; k++)
        {
            Assert.Equal(vfs.Meshes[0].Primitives[k].Vertices, scene.Meshes[0].Primitives[k].Vertices);
            Assert.Equal(vfs.Meshes[0].Primitives[k].Indices, scene.Meshes[0].Primitives[k].Indices);
        }

        Assert.Equal(vfs.Materials.Select(static material => (material.Name, material.BaseColor)),
            scene.Materials.Select(static material => (material.Name, material.BaseColor)));
        Assert.Equal(vfs.Images.Select(static image => image.Source?.Original?.Sha256),
            scene.Images.Select(static image => image.Source?.Original?.Sha256));
        Assert.Equal(Assert.Single(vfs.Palettes).OriginalSha256, Assert.Single(scene.Palettes).OriginalSha256);
        Assert.Equal(XnGineModelTestSupport.Rows(vfs, XnGineModelNativeState.ContainerKind).Single().PayloadJson,
            XnGineModelTestSupport.Rows(scene, XnGineModelNativeState.ContainerKind).Single().PayloadJson);
    }

    /// <summary>The source answers only what it was given: foreign references are refused, unknown paths have no facts.</summary>
    [Fact]
    public async Task MeshSource_AnswersOnlyItsOwnRecords()
    {
        var token = TestContext.Current.CancellationToken;
        var facts = ClassicContainerFacts.ForRobSegment("3dart/TEST.ROB", "WALL", 0, 1, 100, 3, 0, new byte[80]);
        var source = new RedguardSceneMeshSource("TEST.ROB");
        var entry = source.Add("rob/WALL.3D", [1, 2, 3], facts, "test");
        Assert.Same(facts, source.TryGetContainerFacts(entry.Reference));
        Assert.Null(source.TryGetContainerFacts(new AssetReference(source.Id, "rob/OTHER.3D")));
        Assert.Throws<ArgumentException>(() => source.TryGetContainerFacts(new AssetReference("elsewhere", "rob/WALL.3D")));
        await Assert.ThrowsAsync<FileNotFoundException>(async () =>
        {
            await using var missing = await source.OpenReadAsync(new AssetReference(source.Id, "rob/OTHER.3D"), token);
        });
        Assert.Throws<InvalidOperationException>(() => source.Add("rob/WALL.3D", [4], facts, "again"));
        await using (var stream = await source.OpenReadAsync(entry.Reference, token))
        {
            using var output = new MemoryStream();
            await stream.CopyToAsync(output, token);
            Assert.Equal(new byte[] { 1, 2, 3 }, output.ToArray());
        }

        await source.DisposeAsync();
        await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
        {
            await using var retired = await source.OpenReadAsync(entry.Reference, token);
        });
    }

    /// <summary>A header that is not 80 bytes and an index outside the directory are refused.</summary>
    [Fact]
    public void ForRobSegment_RefusesAShortHeaderAndAnIndexOutsideItsDirectory()
    {
        Assert.Throws<ArgumentException>(() =>
            ClassicContainerFacts.ForRobSegment("TEST.ROB", "WALL", 0, 1, 100, 0, 0, new byte[79]));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ClassicContainerFacts.ForRobSegment("TEST.ROB", "WALL", 1, 1, 100, 0, 0, new byte[80]));
        var facts = ClassicContainerFacts.ForRobSegment("maps/../3dart/TEST.ROB", "WALL", 0, 1, 100, 0, 512, new byte[80]);
        Assert.Equal("TEST.ROB", facts.ContainerName);
        Assert.Equal(ClassicContainerKind.RedguardRob, facts.Kind);
        Assert.Equal(512u, facts.SegmentType);
        Assert.False(facts.IsCompressed);
        Assert.Null(facts.EntryId);
    }

    private static async Task<ModelDocument> ReadAsync(ModelSourceItem item, ClassicModelCompanions companions)
    {
        var token = TestContext.Current.CancellationToken;
        await using var input = await item.OpenReadAsync(token);
        await using var cache = BethesdaModelRegistration.CreateCache();
        var context = new ModelReadContext(item, input, cache,
            ModelNativeDetail.Metadata,
            new Dictionary<string, string> { [BethesdaModelRegistration.GameOption] = "redguard" },
            companions.ResolveAsync, ModelReadPurpose.Inspection);
        var document = new XnGineModelReader().Read(item, context, token).Document;
        SceneValidation.ValidateStructure(document, token);
        return document;
    }
}

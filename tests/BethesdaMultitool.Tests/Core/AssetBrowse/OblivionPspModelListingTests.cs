using System.Numerics;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Core.Modeling.OblivionPsp;
using BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Models.Export;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;
using static BethesdaMultitool.Tests.Core.Worlds.OblivionPsp.OblivionPspPlacedObjectsTestData;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The models of an Oblivion PSP pack in Explore's Assets: their folder, names and bytes
///     (<see cref="OblivionPspModelFileSystem" />), the outline they are listed from
///     (<see cref="OblivionPspMemberOutline" />), their preview (<see cref="OblivionPspModelPreview" />) and their
///     export, on synthetic packs no production writer makes.
/// </summary>
public sealed class OblivionPspModelListingTests : IDisposable
{
    private static readonly AssetExtractionOptions Original = new(null, false, false, null, false, false,
        null, false, false, false, null, false, null, 0, null);

    private readonly DirectoryInfo _output = Directory.CreateTempSubdirectory("bmt-psp-model-listing-");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _output.Delete(true);

    /// <summary>The pack, its folder and an image of its disc list the same two models, with the same bytes.</summary>
    [Theory]
    [InlineData("pack")]
    [InlineData("folder")]
    [InlineData("image")]
    public void ASource_ListsTheModelsOfItsMembers(string form)
    {
        using var tree = OblivionPspClumpTestData.CreateInstall();
        tree.Write(OblivionPspDiscTestData.BootPath, [0x7F, (byte)'E', (byte)'L', (byte)'F']);
        using var disc = OblivionPspDiscTestData.CreateDisc(tree.Root);
        using var session = form switch
        {
            "pack" => AssetBrowseSession.OpenArchive(OblivionPspClumpTestData.PackPath(tree), true, Token),
            "image" => AssetBrowseSession.TryOpenGameArchive(disc.Image, true, Token),
            _ => AssetBrowseSession.TryOpenGameRoot(tree.Root, true, Token)
        };
        Assert.NotNull(session);

        var models = Models(session);

        Assert.Equal([@"Models\Box\Crate.dff", @"Models\Box\fx.rws"], models.Select(static node => node.VirtualPath));
        Assert.Equal(["Box/0001.clump", "Box/0002.rws"], models.Select(static node => node.ModelAddress));
        Assert.All(models, static node => Assert.Equal(AssetNodeKind.Model, node.Kind));
        Assert.Equal(CrateClump(), session.FileSystem.TryReadAllBytes(models[0].VirtualPath));
        Assert.Equal(FxRws(), session.FileSystem.TryReadAllBytes(models[1].VirtualPath));
        Assert.Equal([CrateClump().Length, FxRws().Length], models.Select(static node => (int)node.Size));
        Assert.Equal(form != "folder", OblivionPspModelFileSystem.ArchiveOf(session.FileSystem) is not null);

        // What the source lists itself is all still there.
        Assert.Contains(Leaves(session.Root), static node => node.ModelAddress is null);
    }

    /// <summary>Nothing is listed where a caller asked for no look into the files, and for any other archive.</summary>
    [Fact]
    public void NoModels_WithoutLookingIntoTheFiles()
    {
        using var tree = OblivionPspClumpTestData.CreateInstall();
        using var session = AssetBrowseSession.OpenArchive(OblivionPspClumpTestData.PackPath(tree), false, Token);

        Assert.Empty(Models(session));
        Assert.Null(OblivionPspModelFileSystem.Of(session.FileSystem));
        Assert.IsType<ArchiveFileSystem>(OblivionPspModelFileSystem.ArchiveOf(session.FileSystem));
    }

    /// <summary>
    ///     A model is named by its resource, else by the file it was made from, else by the entity that shows it, else
    ///     by that entity's class, or what the member's name adds to it, else by the member. A number of the build
    ///     machine is no name, an extension in a name is not repeated, and equal names are told apart.
    /// </summary>
    [Theory]
    [InlineData("Hall", "Scene object 3", "Scene object 8", "Hall")]
    [InlineData("CSceneObject.Hall", "Hall 3", "Hall 8", "CSceneObject.Hall")]
    public void Names_ArePutTogetherFromWhatTheMemberSays(string member, string fourth, string last, string unshown)
    {
        var guids = Enumerable.Range(0, 9).Select(Id).ToArray();
        var bytes = Concat(
            Registry(("CSceneObject", 3)),
            Model("Iron mace.DFF", guids[0], @"z:\w\other.dff"),
            Model(string.Empty, guids[1], @"z:\w\steel bow.dff"),
            Model(guids[2].ToString("B"), guids[2], $@"z:\w\{guids[2]:B}.dff"),
            Model(string.Empty, guids[3], $@"z:\w\{guids[3]}.dff"),
            Model(string.Empty, guids[4], string.Empty),
            Model("Torch", guids[5], string.Empty),
            Model("torch", guids[6], string.Empty),
            Model("a/b: c?. ", guids[7], string.Empty),
            Model(string.Empty, guids[8], string.Empty),
            Entity("CSceneObject", Guid.NewGuid(), 0, Named("Chapel door"), Attach(guids[2])),
            Entity("CSceneObject", Guid.NewGuid(), 0, Attach(guids[3])),
            Entity("CSceneObject", Guid.NewGuid(), 0, Attach(guids[8])));

        var catalog = OblivionPspMemberCatalog.TryRead(member, bytes, out var error);
        Assert.True(catalog is not null, error);
        Assert.Equal(
            [
                "Iron mace.dff", "steel bow.dff", "Chapel door.dff", fourth + ".dff", unshown + ".dff",
                "Torch (resource 5).dff", "torch (resource 6).dff", "a_b_ c_.dff", last + ".dff"
            ],
            OblivionPspModelFileSystem.Names(member, catalog.Models));

        static byte[] Model(string name, Guid guid, string path) =>
            Resource(name, guid, "rwID_CLUMP", path, CrateClump());
    }

    /// <summary>A class name becomes words.</summary>
    [Theory]
    [InlineData("CSceneObject", "Scene object")]
    [InlineData("CEnemyBehaviourLoot", "Enemy behaviour loot")]
    [InlineData("Crate", "Crate")]
    [InlineData("C", "C")]
    [InlineData("", "")]
    public void Words_OfAClassName(string className, string words)
    {
        Assert.Equal(words, OblivionPspModelFileSystem.Words(className));
    }

    /// <summary>
    ///     The outline gives the catalog of the whole member, and the long payloads between its headers stay unread:
    ///     the body of a clump is zero in it.
    /// </summary>
    [Fact]
    public void Outline_GivesTheSameCatalogWithoutThePayloads()
    {
        var long1 = Parent(0x10, Chunk(0x01, [.. Enumerable.Repeat((byte)0xAB, 100_000)]));
        var member = Concat(
            Registry(("CStaticObject", 2)),
            Resource("First", Id(1), "rwID_CLUMP", @"z:\first.dff", long1),
            Resource("Second", Id(2), "rwID_RWS", @"z:\second.rws",
                Concat(GroupStart("G"), Chunk(0x29, new byte[40_000]), long1, GroupEnd())),
            Entity("CStaticObject", Id(3), 0, Named("one"), Attach(Id(1))),
            Entity("CStaticObject", Id(4), 0, Named("two"), Attach(Id(2))));
        using var tree = new OblivionPspWorldTestData.Install();
        tree.Write("PSP_GAME/PARAM.SFO", [0x00, 0x50, 0x53, 0x46]);
        tree.Write("PSP_GAME/USRDIR/GR.ARC", Pack(("Long", member), ("Box", OblivionPspClumpTestData.Box())));
        using var install = OblivionPspWorldInstall.Open(tree.Root);

        foreach (var entry in install.Archive.Entries)
        {
            var whole = install.Read(entry);
            var outline = OblivionPspMemberOutline.Read(install, entry);

            Assert.Equal(whole.Length, outline.Length);
            Assert.Equal(Listing(entry.Name, whole), Listing(entry.Name, outline));
        }

        var read = OblivionPspMemberOutline.Read(install, install.Archive.Entries[0]);
        Assert.Equal(200_000, member.Count(static value => value == 0xAB));
        Assert.InRange(read.Count(static value => value == 0xAB), 0, 4 * 16_384);
    }

    /// <summary>
    ///     The preview: the crate stands where the game's attachment puts it (its root frame's place dropped), turned
    ///     to the viewer's Z up frame, textured, and drawn solid at the color it stores.
    /// </summary>
    [Fact]
    public void Preview_DrawsTheModelWithItsTexture()
    {
        using var tree = OblivionPspClumpTestData.CreateInstall();
        using var session = AssetBrowseSession.OpenArchive(OblivionPspClumpTestData.PackPath(tree), true, Token);

        var scene = Preview(session, "Crate.dff");

        var part = Assert.Single(scene.MeshParts).Submesh;
        Assert.Equal(6, part.Triangles.Length);
        Assert.Equal(new Vector3(1, -1, 0), scene.Bounds?.Minimum);
        Assert.Equal(new Vector3(2, 0, 0), scene.Bounds?.Maximum);
        Assert.All(part.VertexColors!, static value => Assert.Equal(255, value));
        Assert.False(part.HasAlphaBlend);
        Assert.Equal("psp/crate", part.DiffuseTexturePath);
        Assert.Equal([@"textures\psp\crate"], scene.GeneratedTextures.Keys);
        Assert.Contains(scene.SourceNotes,
            static note => note.StartsWith("textures: crate from ", StringComparison.Ordinal));

        // The quad's stored normal points up; a mirrored turn would leave its front below.
        var corners = part.Triangles.Take(3).Select(index => new Vector3(part.Positions.AsSpan(index * 3, 3)))
            .ToArray();
        Assert.True(Vector3.Cross(corners[1] - corners[0], corners[2] - corners[0]).Z > 0);
    }

    /// <summary>An effect: its glow adds to what is behind it, and the emitter beside it is named, not drawn.</summary>
    [Fact]
    public void Preview_SaysWhatItLeavesOut()
    {
        using var tree = OblivionPspClumpTestData.CreateInstall();
        using var session = AssetBrowseSession.OpenArchive(OblivionPspClumpTestData.PackPath(tree), true, Token);

        var scene = Preview(session, "fx.rws");

        var part = Assert.Single(scene.MeshParts).Submesh;
        Assert.True(part.HasAlphaBlend);
        Assert.Equal((6, 0), (part.SrcBlendMode, part.DstBlendMode));
        Assert.Contains("1 of 2 parts is a particle emitter, not drawn", scene.SourceNotes);
    }

    /// <summary>The stored bytes of a color come back through the document, and a see-through one blends.</summary>
    [Fact]
    public void Preview_KeepsTheStoredColors()
    {
        using var tree = new OblivionPspWorldTestData.Install();
        tree.Write("PSP_GAME/PARAM.SFO", [0x00, 0x50, 0x53, 0x46]);
        tree.Write("PSP_GAME/USRDIR/GR.ARC", Pack(("Colors", Concat(
            Resource("Lamp", Id(1), "rwID_CLUMP", string.Empty, LampClump()),
            Resource("Glass", Id(2), "rwID_CLUMP", string.Empty, GlassClump())))));
        using var session = AssetBrowseSession.OpenArchive(OblivionPspClumpTestData.PackPath(tree), true, Token);

        var lamp = Preview(session, "Lamp.dff");
        var glass = Assert.Single(Preview(session, "Glass.dff").MeshParts).Submesh;

        Assert.Equal([LampGray, LampGray, LampGray, 255],
            Assert.Single(lamp.MeshParts).Submesh.VertexColors!.Take(4));
        Assert.Contains("drawn without light: the game lights it with the place it stands in", lamp.SourceNotes);
        Assert.Contains("untextured part: the texture crate is not among those this model loads", lamp.SourceNotes);
        Assert.Equal((true, 6, 7), (glass.HasAlphaBlend, (int)glass.SrcBlendMode, (int)glass.DstBlendMode));
        Assert.Equal(0x80, glass.VertexColors![3]);
    }

    /// <summary>A model of nothing but emitters says so instead of drawing an empty picture.</summary>
    [Fact]
    public void Preview_OfAnEffectOfParticlesSaysSo()
    {
        using var tree = OblivionPspClumpTestData.CreateSparksInstall();
        using var session = AssetBrowseSession.OpenArchive(OblivionPspClumpTestData.PackPath(tree), true, Token);

        var refusal = Assert.Throws<InvalidDataException>(() => Preview(session, "Sparks.dff"));

        Assert.Equal("Sparks.dff is a particle emitter, not drawn.", refusal.Message);
    }

    /// <summary>The export writes the stored file, or a GLB, under the path the tree shows; a tile draws it.</summary>
    [Fact]
    public async Task Export_WritesTheStoredFileOrAGlb()
    {
        using var tree = OblivionPspClumpTestData.CreateInstall();
        using var session = AssetBrowseSession.OpenArchive(OblivionPspClumpTestData.PackPath(tree), true, Token);
        var node = Models(session)[0];

        var original = await Extract(session, node, Original);
        var converted = await Extract(session, node, Original with { Mesh = "glb" });

        Assert.True(original.Success, original.Error);
        Assert.Equal(CrateClump(), await File.ReadAllBytesAsync(original.OutputPath!, Token));
        Assert.Equal(Path.Combine(_output.FullName, "Models", "Box", "Crate.dff"), original.OutputPath);
        Assert.True(converted.Success, converted.Error);
        Assert.Equal("glTF"u8.ToArray(), (await File.ReadAllBytesAsync(converted.OutputPath!, Token))[..4]);
        Assert.True(ClassicMeshThumbnailSource.IsCandidate(node));
    }

    private async Task<AssetExportResult> Extract(AssetBrowseSession session, AssetNode node,
        AssetExtractionOptions options)
    {
        var results = new Results();
        await AssetSelectionExtraction.RunAsync(session, [node], options, _output.FullName, true, results, _ => { },
            Token);
        return Assert.Single(results);
    }

    private static BethesdaViewerScene Preview(AssetBrowseSession session, string name)
    {
        var node = Assert.Single(Models(session), node => node.Name == name);
        var scene = ClassicMeshPreviewSource.TryLoad(session, node, Token);
        Assert.NotNull(scene);
        return scene;
    }

    private static List<AssetNode> Models(AssetBrowseSession session)
    {
        return Leaves(session.Root).Where(static node => node.ModelAddress is not null).ToList();
    }

    private static IEnumerable<AssetNode> Leaves(AssetNode node)
    {
        return node.Children.Count == 0 ? [node] : node.Children.SelectMany(Leaves);
    }

    private static Guid Id(int last) => new($"72000000-0000-0000-0000-00000000000{last}");

    /// <summary>All a catalog says of a member, one line a resource.</summary>
    private static List<string> Listing(string name, byte[] bytes)
    {
        var catalog = OblivionPspMemberCatalog.TryRead(name, bytes, out var error);
        return catalog is null
            ? ["refused: " + error]
            :
            [
                $"{catalog.Shape} {catalog.DeclaresZone} {catalog.EntityCount} {catalog.OtherChunks}",
                .. catalog.Resources.Select(static resource =>
                    $"{resource.Ordinal} {resource.Role} {resource.Label} {resource.Address} {resource.FirstClump} " +
                    $"{resource.Wrapper} {string.Join(',', resource.AttachedBy)}")
            ];
    }

    private sealed class Results : List<AssetExportResult>, IProgress<AssetExportResult>
    {
        public void Report(AssetExportResult result) => Add(result);
    }
}

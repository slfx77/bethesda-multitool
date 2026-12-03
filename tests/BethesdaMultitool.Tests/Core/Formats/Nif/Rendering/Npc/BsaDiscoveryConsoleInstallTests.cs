using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     The Xbox 360 Oblivion layout in miniature, seen from an archive opened by itself (the archive route of
///     <see cref="NifBrowserService.CreateFromBsa" />, which the Assets preview and tiles, <c>render model</c> and
///     Model Tools take): <c>disc\data\Meshes\m.bsa</c> holds a model, <c>disc\data\Textures\t.bsa</c> a texture,
///     each alone in its folder, and the <c>Oblivion.ini</c> at the disc root lists both by <c>D:\</c> path. Before
///     the fix the archive's own folder was all the route searched, so the model had no texture source (look 122,
///     build 80: the will-o'-the-wisp drew white). Every test names the reading it rules out.
/// </summary>
public sealed class BsaDiscoveryConsoleInstallTests : IDisposable
{
    private const string ListLine = @"sArchiveList=D:\data\Meshes\m.bsa, D:\data\Textures\t.bsa";

    private readonly string _workspace = Directory.CreateTempSubdirectory("bsa-discovery-console-").FullName;

    private string Disc => Path.Combine(_workspace, "disc");

    private string MeshesArchive => Path.Combine(Disc, "data", "Meshes", "m.bsa");

    private string TexturesArchive => Path.Combine(Disc, "data", "Textures", "t.bsa");

    public void Dispose()
    {
        try
        {
            Directory.Delete(_workspace, true);
        }
        catch (IOException)
        {
            // Best-effort cleanup; leaked temp dirs are harmless.
        }
    }

    /// <summary>
    ///     The archive's folder holds no texture archive; the folder above it is a Data folder the ini lists archives
    ///     for, so the model archive takes the listed texture archive and no other mesh archive. Near misses: the old
    ///     rule (the archive's own folder) gives none; reading the ini for the archive's own folder finds no ini.
    /// </summary>
    [Fact]
    public void AnArchiveOneFolderBelowAListedDataFolderTakesTheListedTextureArchive()
    {
        WriteDisc();
        WriteIni(ListLine);

        using var service = NifBrowserService.CreateFromBsa(MeshesArchive);

        Assert.Equal([TexturesArchive], service.TexturePaths);
        Assert.Equal([MeshesArchive], service.ExternalMeshArchivePaths);
    }

    /// <summary>
    ///     Without the ini the archive's own folder is all that is searched, as before: no texture archive. Near miss:
    ///     a sweep of the sibling folders, or of the whole tree, finds t.bsa with no list naming it.
    /// </summary>
    [Fact]
    public void WithoutTheIniTheArchivesOwnFolderIsAllThatIsSearched()
    {
        WriteDisc();

        using var service = NifBrowserService.CreateFromBsa(MeshesArchive);

        Assert.Empty(service.TexturePaths);
    }

    /// <summary>
    ///     A listed archive that is not on disk is skipped and the rest of the list still counts, and an archive the
    ///     list does not name stays out even in a listed folder. Near misses: stopping at the missing entry (or
    ///     throwing) loses t.bsa; a sweep of data\Textures adds u.bsa.
    /// </summary>
    [Fact]
    public void AMissingEntryIsSkippedAndAnUnlistedArchiveStaysOut()
    {
        WriteDisc();
        WriteBsa(Path.Combine(Disc, "data", "Textures", "u.bsa"), @"textures\wisp\other.dds", "other"u8.ToArray());
        WriteIni(@"sArchiveList=D:\data\Textures\gone.bsa, D:\data\Meshes\m.bsa, D:\data\Textures\t.bsa");

        using var service = NifBrowserService.CreateFromBsa(MeshesArchive);

        Assert.Equal([TexturesArchive], service.TexturePaths);
    }

    /// <summary>
    ///     An ini whose list names only missing archives declares none, so the archive's own folder (no texture
    ///     archive, a second mesh archive) is discovered as before and the mesh archive beside it kept. Near miss: a
    ///     rule keyed on the ini's presence turns to data\, whose list mounts nothing, and loses beside.bsa.
    /// </summary>
    [Fact]
    public void AListNamingOnlyMissingArchivesKeepsTheArchivesOwnFolder()
    {
        WriteDisc();
        var beside = Path.Combine(Disc, "data", "Meshes", "beside.bsa");
        WriteBsa(beside, @"meshes\wisp\beside.nif", Triangle());
        WriteIni(@"sArchiveList=D:\data\Textures\gone.bsa");

        using var service = NifBrowserService.CreateFromBsa(MeshesArchive);

        Assert.Empty(service.TexturePaths);
        Assert.Equal([MeshesArchive, beside], service.ExternalMeshArchivePaths);
    }

    /// <summary>
    ///     The PC layout keeps its rule: the archives sit at the top of Data, so the meshes archive's own folder yields
    ///     a texture archive and the install's ini (relative paths, as a PC ini names them) is not read; nothing one
    ///     folder down is added. Near miss: a sweep below Data adds deep.bsa. The answer is the one before the fix (a
    ///     pin).
    /// </summary>
    [Fact]
    public void APcDataFolderKeepsItsOwnTextureArchive()
    {
        var install = Path.Combine(_workspace, "pc");
        var meshes = Path.Combine(install, "Data", "m.bsa");
        var textures = Path.Combine(install, "Data", "t.bsa");
        WriteBsa(meshes, @"meshes\wisp\skeleton.nif", "nif"u8.ToArray());
        WriteBsa(textures, @"textures\wisp\container.dds", "texture"u8.ToArray());
        WriteBsa(Path.Combine(install, "Data", "Textures", "deep.bsa"), @"textures\wisp\deep.dds", "deep"u8.ToArray());
        File.WriteAllText(Path.Combine(install, ConsoleArchiveList.IniFileName),
            "[Archive]\r\n" + @"sArchiveList=Data\m.bsa, Data\t.bsa", Encoding.Latin1);

        using var service = NifBrowserService.CreateFromBsa(meshes);

        Assert.Equal([textures], service.TexturePaths);
    }

    /// <summary>
    ///     An archive the list does not name, one folder below a folder the same ini lists archives for (the disc's
    ///     Data2 twins), takes that list too: its texture archive and, after itself, the listed meshes archive. Near
    ///     miss: a rule that needs the list to name the opened archive leaves the twin with no texture archive.
    /// </summary>
    [Fact]
    public void ATwinTheListDoesNotNameTakesItsInstallsList()
    {
        WriteDisc();
        WriteIni(ListLine);
        var twin = Path.Combine(Disc, "Data2", "Meshes", "m.bsa");
        Directory.CreateDirectory(Path.GetDirectoryName(twin)!);
        File.Copy(MeshesArchive, twin);

        using var service = NifBrowserService.CreateFromBsa(twin);

        Assert.Equal([TexturesArchive], service.TexturePaths);
        Assert.Equal([twin, MeshesArchive], service.ExternalMeshArchivePaths);
    }

    /// <summary>
    ///     An archive the list does not name that holds textures itself, one folder below the listed Data folder (a
    ///     mod's archive in data\Mods), keeps its own folder's discovery: that folder yields a texture archive, so no
    ///     list is read. Near miss: turning to the Data folder whenever a list is declared drops the archive from its
    ///     own texture set (t.bsa instead) and adds m.bsa as a mesh archive.
    /// </summary>
    [Fact]
    public void AnUnlistedArchiveHoldingTexturesKeepsItsOwnFolder()
    {
        WriteDisc();
        WriteIni(ListLine);
        var mod = Path.Combine(Disc, "data", "Mods", "mod.bsa");
        WriteBsa(mod, [(@"meshes\mod\lamp.nif", Triangle()), (@"textures\mod\lamp.dds", "lamp"u8.ToArray())]);

        using var service = NifBrowserService.CreateFromBsa(mod);

        Assert.Equal([mod], service.TexturePaths);
        Assert.Equal([mod], service.ExternalMeshArchivePaths);
    }

    /// <summary>
    ///     An archive directly in a folder beside the ini (disc\Data2\x.bsa) is not one folder below a Data folder:
    ///     its grandparent is the disc root, which holds the ini itself, so its own folder is discovered as before.
    ///     Near miss: a gate that takes any list read for the grandparent discovers the disc root, whose Data child
    ///     (data) gives t.bsa and m.bsa.
    /// </summary>
    [Fact]
    public void AnArchiveDirectlyBesideTheIniKeepsItsOwnFolder()
    {
        WriteDisc();
        WriteIni(ListLine);
        var beside = Path.Combine(Disc, "Data2", "x.bsa");
        WriteBsa(beside, @"meshes\wisp\x.nif", Triangle());

        using var service = NifBrowserService.CreateFromBsa(beside);

        Assert.Empty(service.TexturePaths);
        Assert.Equal([beside], service.ExternalMeshArchivePaths);
    }

    /// <summary>
    ///     The Assets route itself: a model read from the listed meshes archive is prepared with the listed texture
    ///     archive as its scene's texture source, the set the viewer and the tile capture resolve through. Near
    ///     miss: before the fix the scene named no texture source (look 122's misses).
    /// </summary>
    [Fact]
    public void ThePreviewSceneOfAModelInTheListedArchiveNamesTheTextureArchive()
    {
        WriteDisc();
        WriteIni(ListLine);
        var token = TestContext.Current.CancellationToken;

        BethesdaViewerScene scene;
        using (var session = AssetBrowseSession.OpenArchive(MeshesArchive, cancellationToken: token))
        {
            var node = Find(session.Root, @"meshes\wisp\skeleton.nif");
            var prepared = AssetNifPreviewSource.Load(session, node, token, out _, out var winningSource);
            Assert.Equal(MeshesArchive, winningSource);
            scene = Assert.IsType<BethesdaViewerScene>(prepared.Scene);
        }

        Assert.Equal([TexturesArchive], scene.TextureSourcePaths);
        Assert.NotEmpty(scene.MeshParts);
    }

    /// <summary>The node of <paramref name="virtualPath" /> under <paramref name="root" />, or a failure.</summary>
    internal static AssetNode Find(AssetNode root, string virtualPath)
    {
        return FindOrNull(root, virtualPath) ?? throw new InvalidOperationException("No node " + virtualPath);
    }

    private static AssetNode? FindOrNull(AssetNode node, string virtualPath)
    {
        if (VfsPath.Normalize(node.VirtualPath).Equals(virtualPath, StringComparison.OrdinalIgnoreCase))
        {
            return node;
        }

        return node.Children
            .Select(child => FindOrNull(child, virtualPath))
            .FirstOrDefault(found => found is not null);
    }

    private static void WriteBsa(string path, string entry, byte[] data)
    {
        WriteBsa(path, [(entry, data)]);
    }

    /// <summary>An archive of <paramref name="files" />, its header flags taken from their folders.</summary>
    private static void WriteBsa(string path, (string Entry, byte[] Data)[] files)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var writer = BsaWriter.CreateWithAutoFlags(files.Select(static file => file.Entry));
        foreach (var (entry, data) in files)
        {
            writer.AddFile(entry, data);
        }

        writer.Write(path, TestContext.Current.CancellationToken);
    }

    /// <summary>One FNV triangle, laid out as <c>AssetNifPreviewSourceTests</c> lays out its own.</summary>
    private static byte[] Triangle()
    {
        var builder = new NifTestFileBuilder(false, 34);
        var rootName = builder.AddString("Root");
        var shapeName = builder.AddString("Triangle");
        builder.AddBlock("NiNode", writer => NifTestBlockLayouts.Node(writer, 34, rootName, [1]));
        builder.AddBlock("NiTriShape", writer =>
            NifTestBlockLayouts.GeometryShape(writer, 34, shapeName, 2, properties: [3]));
        builder.AddBlock("NiTriShapeData", writer =>
        {
            NifTestBlockLayouts.GeometryData(writer, new NifTestGeometryStreams
            {
                Vertices = [0, 0, 0, 1, 0, 0, 0, 1, 0],
                Normals = [0, 0, 1, 0, 0, 1, 0, 0, 1]
            });
            NifTestBlockLayouts.TriShapeDataTail(writer, [0, 1, 2]);
        });
        builder.AddBlock("NiTexturingProperty", writer =>
            NifTestBlockLayouts.TexturingProperty(writer, applyMode: 2, baseMap: null));
        return builder.Build();
    }

    /// <summary>The model archive (one triangle) and the texture archive, each alone in its folder; no ini.</summary>
    private void WriteDisc()
    {
        WriteBsa(MeshesArchive, @"meshes\wisp\skeleton.nif", Triangle());
        WriteBsa(TexturesArchive, @"textures\wisp\container.dds", "texture"u8.ToArray());
    }

    private void WriteIni(string listLine)
    {
        Directory.CreateDirectory(Disc);
        File.WriteAllText(Path.Combine(Disc, ConsoleArchiveList.IniFileName), "[Archive]\r\n" + listLine,
            Encoding.Latin1);
    }
}

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the archive route on the Oblivion Xbox 360 retail build (2006-2-13),
///     whose meshes archive sits alone in <c>data\Meshes</c> while the build's <c>Oblivion.ini</c> lists the textures
///     archive in <c>data\Textures</c>, and on the Steam build (2022-6-18) as the PC control. The expected values were
///     measured without BMT (TestOutput/matrix-plan-20261116/OB-X360-ARCHIVE-TEXTURES/design/measure: the archives'
///     header flags, the folders' listings, the texture names the two NIFs hold) and the texture sizes come from
///     OB-X360-MEASURE's census (out/tex_census.jsonl).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BsaDiscoveryConsoleInstallRetailTests
{
    private const string TexturesArchive = @"data\Textures\Oblivion - Textures.bsa";
    private const string Wisp = @"meshes\creatures\willothewisp\skeleton.nif";

    /// <summary>The Steam build's nine archives whose header flags name textures, in its listing order.</summary>
    private static readonly string[] SteamTextureArchives =
    [
        "DLCBattlehornCastle.bsa", "DLCFrostcrag.bsa", "DLCHorseArmor.bsa", "DLCOrrery.bsa",
        "DLCShiveringIsles - Textures.bsa", "DLCThievesDen.bsa", "DLCVileLair.bsa", "Knights.bsa",
        "Oblivion - Textures - Compressed.bsa"
    ];

    /// <summary>
    ///     The meshes archive is alone in its folder (the old rule's whole search, which found no texture archive:
    ///     look 122) and the ini beside data lists the textures archive: the archive route takes it, and no other
    ///     mesh archive (the Data2 twin is not listed).
    /// </summary>
    [Fact]
    public void TheMeshesArchiveTakesTheTexturesArchiveTheIniLists()
    {
        var build = Build();
        var meshes = MeshesArchive(build);

        using var service = NifBrowserService.CreateFromBsa(meshes);

        Assert.Equal(["Oblivion - Meshes.bsa"],
            Directory.GetFiles(Path.GetDirectoryName(meshes)!, "*.bsa").Select(static path => Path.GetFileName(path)));
        Assert.Equal([TexturesArchive], service.TexturePaths.Select(path => Relative(build, path)));
        Assert.Equal([meshes], service.ExternalMeshArchivePaths);
    }

    /// <summary>
    ///     The Data2 twin of the meshes archive, which the ini does not list, takes the same textures archive.
    /// </summary>
    [Fact]
    public void TheData2TwinOfTheMeshesArchiveTakesTheSameTexturesArchive()
    {
        var build = Build();

        using var service = NifBrowserService.CreateFromBsa(
            Path.Combine(build, "Data2", "Meshes", "Oblivion - Meshes.bsa"));

        Assert.Equal([TexturesArchive], service.TexturePaths.Select(path => Relative(build, path)));
    }

    /// <summary>
    ///     Every texture the will-o'-the-wisp's skeleton.nif names and the one the steel longsword names resolve
    ///     through the sources the archive route discovers, each at its base size. Near miss: the old rule
    ///     discovered no source, and a resolver over none returns no texture.
    /// </summary>
    [Theory]
    [InlineData(@"textures\creatures\willofthewisp\null.dds", 1, 1)]
    [InlineData(@"textures\creatures\willofthewisp\willowispcontainer.dds", 64, 64)]
    [InlineData(@"textures\creatures\willofthewisp\willowispglow01.dds", 64, 64)]
    [InlineData(@"textures\creatures\willofthewisp\willowispmist01.dds", 256, 256)]
    [InlineData(@"textures\weapons\steellongsword02.dds", 512, 512)]
    public void EveryTextureTheWispAndTheLongswordNameResolves(string request, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(request);
        var build = Build();
        using var service = NifBrowserService.CreateFromBsa(MeshesArchive(build));
        Assert.NotEmpty(service.TexturePaths);
        using var resolver = new NifTextureResolver(service.TexturePaths);

        var texture = resolver.GetTexture(request);

        Assert.NotNull(texture);
        Assert.Equal((width, height), (texture.Width, texture.Height));
    }

    /// <summary>
    ///     The Assets route on look 122's model: the will-o'-the-wisp read from the meshes archive is prepared with
    ///     the textures archive as its scene's only texture source.
    /// </summary>
    [Fact]
    public void TheWispsPreviewSceneNamesTheTexturesArchive()
    {
        var build = Build();
        var meshes = MeshesArchive(build);
        var token = TestContext.Current.CancellationToken;

        BethesdaViewerScene scene;
        using (var session = AssetBrowseSession.OpenArchive(meshes, cancellationToken: token))
        {
            var node = BsaDiscoveryConsoleInstallTests.Find(session.Root, Wisp);
            var prepared = AssetNifPreviewSource.Load(session, node, token, out _, out var winningSource);
            Assert.Equal(meshes, winningSource);
            scene = Assert.IsType<BethesdaViewerScene>(prepared.Scene);
        }

        Assert.Equal([TexturesArchive], scene.TextureSourcePaths.Select(path => Relative(build, path)));
        Assert.NotEmpty(scene.MeshParts);
    }

    /// <summary>
    ///     The PC control, unchanged by the fix: the Steam build's meshes archive sits at the top of Data with the
    ///     nine archives whose header flags name textures, so its own folder yields them and no list is read (its
    ///     install root holds Oblivion_default.ini, no Oblivion.ini, besides).
    /// </summary>
    [Fact]
    public void TheSteamMeshesArchiveKeepsItsDataFoldersTextureArchives()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var data = BuildDataFixtures.DataDirectory(BuildDataFixtures.OblivionPc);
        Assert.SkipWhen(data is null, RealAssetPaths.SkipMessage("The Oblivion Steam build (2022-6-18)"));

        using var service = NifBrowserService.CreateFromBsa(Path.Combine(data, "Oblivion - Meshes.bsa"));

        Assert.Equal(SteamTextureArchives, service.TexturePaths.Select(static path => Path.GetFileName(path)));
    }

    private static string Build()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var build = RealAssetPaths.Consoles.OblivionX360Build();
        Assert.SkipWhen(build is null, RealAssetPaths.SkipMessage("The Oblivion Xbox 360 build (2006-2-13)"));
        return Path.GetFullPath(build);
    }

    private static string MeshesArchive(string build)
    {
        return Path.Combine(build, "data", "Meshes", "Oblivion - Meshes.bsa");
    }

    private static string Relative(string build, string path)
    {
        return Path.GetRelativePath(build, path).Replace(Path.DirectorySeparatorChar, '\\');
    }
}

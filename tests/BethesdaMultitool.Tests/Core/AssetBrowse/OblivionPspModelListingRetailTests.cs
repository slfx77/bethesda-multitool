using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.OblivionPsp;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Oblivion PSP models in Explore's Assets over the six dated builds.
///     The expected figures come from a separate reader of the packs written from the RenderWare 3.7 chunk layouts
///     (<c>TestOutput/matrix-plan-20261116/PSP-MODELS-ASSETS/oracle/psp_models.py</c>, 2026-12-16), which shares no
///     code with the app.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionPspModelListingRetailTests(ITestOutputHelper output)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     The catalog read from an outline equals the catalog of the whole member, for every member the list opens,
    ///     though most of the pack stays unread.
    /// </summary>
    [Theory]
    [InlineData("2006-6-9")]
    [InlineData("2006-11-21")]
    [InlineData("2007-1-11")]
    [InlineData("2007-1-31")]
    [InlineData("2007-2-1")]
    [InlineData("2007-4-27")]
    public void Outline_GivesTheCatalogOfTheWholeMember(string date)
    {
        using var install = OblivionPspWorldInstall.Open(Build(date));
        long whole = 0, filled = 0;
        foreach (var entry in install.Archive.Entries.Where(static entry =>
                     OblivionPspMemberCatalog.IsRenderWareMemberName(entry.Name) &&
                     entry.Size <= OblivionPspMemberCatalog.MaximumEntryBytes))
        {
            Token.ThrowIfCancellationRequested();
            var bytes = install.Read(entry);
            var outline = OblivionPspMemberOutline.Read(install, entry);

            Assert.Equal(Listing(entry.Name, bytes), Listing(entry.Name, outline));
            whole += bytes.Count(static value => value != 0);
            filled += outline.Count(static value => value != 0);
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{date}: {filled} of {whole} bytes"));
        Assert.True(filled * 2 < whole, "The outline read more than half of the pack.");
    }

    /// <summary>
    ///     Every model of a build previews as the files hold it: its triangles, its vertices, its size and place, and,
    ///     where the game draws the stored colors alone, those colors.
    /// </summary>
    /// <remarks>
    ///     The sums run over all models; sizes and places are in the stored axes (Y up), where a place is the sum of a
    ///     box's two ends. The two builds of January 31 and February 1, 2007 hold the same models.
    /// </remarks>
    [Theory]
    [InlineData("2006-6-9", 56, 1, 6_784, 7_595, "131.60 103.88 138.21", "-21.00 118.34 -132.16",
        "12992 13939 13488 41820")]
    [InlineData("2006-11-21", 449, 6, 113_819, 120_022, "1448.74 977.25 1337.42", "255.88 487.30 -3.44",
        "340955 335619 320147 532950")]
    [InlineData("2007-1-11", 481, 2, 161_260, 167_491, "1755.84 1114.73 1538.73", "275.03 710.01 -133.90",
        "437188 422922 396500 729555")]
    [InlineData("2007-1-31", 510, 2, 182_703, 189_663, "1817.96 1156.21 1592.37", "274.74 749.26 -132.29",
        "437188 422922 396500 729555")]
    [InlineData("2007-2-1", 510, 2, 182_703, 189_663, "1817.96 1156.21 1592.37", "274.74 749.26 -132.29",
        "437188 422922 396500 729555")]
    [InlineData("2007-4-27", 147, 3, 85_372, 84_728, "175.94 155.41 147.08", "49.60 191.86 129.22",
        "980312 1031150 913596 1825290")]
    public void EveryModel_PreviewsAsTheFilesHoldIt(string date, int models, int nothingToDraw, int triangles,
        int vertices, string size, string place, string colors)
    {
        ArgumentNullException.ThrowIfNull(size);
        ArgumentNullException.ThrowIfNull(place);
        using var layer = Open(Build(date));
        var entries = layer.EnumerateFiles().ToList();
        var refused = new List<string>();
        var found = (Triangles: 0, Vertices: 0);
        double[] sizes = new double[3], places = new double[3];
        var sums = new long[4];
        foreach (var entry in entries)
        {
            Token.ThrowIfCancellationRequested();
            var read = layer.BuildModel(entry.ModelAddress!, Token);
            BethesdaViewerScene scene;
            try
            {
                scene = OblivionPspModelPreview.Scene(entry.Path, read, Token);
            }
            catch (InvalidDataException refusal)
            {
                refused.Add(refusal.Message);
                continue;
            }

            found.Triangles += scene.MeshParts.Sum(static part => part.Submesh.Triangles.Length / 3);
            found.Vertices += scene.MeshParts.Sum(static part => part.Submesh.Positions.Length / 3);
            var (low, high) = (scene.Bounds!.Value.Minimum, scene.Bounds.Value.Maximum);
            Add(sizes, high.X - low.X, high.Z - low.Z, high.Y - low.Y);
            Add(places, high.X + low.X, high.Z + low.Z, -(high.Y + low.Y));
            if (read.Atomics.Where(static atomic => atomic.DrawClass.DrawsMesh && atomic.IsRendered)
                .All(static atomic => ((int)atomic.Geometry.Geometry.Flags & 0x68) == 0x08))
            {
                foreach (var part in scene.MeshParts)
                {
                    for (var i = 0; i < part.Submesh.VertexColors!.Length; i++)
                    {
                        sums[i % 4] += part.Submesh.VertexColors[i];
                    }
                }
            }
        }

        Assert.Equal(models, entries.Count);
        Assert.Equal(nothingToDraw, refused.Count);
        Assert.All(refused, static message =>
            Assert.EndsWith(" is a particle emitter, not drawn.", message, StringComparison.Ordinal));
        Assert.Equal((triangles, vertices), found);
        Near(size, sizes);
        Near(place, places);
        Assert.Equal(colors, string.Join(' ', sums));
    }

    /// <summary>A disc image lists what the files extracted from it list, and a model's bytes agree.</summary>
    [Theory]
    [InlineData("2006-6-9")]
    [InlineData("2007-4-27")]
    public void AnImage_ListsTheSameModels(string date)
    {
        var root = Build(date);
        var build = Path.GetFileName(root);
        var media = RealAssetPaths.DiscMedia(build, Image(date));
        Assert.SkipWhen(media is null, RealAssetPaths.SkipMessage(build + " disc image"));
        using var tree = Open(root);
        using var session = AssetBrowseSession.TryOpenGameArchive(media, true, Token);
        Assert.NotNull(session);
        var disc = OblivionPspModelFileSystem.Of(session.FileSystem);
        Assert.NotNull(disc);

        Assert.Equal(tree.EnumerateFiles().Select(static entry => (entry.Path, entry.Size, entry.ModelAddress)),
            disc.EnumerateFiles().Select(static entry => (entry.Path, entry.Size, entry.ModelAddress)));
        var last = tree.EnumerateFiles().Last().Path;
        Assert.Equal(tree.TryReadAllBytes(last), session.FileSystem.TryReadAllBytes(last));
    }

    /// <summary>
    ///     The list of a build, name by name, as the separate reader derives it from the same rules: the resource's
    ///     name, the authored file's, the entity's, its class, the member's (<c>oracle/psp_names.py</c>).
    /// </summary>
    [Theory]
    [InlineData("2006-11-21", "9d4a88f8ee8b7398f7c86c307f526b1448b8e056225f1f912bb1757de3e58b45")]
    [InlineData("2006-6-9", "d4c160639e9dfced189e245e1c61f3d1bf6b2d83581df24fb51d208c86b7fae7")]
    [InlineData("2007-1-11", "e7e00beec8023c1750977197a5ced88e164df25841351ecc97f1a202b6064556")]
    [InlineData("2007-1-31", "8864acc497801133bc8240f9d70826f00d11a9f63111196fc2a4a299558a1ad6")]
    [InlineData("2007-2-1", "8864acc497801133bc8240f9d70826f00d11a9f63111196fc2a4a299558a1ad6")]
    [InlineData("2007-4-27", "a955bc5378f9fe336853ac91463f9d6579d87aae72848225bb6ca1686506db54")]
    public void Names_AreTheOnesTheFilesGive(string date, string hash)
    {
        using var layer = Open(Build(date));
        var paths = layer.EnumerateFiles().Select(static entry => entry.Path).ToList();
        output.WriteLine(string.Join(Environment.NewLine, paths));

        Assert.DoesNotContain(paths, static path => Guid.TryParse(Path.GetFileNameWithoutExtension(path), out _));
        var list = Encoding.Latin1.GetBytes(string.Join('\n', paths));
        Assert.Equal(hash, Convert.ToHexStringLower(SHA256.HashData(list)));
    }

    private static void Add(double[] sums, float x, float y, float z)
    {
        sums[0] += x;
        sums[1] += y;
        sums[2] += z;
    }

    private static void Near(string expected, double[] found)
    {
        var wanted = expected.Split(' ').Select(static text => double.Parse(text, CultureInfo.InvariantCulture))
            .ToList();
        for (var axis = 0; axis < wanted.Count; axis++)
        {
            Assert.Equal(wanted[axis], found[axis], 0.011);
        }
    }

    private static string Image(string date)
    {
        return date == "2007-4-27" ? "iND-TESTO270407.iso" : "iND-TESTO090606.iso";
    }

    private static string Build(string date)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.OblivionPspBuild(date);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + date));
        return root;
    }

    private static OblivionPspModelFileSystem Open(string root)
    {
        var source = BethesdaModelWorkflow.TryOpenMembers(root, string.Empty);
        Assert.NotNull(source);
        return OblivionPspModelFileSystem.Open(source, Token);
    }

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
}

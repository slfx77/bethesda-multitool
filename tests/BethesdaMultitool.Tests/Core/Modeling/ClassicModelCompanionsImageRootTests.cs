using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using ArchiveEntry = BethesdaMultitool.Core.Formats.Archives.ArchiveEntry;

namespace BethesdaMultitool.Tests.Core.Modeling;

/// <summary>
///     A classic data root that is a disc image resolves every companion name exactly as the directory it unpacks to
///     (<see cref="ClassicModelCompanions" />, its image-root rule): the same virtual path, length and bytes for a loose
///     file at the root, a file in the <c>ARENA2</c> folder, and an entry of the root's GLOBAL.BSA read out of the image;
///     nothing for a name only another archive deeper in the tree holds, or none at all. Every case reads the directory
///     too, the control that its path is unchanged. An image holding an archive that an image root cannot serve (an XnGine
///     BSA at an archive location, or a GLOBAL.BSA above the bound) is refused when the source opens.
/// </summary>
public sealed class ClassicModelCompanionsImageRootTests : IDisposable
{
    private static readonly byte[] Palette = ArenaSceneTestData.PalCol();
    private static readonly byte[] Floor = ArenaSceneTestData.Wall(1);
    private static readonly byte[] Inf = ArenaSceneTestData.EncipheredInf();

    /// <summary>An XnGine BSA's first four bytes, which no family that opens from memory claims.</summary>
    private static readonly byte[] XnGineHeader = [0x01, 0x00, 0x00, 0x02];

    private readonly string _folder = Directory.CreateTempSubdirectory("bmt-classic-image-root-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    /// <summary>
    ///     Each name resolves to the same path, length and bytes from the image as from the directory, and a name only the
    ///     archive two folders down holds (DECOY.IMG), or no file at all, resolves to nothing in both.
    /// </summary>
    /// <param name="name">The companion name.</param>
    /// <param name="path">The virtual path it resolves to, or null for nothing.</param>
    [Theory]
    [InlineData("PAL.COL", "0/root/PAL.COL")]
    [InlineData("pal.col", "0/root/PAL.COL")]
    [InlineData("ART_PAL.COL", "0/arena2/ART_PAL.COL")]
    [InlineData("TEST.INF", "0/global-bsa/TEST.INF")]
    [InlineData("FLOOR.IMG", "0/global-bsa/FLOOR.IMG")]
    [InlineData("START.MIF", "0/root/START.MIF")]
    [InlineData("DECOY.IMG", null)]
    [InlineData("MISSING.SET", null)]
    public async Task AName_ResolvesFromTheImageAsFromTheDirectory(string name, string? path)
    {
        var (directory, image) = WriteRoots(ArenaSceneTestData.GlobalBsa(("TEST.INF", Inf), ("FLOOR.IMG", Floor)));
        var token = TestContext.Current.CancellationToken;

        var fromDirectory = await ResolveAsync(directory, name, token);
        var fromImage = await ResolveAsync(image, name, token);

        Assert.Equal(fromDirectory, fromImage);
        if (path is null)
        {
            Assert.Empty(fromImage);
            return;
        }

        var (resolved, length, byteCount, _) = Assert.Single(fromImage);
        Assert.Equal(path, resolved);
        Assert.Equal(byteCount, length);
        Assert.True(byteCount > 0);
    }

    /// <summary>The image lists the same companions, under the same paths, as the directory.</summary>
    [Fact]
    public async Task Enumeration_ListsTheDirectorysPaths()
    {
        var (directory, image) = WriteRoots(ArenaSceneTestData.GlobalBsa(("TEST.INF", Inf), ("FLOOR.IMG", Floor)));
        var token = TestContext.Current.CancellationToken;

        var fromDirectory = await PathsAsync(directory, token);
        var fromImage = await PathsAsync(image, token);

        Assert.Equal(fromDirectory, fromImage);
        Assert.Contains("0/global-bsa/FLOOR.IMG", fromImage);
        Assert.DoesNotContain(fromImage, static path => path.Contains("DECOY", StringComparison.Ordinal));
    }

    /// <summary>
    ///     A GLOBAL.BSA that is no Arena BSA holds nothing in either root, as an unreadable archive on disk always has, while
    ///     the root's loose files still resolve.
    /// </summary>
    [Fact]
    public async Task AnUnreadableArchive_HoldsNothing_InTheImageAsInTheDirectory()
    {
        var (directory, image) = WriteRoots("NOT AN ARCHIVE"u8.ToArray());
        var token = TestContext.Current.CancellationToken;

        Assert.Empty(await ResolveAsync(directory, "FLOOR.IMG", token));
        Assert.Empty(await ResolveAsync(image, "FLOOR.IMG", token));
        Assert.Equal(await ResolveAsync(directory, "PAL.COL", token), await ResolveAsync(image, "PAL.COL", token));
        Assert.Single(await ResolveAsync(image, "PAL.COL", token));
    }

    /// <summary>
    ///     A data root that is a file no archive reader opens is refused when the source opens, and a data root where
    ///     nothing exists still is, as a missing directory always was.
    /// </summary>
    [Fact]
    public void ADataRootThatIsNoImage_IsRefused()
    {
        var junk = Path.Combine(_folder, "NOTANIMAGE.ISO");
        File.WriteAllBytes(junk, "NOT A DISC IMAGE AT ALL, ONLY TEXT"u8.ToArray());

        Assert.Throws<InvalidDataException>(() => ClassicModelCompanions.OpenDataRoots([junk]));
        Assert.Throws<DirectoryNotFoundException>(() =>
            ClassicModelCompanions.OpenDataRoots([Path.Combine(_folder, "MISSING.ISO")]));
    }

    /// <summary>
    ///     An image that holds an archive at an archive location whose family does not open from memory (an XnGine BSA:
    ///     BLOCKS.BSA, ARCH3D.BSA, BSI.BSA, 3D.BSA, 3D.BS6) is refused when the source opens, naming the image and the
    ///     archive, because the directory it unpacks to would serve that archive and the image cannot. The control is that
    ///     directory, which opens; the near miss is the image root before this rule, which opened and held nothing there,
    ///     so a scene lost its meshes with no word of why. The archive's bytes do not matter (the refusal is by location),
    ///     so each is a four-byte header that no in-memory family claims.
    /// </summary>
    /// <param name="archive">The archive's path in the image.</param>
    [Theory]
    [InlineData("ARENA2/BLOCKS.BSA")]
    [InlineData("BLOCKS.BSA")]
    [InlineData("ARENA2/ARCH3D.BSA")]
    [InlineData("GAMEDATA/BSI.BSA")]
    [InlineData("3D.BSA")]
    [InlineData("GAMEDATA/3D.BS6")]
    public async Task AnImageHoldingAnArchiveThatDoesNotOpenFromMemory_IsRefused(string archive)
    {
        var (directory, image) = WriteRoots(ArenaSceneTestData.GlobalBsa(("TEST.INF", Inf)),
            (archive, XnGineHeader));

        Assert.Single(await ResolveAsync(directory, "TEST.INF", TestContext.Current.CancellationToken));

        var refused = Assert.Throws<NotSupportedException>(() => ClassicModelCompanions.OpenDataRoots([image]));
        Assert.Contains(image, refused.Message, StringComparison.Ordinal);
        Assert.Contains(archive.Replace('/', '\\'), refused.Message, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Only an archive at an archive location refuses an image: the same XnGine BSA two folders down
    ///     (<c>DEMOS/DELTAV/BLOCKS.BSA</c>), which no location reads, leaves the image open and resolving as its directory.
    /// </summary>
    [Fact]
    public async Task AnArchiveNoLocationReads_DoesNotRefuseTheImage()
    {
        var (directory, image) = WriteRoots(ArenaSceneTestData.GlobalBsa(("TEST.INF", Inf)),
            ("DEMOS/DELTAV/BLOCKS.BSA", XnGineHeader));
        var token = TestContext.Current.CancellationToken;

        var fromImage = await ResolveAsync(image, "TEST.INF", token);

        Assert.Equal(await ResolveAsync(directory, "TEST.INF", token), fromImage);
        Assert.Equal("0/global-bsa/TEST.INF", Assert.Single(fromImage).Path);
    }

    /// <summary>
    ///     The root's GLOBAL.BSA is read out of an image whole, so one above the 64 MiB bound refuses the image with its
    ///     size and the bound; one at the bound, and one above it two folders down, refuse nothing. The entries are stated,
    ///     not written: the rule reads only the listing, so no test writes 64 MiB.
    /// </summary>
    [Fact]
    public void AGlobalBsaAboveTheBound_RefusesTheImage()
    {
        const long bound = ImageDataRoot.ArchiveAllowanceBytes;

        var refused = Assert.Throws<NotSupportedException>(() =>
            ClassicModelCompanions.RefuseUnopenableImageArchives("ARENA.ISO", [Entry("GLOBAL.BSA", bound + 1)]));
        Assert.Contains("GLOBAL.BSA, 67108865 bytes, above the 67108864-byte bound", refused.Message,
            StringComparison.Ordinal);

        ClassicModelCompanions.RefuseUnopenableImageArchives("ARENA.ISO",
            [Entry("GLOBAL.BSA", bound), Entry("DEMOS/DELTAV/GLOBAL.BSA", bound + 1)]);
    }

    /// <summary>An image entry as an image's listing states it.</summary>
    private static ArchiveEntry Entry(string path, long size)
    {
        var cut = path.LastIndexOf('/');
        var name = path[(cut + 1)..];
        return new ArchiveEntry(path, cut < 0 ? string.Empty : path[..cut], name, Path.GetExtension(name), size, 0,
            false, new object());
    }

    /// <summary>
    ///     Writes the data directory and its ISO 9660 image: PAL.COL and START.MIF at the root, ART_PAL.COL in ARENA2,
    ///     <paramref name="globalBsa" /> as the root's GLOBAL.BSA, DEMOS/DELTAV/GLOBAL.BSA (another Arena BSA, holding
    ///     DECOY.IMG and its own FLOOR.IMG) two folders down, and any <paramref name="extra" /> files.
    /// </summary>
    private (string Directory, string Image) WriteRoots(byte[] globalBsa, params (string Path, byte[] Bytes)[] extra)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["PAL.COL"] = Palette,
            ["START.MIF"] = [1, 2, 3, 4],
            ["GLOBAL.BSA"] = globalBsa,
            ["ARENA2/ART_PAL.COL"] = Palette,
            ["DEMOS/DELTAV/GLOBAL.BSA"] = ArenaSceneTestData.GlobalBsa(("DECOY.IMG", Floor),
                ("FLOOR.IMG", ArenaSceneTestData.Wall(9)))
        };
        foreach (var (path, bytes) in extra)
        {
            files[path] = bytes;
        }

        var directory = Path.Combine(_folder, "ARENA");
        foreach (var (relative, bytes) in files)
        {
            var target = Path.Combine(directory, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, bytes);
        }

        var image = Path.Combine(_folder, "ARENA.ISO");
        File.WriteAllBytes(image, BosLevelSceneDiscFixture.Build(files));
        return (directory, image);
    }

    /// <summary>
    ///     Each occurrence a root resolves for a name: its virtual path, its stated length, and the count and hexadecimal
    ///     text of the bytes it opens to (text, so two lists compare by value).
    /// </summary>
    private static async Task<List<(string Path, long? Length, long ByteCount, string Hex)>> ResolveAsync(string root,
        string name, CancellationToken token)
    {
        await using var companions = ClassicModelCompanions.OpenDataRoots([root]);
        await using var source = new InMemoryAssetSource();
        var owner = new ModelSourceItem(source, source.Add("LEVEL.MIF", [0]));
        var resolved = new List<(string Path, long? Length, long ByteCount, string Hex)>();
        foreach (var item in await companions.ResolveAsync(owner, name, token))
        {
            await using var stream = await item.OpenReadAsync(token);
            using var output = new MemoryStream();
            await stream.CopyToAsync(output, token);
            resolved.Add((item.Reference.Path, item.Length, output.Length, Convert.ToHexString(output.ToArray())));
        }

        return resolved;
    }

    /// <summary>Every companion path a root lists, in ordinal order.</summary>
    private static async Task<List<string>> PathsAsync(string root, CancellationToken token)
    {
        await using var companions = ClassicModelCompanions.OpenDataRoots([root]);
        var paths = new List<string>();
        await foreach (var entry in companions.EnumerateAsync(cancellationToken: token))
        {
            paths.Add(entry.Reference.Path);
        }

        paths.Sort(StringComparer.Ordinal);
        return paths;
    }
}

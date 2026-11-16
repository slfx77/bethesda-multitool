using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Tests.Core.Worlds.Travels;
using Slfx77.Multitool.Core.Assets;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;

/// <summary>
///     The Stormhold and Dawnstar map container of the scene commands (travels-export) over the synthetic installs
///     (<see cref="TravelsSceneTestInstalls" />, <see cref="TravelsWorldTestData" />): what opens it, its entries and
///     their bytes, the one entry spelling, and the refusals of an install whose tables or pictures do not read.
/// </summary>
/// <remarks>
///     <para>
///         <b>Lengths</b> worked out by hand from the record (<see cref="TravelsDungeonSceneFormat" />): the line
///         <c>bmt.travels.cells/1 stormhold 2 35</c> and its LF are 19 + 1 + 9 + 1 + 1 + 1 + 2 + 1 = 35 bytes, so map 2 is
///         35 + 35 x 35 = 1,260 bytes, map 10 one more (a two-digit id), the hub 35 + 19 x 19 = 396; Dawnstar's token is
///         one letter shorter: 1,259, 1,260 and 395.
///     </para>
/// </remarks>
public sealed class TravelsDungeonSourceTests : IDisposable
{
    private const string MapNoun = "Stormhold maps are named travels/dungeon/1 to travels/dungeon/37 in the scene " +
                                   "commands, as in classic map export and render classic-world; ";

    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-travels-maps-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, true);
        }
        catch (IOException)
        {
            // Temp cleanup only.
        }
    }

    /// <summary>
    ///     Both games open from the JAR and from the unpacked folder (the game, the display name's suffix, the id's
    ///     prefix); a JAR is an install file and not an install directory, a folder the reverse. Controls that must
    ///     answer null and false: a PKZIP holding only <c>geomin.dat</c> (no install markers), 100 zero bytes named
    ///     <c>x.jar</c>, an empty folder and a missing path; a blank path throws.
    /// </summary>
    [Fact]
    public async Task TryOpen_OpensBothGamesAsJarAndFolder()
    {
        using var stormholdJar = TravelsSceneTestInstalls.StormholdJar();
        using var stormholdFolder = TravelsSceneTestInstalls.StormholdDirectory();
        using var dawnstarJar = TravelsSceneTestInstalls.DawnstarJar();
        using var dawnstarFolder = TravelsSceneTestInstalls.DawnstarDirectory();
        foreach (var (install, game) in new[]
                 {
                     (stormholdJar, BethesdaGame.Stormhold), (stormholdFolder, BethesdaGame.Stormhold),
                     (dawnstarJar, BethesdaGame.Dawnstar), (dawnstarFolder, BethesdaGame.Dawnstar)
                 })
        {
            await using var maps = TravelsDungeonSource.TryOpen(install.Root);
            Assert.NotNull(maps);
            Assert.Equal(game, maps.Game.Game);
            Assert.EndsWith(" (maps)", maps.DisplayName, StringComparison.Ordinal);
            Assert.StartsWith("bmt-travels-maps-", maps.Id, StringComparison.Ordinal);
            Assert.Equal(!install.IsDirectory, TravelsDungeonSource.IsInstallFile(install.Root));
            Assert.Equal(install.IsDirectory, TravelsDungeonSource.IsInstallDirectory(install.Root));
        }

        using var markerless = TravelsWorldTestData.WriteJar(new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["geomin.dat"] = TravelsWorldTestData.Geomin(TravelsWorldTestData.TwoArmRows())
        });
        var zeros = Path.Combine(_directory, "x.jar");
        await File.WriteAllBytesAsync(zeros, new byte[100], Token);
        var empty = Directory.CreateDirectory(Path.Combine(_directory, "empty")).FullName;
        var missing = Path.Combine(_directory, "missing.jar");
        foreach (var path in new[] { markerless.Root, zeros, empty, missing })
        {
            Assert.Null(TravelsDungeonSource.TryOpen(path));
            Assert.False(TravelsDungeonSource.IsInstallFile(path));
            Assert.False(TravelsDungeonSource.IsInstallDirectory(path));
        }

        Assert.Throws<ArgumentException>(() => TravelsDungeonSource.TryOpen(""));
    }

    /// <summary>
    ///     The entries are the catalog's 37 maps in id order at <c>travels/dungeon/1</c> to <c>travels/dungeon/37</c>,
    ///     the layout <c>travels/dungeons</c> not among them, each with its record's length (see the type remarks); all 37
    ///     generate (the synthetic graph generates all or none, and D3's map 2 model needs all). Map 2's provenance names
    ///     the install, its geomin.dat row and its label exactly; Dawnstar's map 2 is "Dungeon 2". A prefix lists the
    ///     maps under it and nothing else.
    /// </summary>
    [Fact]
    public async Task Entries_AreTheCatalogsMapsInIdOrder()
    {
        using var stormhold = TravelsSceneTestInstalls.StormholdJar();
        await using var maps = Open(stormhold.Root);
        var entries = await EntriesAsync(maps);

        Assert.Equal(Enumerable.Range(1, 37).Select(MapId), entries.Select(static entry => entry.Reference.Path));
        Assert.DoesNotContain(entries, static entry => entry.Reference.Path == "travels/dungeons");
        for (var id = 1; id <= 37; id++)
        {
            var expected = id switch
            {
                1 => 396,
                < 10 => 1260,
                _ => 1261
            };
            Assert.True(expected == entries[id - 1].Length, $"map {id} is {entries[id - 1].Length} bytes");
        }

        Assert.Equal(Path.GetFullPath(stormhold.Root) + "|geomin.dat row 2|Stormhold map 2 (Hall 2), 35 x 35 cells " +
                     "generated as the game generates them; no file holds them", entries[1].Provenance);
        Assert.Equal(37, (await EntriesAsync(maps, "travels/dungeon")).Count);
        Assert.Empty(await EntriesAsync(maps, "travels/other"));

        using var dawnstar = TravelsSceneTestInstalls.DawnstarJar();
        await using var dawnstarMaps = Open(dawnstar.Root);
        var dawnstarEntries = await EntriesAsync(dawnstarMaps);
        Assert.Equal(37, dawnstarEntries.Count);
        for (var id = 1; id <= 37; id++)
        {
            var expected = id switch
            {
                1 => 395,
                < 10 => 1259,
                _ => 1260
            };
            Assert.True(expected == dawnstarEntries[id - 1].Length,
                $"Dawnstar map {id} is {dawnstarEntries[id - 1].Length} bytes");
        }

        Assert.Contains("|Dawnstar map 2 (Dungeon 2), 35 x 35 cells generated", dawnstarEntries[1].Provenance,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     Map 2's bytes: the 35-byte line <c>bmt.travels.cells/1 stormhold 2 35</c> and LF, then the cells whose SHA-256
    ///     is the model's source digest and its native row's <c>gridSha256</c> (one interiors object serves both). Control
    ///     that must fail: the same cells read row-major (y outer) give another digest.
    /// </summary>
    [Fact]
    public async Task Bytes_AreTheCellsTheModelIsBuiltFrom()
    {
        using var install = TravelsSceneTestInstalls.StormholdJar();
        await using var maps = Open(install.Root);
        var bytes = await BytesAsync(maps, "travels/dungeon/2");

        Assert.Equal(1260, bytes.Length);
        Assert.Equal("bmt.travels.cells/1 stormhold 2 35\n", Encoding.ASCII.GetString(bytes, 0, 35));
        var cells = bytes[35..];
        var digest = Convert.ToHexStringLower(SHA256.HashData(cells));
        var document = await maps.BuildModelAsync("travels/dungeon/2", Token);
        Assert.NotNull(document.SourceProvenance);
        Assert.Equal(digest, document.SourceProvenance.Sha256);
        var row = JsonNode.Parse(Assert.Single(document.NativeStates).PayloadJson);
        Assert.NotNull(row);
        Assert.Equal(digest, row["gridSha256"]!.GetValue<string>());

        var rowMajor = new byte[cells.Length];
        for (var y = 0; y < 35; y++)
        {
            for (var x = 0; x < 35; x++)
            {
                rowMajor[35 * y + x] = cells[35 * x + y];
            }
        }

        Assert.NotEqual(digest, Convert.ToHexStringLower(SHA256.HashData(rowMajor)));
    }

    /// <summary>
    ///     A reference from another source and one with an occurrence token are refused with the precedent's text (its
    ///     message starts so; .NET appends the parameter), and a path no map has is not found.
    /// </summary>
    [Fact]
    public async Task References_FromElsewhereAreRefused()
    {
        using var install = TravelsSceneTestInstalls.StormholdJar();
        await using var maps = Open(install.Root);

        var foreign = await Assert.ThrowsAsync<ArgumentException>(async () =>
            await maps.OpenReadAsync(new AssetReference("other", "travels/dungeon/2"), Token));
        Assert.StartsWith("The reference was not issued by this map source.", foreign.Message,
            StringComparison.Ordinal);
        Assert.Equal("reference", foreign.ParamName);
        var occurrence = await Assert.ThrowsAsync<ArgumentException>(async () =>
            await maps.OpenReadAsync(new AssetReference(maps.Id, "travels/dungeon/2", "occurrence"), Token));
        Assert.StartsWith("The reference was not issued by this map source.", occurrence.Message,
            StringComparison.Ordinal);
        var none = await Assert.ThrowsAsync<FileNotFoundException>(async () =>
            await maps.OpenReadAsync(new AssetReference(maps.Id, "travels/dungeon/99"), Token));
        Assert.Equal("The path names no map of this Stormhold or Dawnstar install.", none.Message);
    }

    /// <summary>
    ///     One spelling: <c>travels/dungeon/2</c> in any case is a map; <c>dungeon/2</c> and <c>2</c> are usage errors
    ///     that name the right entry; <c>travels/dungeons</c>, <c>0</c> and <c>dungeon/0</c> are usage errors without a
    ///     suggestion (the last two are the control of the id-1 guard: without it they would throw
    ///     <see cref="ArgumentOutOfRangeException" />); <c>travels/dungeon/38</c> and <c>travels/dungeon/02</c> are not
    ///     found, naming the first and last maps in full.
    /// </summary>
    [Fact]
    public async Task RequireEntry_TakesOneSpelling()
    {
        using var install = TravelsSceneTestInstalls.StormholdJar();
        await using var maps = Open(install.Root);

        await maps.RequireEntryAsync("travels/dungeon/2", Token);
        await maps.RequireEntryAsync("TRAVELS/DUNGEON/2", Token);
        await AssertUsageAsync(maps, "dungeon/2",
            MapNoun + "'dungeon/2' is not such a name (use -e travels/dungeon/2).");
        await AssertUsageAsync(maps, "2", MapNoun + "'2' is not such a name (use -e travels/dungeon/2).");
        await AssertUsageAsync(maps, "travels/dungeons", MapNoun + "'travels/dungeons' is not such a name.");
        await AssertUsageAsync(maps, "0", MapNoun + "'0' is not such a name.");
        await AssertUsageAsync(maps, "dungeon/0", MapNoun + "'dungeon/0' is not such a name.");

        var past = await Assert.ThrowsAsync<FileNotFoundException>(async () =>
            await maps.RequireEntryAsync("travels/dungeon/38", Token));
        Assert.Equal("The Stormhold install has no map 'travels/dungeon/38': its maps are travels/dungeon/1 to " +
                     "travels/dungeon/37.", past.Message);
        var padded = await Assert.ThrowsAsync<FileNotFoundException>(async () =>
            await maps.RequireEntryAsync("travels/dungeon/02", Token));
        Assert.Equal("The Stormhold install has no map 'travels/dungeon/02': its maps are travels/dungeon/1 to " +
                     "travels/dungeon/37.", padded.Message);
    }

    /// <summary>
    ///     An install without <c>geomin.dat</c> (its pictures present) still opens as a source, and its first enumeration
    ///     refuses the whole install, quoting the catalog's reason (not restated here).
    /// </summary>
    [Fact]
    public async Task TablesThatDoNotRead_RefuseTheWholeInstall()
    {
        var files = TravelsWorldTestData.StormholdFiles(null);
        AddPictures(files, ownWalls: true);
        using var install = TravelsWorldTestData.WriteDirectory(files);
        await using var maps = Open(install.Root);

        var refused = await Assert.ThrowsAsync<InvalidDataException>(() => EntriesAsync(maps));
        Assert.StartsWith("The Stormhold install's maps do not open: ", refused.Message, StringComparison.Ordinal);
        Assert.EndsWith(".", refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     An install without view pictures lists its 37 maps, and each read is refused with the map's catalog detail,
    ///     which holds the picture store's reason without its final period.
    /// </summary>
    [Fact]
    public async Task MissingPictures_ListTheMapsAndRefuseEachRead()
    {
        using var install = TravelsWorldTestData.StormholdJar();
        await using var maps = Open(install.Root);

        Assert.Equal(37, (await EntriesAsync(maps)).Count);
        var refused = await Assert.ThrowsAsync<NotSupportedException>(async () =>
            await maps.BuildModelAsync("travels/dungeon/2", Token));
        Assert.StartsWith("The Stormhold map travels/dungeon/2 offers no 3D model: its catalog entry says the " +
                          "install's view pictures do not read (", refused.Message, StringComparison.Ordinal);
        Assert.Contains("no 3D: Stormhold draws its view from floor3.png, which the install does not hold",
            refused.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The wrong game's pictures: a Stormhold folder whose <c>newwallsnok.png</c> is Dawnstar's 231 x 176
    ///     <c>wallsi.png</c> is refused by the picture store, its reason quoted without its final period. Control: the
    ///     same folder with Stormhold's own wall sheet builds map 2.
    /// </summary>
    [Fact]
    public async Task WrongGamesPictures_AreRefusedByTheStore()
    {
        var geomin = TravelsWorldTestData.Geomin(TravelsWorldTestData.TwoArmRows());
        var wrong = TravelsWorldTestData.StormholdFiles(geomin);
        AddPictures(wrong, ownWalls: false);
        using var wrongInstall = TravelsWorldTestData.WriteDirectory(wrong);
        await using var wrongMaps = Open(wrongInstall.Root);
        var refused = await Assert.ThrowsAsync<NotSupportedException>(async () =>
            await wrongMaps.BuildModelAsync("travels/dungeon/2", Token));
        Assert.Contains("newwallsnok.png is 231 x 176 pixels; Stormhold draws its view from a 144 x 176 picture",
            refused.Message, StringComparison.Ordinal);

        var right = TravelsWorldTestData.StormholdFiles(geomin);
        AddPictures(right, ownWalls: true);
        using var rightInstall = TravelsWorldTestData.WriteDirectory(right);
        await using var rightMaps = Open(rightInstall.Root);
        var document = await rightMaps.BuildModelAsync("travels/dungeon/2", Token);
        Assert.Equal(TravelsDungeonSceneFormat.FormatId, document.SourceFormat);
    }

    /// <summary>After disposal the enumeration, a read and a model build are refused.</summary>
    [Fact]
    public async Task Disposal_RefusesLaterCalls()
    {
        using var install = TravelsSceneTestInstalls.StormholdJar();
        await using var maps = Open(install.Root);
        Assert.Equal(37, (await EntriesAsync(maps)).Count);

        // Disposed again at the end of the scope: the second disposal is harmless.
        await maps.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => EntriesAsync(maps));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
            await maps.OpenReadAsync(new AssetReference(maps.Id, "travels/dungeon/2"), Token));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
            await maps.BuildModelAsync("travels/dungeon/2", Token));
    }

    /// <summary>Opens an install that must open.</summary>
    internal static TravelsDungeonSource Open(string root)
    {
        return TravelsDungeonSource.TryOpen(root) ??
               throw new InvalidOperationException("The synthetic install did not open as maps: " + root);
    }

    /// <summary>Every entry under a prefix (null for all).</summary>
    internal static async Task<List<AssetEntry>> EntriesAsync(TravelsDungeonSource maps, string? prefix = null)
    {
        var entries = new List<AssetEntry>();
        await foreach (var entry in maps.EnumerateAsync(prefix, Token))
        {
            entries.Add(entry);
        }

        return entries;
    }

    /// <summary>An entry's bytes as the source serves them.</summary>
    internal static async Task<byte[]> BytesAsync(TravelsDungeonSource maps, string path)
    {
        await using var stream = await maps.OpenReadAsync(new AssetReference(maps.Id, path), Token);
        using var copy = new MemoryStream();
        await stream.CopyToAsync(copy, Token);
        return copy.ToArray();
    }

    /// <summary>A map entry's identity.</summary>
    internal static string MapId(int id)
    {
        return "travels/dungeon/" + id.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    ///     Adds Stormhold's two plain pictures to an install's files; without <paramref name="ownWalls" /> its wall sheet
    ///     is Dawnstar's <c>wallsi.png</c>, the other game's picture.
    /// </summary>
    private static void AddPictures(Dictionary<string, byte[]> files, bool ownWalls)
    {
        var stormhold = TravelsSceneTestPictures.Stormhold(named: false);
        foreach (var spec in TravelsViewGame.Stormhold.Pictures)
        {
            files[spec.Name] = TravelsSceneTestPictures.Png(stormhold[spec.Name]);
        }

        if (!ownWalls)
        {
            files["newwallsnok.png"] =
                TravelsSceneTestPictures.Png(TravelsSceneTestPictures.Dawnstar(named: false)["wallsi.png"]);
        }
    }

    private static async Task AssertUsageAsync(TravelsDungeonSource maps, string entry, string expected)
    {
        var refused = await Assert.ThrowsAsync<SceneUsageException>(async () =>
            await maps.RequireEntryAsync(entry, Token));
        Assert.Equal(expected, refused.Message);
    }
}

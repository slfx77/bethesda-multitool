using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Formats.Travels.Dawnstar;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.View;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the view pictures and the view area on the retail JARs: properties of
///     the pictures and of two views, and the composed view area at the 41 positions captured from the running games
///     (<see cref="RetailViews_EqualTheCapturedFrames" />).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class TravelsViewRetailTests
{
    // SHA-256 of each picture file, then of its palette expansion (transparent pixels black); see the test below.
    private static readonly Dictionary<string, string> FileDigests = new(StringComparer.Ordinal)
    {
        ["Dawnstar/floor3.png"] = "73295339375a5628e8ca5becd3d5fbbf2e98a56585a9eaab23ca67a397a99895",
        ["Dawnstar/floorIce.png"] = "58d5c34027875b3362a0b142f7147dd1b586dce09966fb95a047ac30b54106a0",
        ["Dawnstar/wallsr.png"] = "83248ae7df5a7bd3223371bfe7b0e00e497352aa45e5b81b3c74401a45cdb807",
        ["Dawnstar/wallsi.png"] = "3fd7d49286925ef85e3a514c0994e34d7f8765c382dfe6671f0e1347f60b88d9",
        ["Dawnstar/gate.png"] = "7af86116a567f9d506d34f5ca7d8a3469408fe590277628575cc61aee4bf6ff6",
        ["Stormhold/floor3.png"] = "e2d23b86283fc76cdb25ecea5f195b1f36fb4ddf002be5a872b07e79de9f24c4",
        ["Stormhold/newwallsnok.png"] = "3f00d9048373f518545732ff53e6627f95bd90ba25f0a5e8adfaca1ef81e065d"
    };

    private static readonly Dictionary<string, string> RgbaDigests = new(StringComparer.Ordinal)
    {
        ["Dawnstar/floor3.png"] = "396132d161a68aaccac444dce74adbe72dc36fdea4c430452826f28c83e5d4d4",
        ["Dawnstar/floorIce.png"] = "0c3a655a1e42f9162d12e53ca37ee7a67092542e3e394383413d724ae21f0a53",
        ["Dawnstar/wallsr.png"] = "5acea371c28f8c2a28c819cc3de07c695e636bc9c0aed1e4a829a415636d6ea9",
        ["Dawnstar/wallsi.png"] = "1e1f7728b9e606bb07fb7745f6ac70031af6a465e0f19520499fd812f299f4cb",
        ["Dawnstar/gate.png"] = "4f6accea90a6ae4c2c51136f04b9549bf58247325cc8f055f43fe3fd046ccda2",
        ["Stormhold/floor3.png"] = "f64cdf371cb825ba39ba7a6e8b09d79ba887fc564ba3b5613a89b381e532abf6",
        ["Stormhold/newwallsnok.png"] = "d8dd3b4a38e52040204be624d6086d9286708667a0a723a46a27d56bef86b7f6"
    };

    // The rectangles (x, y, width, height) of the view area that the running game draws its overlays into: the small
    // in-game map, the facing letter, the status bars and a message box. See RetailViews_EqualTheCapturedFrames.
    internal static readonly (int X, int Y, int Width, int Height)[] OverlayRectangles =
    [
        (10, 20, 23, 23),
        (14, 8, 14, 12),
        (5, 130, 40, 23),
        (96, 118, 75, 35)
    ];

    // Dawnstar: map, x, y, facing, then the two digests of RetailViews_EqualTheCapturedFrames (20 positions).
    internal static readonly CapturedView[] DawnstarViews =
    [
        new(1, 9, 0, 1, "6160564ab83db3e44b780e6abaf213fc598cf98d30e972483d299ac26c08b24a",
            "0c3d7eeb210dde898003083b449f1191a332d3658d0f7c752a1c0059fd707c8d"),
        new(1, 9, 1, 1, "ab9a9e7f14f13b4a628946082bbacf2a34a337efcd222a0be9806578b62a9974",
            "6556ea9575bde60db1b0ef2bdf241149d11b5f31f0a7e0e1a244d08398b9bebc"),
        new(1, 9, 2, 1, "a67b7c76b1c6cbc4c1709d04ea414e9b5ee4b80cd528bf7462efe6007bce2381",
            "b42baef67585b3a2aa1bc3caaca3fc77a2432747843c715e804969730183dfbe"),
        new(1, 9, 3, 1, "7fe16457a7aabaf3fd3a3b13fb862b95d24a0484ca759bd6d4a3f3d6bd7f426c",
            "7c554d1868eeaecbde3300da68b854d27ef024a52ef7e89325c980acb56132f4"),
        new(1, 9, 4, 1, "7fe16457a7aabaf3fd3a3b13fb862b95d24a0484ca759bd6d4a3f3d6bd7f426c",
            "7c554d1868eeaecbde3300da68b854d27ef024a52ef7e89325c980acb56132f4"),
        new(1, 9, 5, 1, "6e8434c4f78a13570bfb12d96051e285deb30da32ecc3fb975aa3c87eec11b1a",
            "3aab46b1eafe4a791187878fa8f9a9548f8195443be3203e83b81efbca76a21b"),
        new(1, 9, 6, 1, "bf7421d0238bea2921c1ca3dd620a59aa33e77c49b026ddf97be8d59c9e788e8",
            "cf929217a6bcafe85b79906205e33d0cfdebfae1dd921e6408db8c84b26b87be"),
        new(1, 9, 7, 1, "dbd0b0c9fd6eeffd32079a0f46edb1d78bab68c4923234a4db23974fbc184f0d",
            "a2aa1d3dbe22efd558fa1c00a667d1ba8f70e3e3115b9e9a194a79b2dd85c593"),
        new(1, 9, 7, 4, "5353b46957dfec62f9d68a62183f6ef00ef16dce0d624b7739cf0e31b011bcb5",
            "4d53ba0969d812836e49ee270a54e2bf68be5d39cc4bf6851d1c40597d7c674e"),
        new(1, 9, 8, 1, "90b96c7b8dfac9bb248bce2eeca670f409827972a85581fe218982df6ed479f4",
            "6c8236b8ece7f33e18628ed4bdefc2af6a51f866e31a201018454ee04923fc6d"),
        new(1, 9, 9, 1, "6e8434c4f78a13570bfb12d96051e285deb30da32ecc3fb975aa3c87eec11b1a",
            "3aab46b1eafe4a791187878fa8f9a9548f8195443be3203e83b81efbca76a21b"),
        new(1, 9, 9, 2, "954fa5d70cce8beed73efbb4103b182193c93fe5431e95c603b5545ca8d15972",
            "2e8146cd8530e7dbdbcd917af4c126870d4d61920d2008ebfe665ad09c30b248"),
        new(1, 9, 9, 3, "6e8434c4f78a13570bfb12d96051e285deb30da32ecc3fb975aa3c87eec11b1a",
            "3aab46b1eafe4a791187878fa8f9a9548f8195443be3203e83b81efbca76a21b"),
        new(1, 9, 9, 4, "6e8434c4f78a13570bfb12d96051e285deb30da32ecc3fb975aa3c87eec11b1a",
            "3aab46b1eafe4a791187878fa8f9a9548f8195443be3203e83b81efbca76a21b"),
        new(2, 17, 29, 1, "d077beb507b13087fdb912d880b572f1e321e42f3c3e610d3e0ce35036d95354",
            "e3fa13057547e558e2716b7da398a377b597fd8225123752bd119f94c90e2d50"),
        new(2, 17, 30, 1, "e006b30615da27482c73651865b76a7c1cfbc144ded17601e7824c9e1250c624",
            "d42a13bc1ebf742bd454929969fe25368716240b96605384cb36d56c22549e39"),
        new(2, 17, 31, 1, "b4da0f5b4b0e5130e7cf52b3f78296dbafb958b59113075417260b109c6ee08c",
            "ef6326b01edb460614ff8e996b544cd8f6427e1f29f20a0f0550991ba38ea9cb"),
        new(2, 17, 32, 1, "d3e2993a2cb7b33dc2e02b549840964a1e3d28241f786a329b2f8b4608f6cd0e",
            "fb8a2e3a0f55726ab4e23090809419afd1c13f1ec51a79b2d329ad73a11f17ac"),
        new(2, 17, 33, 1, "114ab2e1cebe9ce82939529c8afe70aceca8bc846062b68ff4216b3007f70980",
            "15c9ae77aaceece635d3737df7462f8fa23ec7fd6e15d0cc456dae4adf24ef2a"),
        new(2, 17, 34, 1, "c807a84a649a960a15f9200f3c79f154530ae21d6843064b30311da58ce9b558",
            "13dbcadbbd86dc56e38646912019e7397c9ab0e051eb08f0019101913c8ead35")
    ];

    // Stormhold: the same columns (21 positions).
    internal static readonly CapturedView[] StormholdViews =
    [
        new(1, 9, 0, 1, "2a23a46b9219049938fa0ab04c31258259879f2a79c6ec0b13dd051171a42963",
            "df53f7c561ceae3b0330d1a6e6fe33cf1898aaaeb85ed7bc37940562157eb654"),
        new(1, 9, 1, 1, "2a23a46b9219049938fa0ab04c31258259879f2a79c6ec0b13dd051171a42963",
            "df53f7c561ceae3b0330d1a6e6fe33cf1898aaaeb85ed7bc37940562157eb654"),
        new(1, 9, 2, 1, "2a23a46b9219049938fa0ab04c31258259879f2a79c6ec0b13dd051171a42963",
            "df53f7c561ceae3b0330d1a6e6fe33cf1898aaaeb85ed7bc37940562157eb654"),
        new(1, 9, 3, 1, "2a23a46b9219049938fa0ab04c31258259879f2a79c6ec0b13dd051171a42963",
            "df53f7c561ceae3b0330d1a6e6fe33cf1898aaaeb85ed7bc37940562157eb654"),
        new(1, 9, 4, 1, "316f03543e0d194bc7238d3d27bfe422dc092976c1bfcad7cb85a6a5b8e681f9",
            "6eedbf5eb2b5c7df9255565be5bb22204c7ea3a1de88dc870b743b81ee7ef766"),
        new(1, 9, 5, 1, "2e6ccf806c66fac3a5a9abcd96856b89f6be7c20164429f21c902cd68ed4c145",
            "a108852250af7652cf71ba74c6853a0fe7764f0cde017ec8a208c9245426ebfe"),
        new(1, 9, 6, 1, "d4bb8c3ef69f5d8960596f704c7fba0f62ea449961e36616ffdf28678b0938c1",
            "c5685b1af5c9decdcfe370453705ef6cf70290a5d8f544281acd8ec6b7911466"),
        new(1, 9, 7, 1, "f9b9c4abee9b0ee15fa25ca13a8a49efdfb93fc625c0915126f24cdae2b294c1",
            "e03ca4ec3ee12b6cd0a3c36799b4b31557f40a7e74b722294e362833f885e106"),
        new(1, 9, 8, 1, "3972efc534426c9ae76cce62e04e20168508c224f52a4f3dcf78a32c29b9b111",
            "0ebfcd9e04578c129d7635fb23e4db30765c28bbdda59518c9e06848f4dd5a69"),
        new(1, 9, 9, 1, "903af70c4aa266dc554ac450051d20acc67f6576b8fa70da69eb4bfc048ebead",
            "e0090e5fe1ed52c388ecc36acbd4d83ed716358c8a8f1b2ea395b01b8356b948"),
        new(1, 9, 10, 1, "1afe9c3105297105c095d56365daddb67598f6c0f6b24f1dfcd253fef220114e",
            "94d247079cddd9d9f3e899bfa23320270c39d1096c94b31c3c828e71d447cba3"),
        new(1, 9, 10, 2, "b6d375a09d5cc57d041d66ee6fd5be99aa6df42b708a9a4829291fd89fceff3f",
            "63f2022137614127e4428d3c349ec70a085cdf35a12c35d6313ccbfa2b3dfd54"),
        new(1, 9, 10, 3, "3e9be0188410b0916b4c9b86ee94cd21c71509002b9f340a0b530b9d65e94cfb",
            "73dc60607a7cb78e239ad5e51144c50aaa2add299f0aef7ccfff8475725dbfac"),
        new(1, 9, 10, 4, "24b14e77f813fa9ad42d23f83942555f296e2f4563810ecd9b574e7b51039812",
            "c8a008eb71b60a5eeb83630378f41bbd38df6798514171d2532f3da43e4c71ed"),
        new(2, 17, 28, 1, "73c675eb2192ce27e82ad5fc12fcc54dc7145dbc18b96dc9c2016affc785905c",
            "1398b5c3586ab01d0eeaa3a35a76083983fdf7095463ff6eaacb21c44317b011"),
        new(2, 17, 29, 1, "637184e92f80aa5cd8fe1cdcc779cd1b5abe3069c8646aa1697a2679db4fc5ad",
            "79b0a360aee0da46e53353f486e94ff10e0804cde8365d2d66f3fa863c5e139c"),
        new(2, 17, 30, 1, "9961a9b1a5f739fc9227d88269e0d18ad6c2a5312d41a2d66b00811d09269c2f",
            "7c27ebc301a94418abc77afcef70290830bcd0edc258a3ea579a6d6d42c5581f"),
        new(2, 17, 31, 1, "48ab9df20dcce9dc42b8fe8808069fadbdb9097af48f343f3824647790995a18",
            "0f25b7268f43662aa527c02142761084409c34daa5763ff7dcb8c4e2297771ba"),
        new(2, 17, 32, 1, "8e62f09b98ef9d4cdca1b87af3a0181a11677b7cbaf7da0b62554c5bb7e80ff6",
            "b1c0de268ac2a6a64803a181fa09d84e716bd4501c8a013a3e21893e6e231544"),
        new(2, 17, 33, 1, "2a23a46b9219049938fa0ab04c31258259879f2a79c6ec0b13dd051171a42963",
            "df53f7c561ceae3b0330d1a6e6fe33cf1898aaaeb85ed7bc37940562157eb654"),
        new(2, 17, 34, 1, "2a23a46b9219049938fa0ab04c31258259879f2a79c6ec0b13dd051171a42963",
            "df53f7c561ceae3b0330d1a6e6fe33cf1898aaaeb85ed7bc37940562157eb654")
    ];

    /// <summary>
    ///     The store reads the game's pictures with the specified sizes, which means the decoded pictures pass the
    ///     picture set's checks (opaque or fully transparent pixels, opaque floors: a check of the decoder's alpha too);
    ///     every sheet and the gate has a transparent pixel. Control: a decoder that writes another alpha than 0 for the
    ///     transparent entry fails the set's checks.
    /// </summary>
    /// <param name="dawnstar">The game.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RetailPictures_ReadWithTheirSpecifiedSizes(bool dawnstar)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = Jar(dawnstar);
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage(What(dawnstar)));
        var view = View(dawnstar);
        var pictures = TravelsPictureStore.Read(view, jar);
        foreach (var spec in view.Pictures)
        {
            var picture = pictures[spec.Name];
            Assert.Equal((spec.Width, spec.Height), (picture.Width, picture.Height));
            if (spec.HasTransparency)
            {
                Assert.True(HasTransparentPixel(picture), $"{spec.Name} has no transparent pixel.");
            }
        }
    }

    /// <summary>
    ///     The town (map 1) at (9, 9) facing north, from the JAR's own graph and the generated interiors: the floor is
    ///     floor3.png, every hit is drawn from the town's wall sheet (or, in Dawnstar, the gate), and columns 4 and 5,
    ///     which look up column x = 9, open in both hubs, show the retail floor picture's (X mod 36, Y). Control: a
    ///     viewer rule that takes a dungeon's art in the town.
    /// </summary>
    /// <param name="dawnstar">The game.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RetailTown_TakesTheTownArt(bool dawnstar)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = Jar(dawnstar);
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage(What(dawnstar)));
        var view = View(dawnstar);
        var pictures = TravelsPictureStore.Read(view, jar);
        var sampler = Sampler(dawnstar, jar);
        var frame = TravelsViewCompositor.Compose(pictures, (cellX, cellY) => sampler.Sample(1, cellX, cellY), 1, 9, 9,
            1);

        Assert.Equal("floor3.png", frame.FloorPicture);
        AssertHitsFrom(frame, view.WallPicture(1), view.GatePicture);
        Assert.Null(frame.Columns[4].Hit);
        Assert.Null(frame.Columns[5].Hit);
        var floor = pictures[frame.FloorPicture].Rgba;
        var rgba = frame.Rgba.Span;
        for (var y = 0; y < TravelsViewTable.Height; y++)
        {
            for (var x = 72; x < 108; x++)
            {
                var at = 4 * (y * TravelsViewTable.Width + x);
                var from = 4 * (y * 36 + x % 36);
                Assert.True(rgba.Slice(at, 4).SequenceEqual(floor.Slice(from, 4)),
                    $"Screen pixel ({x}, {y}) is not the floor's ({x % 36}, {y}).");
            }
        }
    }

    /// <summary>
    ///     Map 2 at its first open cell (x then y order) facing north: Dawnstar draws floorIce.png and every hit from
    ///     wallsi.png or gate.png, Stormhold floor3.png and newwallsnok.png. Control: the town's art in a dungeon.
    /// </summary>
    /// <param name="dawnstar">The game.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RetailDungeon_TakesTheDungeonArt(bool dawnstar)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = Jar(dawnstar);
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage(What(dawnstar)));
        var view = View(dawnstar);
        var pictures = TravelsPictureStore.Read(view, jar);
        var world = World(dawnstar);
        var data = TravelsWorldInstall.Read(world, jar, TestContext.Current.CancellationToken);
        Assert.NotNull(data.Graph);
        var interiors = TravelsWorldInteriors.Build(world, data.Graph, TestContext.Current.CancellationToken);
        Assert.Equal(37, interiors.GeneratedCount);
        var sampler = new TravelsCellSampler(world.Game, data.Graph, [.. interiors.Maps.Select(static map => map.Grid!)]);
        var grid = interiors.Map(2).Grid!;
        var cell = FirstOpen(grid);
        var frame = TravelsViewCompositor.Compose(pictures, (cellX, cellY) => sampler.Sample(2, cellX, cellY), 2,
            cell.X, cell.Y, 1);

        var floor = "floor3.png";
        if (dawnstar)
        {
            floor = "floorIce.png";
        }

        Assert.Equal(floor, frame.FloorPicture);
        AssertHitsFrom(frame, view.WallPicture(2), view.GatePicture);
    }

    /// <summary>
    ///     Every view picture of the game, read as the store reads it, is the measured file, and the app's decoder turns
    ///     it into its palette expansion: every alpha 0 or 255, and with the color of every transparent pixel set to
    ///     black the RGBA bytes have the measured digest. The digests were measured on 2026-11-15 from the PNG's own
    ///     PLTE, tRNS and index rows by an independent reader
    ///     (TestOutput/mobile-20261111/TRAVELS-3D/measure/palette_expand.py); not the decoder's output. A picture that is
    ///     not the measured file FAILS the test. Control: a decoder that applies a gamma or color conversion, or one
    ///     that writes another alpha. This checks the app's decoder on the games' files; it pins no composed picture.
    /// </summary>
    /// <param name="dawnstar">The game.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RetailPictures_DecodeToTheirPaletteExpansion(bool dawnstar)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = Jar(dawnstar);
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage(What(dawnstar)));
        var view = View(dawnstar);
        using var files = GameFileSystem.OpenArchive(jar);
        DawnstarLumpArchive? lump = null;
        if (dawnstar)
        {
            var lumpBytes = files.TryReadAllBytes(TravelsPictureStore.DawnstarPictureLump);
            Assert.NotNull(lumpBytes);
            lump = DawnstarLumpArchive.Parse(lumpBytes, TravelsPictureStore.DawnstarPictureLump);
        }

        foreach (var spec in view.Pictures)
        {
            byte[] bytes;
            if (lump is not null)
            {
                Assert.True(lump.TryGetEntry(spec.Name, out var entry), $"imgfiles.lmp has no {spec.Name}.");
                bytes = lump.Read(entry!).ToArray();
            }
            else
            {
                var loose = files.TryReadAllBytes(spec.Name);
                Assert.NotNull(loose);
                bytes = loose;
            }

            var key = view.Title + "/" + spec.Name;
            var fileDigest = Convert.ToHexStringLower(SHA256.HashData(bytes));
            if (!string.Equals(FileDigests[key], fileDigest, StringComparison.Ordinal))
            {
                Assert.Fail($"The install's {spec.Name} is not the measured file: its SHA-256 is {fileDigest}, the " +
                            $"measured file's {FileDigests[key]}.");
            }

            var rgba = PngImageDecoder.Decode(bytes).Pixels.AsSpan().ToArray();
            for (var at = 0; at < rgba.Length; at += 4)
            {
                var alpha = rgba[at + 3];
                if (alpha is not (0 or 255))
                {
                    Assert.Fail($"{spec.Name} decodes pixel {at / 4} with alpha {alpha}.");
                }

                if (alpha == 0)
                {
                    rgba[at] = 0;
                    rgba[at + 1] = 0;
                    rgba[at + 2] = 0;
                }
            }

            var rgbaDigest = Convert.ToHexStringLower(SHA256.HashData(rgba));
            if (!string.Equals(RgbaDigests[key], rgbaDigest, StringComparison.Ordinal))
            {
                Assert.Fail($"{spec.Name} decodes to RGBA bytes of SHA-256 {rgbaDigest}, not its palette expansion's " +
                            $"{RgbaDigests[key]}.");
            }
        }
    }

    /// <summary>
    ///     The app's own picture against the running games. Both games ran under an emulator on 2026-11-15 and their
    ///     screens were captured at 41 positions with a known map, cell and facing (Dawnstar 20, Stormhold 21: the town
    ///     or camp, and map 2). Each position has two digests of the 176 x 156 view area as RGBA bytes. The
    ///     first is the SHA-256 of the CAPTURED FRAME's view area with the red, green and blue of every pixel inside the
    ///     game's four overlay rectangles set to 0: the game's own pixels. The second is the SHA-256 of the whole view
    ///     area that an independent implementation of the written rules composed for that position, nothing masked:
    ///     under the overlays only the written rules speak, since the game draws its overlays there. Measured by
    ///     TestOutput/mobile-20261111/TRAVELS-3D/emulator/view_digests.py from the frames and views of
    ///     emulator/COMPARE-VIEW.md; that script refuses a position whose masked frame and masked view differ. Several
    ///     positions share a pair (the same walls in view give the same picture: Dawnstar's start cell facing north,
    ///     south and west; Stormhold's camp at (9, 0) and map 2 at (17, 34)); each game's table holds 16 different
    ///     pairs. Control: a compositor that ignores the facing or turns east as north (the start cell facing east has
    ///     another pair than facing north in both games).
    /// </summary>
    /// <param name="dawnstar">The game.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RetailViews_EqualTheCapturedFrames(bool dawnstar)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = Jar(dawnstar);
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage(What(dawnstar)));
        var pictures = TravelsPictureStore.Read(View(dawnstar), jar);
        var sampler = Sampler(dawnstar, jar);
        var positions = StormholdViews;
        if (dawnstar)
        {
            positions = DawnstarViews;
        }

        var failures = new List<string>();
        foreach (var captured in positions)
        {
            var frame = TravelsViewCompositor.Compose(pictures,
                (cellX, cellY) => sampler.Sample(captured.Map, cellX, cellY), captured.Map, captured.X, captured.Y,
                captured.Facing);
            var rgba = frame.Rgba.ToArray();
            var full = Convert.ToHexStringLower(SHA256.HashData(rgba));
            foreach (var (left, top, width, height) in OverlayRectangles)
            {
                for (var row = top; row < top + height; row++)
                {
                    for (var column = left; column < left + width; column++)
                    {
                        var at = 4 * (row * TravelsViewTable.Width + column);
                        rgba[at] = 0;
                        rgba[at + 1] = 0;
                        rgba[at + 2] = 0;
                    }
                }
            }

            var masked = Convert.ToHexStringLower(SHA256.HashData(rgba));
            var where = $"map {captured.Map}, cell ({captured.X}, {captured.Y}), facing {captured.Facing}";
            if (!string.Equals(captured.Masked, masked, StringComparison.Ordinal))
            {
                failures.Add($"{where}: outside the overlays the picture's SHA-256 is {masked}, the captured " +
                             $"frame's {captured.Masked}.");
            }
            else if (!string.Equals(captured.Full, full, StringComparison.Ordinal))
            {
                failures.Add($"{where}: equal to the captured frame outside the overlays, but the whole area's " +
                             $"SHA-256 is {full}, the written rules' {captured.Full}.");
            }
        }

        if (failures.Count > 0)
        {
            Assert.Fail(string.Join(Environment.NewLine, failures));
        }
    }

    /// <summary>One captured position and its two digests (see <see cref="RetailViews_EqualTheCapturedFrames" />).</summary>
    /// <param name="Map">The map the player stands in.</param>
    /// <param name="X">The player's column.</param>
    /// <param name="Y">The player's row.</param>
    /// <param name="Facing">The facing, 1 north to 4 west.</param>
    /// <param name="Masked">The captured frame's view area, overlay rectangles black.</param>
    /// <param name="Full">The written rules' whole view area.</param>
    internal readonly record struct CapturedView(int Map, int X, int Y, int Facing, string Masked, string Full);

    /// <summary>The retail JAR of a game, or null.</summary>
    private static string? Jar(bool dawnstar)
    {
        if (dawnstar)
        {
            return RealAssetPaths.Travels.DawnstarJar();
        }

        return RealAssetPaths.Travels.StormholdJar();
    }

    /// <summary>The fixture's name for the skip message.</summary>
    private static string What(bool dawnstar)
    {
        if (dawnstar)
        {
            return "TES Travels: Dawnstar";
        }

        return "TES Travels: Stormhold";
    }

    /// <summary>The view of a game.</summary>
    private static TravelsViewGame View(bool dawnstar)
    {
        if (dawnstar)
        {
            return TravelsViewGame.Dawnstar;
        }

        return TravelsViewGame.Stormhold;
    }

    /// <summary>The world adapter's game.</summary>
    private static TravelsWorldGame World(bool dawnstar)
    {
        if (dawnstar)
        {
            return TravelsWorldGame.Dawnstar;
        }

        return TravelsWorldGame.Stormhold;
    }

    /// <summary>The cell read of a retail world: the JAR's graph and every map generated.</summary>
    private static TravelsCellSampler Sampler(bool dawnstar, string jar)
    {
        var world = World(dawnstar);
        var data = TravelsWorldInstall.Read(world, jar, TestContext.Current.CancellationToken);
        Assert.NotNull(data.Graph);
        var interiors = TravelsWorldInteriors.Build(world, data.Graph, TestContext.Current.CancellationToken);
        Assert.Equal(37, interiors.GeneratedCount);
        return new TravelsCellSampler(world.Game, data.Graph, [.. interiors.Maps.Select(static map => map.Grid!)]);
    }

    /// <summary>The first cell of value 0 in x then y order.</summary>
    private static (int X, int Y) FirstOpen(TravelsInteriorGrid grid)
    {
        for (var x = 0; x < grid.Size; x++)
        {
            for (var y = 0; y < grid.Size; y++)
            {
                if (grid[x, y] == TravelsCellBits.Open)
                {
                    return (x, y);
                }
            }
        }

        Assert.Fail("The grid has no open cell.");
        return (0, 0);
    }

    /// <summary>Asserts that every hit is drawn from the wall sheet or the gate picture.</summary>
    private static void AssertHitsFrom(TravelsViewFrame frame, string wall, string? gate)
    {
        foreach (var column in frame.Columns)
        {
            if (column.Hit is not { } hit)
            {
                continue;
            }

            var allowed = string.Equals(hit.Picture, wall, StringComparison.Ordinal) ||
                          (gate is not null && string.Equals(hit.Picture, gate, StringComparison.Ordinal));
            Assert.True(allowed, $"Column {column.Column} is drawn from {hit.Picture}.");
        }
    }

    /// <summary>Whether a picture has a pixel of alpha 0.</summary>
    private static bool HasTransparentPixel(TravelsPicture picture)
    {
        for (var y = 0; y < picture.Height; y++)
        {
            for (var x = 0; x < picture.Width; x++)
            {
                if (picture.IsTransparent(x, y))
                {
                    return true;
                }
            }
        }

        return false;
    }
}

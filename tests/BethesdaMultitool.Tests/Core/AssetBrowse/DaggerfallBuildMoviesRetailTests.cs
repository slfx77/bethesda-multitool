using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Media.Video;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks that every Daggerfall movie plays in Explore &gt; Assets from each build
///     that ships it, not only from Steam's: the 17 VIDs, 16 Daedra FLCs and 3 class CELs of the Steam game and of both
///     CDs, the 23 of the October 1996 demo (DAGDEMO) and the 4 of the November one (DAGLITE). Each build folder is
///     opened as Explore opens it (Steam's at its <c>DF\DAGGER</c> install, which sits beside the <c>DFCD</c> one) and
///     published as the browser's current opening. Each movie is prepared through the browser's one movie preparation,
///     read through the opening's file system and decoded: a VID to the frame count and size its header declares, a
///     FLIC or CEL, drawn as the format draws it, to the frames FFmpeg decodes.
/// </summary>
/// <remarks>
///     The expectations were read outside the app on December 17, 2026 by
///     <c>TestOutput/matrix-plan-20261116/DF-BUILD-MOVIES/oracle/movies.py</c> (its output beside it): each file's
///     SHA-256 (every copy in the five builds is Steam's bytes), a VID's header words, a FLIC's header words, and
///     FFmpeg 9.1's decode of each FLIC and CEL to <c>rgb24</c> with no error, its first N frames hashed in order, N
///     the header's frame count. FFmpeg also returns the loop-back frame, which the adapter does not show; in all
///     nineteen it equals the first frame. A FLIC's frame rate is 1,000 over its header's milliseconds (214 for fifteen
///     Daedra, 142 for PERYITE, 71 for VAERNIMA and the CELs); ffprobe rounds the 214 to 14/3. The adapter's RGBA
///     frames are hashed without their alpha bytes.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallBuildMoviesRetailTests
{
    private const string Prefix = @"Builds\The Elder Scrolls II - Daggerfall (";

    /// <summary>Each movie: its header's size and frames, a FLIC's rate, its hash, FFmpeg's frames' hash.</summary>
    private static readonly Movie[] Movies =
    [
        new("ANIM0000.VID", 320, 200, 633, (0, 0),
            "69f021fedaf9de3186fae07b168746c17e9ce6e3d200d1a978dfd4d3e8ba9cc6", null),
        new("ANIM0001.VID", 320, 200, 190, (0, 0),
            "7bce340fba63beb614802904a514294f896f196031d7ae1a698dfca61e422938", null),
        new("ANIM0002.VID", 320, 200, 47, (0, 0),
            "83015ef97f21d403348658d6591c1fe6da3994c644dc2ee6646beacc95e6ddf5", null),
        new("ANIM0003.VID", 320, 200, 207, (0, 0),
            "8ed8565dda0fbbd8b13f93dbed77a039752360c1a521fc8f0cf957aee5c8d321", null),
        new("ANIM0004.VID", 320, 200, 77, (0, 0),
            "76d41aa440e84e3187453138f23ba878e6eea4c11237c5eb094c67d7d9935e4c", null),
        new("ANIM0005.VID", 320, 200, 590, (0, 0),
            "983faf1a268045d225d94a0df5f420310996b5140b496f9047d7b181b042a4b4", null),
        new("ANIM0006.VID", 320, 200, 204, (0, 0),
            "3b49d8741683b62cc4a2b5cf47a3eeb370c4b221ddbca2eb9c6ac00b612dbbed", null),
        new("ANIM0007.VID", 320, 200, 138, (0, 0),
            "a733f21dfa983f17a9db1089c5f0a69eff47fd063fde4d3471eb7b4e68b64edf", null),
        new("ANIM0008.VID", 320, 200, 240, (0, 0),
            "81b1ce507cea5882f77711e44a0219eb0bf8bd6246ab35f75427ca38789c9851", null),
        new("ANIM0009.VID", 320, 200, 200, (0, 0),
            "f9d1a5e540740db96b3dd4277bcecb592679a2f6f3a5b896c2eeca7b12533b4a", null),
        new("ANIM0010.VID", 320, 200, 197, (0, 0),
            "4eb1beb5a6fae4369e146270e766b7e552ec6a752188319d3d176529a6aeb45c", null),
        new("ANIM0011.VID", 320, 200, 35, (0, 0),
            "03a06a9c60077553a417bdea6f36a7d272384e2ffef1a3abefb60fa1fc719705", null),
        new("ANIM0012.VID", 320, 200, 130, (0, 0),
            "7724df81ba4bc2c0cae35b1f1be6149dc7126e8a19b05a8f05187c2efc786a57", null),
        new("ANIM0013.VID", 320, 200, 151, (0, 0),
            "31f4f2cbb3ae679e241e7ad550250b2498aca7ddd7229d802cd53fba9f8c9c55", null),
        new("ANIM0014.VID", 320, 200, 218, (0, 0),
            "da694ddc433872ee203275ee4913fcf6b8511db4a5efd4f0193cc6117de67f4c", null),
        new("ANIM0015.VID", 320, 200, 240, (0, 0),
            "e9f79993ef701a649f7d3b0665de156fbd3f4751107bdd5cc1f719a73c6d18cd", null),
        new("AZURA.FLC", 320, 200, 14, (500, 107),
            "aef7e9faed8ec94e5e70fee8837400aaadcb9eff66b76859534ba03e5e3cf026",
            "716385bb8d34bc65379b6027d808d83247367feb85bc3c5ae28fb7f46cffec7a"),
        new("BOETHIAH.FLC", 320, 200, 14, (500, 107),
            "96d124aa70f137eda09788dcc362c98b3797fe8ad46098116c2d80b336d7a61d",
            "0597b1e19ed42b45c9295e9e200b8bb72234104cd244febffd8efb62b2542e26"),
        new("CLAVICUS.FLC", 320, 200, 14, (500, 107),
            "eea4fde42f24b0ee2420fc862d9194f43e677ef6ab6bcbd1ea0be35d5f79d57f",
            "1675d54878c47106c73d10c66e23e4aedf70db807ea6c02c3fabde7deac80e1d"),
        new("DAG2.VID", 256, 200, 1164, (0, 0),
            "e5c929fbf98ffd23aed35f8f3d3c8b7f6eee11b711772182f49665fc0c1dd836", null),
        new("HERMAEUS.FLC", 320, 200, 14, (500, 107),
            "97617b5be3c184626c6645a73be5a4e2a5c409284c8fedc7e35fd789dd69ba0a",
            "b44580c739076dfe59fe5e46d664975292080d978411801fd56c499f878bd34f"),
        new("HIRCINE.FLC", 320, 200, 14, (500, 107),
            "9e1931720489dbe12d72126824ec49adc9abaf572ab84cb7ab1f0fb13b1ac0ab",
            "7b57a8c00abef44d008ed3cc3fd0c348e4e291c5d4983b577f9758022080ddd7"),
        new("MAGE.CEL", 110, 119, 15, (1000, 71),
            "47314ef76a02f0ed9461098b02807eedef5f4d9e1f7963e21dcb48a4f3898e90",
            "e81e9981832936b82db1e43e02eaa6c52b3054bde078f905459f2b40a956bf29"),
        new("MALACATH.FLC", 320, 200, 14, (500, 107),
            "1fc1c6a151177abeb4bc8f1c367ace50ed3f67dbc625735931d4ad60de24db20",
            "4f6032bf66b55c9e262a71cc0c96d3d1cc8ef1322ac1aac67dfebd88dd1b5a18"),
        new("MEHRUNES.FLC", 320, 200, 14, (500, 107),
            "dfae4bc129a4ec5aa2ee5613134b199590df88de8bb9b6066aebb1f9c344f8bf",
            "03468d6839d90e17b80f002fd1fe36466a9a02f7f7e8e9df44f44ec91cae2fcc"),
        new("MEPHALA.FLC", 320, 200, 14, (500, 107),
            "4fff7ef1edd1dba71a75c1ae10ac5720b0a9bc95160928f9a546a5e2fb4742ff",
            "e11c4bd7566cd09781baa7fccf4e410864e2e022f5998c15ae7f931838f6698f"),
        new("MERIDIA.FLC", 320, 200, 14, (500, 107),
            "f3cf6576886c8e613387a950f0b4a9b68aacbbc18e642be51bbef3cf564ebc80",
            "827672bff61aa8275f30387b473d8baf5292f3e2f76ab0c0ac52d05a87480e55"),
        new("MOLAGBAL.FLC", 320, 200, 14, (500, 107),
            "ba60afd6fd27acf1ff48ffe71c3ff6ce67a556d59c069a5ef18cc93e2d5144ab",
            "479a6db90353907f7c56dcb838c9c65711bdab0243314104fb60a11867c7bba0"),
        new("NAMIRA.FLC", 320, 200, 14, (500, 107),
            "0d783824d807d8c06b264f7cb5c54b8b1a8218e22b0b65cecda92c8f8b4e151a",
            "4286bc0a569e3c5dacf59830dd0c7d1b1dee6bb00982546f1d638a2f68e48ecf"),
        new("NOCTURNA.FLC", 320, 200, 14, (500, 107),
            "9eb7b3dec0dc082584b6fc2db40c2bce57e0f43a592cb2fcee607c719a3f40bd",
            "ac96ca5af43b18fcb9a543c634b9e0244ad46e93de000e95cf6ee859c2211816"),
        new("PERYITE.FLC", 320, 200, 14, (500, 71),
            "73ee098993cc82ce09a523e0fb7d6b7f65a8f74038aa68904f9a2b4a29426334",
            "cceb7418e12d959b0d76ae1792ba325d2def6d19723129a5b274b096da274c40"),
        new("ROGUE.CEL", 175, 119, 10, (1000, 71),
            "e5a73e78df1537d425163fccc3a223d1c23700fe3e4d257da1f2f190b4f9393d",
            "014efcc6dd92e798fd269cea5a98a0617d485965fab17265f95559dda6c22e33"),
        new("SANGUINE.FLC", 320, 200, 14, (500, 107),
            "aa2efaed04d77689f1f44446c75e7eb438f3be0ed3c07e6c4d502308818ce4d7",
            "6ca6fe9a748c42ce67c3a5b74476ad9c4899d07abfa77ed487a056356451ef58"),
        new("SHEOGRTH.FLC", 320, 200, 14, (500, 107),
            "37f2970f53382a2769efea1fdce6755c18d14869f320e066af68e94b85975371",
            "e9752f72b7ee22bdff8b638bcc8703987a88a84fe6271ec449c75c4e0222e184"),
        new("VAERNIMA.FLC", 320, 200, 14, (1000, 71),
            "5aabdb4f8cb6b1a83cd3fd9e5748a9839658a4b5e0442f6667c37c25bdcc9bb9",
            "3326fd48152412a034aa8c570fe9173b53633682c0ef3d8a02a25c7041428dda"),
        new("WARRIOR.CEL", 183, 119, 15, (1000, 71),
            "2ae805efd5ff178cedb62e91187f79646bcccf8ae7d9d6784b3d2e86b4a24b60",
            "e8a3aafdb40e41e7d6b6ae047dd1c50280fdabb8bd7c5345dd8bb91344beebea")
    ];

    /// <summary>The October 1996 demo's movies.</summary>
    private static readonly string[] OctoberDemo =
    [
        "ANIM0000.VID", "ANIM0001.VID", "ANIM0011.VID", "AZURA.FLC", "BOETHIAH.FLC", "CLAVICUS.FLC", "DAG2.VID",
        "HERMAEUS.FLC", "HIRCINE.FLC", "MAGE.CEL", "MALACATH.FLC", "MEHRUNES.FLC", "MEPHALA.FLC", "MERIDIA.FLC",
        "MOLAGBAL.FLC", "NAMIRA.FLC", "NOCTURNA.FLC", "PERYITE.FLC", "ROGUE.CEL", "SANGUINE.FLC", "SHEOGRTH.FLC",
        "VAERNIMA.FLC", "WARRIOR.CEL"
    ];

    /// <summary>The November 1996 demo's movies.</summary>
    private static readonly string[] NovemberDemo = ["ANIM0001.VID", "MAGE.CEL", "ROGUE.CEL", "WARRIOR.CEL"];

    /// <summary>Opens the build as Explore opens it and plays every movie it ships.</summary>
    /// <param name="build">The build folder under Sample, and the install inside it for Steam's.</param>
    [Theory]
    [InlineData(@"2026-8-31, Steam - Final)\DF\DAGGER")]
    [InlineData("1996-9-6, PC - Final)")]
    [InlineData("1997-6-26, PC - Final)")]
    [InlineData("1996-10-21, PC - Demo)")]
    [InlineData("1996-11-27, PC - Demo)")]
    public async Task EveryMoviePlaysFromItsBuildAsReadOutsideTheApp(string build)
    {
        ArgumentNullException.ThrowIfNull(build);
        BucketBTestGuard.SkipUnlessEnabled();
        var folder = RealAssetPaths.SampleDirectory(Prefix + build);
        Assert.SkipWhen(folder is null, RealAssetPaths.SkipMessage(Prefix + build));
        var token = TestContext.Current.CancellationToken;
        var plan = ExploreSourcePlanner.Create(folder!, token);
        await using var browser = new BrowserSession();
#pragma warning disable CA2000 // ownership passes to the browser on publication, which disposes it
        var source = BethesdaBrowseSource.Open(plan, sniffContent: true, token);
        await browser.ReplaceAsync(source, token);
#pragma warning restore CA2000
        var snapshot = browser.Current!;
        var session = source.Session;
        Assert.Equal(BethesdaGame.Daggerfall, session.Profile?.Game);
        var shipped = build.Contains("Demo", StringComparison.Ordinal)
            ? Movies.Where(movie => (build.StartsWith("1996-10", StringComparison.Ordinal) ? OctoberDemo : NovemberDemo)
                .Contains(movie.Name)).ToList()
            : [.. Movies];
        var movies = Files(session.Root).Where(node => IsMovie(node.Name)).ToList();
        Assert.Equal(shipped.Select(movie => movie.Name).Order(StringComparer.Ordinal),
            movies.Select(node => node.Name.ToUpperInvariant()).Order(StringComparer.Ordinal));

        foreach (var movie in shipped)
        {
            var name = movie.Name;
            var node = Assert.Single(movies, node => node.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            Assert.Equal((name, AssetNodeKind.Video), (name, node.Kind));
            Assert.True(FlicPreviewPreparation.IsCandidate(snapshot, node), name);
            await using (var prepared = await FlicPreviewPreparation.OpenAsync(snapshot, node, token))
            {
                Assert.Equal((name, (string?)null), (name, prepared.StrictDeclineReason));
                var decoded = Assert.IsAssignableFrom<IDecodedMediaSession>(prepared.DecodedSession);
                Assert.Equal((name, movie.IsVid ? "Daggerfall.VID" : "Autodesk.FLC"),
                    (name, decoded.Description.Tracks[0].Codec));
            }

            var bytes = Assert.IsType<byte[]>(session.FileSystem.TryReadAllBytes(node.VirtualPath));
            Assert.Equal((name, movie.Sha256), (name, Convert.ToHexStringLower(SHA256.HashData(bytes))));
            await CheckDecodeAsync(bytes, movie, token);
        }
    }

    private static async Task CheckDecodeAsync(byte[] bytes, Movie movie, CancellationToken token)
    {
        var name = movie.Name;
        await using var decoder = ClassicDecodedMediaDecoders.Open(bytes, name, "retail:" + name, FlicPlayback.Format,
            null, token);
        var video = Assert.IsType<DecodedVideoFormat>(decoder.Description.Tracks[0].Video);
        Assert.Equal((name, movie.Width, movie.Height, movie.Frames),
            (name, video.StoredWidth, video.StoredHeight, decoder.FrameCount));
        if (movie.IsVid)
        {
            Assert.IsType<DaggerfallVidDecodedMediaDecoder>(decoder);
            return;
        }

        Assert.IsType<FlicDecodedMediaDecoder>(decoder);
        Assert.Equal((name, movie.Rate), (name, Assert.NotNull(video.NominalFrameRate)));
        Assert.Equal((name, movie.FramesSha256), (name, await HashShownFramesAsync(decoder, token)));
    }

    private static async Task<string> HashShownFramesAsync(IClassicMovieDecoder decoder, CancellationToken token)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        while (await decoder.ReadVideoAsync(token) is { } frame)
        {
            var rgba = frame.Image.Pixels.Span;
            var rgb = new byte[rgba.Length / 4 * 3];
            for (int source = 0, target = 0; source < rgba.Length; source += 4, target += 3)
            {
                rgb[target] = rgba[source];
                rgb[target + 1] = rgba[source + 1];
                rgb[target + 2] = rgba[source + 2];
            }

            hash.AppendData(rgb);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private static bool IsMovie(string name) =>
        Path.GetExtension(name).ToUpperInvariant() is ".VID" or ".FLC" or ".CEL";

    private static IEnumerable<AssetNode> Files(AssetNode node) =>
        node.Children.Count == 0 ? [node] : node.Children.SelectMany(Files);

    /// <summary>One movie as the outside read gives it; a VID has no FLIC rate or FFmpeg hash.</summary>
    private sealed record Movie(string Name, int Width, int Height, int Frames, (int, int) Rate, string Sha256,
        string? FramesSha256)
    {
        public bool IsVid => FramesSha256 is null;
    }
}

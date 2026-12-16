using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Bink;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Bink;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks of the sound of the games' Bink movies against the games' own library.
/// </summary>
/// <remarks>
///     The expected samples are what Fallout 4's <c>bink2w64.dll</c>, which still plays the older movies, gives for the
///     first 400 pictures of each movie: the loudest sample frame of each of 16 equal stretches (measured December 16,
///     2026, outside the app). The expected sizes are the sums of the sizes the movie's packets declare, read by a
///     separate program.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BinkSoundtrackRetailTests
{
    private const string Morrowind = "The Elder Scrolls III - Morrowind (2026-6-15, Steam - Final)/Data Files/Video/";

    /// <summary>
    ///     A movie of each coding, rate and channel count decodes to the size its packets declare and to the library's
    ///     samples, at most one step away.
    /// </summary>
    /// <param name="movie">The movie's path under the builds.</param>
    /// <param name="descriptor">The track word.</param>
    /// <param name="bytes">The size of its sound as 16-bit samples.</param>
    /// <param name="samples">The library's values: sample frame, then one value a channel.</param>
    [Theory]
    [InlineData(Morrowind + "mw_cavern.bik", 0xE000AC44, 7_402_920,
        "9987:20972:27504 45923:15645:20590 92319:26913:26896 120662:-4136:-5428 170631:22666:22715 " +
        "213486:23030:24587 241257:8167:15023 298812:25449:32767 328719:29977:21635 382131:17545:20718 " +
        "389329:12005:11273 465095:-8544:-3867 489821:25919:27776 523089:27509:28239 564684:13744:17580 " +
        "583267:14810:16250")]
    [InlineData(Morrowind + "bm_werewolf1.bik", 0x7000AC44, 2_222_640,
        "19457:-18282:-23451 36243:-9611:-13840 97339:16755:21053 107413:24559:19215 157186:-17000:-20735 " +
        "173738:-17299:-15509 231158:-18661:-22527 264169:11317:14128 300885:-25290:-11305 344520:-16974:-12066 " +
        "373481:-30468:-32752 390712:-32768:-31477 424902:-19435:-27912 457353:-24902:-15894 519817:26752:32767 " +
        "525690:-32768:-27375")]
    [InlineData("The Elder Scrolls IV - Oblivion (2022-6-18, Steam - Final)/Data/Video/OblivionOutro.bik", 0x7000AC44,
        10_235_556,
        "36352:-443:282 74970:17847:19709 105355:17964:16547 118096:-2396:-4455 172999:15019:13874 " +
        "215583:9825:8168 236543:3172:-2580 310801:14832:11862 318157:17613:18195 386221:-8119:-7893 " +
        "395209:11098:11164 466497:14789:16273 494223:16607:15756 511903:11236:13250 560171:3601:2205 " +
        "591298:15798:13508")]
    [InlineData("Fallout 3 (2026-2-15, Steam - Final)/Data/Video/1 year later.bik", 0x7000BB80, 1_217_220,
        "18467:-28:39 33524:-75:163 50153:-172:278 68074:267:-370 93167:278:-544 98396:382:-824 121004:670:-562 " +
        "149271:687:-1200 157356:-725:867 180766:-673:638 206225:-526:1030 211803:-710:925 244659:615:-1389 " +
        "253815:1016:-1522 273359:-521:1102 287671:473:-501")]
    [InlineData("Fallout - New Vegas (2022-5-24, Steam - Final)/Data/Video/FNVIntro.bik", 0x7000BB80, 55_628_744,
        "5777:1390:1413 55881:-1875:-1893 104188:1548:1580 146111:1572:1695 204985:-1838:-1693 " +
        "246462:-3713:-1921 285462:4577:4681 329904:5451:6796 346058:5270:5265 384716:2950:4765 456743:3288:3932 " +
        "484915:-3072:-2803 548714:-3370:-2798 576905:5383:5781 607296:2226:7686 659809:-1868:-5014")]
    [InlineData("The Elder Scrolls V - Skyrim (2026-6-16, Steam - Final)/Data/Video/BGS_Logo.bik", 0x7000AC44,
        1_221_320,
        "37929:16748:-9406 38489:-12142:3890 57532:4836:-2000 80298:-1632:802 113754:6380:-17854 " +
        "118430:-20617:15110 148904:10375:9333 152979:-7638:-7021 184033:2796:5617 194856:1898:3166 " +
        "213426:-2107:-2460 236711:588:694 249010:-384:-278 267252:-76:-95 286383:-20:-15")]
    [InlineData("Fallout Tactics - Brotherhood of Steel (2023-6-13, Steam - Final)/core/locale/missions/tutorial2/" +
                "tut2a.bik", 0xC000AC44, 2_810_640,
        "12731:17604 72176:16981 102291:13753 124293:14625 158074:17095 203825:12419 256962:17006 285659:16017 " +
        "342266:16581 368758:16243 392792:-16244 443737:13495 501864:16291 525714:16525 559268:15595 " +
        "596355:16400")]
    [InlineData("Fallout - Brotherhood of Steel (2003-10-4, Xbox - Final)/extracted/resx/fo1_intro.bik", 0x70005622,
        8_067_360,
        "7125:-3675:-5140 30531:9318:9857 44023:-1721:-732 67346:8035:9808 80752:-5765:-6410 107048:7934:9779 " +
        "135595:1914:2117 143863:7120:8929 157269:-5602:-6579 179885:6937:9151 205670:6986:4602 " +
        "221179:-10730:-11443 248363:12153:11826 271281:7617:6748 277290:-15445:-14680 305489:-12737:-12460")]
    [InlineData("Van Buren (2003-12-9, PC - Prototype)/Movies/BISlogo.mve", 0x70005622, 1_087_800,
        "10653:2306:2371 29051:-13542:-14315 37217:10267:8369 60241:21815:16771 83705:-15076:-20685 " +
        "85774:11621:11948 105167:-19646:-27709 135033:-24802:-23442 136604:22152:28823 155349:-10825:-11619 " +
        "172263:-4751:-4540 203921:6203:5213 215356:-11699:-11001 227204:-7882:-9964 239355:-926:592 " +
        "256584:-159:-167")]
    public async Task ATrackDecodesToTheLibrarysSound(string movie, uint descriptor, int bytes, string samples)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(FfmpegLocator.FfmpegPath is null, "FFmpeg is not installed.");
        ArgumentNullException.ThrowIfNull(samples);
        var token = TestContext.Current.CancellationToken;
        var path = RealAssetPaths.SampleFile(Path.Combine("Builds", movie));
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(movie));
        var file = BinkFile.Parse(await File.ReadAllBytesAsync(path, token), movie);
        Assert.Equal(descriptor, Assert.Single(file.AudioTracks).Descriptor);

        var sound = BinkSoundtrack.Inspect(file, 0, token);
        Assert.Null(sound.UnsupportedReason);
        Assert.Equal(bytes, sound.PcmBytes);
        var pcm = await BinkSoundtrack.DecodePcmAsync(file, sound, token);

        Assert.Equal(bytes, pcm.Length);
        var channels = file.AudioTracks[0].Channels;
        foreach (var sample in samples.Split(' '))
        {
            var values = sample.Split(':').Select(int.Parse).ToArray();
            Assert.Equal(channels, values.Length - 1);
            for (var channel = 0; channel < channels; channel++)
            {
                var value = BitConverter.ToInt16(pcm, ((values[0] * channels) + channel) * sizeof(short));
                Assert.InRange(value, values[1 + channel] - 1, values[1 + channel] + 1);
            }
        }
    }

    /// <summary>Every sound track of a build's movies decodes to exactly the size its packets declare.</summary>
    /// <param name="folder">The folder of the movies under the builds.</param>
    /// <param name="movies">The movies with sound.</param>
    /// <param name="tracks">Their tracks.</param>
    /// <param name="bytes">The sum of the declared sizes.</param>
    [Theory]
    [InlineData(Morrowind, 14, 14, 75_687_360)]
    [InlineData("The Elder Scrolls III - Morrowind - Game of the Year Edition (2003-10-21, Xbox - Final)/Data Files/" +
                "Video", 14, 14, 74_705_400)]
    [InlineData("The Elder Scrolls IV - Oblivion (2022-6-18, Steam - Final)/Data/Video", 4, 4, 34_132_256)]
    [InlineData("The Elder Scrolls Travels - Oblivion (2007-4-27, PSP - Prototype)/PSP_GAME/USRDIR/DATA/MOVIES", 3, 3,
        2_675_400)]
    [InlineData("The Elder Scrolls V - Skyrim Special Edition (2026-8-31, Steam - Final)/Data/Video", 1, 2, 2_658_656)]
    [InlineData("Fallout - New Vegas (2010-7-21, X360 - Prototype)/FalloutNV/Data/Video", 3, 3, 87_455_252)]
    [InlineData("Fallout 3 (2026-2-15, Steam - Final)/Data/Video", 34, 34, 137_166_576)]
    [InlineData("Fallout - Brotherhood of Steel (2003-10-4, Xbox - Final)/extracted/resx", 21, 21, 261_861_588)]
    [InlineData("Fallout Tactics - Brotherhood of Steel (2023-6-13, Steam - Final)/core", 17, 17, 372_647_940)]
    public async Task EveryTrackOfABuildDecodesToItsDeclaredSize(string folder, int movies, int tracks, long bytes)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(FfmpegLocator.FfmpegPath is null, "FFmpeg is not installed.");
        var token = TestContext.Current.CancellationToken;
        var directory = RealAssetPaths.SampleDirectory(Path.Combine("Builds", folder));
        Assert.SkipWhen(directory is null, RealAssetPaths.SkipMessage(folder));
        var (foundMovies, foundTracks, foundBytes) = (0, 0, 0L);
        foreach (var path in Directory.EnumerateFiles(directory, "*.bik", SearchOption.AllDirectories)
                     .Where(path => path.EndsWith(".bik", StringComparison.OrdinalIgnoreCase)))
        {
            var movie = BinkFile.Parse(await File.ReadAllBytesAsync(path, token), Path.GetFileName(path));
            for (var track = 0; track < movie.AudioTracks.Count; track++)
            {
                var sound = BinkSoundtrack.Inspect(movie, track, token);
                foundBytes += (await BinkSoundtrack.DecodePcmAsync(movie, sound, token)).Length;
            }

            foundTracks += movie.AudioTracks.Count;
            foundMovies += movie.AudioTracks.Count == 0 ? 0 : 1;
        }

        Assert.Equal((movies, tracks, bytes), (foundMovies, foundTracks, foundBytes));
    }

    /// <summary>The player reads the same samples, from the start and after a jump to 2.5 seconds.</summary>
    [Fact]
    public async Task ThePlayerReadsTheTracksSamples()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(FfmpegLocator.FfmpegPath is null, "FFmpeg is not installed.");
        var token = TestContext.Current.CancellationToken;
        const string movie = Morrowind + "bm_werewolf1.bik";
        var path = RealAssetPaths.SampleFile(Path.Combine("Builds", movie));
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(movie));
        var bytes = await File.ReadAllBytesAsync(path, token);
        var file = BinkFile.Parse(bytes, movie);
        var pcm = await BinkSoundtrack.DecodePcmAsync(file, BinkSoundtrack.Inspect(file, 0, token), token);

        await using var decoder = ClassicDecodedMediaDecoders.Open(bytes, "bm_werewolf1.bik", "test", null, token);
        var audio = Assert.Single(decoder.Description.Tracks, track => track.Kind == DecodedMediaKind.Audio);
        Assert.Equal(audio.Id, decoder.Selection.AudioTrackId);
        await CompareAsync(0);
        await decoder.SeekAsync(new DecodedMediaSeekRequest(TimeSpan.FromSeconds(2.5), decoder.Selection), token);
        await CompareAsync(110_250);

        async Task CompareAsync(int frame)
        {
            var buffer = new float[2048];
            for (var compared = 0; compared < 44_100;)
            {
                var read = await decoder.ReadAudioAsync(buffer, token);
                Assert.True(read.FrameCount > 0, "The sound ends early.");
                for (var value = 0; value < read.FrameCount * 2; value++)
                {
                    var expected = BitConverter.ToInt16(pcm, (((frame + compared) * 2) + value) * sizeof(short));
                    Assert.Equal(expected / 32768f, buffer[value]);
                }

                compared += read.FrameCount;
            }
        }
    }
}

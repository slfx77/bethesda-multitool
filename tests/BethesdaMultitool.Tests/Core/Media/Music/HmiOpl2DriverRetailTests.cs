using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Media.Music;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Music;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): the FM driver model on Daggerfall's installed driver, banks and FMOVER_S.HMI.
///     The pins are digests, not game data: the SHA-256 of the driver's raw write list as the VALIDATED Python
///     prototype computes it (TestOutput/music-fm-prototype-20261022/python/hmi_opl2_driver.py, which reproduces
///     capture E's DRO write for write through the capture filter on all of its first 259 s and, with five lost ticks
///     withheld, on all 52,566 writes; its 157,536 raw writes for this stream also equal the verifier's independent
///     reading of the driver, verify/driver_v/out/v_mydriver.txt), recomputed for this package with the prototype and
///     the S1 player mirror (TestOutput/music-s3s4-fm-core-20261022, receipts/scripts/driver_pins.py,
///     receipts/out/driver_pins.txt). The input stream is pinned too, so a failure says whether the player or the
///     driver moved. Hash formats: messages sorted by (tick, phase, order, sub), each as tick int64, phase int32,
///     length u8 and the bytes; writes in order, each as tick int32 (boot -1), index int32, register u8, value u8; all
///     little-endian.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class HmiOpl2DriverRetailTests
{
    private const string ImageSha256 = "c699e92afeec857a5632276fb250452f1551d26b2c73f1036ec014bdf0812f8c";
    private const string FmoverSSha256 = "d1550afc0792d8fe44b9f08bf0e856b508f71b8dc7d801c74d18da34cd8e5d42";

    // FMOVER_S, A002, master 127, passes:5: 11,901 messages, 157,536 writes (master 128, capture E's, gives the same
    // writes: a CC 7 of 128 levels as 127 and FMOVER_S's drums never reach a velocity of 128)
    private const string Passes5Messages127Sha256 = "49253df3c5965f6c8a2b8081fb4b7103bb31a5aa9f477d382d7a0d65bd6a181c";
    private const string Passes5Messages128Sha256 = "b3f33e1d2eb9b120320aed5c624604a24c81ac11956b1e9e5d6217fceea4461a";
    private const string Passes5WritesSha256 = "e18feda3a0a0d8ad803eed6056ebdf68ebcede085d89a763a61e9af41ca4feaf";

    // FMOVER_S, A002, master 127, once (the render default): 2,441 messages, 31,524 writes
    private const string OnceMessagesSha256 = "bb5f3f8babe4c8015ef1ae51a6eb6ff0a031f7ca19679cb05a7b9ecf43316735";
    private const string OnceWritesSha256 = "ac817f28dad0e7958499dcc2931da49ec27843e05dd65803918858881b6b17ee";

    private const string FmoverS = "FMOVER_S.HMI";

    // Measured from the user's banks, not bank bytes (no record's data is embedded): the records whose connection
    // bit (+0x1C bit 0) is 1, 16 melodic and 7 drum (report 1.1)
    private static readonly uint[] MelodicAdditiveRecords =
        [8, 9, 10, 11, 12, 16, 17, 18, 19, 45, 55, 78, 86, 88, 97, 114];

    private static readonly uint[] DrumAdditiveRecords = [34, 41, 43, 45, 47, 48, 50];

    [Fact]
    public void Install_TheThreeFilesPassTheAllowlist_AndTheContainerWalksToFmmidi()
    {
        var dagger = RequireDagger();
        var container = File.ReadAllBytes(Path.Combine(dagger, HmiDriverImage.FileName));
        Assert.Equal(HmiDriverImage.InstallSha256, Convert.ToHexStringLower(SHA256.HashData(container)));
        Assert.Equal(117_852, container.Length);

        // 8 entries tiling the file; fmmidi.com (A002) first, 0x318C bytes at file offset 0x5C
        Assert.Equal(0xA002u, BinaryPrimitives.ReadUInt32LittleEndian(container.AsSpan(0x2C + 0x28)));
        Assert.Equal(0x318Cu, BinaryPrimitives.ReadUInt32LittleEndian(container.AsSpan(0x2C + 0x24)));
        var install = HmiOpl2DriverInstall.Load(dagger);
        Assert.Equal(0x318C, install.Image.Length);
        Assert.Equal(ImageSha256, install.Image.Sha256);
        Assert.Equal(container.AsSpan(0x5C, 0x318C).ToArray(), HmiDriverImage.ExtractImage(container, 0xA002));

        // the tables, pinned by the SHA-256 of their bytes (values not copied; receipts/out/driver_pins.txt)
        Assert.Equal("5f0774dd512cbc13eba4668f6540c33e123074a76ab1d8ee7800ea8add79afbb",
            TableSha256(install.Image, HmiDriverImage.OperatorSlots, 18));
        Assert.Equal("79d992d22144691960637daedea4651e86e0940f5dfaddc5007bc14ce3da3b3f",
            TableSha256(install.Image, HmiDriverImage.VolumeTable, HmiDriverImage.VolumeEntries));
        Assert.Equal("c826459c0d8366d10383b36446153fb8e2bc24c959202fad47570aa092ad0c77",
            TableSha256(install.Image, HmiDriverImage.FrequencyTable, 4 * HmiDriverImage.FrequencyEntries));
        Assert.Equal("75363e02637e5f3f97bbabb4478f22e753044f707e27539ae7ad928244b55b1b",
            TableSha256(install.Image, HmiDriverImage.BendTable, 4 * HmiDriverImage.BendEntries));

        // the initial state as FALL.EXE loads the image (report section 0: post-reset volume 127, bend 64, range 2)
        Assert.Equal(1u, install.Image.ReadUInt32(HmiDriverImage.BendSwitchOffset));
        for (uint channel = 0; channel < 16; channel++)
        {
            Assert.Equal(0u, install.Image.ReadUInt32(HmiDriverImage.ProgramArray + 4 * channel));
            Assert.Equal(64u, install.Image.ReadUInt32(HmiDriverImage.BendArray + 4 * channel));
            Assert.Equal(0u, install.Image.ReadUInt32(HmiDriverImage.BendFlagArray + 4 * channel));
            Assert.Equal(2u, install.Image.ReadUInt32(HmiDriverImage.BendRangeArray + 4 * channel));
            Assert.Equal(127u, install.Image.ReadUInt32(HmiDriverImage.ChannelVolumeArray + 4 * channel));
            Assert.Equal(0u, install.Image.ReadUInt32(HmiDriverImage.SustainArray + 4 * channel));
        }

        // the banks: 127 declared, 128 held; connection 1 on 16 melodic and 7 drum records (report 1.1); drum
        // records 80 and 81 play at pitch 81 (their name entries' byte 2), a measured fact, not bank data
        Assert.Equal(127, install.Melodic.DeclaredRecords);
        Assert.Equal(128, install.Melodic.RecordCount);
        Assert.Equal(MelodicAdditiveRecords, Additive(install.Melodic));
        Assert.Equal(DrumAdditiveRecords, Additive(install.Drum));
        Assert.Equal(81, install.Drum.NameEntryByte(80, 2));
        Assert.Equal(81, install.Drum.NameEntryByte(81, 2));
    }

    [Fact]
    public void FmoverS_Passes5_GivesThePrototypes157536Writes()
    {
        var playback = Play(FmoverS, 127, HmiLoopExport.ForPasses(5));
        Assert.Equal(11_901, playback.Messages.Count);
        Assert.Equal(Passes5Messages127Sha256, MessagesSha256(playback.Messages));

        var driver = RequireInstall().Play(playback.Messages);
        Assert.Equal(157_536, driver.Writes.Count);
        Assert.Equal(21, driver.Writes.Count(static w => w.Tick == HmiOpl2Driver.BootTick));
        Assert.Equal(Passes5WritesSha256, WritesSha256(driver.Writes));

        // Driver.log: no rule capture E did not check fires on FMOVER_S; CC 10 and the drum bends are ignored
        Assert.Equal(1, driver.Log.Count(HmiOpl2DriverLogKey.FirstSong));
        Assert.Equal(5, driver.Log.Count(HmiOpl2DriverLogKey.IgnoredDrumBend));
        Assert.Equal(27, driver.Log.Details(HmiOpl2DriverLogKey.IgnoredController)["CC 10"]);
        foreach (var key in Enum.GetValues<HmiOpl2DriverLogKey>().Where(static k => k is not
                     (HmiOpl2DriverLogKey.FirstSong or HmiOpl2DriverLogKey.IgnoredDrumBend
                     or HmiOpl2DriverLogKey.IgnoredController)))
        {
            Assert.True(driver.Log.Count(key) == 0, $"{key} fired {driver.Log.Count(key)} times");
        }
    }

    [Fact]
    public void FmoverS_Once_TheRenderDefault_GivesThePrototypesWrites()
    {
        var playback = Play(FmoverS, 127, HmiLoopExport.Once);
        Assert.Equal(2_441, playback.Messages.Count);
        Assert.Equal(OnceMessagesSha256, MessagesSha256(playback.Messages));
        var driver = RequireInstall().Play(playback.Messages);
        Assert.Equal(31_524, driver.Writes.Count);
        Assert.Equal(OnceWritesSha256, WritesSha256(driver.Writes));
        Assert.Equal(7, driver.Log.Details(HmiOpl2DriverLogKey.IgnoredController)["CC 10"]);
    }

    [Fact]
    public void FmoverS_Passes5AtMaster128_CaptureEsStream_GivesTheSameWrites()
    {
        // capture E ran at master 128 (a loaded save); HmiPlayer accepts 128 from slice S2b on. Only the player's
        // refusal of the master volume skips: any other exception, or one from reading the song, fails the test.
        var song = ReadSong(FmoverS);
        HmiPlayback playback;
        try
        {
            playback = HmiPlayer.Play(song, song.Select(0xA002), 128, HmiLoopExport.ForPasses(5));
        }
        catch (ArgumentOutOfRangeException e) when (e.ParamName == "masterVolume")
        {
            Assert.Skip("HmiPlayer refuses master volume 128 until slice S2b (music-s2-gm-renderer) lands.");
            return;
        }

        Assert.Equal(Passes5Messages128Sha256, MessagesSha256(playback.Messages));
        var driver = RequireInstall().Play(playback.Messages);
        Assert.Equal(157_536, driver.Writes.Count);
        Assert.Equal(Passes5WritesSha256, WritesSha256(driver.Writes));
        Assert.Equal(33, driver.Log.Details(HmiOpl2DriverLogKey.DataByte128)["CC 7"]);
    }

    /// <summary>
    ///     Every FM-class song of MIDI.BSA (the 59 the driver report's census plays), once through at master 127 on
    ///     A002 (the render default), because FMOVER_S fires none of the rules capture E did not check (review finding
    ///     2). Each row pins the input stream (message count and SHA-256), the driver's raw writes (count and SHA-256,
    ///     hash formats as above) and the timer-lattice overruns (<see cref="OplWriteTiming.MeasureOverruns" /> at
    ///     capture E's timing: overlapping tick pairs and the largest burst), all recomputed with the validated
    ///     prototype (receipts/scripts/fm_song_pins.py, receipts/out/fm_song_pins.txt). The script's control: the
    ///     prototype first reproduces this class's FMOVER_S pins (passes:5 and once). Its oracle: the census's write
    ///     and message counts, made with the EMULATED shipped driver (unicorn,
    ///     TestOutput/re-batch-20261022/fm-driver-rules), equal the prototype's on 59 of 59 songs. The rules the review
    ///     named, and the near miss each rejects (the songs whose write digest the near miss changes, over all 59): the
    ///     steal decided by the bend flags (D6, report 1.5: FM_DNGN3, FM_SUNNY, FM_SWIM2; a steal search without the
    ///     flag filter changes exactly those three); the up-bend's d recomputed after the octave branch (D11, report
    ///     1.6: 05FM, D10FM, D3FM, FDUNGN9; keeping the first d changes exactly those four); PIZZ's C0 = 0x09 (D8,
    ///     report 1.1: 29FM's 177 note-ons; C0 forced to FM changes 20 songs, 29FM among them); a drum's modulator
    ///     levelled by the melodic record's connection (D9, report 1.2: 15FM, the one additive drum note; levelling by
    ///     the drum record's own connection changes exactly 15FM).
    /// </summary>
    [Theory]
    [InlineData("02FM.HMI", 1118, "5e17bd85b76f94b07b791aec458a665cbdfaf445a23d25273536de602a66ebbf", 9346,
        "f424e2a52fba135023eb3188d8cebe9750f850a06b247c5b7574f97395d1d670", 0, 148)]
    [InlineData("03FM.HMI", 4080, "c4462e5d0be80da4d8b30ee5d3b039f834b3316b522f4fa20a8353fc1bf1edad", 49484,
        "bbbc51de2ef8fdf3ab23e380893c4a8e1bf448a6cc7a00f1c5144a5c37fcf22e", 0, 192)]
    [InlineData("04FM.HMI", 2668, "f539e8a52e9610b6005156bae87ec327668150c78523012213f1e21a65b8d55d", 18175,
        "efccd325791856847492d0d2834761a4cb809c18c9f453cca07e2439b54c23d7", 0, 100)]
    [InlineData("05FM.HMI", 3550, "efefaec2e0e24253d8feac4a59574c676b8dafbbeeb82f4da5ece5d12fa17ab7", 12219,
        "9b0de09bd53ef7fc5a90fd83ecc6495e081f818eb729634953ded06d14bb9cb8", 0, 59)]
    [InlineData("06FM.HMI", 2167, "1f54532c19b196acb7420684dc4bc3bd154b206e20b5e9171cdfdb2b4e3d73ac", 25702,
        "34fbab11e40d67962823b408def4e3047de8818a3fa4e071489e87605db158ad", 0, 169)]
    [InlineData("07FM.HMI", 5587, "645f2274d3cc9f27c621c3dd35253e3521ef0d61043ce9e1589a4c06eece670e", 4503,
        "f7a0b07ed6b42271981c5864d496f14b89abd6d38e46b32c9d0a0d007fdbf1cb", 0, 26)]
    [InlineData("08FM.HMI", 2428, "74f1e98f9b8f072eabe0fe05ee74ca61150a03265bcad14e9d4d8dc6a911aa51", 29129,
        "9fb45eac90268668d81bb56d2e81a8d445b91f170b6b9e4324ce5f999cec414e", 0, 194)]
    [InlineData("09FM.HMI", 930, "5282458fb492e1c4fa79a004daad27572531091401ba87228bf52135b8df9d45", 9470,
        "87b1bcb8959e801ca09def728f866f8f7e7e3339f063bb887226d1ef6d57c37a", 0, 145)]
    [InlineData("11FM.HMI", 6118, "913d054df147d8a9df5a994228912b7c62ce9c9f1277d28125f38f3ce18e04db", 12515,
        "54eb0ef9b48060a8b90760cbc59aabf1ae3a835994c1f74aa21bccb5aea30e7b", 0, 74)]
    [InlineData("12FM.HMI", 2156, "799c3ceeee71adf7c40951e096247713b977cb1f2bd188f328fec6fd67b8c523", 22049,
        "f94f0d51e09ef0aa977fc9eb2e7e0fbb8e51de19c63274af9f20c0e86ad61328", 0, 229)]
    [InlineData("13FM.HMI", 4136, "8f7f214af600008e7febfbe55d648af897c8039ea978bb405985756c69f7fc44", 12345,
        "8589bdf6e8c6fa10075186f61041ff10019bfb9ed7e9faddb952a9494958f81b", 0, 144)]
    [InlineData("15FM.HMI", 2162, "7cf5c866293c1ebbb89880f8b4579147f1f38e23081b9b1ff0068f6d6d78a1a1", 25884,
        "4132625a48b40ed0392276251dd3aa52eb97a3d2ffc2c1eabc79a04b34740d9e", 1, 217)]
    [InlineData("16FM.HMI", 1144, "65cfd2df0c77bf37860a658eb5ef4cb3b8fb0b25948fe7de4e2a824a9756a49e", 9734,
        "7e27487e6ecf820c97c83fb664ca8dada4ee00b3f2fcf51bd5f67bc14bd4c17d", 0, 145)]
    [InlineData("17FM.HMI", 2323, "a4d4261e9a0d2060878b8bee0d765a8543c0765a0a822f509e46ab7e8bc5e2c6", 27804,
        "e81a90deb8681f14fc47d51edbf7caec65fd5ac4a02f58fc9c3cdea53881f992", 0, 243)]
    [InlineData("18FM.HMI", 3425, "9319aa081e0e4155b1d28a74aef492edf0468cf451954a28d29d26206151d7b4", 11886,
        "0c72ee64f45f42e4b7457c32eb028e903b0636eac84cd1ffb49d0093c72067a1", 0, 72)]
    [InlineData("20FM.HMI", 2943, "d75ef7cb7f150a5e06facb55e371d30b780b31512eb6de5a3c276b896843a1dc", 36004,
        "9e6bcb886b400b783c88dbdb5004b52f98016659314c560a4cee0d11773b8743", 0, 170)]
    [InlineData("21FM.HMI", 1239, "afd57622da9b1538e6b14ca7b2df0c2e6a7119bd5a07609239c720ed8a11c4fa", 8080,
        "97ab2309b3b385006d3472c135e8e4a218ce96d46fae8e07133737dcab709c14", 0, 130)]
    [InlineData("22FM.HMI", 3624, "91155ebf8b6e53c4ce71d41638d5cf29532daeccafecc87cc40813c1839fd05f", 40636,
        "faea6df73bac0d3d1d348bea0928e8cf758cda8dc3415976c74a95bc7eb29f99", 0, 144)]
    [InlineData("23FM.HMI", 2366, "ccec91c670c9f3c849392bcae3c943372b160c2b437097a1b954860fa48a6ec2", 24497,
        "813fa83be7588ca667561fd2f48b39e5991500244ea9d383229715e900dfe212", 0, 153)]
    [InlineData("25FM.HMI", 873, "64c4afb33d317a553caa539d0af674dc89c58d407d882697672d2e0582e8ca64", 5474,
        "e0e92fd5d1881f23f24116a8649d691846f9527ddd680a32675657ee43dc043d", 0, 122)]
    [InlineData("29FM.HMI", 1984, "d1319dbca6fc5a599a5daeceed5925403f04fc07a8f590f7810fc4d51f9c72f2", 23586,
        "bc430420044c8f8d5052392d38a685c12b776e9de867f32137d5592d465e5c0a", 3, 245)]
    [InlineData("30FM.HMI", 8633, "2abdf97aa7ee42dfc8820d8a8eaebfb8d047d940d18f1a4fedb2b530938e095b", 21480,
        "1e2cfe806f9b7ee2552745e213e98317389dd25b25db69489f1c6f17ff939777", 0, 122)]
    [InlineData("D10FM.HMI", 4515, "d8d8c3a5b803d2ab6c18e9a46131bfc0158cb63c2c144576c648cb7598886dd1", 28211,
        "971f1b89f1928b46b7c9bed3d91df0f81e21cdb6f49eebdf7215a96cbaeaf696", 0, 105)]
    [InlineData("D1FM.HMI", 6090, "ff6a14183769883e95318bbd4d9c250d5592bec6f9cec853f4e7fb7b063cbce6", 13202,
        "72817229b7ea68b788b5a184fabe3413de6793fabad69b54bfbf0373511d0a2d", 0, 72)]
    [InlineData("D2FM.HMI", 1842, "1c648f72058970f4a7383128eeae1f5bd1f79768eff1cdbebc593ecd75aa50d1", 4723,
        "990f3feab33b6e0025e846fd6c208597a5223be0b90a9c13ae2aec89170cd2b2", 0, 48)]
    [InlineData("D3FM.HMI", 1668, "e9a2ce8d12731111bdb4e7f64deb3c40f33fd3767cdd61747b14d4f7813b72ca", 9067,
        "66c785f726198da750f86bc70bb220ba49fe3c8d14710b5ffbee9d5990c48958", 0, 78)]
    [InlineData("D4FM.HMI", 1279, "7d7bb12afe04061fb35ec3e7e7805bccecb32c7f24ad8e362558934f44b410a2", 11388,
        "dcf7c1c1b47a8168e9b7857d27879170d85fc0c509fdb398342c989d5f696a1f", 0, 72)]
    [InlineData("D5FM.HMI", 3163, "2ddec0a9bd55a7e7cd064b40d5cd80ddc92bf240301c90a01dee704c672fde65", 13580,
        "91b4b9113a4ddb7cf1e5b27c6e6f00c6c8308210ba285c6e255c5736a8c264af", 0, 97)]
    [InlineData("D6FM.HMI", 656, "4c408bde8576b528e1401a1851d2a3e98e41a93b4c9b195ee0a35fbdcd709eda", 3376,
        "38fe539289e063110d7dff5bc150325bd89a42abea0d48a10c2265158277582a", 0, 78)]
    [InlineData("D7FM.HMI", 8420, "4bcfb4e224bb837c57f9498b85dcb98af8c9d3d9d5dd448693124d443e8caa26", 91905,
        "4ffbb7ae6eeb42161e2d68d3594ca4e2e1bd0f17fb8097f5148384902f80f5d6", 0, 97)]
    [InlineData("D8FM.HMI", 682, "569ebde0e6af0ecde60c1950cc25b38be972d1f7f88332c8e1a83689ccb96a40", 3233,
        "43e4abd5b68f4c755ba70fde4e705a49f1d2d50026613c0095682e68d961d94a", 0, 72)]
    [InlineData("D9FM.HMI", 6066, "e54fa37bb06f8d5a6ce1ce979c6caee1e36f684abb63c7144cd02a2babfb6c3f", 67209,
        "9759da32e4d0b352360e27135ed2fea0535f804b0a9b281f1737df1473e65a46", 0, 120)]
    [InlineData("FBAD.HMI", 2271, "8401917b11421dee4e5078e85b9b04e21e8ebfc7315456638824f3acc0034e5f", 27321,
        "dba2252664aa1b00cb9d081125d8a2fc54846ebddb77c2870a303a64a37aa3c0", 0, 216)]
    [InlineData("FCURSE.HMI", 1626, "1dded27cc729c5e27f0a260215a559210e4868622d61059a9c84fd11c9fe5b68", 17796,
        "1adb7347f9891de3b9b532adf3d535c7352ef971eb8aa0abacf859521a3caf4e", 0, 74)]
    [InlineData("FDAY___D.HMI", 3773, "bade056a3eec7d58dc4f698345adf5ca4c363df60863bb1f14705e58fdb7a59a", 45831,
        "51667cc740346e3b07f0ffed128b7b6df715af8f6eee0cb53f6a36ac5ffc28cc", 0, 216)]
    [InlineData("FDNGN10.HMI", 2461, "305c421a032e5b30d8cd9ae93314c05cc28ba345bf26e0e1fb7acb208fbf72d9", 22952,
        "fe436d09f3f6d28ba9793a7cf48150798cab81ceb5f7dc59368a05fa91918972", 0, 96)]
    [InlineData("FDNGN11.HMI", 2941, "88591f6220780c7e5bf75869d8ca96609d2b05d0f7ac818a21d5f0f58dddfbae", 24860,
        "6fecf1360a0196b64964140b9c490bdaf786d1452535879800337dbb731675d7", 0, 73)]
    [InlineData("FDUNGN4.HMI", 1002, "024749a63d906a8ffbe53d938e973a34e3a652434b17e3eb20f64ffe28eae347", 8437,
        "66a7a354cb02a207c8a5e35f8cf2518a8fe84ce22c0098f8e37b81d35b124a15", 0, 144)]
    [InlineData("FDUNGN9.HMI", 3569, "a1d7ac262a4cbb60a0327aa78cdcffc1bff0660a3b1c3002124e97df56940656", 17858,
        "b3df8f2af30da3e8928d843deb01c7b6eaf3f0018611a4b2566135da72cc8ba2", 0, 101)]
    [InlineData("FEERIE.HMI", 1960, "be10bfa06d8a0422b3b0201c28a03f7dba732abc2bdad8e60d50989a56993f54", 13029,
        "2e97d6e1d73cc41972d0aa42d7f46fd5a066961c181a006b126552c1a0f2f7e5", 0, 219)]
    [InlineData("FGOOD.HMI", 1729, "4bab8ec9687ef6fa8b87e0d5d5439c3291fd395a2cc0711ee1d27a4f8bae8e4e", 19925,
        "d604150f1dc39874c2bc8e16d3c3d9630f17b0a0aa5c50aa1dfd20783e5b458c", 1, 248)]
    [InlineData("FMOVER_C.HMI", 1968, "e0f11c5258f818f747b30b5ad06540f43f2006bccabd96d01611375d4cf8e3e7", 15614,
        "e7469551abd292e3b9dcdeaaa6311d66c4dd59e40eb2e1de9a70008fc62b78ee", 0, 189)]
    [InlineData("FMOVER_S.HMI", 2441, "bb5f3f8babe4c8015ef1ae51a6eb6ff0a031f7ca19679cb05a7b9ecf43316735", 31524,
        "ac817f28dad0e7958499dcc2931da49ec27843e05dd65803918858881b6b17ee", 0, 183)]
    [InlineData("FMSNEAK2.HMI", 1804, "77f05ce38bab99201871d264e077789844b4c40dd7cd8a5527aed59945a99c44", 13502,
        "0c025c6d3a246d9c71b65a12ae41cbf6050ae1d7227070e659081f5e2c536323", 0, 162)]
    [InlineData("FM_DNGN1.HMI", 617, "dc78b9aa6621c81a70397a4a0399444aa48ac48a337214b1a76617cf6bd458d3", 4026,
        "f160db3b01319d7cf388a77397259e345884080e098057232870903720f87be1", 0, 106)]
    [InlineData("FM_DNGN2.HMI", 784, "71350c935b9add3f4478248b4ca7c13c47694503f8d193dd38ce470eabdd19a8", 7177,
        "1781096edad1bb24dcd93048a75a83a561f2134ba978dbeeb806f671d4faed22", 0, 130)]
    [InlineData("FM_DNGN3.HMI", 683, "7efbdef4c7240eff660f395578b83ce1bb0e28df56f284ff02c265e55f2e9bc9", 7168,
        "457d18a42961b06b4b237c9dac4f4e695d0f16c3911793612a296533b15e4187", 0, 130)]
    [InlineData("FM_DNGN4.HMI", 591, "267c1ef5c518670d24ed1d5889dd661ace923e5918da31adb4e1237cadcebfd1", 5427,
        "99b6cfcbf71cba21e7c79b2a8e11892f16cf9dd7cdd6c2788e199824bf7579a7", 0, 104)]
    [InlineData("FM_DNGN5.HMI", 844, "aed285a26cbdd527025bea907a3737ec1e6b561155589efe2b0ca081c39fda93", 8563,
        "b68c62d11f0965953666ff7f60f05d010c39eb59acbcef61f893bb983eded7ca", 0, 72)]
    [InlineData("FM_NITE3.HMI", 2954, "a6d1b65299ab75e7d72c5ec99710b2b5b1ef0a15893cf8d8c043ddbec4b40d45", 12549,
        "cebb72d33933f9cc8e6f759202f0c6b25bdc704e300e7702dbcb666687e9a8be", 0, 135)]
    [InlineData("FM_RAIN.HMI", 3350, "e57dbd0ae79e529c932c1d72fb70ca2da831453ca4a090828f88bef1d3cf3eae", 31276,
        "40fd488cbf9248f57e80d5fc5aa104e64d86a4b0e078ba9299e2c03c24c243c7", 0, 207)]
    [InlineData("FM_SQR_2.HMI", 1040, "22c5e6a228da11bccea01d5876fa01201bf68f940c8bdcf2c4bbc2520dd24802", 12211,
        "942659c13c835c009abda4ae59551517663b8965b8659b5a0c4506c5aa81e5d3", 0, 182)]
    [InlineData("FM_SUNNY.HMI", 2403, "e9dfeb046486395a72bc0bce5a01e6e4825e80a4ef2729dba372990d6465d14d", 23255,
        "2a8a537dfd5c8961f5661a00255c069d56059b21fd150e25a91ce315b39f3ce5", 2, 268)]
    [InlineData("FM_SWIM2.HMI", 2978, "c2c5afd3e7bf3be43c0c757b287804705c3275c6e245ae73258f0a2c7b651d89", 36212,
        "4386af3219d12d31dd24c53a43bdc039f29573ef6b836ea9df73ee51d1f05b70", 0, 165)]
    [InlineData("FNEUT.HMI", 1780, "adca7549446f5575933ef8a5251dadb481d20d4fda288f0fa0f7a7f1f417c405", 21221,
        "e4b3474721ad85dca2ce4b885e98ff1a5bedc3995fb1fea3816664277e900275", 0, 220)]
    [InlineData("FPALAC.HMI", 1523, "7d4ff2d2bd79a0196c08f40ce74764e06d408151750fc55b1190d02e45e4f96f", 13037,
        "3a8c66d163e6463686aef8f9c1276524617dc837b48b84c5c1b5ccea767a9c70", 0, 175)]
    [InlineData("FRUINS.HMI", 1722, "d959d4eed37a2bbd819bac0ea8fd58d82e63aa242a7013619470b310340541eb", 14110,
        "c9cd278024b5f0f2ea7200edc110bccbacb04254b388599eff1125d42d880e5e", 0, 122)]
    [InlineData("FSNEAK2.HMI", 1521, "5f315436b8d0bf3efabb845b1ca0278da27950c146bbdefed6456b8c4332d458", 16832,
        "5b74f153f6713ee9f8234e179a03360537fe2361736638d2053049f4d87ff96a", 0, 124)]
    [InlineData("FSNOW__B.HMI", 2816, "e1fa0d4ea993345f2d347bc4de7f94b1a62d47b2a829f63a6abbbe346fe50265", 34172,
        "c677e53fc24dbd64b245780cc0ef221461859893ff0f069b91e08c646d05785f", 0, 220)]
    public void FmClassSong_Once_GivesThePrototypesWrites(string name, int messageCount, string messagesSha256,
        int writeCount, string writesSha256, int overlappingTickPairs, int largestBurst)
    {
        var playback = Play(name, 127, HmiLoopExport.Once);
        Assert.Equal(messageCount, playback.Messages.Count);
        Assert.Equal(messagesSha256, MessagesSha256(playback.Messages));

        var driver = RequireInstall().Play(playback.Messages);
        Assert.Equal(writeCount, driver.Writes.Count);
        Assert.Equal(writesSha256, WritesSha256(driver.Writes));
        var overruns = OplWriteTiming.CaptureE.MeasureOverruns(driver.Writes);
        Assert.Equal(overlappingTickPairs, overruns.OverlappingTickPairs);
        Assert.Equal(largestBurst, overruns.LargestBurst);
    }

    private static string RequireArena2()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var arena2 = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(arena2 is null, RealAssetPaths.SkipMessage("Daggerfall (ARENA2)"));
        return arena2;
    }

    private static string RequireDagger()
    {
        var dagger = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(RequireArena2()));
        Assert.SkipWhen(dagger is null || !File.Exists(Path.Combine(dagger, HmiDriverImage.FileName)),
            RealAssetPaths.SkipMessage("Daggerfall (DAGGER\\HMIMDRV.386)"));
        return dagger;
    }

    private static HmiOpl2DriverInstall RequireInstall()
    {
        return HmiOpl2DriverInstall.Load(RequireDagger());
    }

    private static HmiPlayback Play(string name, int masterVolume, HmiLoopExport loop)
    {
        var song = ReadSong(name);
        return HmiPlayer.Play(song, song.Select(0xA002), masterVolume, loop);
    }

    // a MIDI.BSA song by name; FMOVER_S's file is pinned by its SHA-256, every other song by its message stream
    private static HmiFile ReadSong(string name)
    {
        var midiBsa = Path.Combine(RequireArena2(), "MIDI.BSA");
        Assert.SkipWhen(!File.Exists(midiBsa), RealAssetPaths.SkipMessage("MIDI.BSA"));
        using var archive = ArchiveReader.Open(midiBsa);
        var entry = archive.ListFiles().Single(e => e.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        var bytes = archive.ReadFile(entry.FullPath);
        Assert.NotNull(bytes);
        if (name == FmoverS)
        {
            Assert.Equal(FmoverSSha256, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        }

        return HmiFile.Parse(bytes, entry.Name);
    }

    private static string MessagesSha256(IReadOnlyList<HmiPlayedMessage> messages)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> head = stackalloc byte[13];
        foreach (var m in messages.OrderBy(static m => (m.Tick, m.Phase, m.Order, m.Sub)))
        {
            BinaryPrimitives.WriteInt64LittleEndian(head, m.Tick);
            BinaryPrimitives.WriteInt32LittleEndian(head[8..], m.Phase);
            head[12] = (byte)m.Bytes.Length;
            hash.AppendData(head);
            hash.AppendData(m.Bytes);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private static string WritesSha256(IReadOnlyList<OplWrite> writes)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> record = stackalloc byte[10];
        foreach (var w in writes)
        {
            BinaryPrimitives.WriteInt32LittleEndian(record, (int)w.Tick);
            BinaryPrimitives.WriteInt32LittleEndian(record[4..], w.IndexInTick);
            record[8] = w.Register;
            record[9] = w.Value;
            hash.AppendData(record);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private static string TableSha256(HmiDriverImage image, uint offset, int length)
    {
        return Convert.ToHexStringLower(SHA256.HashData(image.Slice((int)offset, length)));
    }

    private static uint[] Additive(AdlibBank bank)
    {
        return Enumerable.Range(0, bank.RecordCount).Select(static i => (uint)i)
            .Where(i => (bank.Record(i)[AdlibBank.FeedbackConnection] & 1) != 0).ToArray();
    }
}

using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Audio.Wwise;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks of every Wwise sound in the installed Starfield's archives, through the
///     session Explore &gt; Assets opens. The expected counts and hashes come from Python and C readers written apart
///     from the app (SF-WWISE-AUDIO oracle/census.py, walk.c and pins.py, December 15, 2026, Starfield.exe
///     1.16.244.0).
/// </summary>
/// <remarks>
///     A pinned Vorbis sound's hash is that of the whole Ogg stream the Python rebuild made, which FFmpeg decoded
///     without a message to exactly the frames given here: two sounds for each of the 18 setup headers the game uses.
///     A pinned PCM sound's is that of its samples. A game update can change these numbers; a failure names the
///     archive.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class StarfieldWwiseAudioRetailTests
{
    private static readonly Pin[] Pins =
    [
        new("SFBGS003 - Main.ba2", "sound/soundbanks",
            "501017836.wem", 0x081E7C2F, 1, 48_000, 480_000,
            "fd528269f020bee2912cd1f054dcaa2e9cffb1e080151b0df7e2cb3cc2c71f9e"),
        new("SFBGS003 - Main.ba2", "sound/soundbanks",
            "730093383.wem", 0x081E7C2F, 1, 48_000, 864_000,
            "c4e93c4dde0b9e360b99003443e443f939a9f322eb451e4e878594d04fd894dd"),
        new("Starfield - WwiseSounds01.ba2", "sound/soundbanks",
            "163388538.wem", 0x2F9CBC1B, 1, 48_000, 87_552,
            "8238fa6f566b00d1be701a550577540eaf4487b938fc5e7c0c904578e48dd2f5"),
        new("Starfield - WwiseSounds02.ba2", "sound/soundbanks",
            "250097998.wem", 0x2F9CBC1B, 1, 48_000, 612_354,
            "cb1b7ff9a08e37c1212f1398ff88abe7c90d47e3b1ac01ec8d25b102578be778"),
        new("SFBGS003 - Voices_de.ba2", "sound/voice/sfbgs003.esm/genericfemale10",
            "0004487f.wem", 0x35A2AA01, 1, 44_100, 393_901,
            "1b7034afe0c54ee139d52eda2af62de3fb50165abc9713e10dae5f7820ddd988"),
        new("SFBGS003 - Voices_de.ba2", "sound/voice/sfbgs003.esm/genericfemale10",
            "0042e792.wem", 0x35A2AA01, 1, 44_100, 319_078,
            "192a60b673ce864dfb6b0375acbdb70c8dc2f2635db48a4dc7c23f86431e5c4a"),
        new("SFBGS00D - Main.ba2", "sound/soundbanks",
            "404325794.wem", 0x4293DC30, 1, 48_000, 10_579,
            "768797746c35d1512ed2eee61c756825e09f96f3d312582a9c18b1cb87e28741"),
        new("SFBGS00D - Main.ba2", "sound/soundbanks",
            "480409909.wem", 0x4293DC30, 1, 48_000, 10_907,
            "629dd1a99edb0f578ec8b22d8e7e95f9bea0c0e018f99fd61e97bb62c7038964"),
        new("SFBGS003 - Main.ba2", "sound/soundbanks",
            "201090473.wem", 0x4B842478, 2, 44_100, 624_801,
            "f3fe655aa4afc85fe22956542d54622dd7ebccfed9f4e9a3840b9aec3091f044"),
        new("SFBGS003 - Main.ba2", "sound/soundbanks",
            "360126744.wem", 0x4B842478, 2, 44_100, 587_064,
            "548b55f5d04c50e1e05326ac061b31aff7ad18bee6bf22371c8331f29c3ea34c"),
        new("Starfield - Voices01.ba2", "sound/voice/starfield.esm/genericfemale01",
            "002264a7.wem", 0x6376B9C0, 2, 48_000, 182_470,
            "4d16146bb1bd51e0eca522b432f6f050b13534a78aabe0f96748ab3510eec342"),
        new("Starfield - Voices01.ba2", "sound/voice/starfield.esm/genericfemale01",
            "003dc0fd.wem", 0x6376B9C0, 2, 48_000, 181_476,
            "a23ffc34f79c139b9b0b2c8881fee8e024c14b6da7d3638304df080ed84760c1"),
        new("SFBGS003 - Main.ba2", "sound/soundbanks",
            "1000628662.wem", 0x7F3FFC2E, 2, 44_100, 164_595,
            "f8af897458335c1b26d8130511fb5351bfccfe7793e494ea0d22e1c704a234d2"),
        new("SFBGS003 - Main.ba2", "sound/soundbanks",
            "1041653070.wem", 0x7F3FFC2E, 2, 44_100, 164_595,
            "5dfc87c5c1bd267bc0812d890f0e40f9451ada8efe268e0e758e3714743d676f"),
        new("SFBGS00D - Main.ba2", "sound/soundbanks",
            "344383880.wem", 0x80AB7560, 2, 48_000, 197_852,
            "3534a589900468db8f9525d291dc2ba44854923bfebb4b1e4f4fe83e58dd5618"),
        new("SFBGS00D - Main.ba2", "sound/soundbanks",
            "764217643.wem", 0x80AB7560, 2, 48_000, 33_067,
            "9f7a1bf4241aca5179b5a73708af05ce6ef30fcad71ab701c66f410c82546bba"),
        new("SFBGS003 - Voices_en.ba2", "sound/voice/sfbgs003.esm/sfbgs003_scannerbountyfemale01",
            "009659ca.wem", 0xA6FF1D80, 1, 32_000, 79_184,
            "3e31702dda9ee61f7c4a3dbf5d8ab7d964ad2083b0c29ce0868ac2664fe92306"),
        new("SFBGS003 - Voices_en.ba2", "sound/voice/sfbgs003.esm/sfbgs003_scannerbountyfemale01",
            "00b21e6c.wem", 0xA6FF1D80, 1, 32_000, 156_784,
            "6686df6d3dd9190bde90569186b2c452df5cb6f14213c33d425f4e22bca3d9f4"),
        new("SFBGS003 - Voices_de.ba2", "sound/voice/sfbgs003.esm/sfbgs003_npcxagentno1",
            "0000cdf6.wem", 0xA950CE6F, 2, 44_100, 210_592,
            "77606a7d9b11c13b34800aac511ddc33f5ec44f3a0cd2e59927af37d712310b4"),
        new("SFBGS003 - Voices_de.ba2", "sound/voice/sfbgs003.esm/sfbgs003_npcxagentno1",
            "00016c9d.wem", 0xA950CE6F, 2, 44_100, 127_218,
            "540fe85701097f44d5dc7be76d6d671d82f51ff0dd040b85474afa07243a9ed1"),
        new("SFBGS00D - Main.ba2", "sound/soundbanks",
            "156459600.wem", 0xA9C4C4FD, 1, 44_100, 124_757,
            "b7c0091e9af3e6d628138f803b215f4674881705721d3336afbe1375d6aaacf0"),
        new("SFBGS00D - Main.ba2", "sound/soundbanks",
            "167837926.wem", 0xA9C4C4FD, 1, 44_100, 86_128,
            "6b4d3b7b2cda666004c3ee025dbde26264ba7d8e856e70a963ea757956ad236a"),
        new("SFBGS00D - Voices_de.ba2", "sound/voice/sfbgs00d.esm/sffl_ms01_npcfsunnikim",
            "0074dfea.wem", 0xACA81E41, 1, 48_000, 62_415,
            "a99e60e742db5609c5cd22a08d8dfb27bacb408a1117d4bd4c23bc2d95bf3450"),
        new("SFBGS00D - Voices_es.ba2", "sound/voice/sfbgs00d.esm/sffl_ms01_npcfsunnikim",
            "0074dfea.wem", 0xACA81E41, 1, 48_000, 62_415,
            "a99e60e742db5609c5cd22a08d8dfb27bacb408a1117d4bd4c23bc2d95bf3450"),
        new("SFBGS00D - Main.ba2", "sound/soundbanks",
            "1005975597.wem", 0xB3DEA448, 1, 44_100, 132_300,
            "694c2af12add6f9c4ec152b06efa3a42ff1e5c1956befe5ff0e7f11e6ecb63e6"),
        new("SFBGS00D - Main.ba2", "sound/soundbanks",
            "1006941954.wem", 0xB3DEA448, 1, 44_100, 96_689,
            "171e0683397bafe540817f29059014a55de416291a127c85a37ad63637bb81e4"),
        new("SFBGS050 - Main.ba2", "sound/soundbanks",
            "1036344767.wem", 0xB6C0A30E, 2, 48_000, 276_998,
            "ba91dec3f627e0f31a9c7a1b413ebcd1a50f68d00655faaf333027baad98f606"),
        new("SFBGS050 - Main.ba2", "sound/soundbanks",
            "367354693.wem", 0xB6C0A30E, 2, 48_000, 285_173,
            "cdb0261ffb5bf733d7691df31b7a82dad21542f4f7b94da44dde41e90a7d9365"),
        new("Starfield - WwiseSoundsPatch.ba2", "sound/soundbanks",
            "285001013.wem", 0xC279396B, 2, 32_000, 235_110,
            "12686222ff455e58d9dbd3e180d93d707a30403e0a6e70f95e5830260ba3f3db"),
        new("Starfield - WwiseSoundsPatch.ba2", "sound/soundbanks",
            "634457936.wem", 0xC279396B, 2, 32_000, 236_335,
            "a0e42ffa4d176df8ee7a343f3e7911419ccd9617f4d3632a992de06ccc277429"),
        new("Starfield - WwiseSounds01.ba2", "sound/soundbanks",
            "186678400.wem", 0xC28E8C38, 1, 32_000, 23_895,
            "7ed6f132ddab1030c9d3d3ea088f9ea06ef6c931f0905f4e7e1c9ef748522eaf"),
        new("Starfield - WwiseSounds02.ba2", "sound/soundbanks",
            "255839180.wem", 0xC28E8C38, 1, 32_000, 12_703,
            "3b0d1361b7efff5afa5f19e152bd489ea64d0b8d4e45efbe0984edfa46a8cad0"),
        new("SFBGS003 - Main.ba2", "sound/soundbanks",
            "1005679773.wem", 0xD54BA8E8, 2, 44_100, 109_133,
            "02075aaf330032efd4aea423f927fb8595a178fbe42b622cc1fe5564440f5781"),
        new("SFBGS003 - Main.ba2", "sound/soundbanks",
            "1021930765.wem", 0xD54BA8E8, 2, 44_100, 1_521_450,
            "16d6049380f1c80e4e640d5f90dc3d87e094e9cf017f7aa63af0d86ae635885a"),
        new("SFBGS003 - Main.ba2", "sound/soundbanks",
            "152893889.wem", 0xEC69CB18, 2, 48_000, 122_366,
            "48046d0fe5a2daef401637b3462a8695fbd0177b575885c3d188fe60374af9dd"),
        new("SFBGS003 - Main.ba2", "sound/soundbanks",
            "188457444.wem", 0xEC69CB18, 2, 48_000, 95_356,
            "85ca51ffa3a2bba8eb950f40b8a46fa5a59726d6d6e7aed055bc7559a63a0280"),
        new("SFBGS050 - Main.ba2", "sound/soundbanks",
            "1007435058.wem", 0, 1, 44_100, 21_689,
            "65718898b53460208495cc69befa2f1721c8860446d2838d3244ca85bd1f2884"),
        new("SFBGS050 - Main.ba2", "sound/soundbanks",
            "1018854762.wem", 0, 2, 44_100, 66_150,
            "8a1f2b6e0f8f61c65c3ca69ae4dc1a1d9a66e34a2482144e1339cd1aed4812b8"),
        new("SFBGS050 - Main.ba2", "sound/soundbanks",
            "1024296607.wem", 0, 2, 44_100, 45_940,
            "af530a46e83a3b0eeb340b08a63ac876b49c28653ff0778dc8ef8df3eab5bb58"),
        new("SFBGS050 - Main.ba2", "sound/soundbanks",
            "1026229749.wem", 0, 2, 44_100, 43_059,
            "8c4afe9e62e18db03c1d632ae1a08ab4c678f3ee281aed12b415a0c81d8aaa4f")
    ];

    /// <summary>
    ///     Every <c>.wem</c> of the game's archives, 382,013 files, is offered to the player, and its head is one of
    ///     the two forms the reader takes: 362,085 Vorbis and 19,928 PCM, by channels. The archives store every one
    ///     uncompressed, so a head is read where the file begins.
    /// </summary>
    [Fact]
    public void EverySoundIsOfferedInAFormTheReaderTakes()
    {
        var data = RequireData();
        var token = TestContext.Current.CancellationToken;
        var forms = new Dictionary<(int Tag, int Channels), int>();
        var problems = new List<string>();
        foreach (var archive in Directory.EnumerateFiles(data, "*.ba2").Order(StringComparer.OrdinalIgnoreCase))
        {
            using var session = AssetBrowseSession.OpenArchive(archive, sniffContent: true, cancellationToken: token);
            using var reader = ArchiveReader.Open(archive);
            using var file = File.OpenHandle(archive);
            var offsets = reader.ListFiles().Where(static entry => !entry.Compressed)
                .ToDictionary(static entry => Normalize(entry.FullPath), static entry => entry.Offset);
            foreach (var node in Sounds(session.Root))
            {
                token.ThrowIfCancellationRequested();
                var head = new byte[64];
                Assert.Equal(head.Length, RandomAccess.Read(file, head, offsets[Normalize(node.VirtualPath)]));
                if (!AssetAudioSource.CanPlay(node) || !WwiseSound.IsWwise(head))
                {
                    problems.Add($"{Path.GetFileName(archive)} {node.VirtualPath}");
                    continue;
                }

                var form = (BinaryPrimitives.ReadUInt16LittleEndian(head.AsSpan(20)),
                    BinaryPrimitives.ReadUInt16LittleEndian(head.AsSpan(22)));
                forms[form] = forms.GetValueOrDefault(form) + 1;
            }
        }

        Assert.Empty(problems);
        Assert.Equal(new Dictionary<(int Tag, int Channels), int>
        {
            [(WwiseSound.VorbisFormatTag, 1)] = 349_118,
            [(WwiseSound.VorbisFormatTag, 2)] = 12_967,
            [(WwiseSound.PcmFormatTag, 1)] = 10_783,
            [(WwiseSound.PcmFormatTag, 2)] = 9_145
        }, forms);
    }

    /// <summary>
    ///     The codebooks are found in the installed game's program from the archive's path alone, and each pinned
    ///     Vorbis sound is rebuilt to the byte as the independent reader rebuilt it.
    /// </summary>
    [Fact]
    public void ThePinnedSoundsAreRebuiltToTheByte()
    {
        var data = RequireData();
        var token = TestContext.Current.CancellationToken;
        var problems = new List<string>();
        foreach (var pins in Pins.GroupBy(static pin => pin.Archive))
        {
            var archive = Path.Combine(data, pins.Key);
            var codebooks = Assert.IsType<WwiseCodebookLibrary>(WwiseCodebookLibrary.FindFor(archive, token));
            using var session = AssetBrowseSession.OpenArchive(archive, sniffContent: true, cancellationToken: token);
            foreach (var pin in pins)
            {
                var sound = WwiseSound.Read(Read(session.FileSystem, pin), pin.Name);
                var bytes = sound.IsVorbis ? WwiseVorbisStream.ToOgg(sound, codebooks, token) : sound.Data.ToArray();
                var read = (sound.IsVorbis ? SetupHash(session.FileSystem, pin) : 0, sound.Channels, sound.SampleRate,
                    sound.FrameCount, Convert.ToHexStringLower(SHA256.HashData(bytes)));
                if (read != (pin.Setup, pin.Channels, pin.SampleRate, pin.Frames, pin.Sha256))
                {
                    problems.Add($"{pin.Archive} {pin.Name}: {read}");
                }
            }
        }

        Assert.Empty(problems);
        Assert.Equal(18, Pins.Where(static pin => pin.Setup != 0).Select(static pin => pin.Setup).Distinct().Count());
    }

    /// <summary>
    ///     Every 50th Vorbis sound of each archive is rebuilt whole: its setup header ends where the audio begins, its
    ///     packets end at the file's last byte, and they hold the frames its header states.
    /// </summary>
    [Fact]
    public void ASampleOfEveryArchiveIsRebuiltWhole()
    {
        var data = RequireData();
        var token = TestContext.Current.CancellationToken;
        var rebuilt = 0;
        var problems = new List<string>();
        foreach (var archive in Directory.EnumerateFiles(data, "*.ba2").Order(StringComparer.OrdinalIgnoreCase))
        {
            using var session = AssetBrowseSession.OpenArchive(archive, sniffContent: true, cancellationToken: token);
            var sounds = Sounds(session.Root).OrderBy(static one => one.VirtualPath, StringComparer.OrdinalIgnoreCase);
            foreach (var node in sounds.Where(static (_, index) => index % 50 == 0))
            {
                token.ThrowIfCancellationRequested();
                var sound = WwiseSound.Read(AssetSelectionExtraction.ReadSelected(session.FileSystem, node), node.Name);
                if (!sound.IsVorbis)
                {
                    continue;
                }

                var codebooks = Assert.IsType<WwiseCodebookLibrary>(WwiseCodebookLibrary.FindFor(archive, token));
                try
                {
                    Assert.NotEmpty(WwiseVorbisStream.ToOgg(sound, codebooks, token));
                    rebuilt++;
                }
                catch (InvalidDataException e)
                {
                    problems.Add($"{Path.GetFileName(archive)} {node.VirtualPath}: {e.Message}");
                }
            }
        }

        Assert.Empty(problems);
        Assert.True(rebuilt > 7_000, $"{rebuilt} sounds were rebuilt");
    }

    /// <summary>Each pinned sound plays in the pane: FFmpeg decodes it to the frames its header states.</summary>
    /// <returns>A task that completes when every pinned sound was decoded.</returns>
    [Fact]
    public async Task ThePinnedSoundsPlay()
    {
        var data = RequireData();
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode Vorbis.");
        var token = TestContext.Current.CancellationToken;
        var problems = new List<string>();
        foreach (var pins in Pins.GroupBy(static pin => pin.Archive))
        {
            using var session = AssetBrowseSession.OpenArchive(Path.Combine(data, pins.Key), sniffContent: true,
                cancellationToken: token);
            var nodes = Sounds(session.Root).ToLookup(static node => Normalize(node.VirtualPath));
            foreach (var pin in pins)
            {
                var node = Assert.Single(nodes[$"{pin.Folder}/{pin.Name}"]);
                var audio = Assert.IsType<PlayableAudio>(await AssetAudioSource.LoadAsync(session, node, token));
                var silent = audio.Riff.AsSpan(PlayableAudio.WavHeaderBytes).IndexOfAnyExcept((byte)0) < 0;
                if (silent || (audio.Channels, audio.SampleRate, audio.BitsPerSample, (long)audio.FrameCount) !=
                    (pin.Channels, pin.SampleRate, 16, pin.Frames))
                {
                    problems.Add($"{pin.Archive} {pin.Name}: {audio.Channels} channels, {audio.SampleRate} Hz, " +
                                 $"{audio.FrameCount} frames, silent: {silent}");
                }
            }
        }

        Assert.Empty(problems);
    }

    private static string RequireData()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.Starfield();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Starfield"));
        return Path.GetDirectoryName(master!)!;
    }

    private static byte[] Read(IGameFileSystem files, Pin pin)
    {
        return Assert.IsType<byte[]>(files.TryReadAllBytes($"{pin.Folder}/{pin.Name}"));
    }

    /// <summary>The number a Vorbis format chunk states for its setup header.</summary>
    private static uint SetupHash(IGameFileSystem files, Pin pin)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(Read(files, pin).AsSpan(20 + 60));
    }

    private static string Normalize(string path)
    {
        return path.Replace('\\', '/').ToLowerInvariant();
    }

    private static IEnumerable<AssetNode> Sounds(AssetNode node)
    {
        return node.Children.Count > 0
            ? node.Children.SelectMany(Sounds)
            : Enumerable.Repeat(node, node.Name.EndsWith(".wem", StringComparison.OrdinalIgnoreCase) ? 1 : 0);
    }

    /// <summary>One sound: where it is, the number of its setup header (0 for PCM), its form, and its hash.</summary>
    private sealed record Pin(string Archive, string Folder, string Name, uint Setup, int Channels, int SampleRate,
        long Frames, string Sha256);
}

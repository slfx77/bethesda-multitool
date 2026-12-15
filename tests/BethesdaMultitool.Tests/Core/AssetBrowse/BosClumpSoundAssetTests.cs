using System.Buffers.Binary;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The sounds with no RIFF header in a Brotherhood of Steel clump, in the Assets pane: each section is told by its
///     first 16,384 bytes whatever it is listed as, and plays as the PCM its blocks decode to. The clump is synthetic
///     (<see cref="BosClumpFixture" />, streamed pages, as SFX.CLP and MOVIES.CLP are).
/// </summary>
public sealed class BosClumpSoundAssetTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("bmt-bos-clump-sound-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    /// <summary>A name's ordinal outlives the extension it stands after; nothing else that follows a tilde does.</summary>
    [Theory]
    [InlineData("amb_bar.va1", "amb_bar")]
    [InlineData("amb_bar.va1~1", "amb_bar~1")]
    [InlineData("#253D538D~1", "#253D538D~1")]
    [InlineData("GLOW4W~1.INT", "GLOW4W~1")]
    [InlineData("note.txt~", "note")]
    [InlineData("note.~bak", "note")]
    [InlineData(".7", ".7")]
    public void OutputStem_KeepsTheOrdinalOfARepeatedName(string name, string stem)
    {
        Assert.Equal(stem, AssetExportService.OutputStem(name));
    }

    /// <summary>
    ///     A stream listed by its tag, one under its <c>.va1</c> name and a <c>VAGp</c> file are audio the pane offers.
    ///     Near misses: a voice bank, which opens as a stream does and is told by its <c>.vat</c> name; a section whose
    ///     first 80 bytes are a stream's and whose rest is not, which a head of that length would offer; and a stream's
    ///     opening over two sounds, offered by its head and declined when it is read.
    /// </summary>
    [Fact]
    public async Task ClumpSounds_AreNamedByTheirHeadAndPlay()
    {
        var token = TestContext.Current.CancellationToken;
        var bank = (byte[])[.. BosPs2SoundFixture.Mono(200, 1), .. BosPs2SoundFixture.Mono(90, 2)];
        var other = BosPs2SoundFixture.Mono(200, 1);
        other.AsSpan(1024).Fill(0xAB);
        var path = Path.Combine(_folder, "SFX.CLP");
        await File.WriteAllBytesAsync(path, BosClumpFixture.Build(BosClumpFile.StreamedPageLength,
        [
            new BosClumpFixture.Entry(0x11111111, BosPs2SoundFixture.Mono(200, 1)),
            new BosClumpFixture.Entry(BosAssetHash.Compute("mx_main_menu.va1"), BosPs2SoundFixture.Stereo(100, 2, 15)),
            new BosClumpFixture.Entry(0x22222222, BosPs2SoundFixture.Vag(18000, 5, 1)),
            new BosClumpFixture.Entry(BosAssetHash.Compute("lab_bossa.vat"), bank),
            new BosClumpFixture.Entry(0x33333333, other),
            new BosClumpFixture.Entry(0x44444444, bank)
        ]), token);

        using var session = AssetBrowseSession.OpenArchive(path, sniffContent: true, cancellationToken: token);
        var leaves = session.Root.Children.ToDictionary(static node => node.Name, StringComparer.Ordinal);

        Assert.Equal(6, leaves.Count);
        Assert.Equal(["#11111111", "#22222222", "#44444444", "mx_main_menu.va1"],
            leaves.Values.Where(static node => node is { Kind: AssetNodeKind.Audio, IsClumpSound: true })
                .Select(static node => node.Name).Order(StringComparer.Ordinal));
        Assert.All(leaves.Values, static node => Assert.Equal(node.IsClumpSound, AssetAudioSource.CanPlay(node)));
        Assert.Equal((AssetNodeKind.Raw, AssetNodeKind.Raw), (leaves["lab_bossa.vat"].Kind, leaves["#33333333"].Kind));
        Assert.Equal(AssetPreviewSurface.Audio, AssetPreviewRouting.Select(null, leaves["#11111111"], false));

        var mono = Assert.NotNull(await AssetAudioSource.LoadAsync(session, leaves["#11111111"], token));
        var stereo = Assert.NotNull(AssetAudioSource.TryLoad(session, leaves["mx_main_menu.va1"], token));
        var vag = Assert.NotNull(AssetAudioSource.TryLoad(session, leaves["#22222222"], token));

        Assert.Equal((23977, 16, 1, 201 * 28), (mono.SampleRate, mono.BitsPerSample, mono.Channels, mono.FrameCount));
        Assert.Equal((48000, 16, 2, 101 * 28),
            (stereo.SampleRate, stereo.BitsPerSample, stereo.Channels, stereo.FrameCount));
        Assert.Equal((18000, 16, 1, 6 * 28), (vag.SampleRate, vag.BitsPerSample, vag.Channels, vag.FrameCount));
        Assert.Equal("RIFF"u8.ToArray(), stereo.Riff[..4]);
        Assert.Equal((48000, 2), (BinaryPrimitives.ReadInt32LittleEndian(stereo.Riff.AsSpan(24)),
            BinaryPrimitives.ReadInt16LittleEndian(stereo.Riff.AsSpan(22))));
        Assert.Equal((8192, -4096), (BinaryPrimitives.ReadInt16LittleEndian(stereo.Riff.AsSpan(stereo.Riff.Length - 4)),
            BinaryPrimitives.ReadInt16LittleEndian(stereo.Riff.AsSpan(stereo.Riff.Length - 2))));
        Assert.Null(AssetAudioSource.TryLoad(session, leaves["#44444444"], token));
    }

    /// <summary>
    ///     The Xbox disc's streams play the same way, at their slots' rates. Near misses: zeros, which a mono and a
    ///     stereo stream both could be, and a voice bank.
    /// </summary>
    [Fact]
    public async Task XboxStreams_AreNamedByTheirHeadAndPlay()
    {
        var token = TestContext.Current.CancellationToken;
        var path = Path.Combine(_folder, "sfx.clp");
        await File.WriteAllBytesAsync(path, BosClumpFixture.Build(BosClumpFile.StreamedPageLength,
        [
            new BosClumpFixture.Entry(0x11111111, BosXboxStreamFixture.Stream(512, 1000)),
            new BosClumpFixture.Entry(BosAssetHash.Compute("mx_main_menu.va1"),
                BosXboxStreamFixture.Stream(256, 1000, -2000)),
            new BosClumpFixture.Entry(BosAssetHash.Compute("lab_bossa.vat"), BosXboxStreamFixture.Stream(512, 1000)),
            new BosClumpFixture.Entry(0x22222222, new byte[20480])
        ]), token);

        using var session = AssetBrowseSession.OpenArchive(path, sniffContent: true, cancellationToken: token);
        var leaves = session.Root.Children.ToDictionary(static node => node.Name, StringComparer.Ordinal);

        Assert.Equal(["#11111111", "mx_main_menu.va1"],
            leaves.Values.Where(static node => node is { Kind: AssetNodeKind.Audio, IsClumpSound: true })
                .Select(static node => node.Name).Order(StringComparer.Ordinal));
        Assert.All(leaves.Values, static node => Assert.Equal(node.IsClumpSound, AssetAudioSource.CanPlay(node)));
        var mono = Assert.NotNull(AssetAudioSource.TryLoad(session, leaves["#11111111"], token));
        var stereo = Assert.NotNull(AssetAudioSource.TryLoad(session, leaves["mx_main_menu.va1"], token));
        Assert.Equal((24000, 16, 1, 568 * 64), (mono.SampleRate, mono.BitsPerSample, mono.Channels, mono.FrameCount));
        Assert.Equal((48000, 16, 2, 284 * 64),
            (stereo.SampleRate, stereo.BitsPerSample, stereo.Channels, stereo.FrameCount));
    }
}

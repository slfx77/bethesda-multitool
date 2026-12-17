using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Formats.VanBuren;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Sounds no name announces play in the Assets pane (CLASSIC-AUDIO-PLAY): a Van Buren <c>.grp</c> member listed
///     <c>NNNNN.RIFF</c> and a Brotherhood of Steel clump section are named by their first bytes
///     (<see cref="AssetTreeBuilder.IsContentNamedRiff" />), read through the backend's prefix read, and a PCM RIFF WAVE
///     plays as the canonical WAV of its data chunk. Archives are synthetic: the <c>.grp</c> is written here, the clump by
///     <see cref="BosClumpFixture" />; every expected WAV is spelled out byte by byte, not by <c>WavWriter</c>. Near
///     misses: the extension table, which lists both as Raw (no tile plays them), and the pass-through route, which would
///     hand the player the stored file with its 18-byte fmt and trailing LIST chunk.
/// </summary>
public sealed class ContentNamedRiffAudioTests : IDisposable
{
    /// <summary>Three frames of 16-bit mono samples.</summary>
    private static readonly byte[] Samples = [0x10, 0x00, 0xF0, 0xFF, 0x00, 0x40];

    private readonly string _folder = Directory.CreateTempSubdirectory("bmt-content-riff-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    /// <summary>
    ///     A Van Buren <c>.grp</c> opened in Explore: the PCM RIFF WAVE member (an 18-byte fmt chunk, as 59 of Sounds.grp's
    ///     113 sounds have, and a LIST chunk after the data, as 9 have) is audio the pane offers and plays as a canonical
    ///     WAV of its three frames at 22,050 Hz. A RIFF that is not WAVE stays Raw; a RIFF WAVE in IMA ADPCM (format 0x11) is
    ///     audio the pane does not offer; a member named by another tag is not read as a sound.
    /// </summary>
    [Fact]
    public async Task GrpMembers_ArePlayedOnlyWhenTheyArePcmRiffWaves()
    {
        var token = TestContext.Current.CancellationToken;
        var wave = Riff(("fmt ", Fmt(1, 1, 22050, 16, 2, extended: true)), ("data", Samples),
            ("LIST", "INFOISFT"u8.ToArray()));
        var avi = Encoding.ASCII.GetBytes("RIFF\u0008\0\0\0AVI LIST");
        var adpcm = Riff(("fmt ", Fmt(0x11, 1, 22050, 4, 256)), ("data", new byte[256]));
        var path = WriteGrp("Sounds.grp", wave, avi, adpcm, "//  a comment, not a sound"u8.ToArray());
        var authored = GrpSoundUnderItsName(wave);

        using var session = AssetBrowseSession.OpenArchive(path, sniffContent: true, cancellationToken: token);
        var sound = Leaf(session.Root, "00000.RIFF");
        var notWave = Leaf(session.Root, "00001.RIFF");
        var compressed = Leaf(session.Root, "00002.RIFF");
        var text = Leaf(session.Root, "00003.BIN");

        Assert.Equal((AssetNodeKind.Audio, true, true), (sound.Kind, sound.IsPlayableRiffWave, AssetAudioSource.CanPlay(sound)));
        Assert.Equal(AssetPreviewSurface.Audio, AssetPreviewRouting.Select(null, sound, false));
        Assert.Equal((AssetNodeKind.Raw, false), (notWave.Kind, AssetAudioSource.CanPlay(notWave)));
        Assert.Equal((AssetNodeKind.Audio, false, false),
            (compressed.Kind, compressed.IsPlayableRiffWave, AssetAudioSource.CanPlay(compressed)));
        Assert.Null(AssetAudioSource.TryLoad(session, compressed, token));
        Assert.Equal((AssetNodeKind.Raw, false), (text.Kind, text.IsPlayableRiffWave));

        var playable = Assert.NotNull(await AssetAudioSource.LoadAsync(session, sound, token));

        Assert.Equal((22050, 16, 1, 3), (playable.SampleRate, playable.BitsPerSample, playable.Channels,
            playable.FrameCount));
        Assert.Equal(CanonicalWave(22050, 16, 1, Samples), playable.Riff);
        Assert.NotEqual(wave.Length, playable.Riff.Length);

        // Under its authored name the sound is audio by its extension, and is still played from its data chunk.
        using var build = AssetBrowseSession.OpenArchive(authored, sniffContent: true, cancellationToken: token);
        var click = Leaf(build.Root, "btnclick01.wav");
        Assert.Equal((AssetNodeKind.Audio, true), (click.Kind, click.IsPlayableRiffWave));
        Assert.Equal(playable.Riff, Assert.NotNull(await AssetAudioSource.LoadAsync(build, click, token)).Riff);
    }

    /// <summary>
    ///     The backend's prefix read serves the sniff: the head of a member larger than the 4 MiB the sniff reads whole
    ///     (four of Sounds.grp's sounds are, the largest 60,977,708 bytes) is read through
    ///     <see cref="IGameFileSystem.TryReadPrefix" />, so the member is named audio. A short read asks for no more than
    ///     the member holds. Near miss: a file system without a prefix read (the memory layer here), where the same
    ///     member over the ceiling stays Raw, unread.
    /// </summary>
    [Fact]
    public void AMemberOverTheSniffCeiling_IsNamedThroughThePrefixRead()
    {
        var token = TestContext.Current.CancellationToken;
        var large = Riff(("fmt ", Fmt(1, 1, 22050, 16, 2)),
            ("data", new byte[AssetTreeBuilder.MaximumSniffEntryBytes + 2]));
        var path = WriteGrp("Large.grp", large, "//  a comment, not a sound"u8.ToArray());

        using var session = AssetBrowseSession.OpenArchive(path, sniffContent: true, cancellationToken: token);
        var sound = Leaf(session.Root, "00000.RIFF");
        var head = Assert.IsType<GameFileReadResult>(session.FileSystem.TryReadPrefix(sound.VirtualPath, 80));
        var whole = Assert.IsType<GameFileReadResult>(session.FileSystem.TryReadPrefix("00001.BIN", 1000));

        Assert.True(sound.Size > AssetTreeBuilder.MaximumSniffEntryBytes);
        Assert.Equal((AssetNodeKind.Audio, true), (sound.Kind, sound.IsPlayableRiffWave));
        Assert.Equal(large.AsSpan(0, 80).ToArray(), head.Data);
        Assert.Equal((sound.Source, large.Length), (head.Entry.Source, (int)head.Entry.Size));
        Assert.Equal("//  a comment, not a sound"u8.ToArray(), whole.Data);

        using var memory = new MemoryGameFileSystem(@"C:\fixture\data", ("00000.RIFF", large));
        var unread = Assert.Single(AssetTreeBuilder.Build(memory, "fixture", AssetTreeBuilder.HeadReader(memory), token)
            .Children);
        Assert.Equal((AssetNodeKind.Raw, false, 0), (unread.Kind, unread.IsPlayableRiffWave, memory.Reads));
    }

    /// <summary>
    ///     A Brotherhood of Steel clump: every section is asked, whatever its name. A section with the canonical header the
    ///     Xbox loader reads at fixed offsets plays, and its canonical WAV is the section itself; so does one listed under
    ///     a PS2 <c>.vag</c> name. A section with a <c>bext</c> chunk first (the shape of the three Pro Tools leftovers the
    ///     game plays as silence) is audio the pane does not offer, though its fmt chunk, in reach of the head, is PCM:
    ///     the generic PCM rule would offer it. Any other section stays Raw.
    /// </summary>
    [Fact]
    public async Task ClumpSections_PlayOnlyWithTheLoadersCanonicalHeader()
    {
        var token = TestContext.Current.CancellationToken;
        var canonical = Riff(("fmt ", Fmt(1, 1, 24000, 16, 2)), ("data", Samples));
        var named = Riff(("fmt ", Fmt(1, 1, 18000, 16, 2)), ("data", Samples[..4]));
        var proTools = Riff(("bext", new byte[8]), ("fmt ", Fmt(1, 1, 24000, 16, 2)), ("data", Samples));
        var path = Path.Combine(_folder, "SFX_S.clp");
        await File.WriteAllBytesAsync(path, BosClumpFixture.Build(BosClumpFile.ResidentPageLength,
        [
            new BosClumpFixture.Entry(0x11111111, canonical),
            new BosClumpFixture.Entry(BosAssetHash.Compute("/final_assets/sound/fs_jump.vag"), named),
            new BosClumpFixture.Entry(0x22222222, proTools),
            new BosClumpFixture.Entry(0x33333333, "v2.7 not a sound at all"u8.ToArray())
        ]), token);

        using var session = AssetBrowseSession.OpenArchive(path, sniffContent: true, cancellationToken: token);
        var sound = Leaf(session.Root, "#11111111");
        var vag = Leaf(session.Root, "fs_jump.vag");
        var silent = Leaf(session.Root, "#22222222");
        var other = Leaf(session.Root, "#33333333");

        Assert.Equal((AssetNodeKind.Audio, true, true), (sound.Kind, sound.IsPlayableRiffWave, AssetAudioSource.CanPlay(sound)));
        Assert.Equal((AssetNodeKind.Audio, true), (vag.Kind, AssetAudioSource.CanPlay(vag)));
        Assert.Equal((AssetNodeKind.Audio, false, false),
            (silent.Kind, silent.IsPlayableRiffWave, AssetAudioSource.CanPlay(silent)));
        Assert.True(RiffWaveFile.IsPcm(proTools));
        Assert.Null(AssetAudioSource.TryLoad(session, silent, token));
        Assert.Equal((AssetNodeKind.Raw, false), (other.Kind, AssetAudioSource.CanPlay(other)));

        var played = Assert.NotNull(await AssetAudioSource.LoadAsync(session, sound, token));
        var playedVag = Assert.NotNull(AssetAudioSource.TryLoad(session, vag, token));

        Assert.Equal((24000, 16, 1), (played.SampleRate, played.BitsPerSample, played.Channels));
        Assert.Equal(CanonicalWave(24000, 16, 1, Samples), played.Riff);
        Assert.Equal(canonical, played.Riff);
        Assert.Equal(CanonicalWave(18000, 16, 1, Samples[..4]), playedVag.Riff);
    }

    /// <summary>
    ///     Daggerfall's DAGGER.SND is samples by its name: its entry stays unread and plays as 8-bit samples at
    ///     11,025 Hz, whatever its bytes say (a PCM RIFF WAVE here); its empty record is not offered. A nameless
    ///     entry of Battlespire's SPIRE.SND is asked: a PCM RIFF WAVE plays as the canonical WAV of its data, a
    ///     compressed one stays audio without a player. A loose <c>.riff</c> is asked as a <c>.grp</c> member is,
    ///     read whole where the file system has no prefix read; a loose nameless file is not read at all.
    /// </summary>
    [Fact]
    public void OtherSources_KeepTheirRules()
    {
        var token = TestContext.Current.CancellationToken;
        var pcm = Riff(("fmt ", Fmt(1, 1, 11025, 8, 1)), ("data", [0x80, 0x81]));
        using var bank = new MemoryGameFileSystem(@"C:\fixture\ARENA2\DAGGER.SND", ("220", pcm), ("8", []));
        using var spire = new MemoryGameFileSystem(@"C:\fixture\GAMEDATA\SPIRE.SND", ("2", pcm),
            ("505", Riff(("fmt ", Fmt(0x11, 1, 11025, 4, 256)), ("data", new byte[256]))));
        using var loose = new MemoryGameFileSystem(@"C:\fixture\data", ("voice.riff", pcm), ("nameless", pcm),
            ("movie.riff", Encoding.ASCII.GetBytes("RIFF\u0004\0\0\0AVI ")));

        var bankRoot = AssetTreeBuilder.Build(bank, "bank", AssetTreeBuilder.HeadReader(bank), token);
        var bankEntry = Leaf(bankRoot, "220");
        var spireRoot = AssetTreeBuilder.Build(spire, "bank", AssetTreeBuilder.HeadReader(spire), token);
        var looseRoot = AssetTreeBuilder.Build(loose, "loose", AssetTreeBuilder.HeadReader(loose), token);

        Assert.Equal((AssetNodeKind.Audio, false, true, 0),
            (bankEntry.Kind, bankEntry.IsPlayableRiffWave, AssetAudioSource.CanPlay(bankEntry), bank.Reads));
        Assert.Equal((AssetNodeKind.Audio, false), (Leaf(bankRoot, "8").Kind,
            AssetAudioSource.CanPlay(Leaf(bankRoot, "8"))));
        Assert.Equal((AssetNodeKind.Audio, true, false, true), (Leaf(spireRoot, "2").Kind,
            Leaf(spireRoot, "2").IsPlayableRiffWave, Leaf(spireRoot, "2").IsDaggerfallSound,
            AssetAudioSource.CanPlay(Leaf(spireRoot, "2"))));
        Assert.Equal((AssetNodeKind.Audio, false), (Leaf(spireRoot, "505").Kind,
            AssetAudioSource.CanPlay(Leaf(spireRoot, "505"))));
        Assert.Equal((AssetNodeKind.Audio, true), (Leaf(looseRoot, "voice.riff").Kind,
            AssetAudioSource.CanPlay(Leaf(looseRoot, "voice.riff"))));
        Assert.Equal(AssetNodeKind.Raw, Leaf(looseRoot, "movie.riff").Kind);
        Assert.Equal((AssetNodeKind.Raw, false), (Leaf(looseRoot, "nameless").Kind,
            Leaf(looseRoot, "nameless").IsPlayableRiffWave));
        Assert.Equal(2, loose.Reads);
    }

    /// <summary>
    ///     The clump rule judged from heads alone: the canonical 44-byte header at 16 bits is the loader's, and a head
    ///     cut short, an 8-bit format, an 18-byte fmt chunk and a fmt chunk behind another chunk are not.
    /// </summary>
    [Fact]
    public void CanonicalHead_IsTheLoadersFixedOffsets()
    {
        var canonical = Riff(("fmt ", Fmt(1, 1, 24000, 16, 2)), ("data", Samples));

        Assert.True(BosXboxSound.IsCanonicalHead(canonical.AsSpan(0, BosXboxSound.CanonicalHeaderLength)));
        Assert.False(BosXboxSound.IsCanonicalHead(canonical.AsSpan(0, BosXboxSound.CanonicalHeaderLength - 1)));
        Assert.False(BosXboxSound.IsCanonicalHead(Riff(("fmt ", Fmt(1, 1, 24000, 8, 1)), ("data", Samples))));
        Assert.False(BosXboxSound.IsCanonicalHead(
            Riff(("fmt ", Fmt(1, 1, 24000, 16, 2, extended: true)), ("data", Samples))));
        Assert.False(BosXboxSound.IsCanonicalHead(
            Riff(("LIST", new byte[4]), ("fmt ", Fmt(1, 1, 24000, 16, 2)), ("data", Samples))));
    }

    /// <summary>The leaf named <paramref name="name" /> anywhere under <paramref name="root" />.</summary>
    private static AssetNode Leaf(AssetNode root, string name)
    {
        var pending = new Stack<AssetNode>([root]);
        var found = new List<AssetNode>();
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            if (node.Kind != AssetNodeKind.Folder && node.Name == name)
            {
                found.Add(node);
            }

            foreach (var child in node.Children)
            {
                pending.Push(child);
            }
        }

        return Assert.Single(found);
    }

    /// <summary>Writes a build whose <c>resource.rht</c> names its one sound; returns the archive's path.</summary>
    private string GrpSoundUnderItsName(byte[] wave)
    {
        Directory.CreateDirectory(Path.Combine(_folder, "build", "data"));
        File.WriteAllBytes(Path.Combine(_folder, "build", VanBurenResourceIndex.FileName),
            VanBurenSyntheticInstall.ResourceIndex([("Sounds", 0, 1100, "btnclick01")]));
        return WriteGrp(Path.Combine("build", "data", "Sounds.grp"), wave);
    }

    /// <summary>Writes a Van Buren <c>.grp</c>: the 2 and 1 header dwords, the count, then offsets and sizes that tile.</summary>
    private string WriteGrp(string name, params byte[][] members)
    {
        var directory = VanBurenGrpArchive.HeaderLength + members.Length * VanBurenGrpArchive.EntryLength;
        var bytes = new byte[directory + members.Sum(static member => member.Length)];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, 2);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), (uint)members.Length);
        var cursor = directory;
        for (var i = 0; i < members.Length; i++)
        {
            var at = VanBurenGrpArchive.HeaderLength + i * VanBurenGrpArchive.EntryLength;
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(at), (uint)cursor);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(at + 4), (uint)members[i].Length);
            members[i].CopyTo(bytes, cursor);
            cursor += members[i].Length;
        }

        var path = Path.Combine(_folder, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    /// <summary>A RIFF WAVE of the given chunks in order, each padded to an even length.</summary>
    private static byte[] Riff(params (string Tag, byte[] Body)[] chunks)
    {
        var bytes = new List<byte>();
        bytes.AddRange("RIFF"u8.ToArray());
        bytes.AddRange(new byte[4]);
        bytes.AddRange("WAVE"u8.ToArray());
        foreach (var (tag, body) in chunks)
        {
            bytes.AddRange(Encoding.ASCII.GetBytes(tag));
            bytes.AddRange(BitConverter.GetBytes(body.Length));
            bytes.AddRange(body);
            if (body.Length % 2 == 1)
            {
                bytes.Add(0);
            }
        }

        var riff = bytes.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(riff.AsSpan(4), (uint)(riff.Length - 8));
        return riff;
    }

    /// <summary>A fmt chunk body: 16 bytes, or 18 with a zero cbSize.</summary>
    private static byte[] Fmt(ushort format, ushort channels, uint rate, ushort bits, ushort block, bool extended = false)
    {
        var body = new byte[extended ? 18 : 16];
        BinaryPrimitives.WriteUInt16LittleEndian(body, format);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(2), channels);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(4), rate);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(8), rate * block);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(12), block);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(14), bits);
        return body;
    }

    /// <summary>The canonical 44-byte-header PCM WAV of <paramref name="samples" />, spelled out field by field.</summary>
    private static byte[] CanonicalWave(int rate, int bits, int channels, byte[] samples)
    {
        var block = channels * bits / 8;
        var wave = new byte[44 + samples.Length];
        "RIFF"u8.CopyTo(wave);
        BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(4), 36 + samples.Length);
        "WAVEfmt "u8.CopyTo(wave.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(16), 16);
        BinaryPrimitives.WriteInt16LittleEndian(wave.AsSpan(20), 1);
        BinaryPrimitives.WriteInt16LittleEndian(wave.AsSpan(22), (short)channels);
        BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(24), rate);
        BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(28), rate * block);
        BinaryPrimitives.WriteInt16LittleEndian(wave.AsSpan(32), (short)block);
        BinaryPrimitives.WriteInt16LittleEndian(wave.AsSpan(34), (short)bits);
        "data"u8.CopyTo(wave.AsSpan(36));
        BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(40), samples.Length);
        samples.CopyTo(wave, 44);
        return wave;
    }
}

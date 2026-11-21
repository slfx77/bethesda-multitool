using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Formats.Audio;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Morrowind's voice lines play from the Dialogue tab (MW-XBOX-VOICE). The tab's Play button asks
///     <see cref="MorrowindVoiceLine.OffersPlay" /> and its click hands the INFO's stored path
///     (<see cref="MorrowindVoiceLine.StoredPath" />, SNAM as Tes3InfoDetailReader reads it) to the speech panel, which
///     finds the file in Explore's source (<see cref="MorrowindVoiceLine.Locate" /> over the session's file system and
///     the folder it mounted) and reads it (<see cref="MorrowindVoiceLine.Read" />): an Xbox IMA ADPCM .wav decoded by
///     Shared, a PC MP3 as it is. The near miss is HEAD: no speech panel for Morrowind
///     (DialoguePaneLayoutTests), and the PC rule, the only one a reader of SNAM had, finds nothing on an Xbox disc,
///     whose voices lie above Data Files without their <c>Vo\</c> folder, as .wav. Every tree is synthetic, laid out as
///     the 2002 disc and the Steam build are (measured November 20, 2026); every RIFF field is pinned by its value.
/// </summary>
public sealed class MorrowindVoiceLineTests : IDisposable
{
    /// <summary>
    ///     The stored path of the measured INFO 646015902180220935 ("Get out of here!", Argonian, Intruder).
    /// </summary>
    private const string Stored = @"Vo\a\f\Hlo_AF000e.mp3";

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-mw-voice-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>
    ///     An Xbox disc: Data Files mounted as Explore mounts it (a Data Files folder plan), the voice at
    ///     <c>a\f\Hlo_AF000e.wav</c> above it. The line is found there and plays as 16-bit PCM at the file's rate,
    ///     holding the hand-computed samples. Near misses, each finding nothing on this tree: the PC rule
    ///     (<c>Sound\Vo\...</c> in the mount), the <c>Vo\</c> kept, the .mp3 kept.
    /// </summary>
    [Fact]
    public async Task AnXboxVoicedInfo_PlaysTheWaveAboveDataFiles_ThroughExploresMount()
    {
        var dataFiles = XboxDisc();
        Write(@"a\f\Hlo_AF000e.wav", ConsoleAudioFixtures.XboxWave(1, ConsoleAudioFixtures.MonoBlock()));
        var info = VoicedInfo(Stored);
        await using var source = OpenDataFiles(dataFiles);
        var session = source.Session;
        var stored = MorrowindVoiceLine.StoredPath(info);

        Assert.NotNull(stored);
        Assert.Equal(Stored, stored);
        Assert.True(MorrowindVoiceLine.OffersPlay(info));
        Assert.Null(session.FileSystem.TryReadAllBytes(MorrowindVoiceLine.DataFilesPath(stored)));
        using (var discRoot = new LooseFileSystem(_root))
        {
            Assert.False(discRoot.Exists(@"Vo\a\f\Hlo_AF000e.wav"));
            Assert.False(discRoot.Exists(@"a\f\Hlo_AF000e.mp3"));
        }

        var location = MorrowindVoiceLine.Locate(session.FileSystem, session.SourcePath, stored);

        Assert.NotNull(location);
        Assert.Equal(@"a\f\Hlo_AF000e.wav", location.Path);
        Assert.Equal(MorrowindVoiceLayout.XboxDiscRoot, location.Layout);
        var audio = MorrowindVoiceLine.Read(session.FileSystem, session.SourcePath, location,
            TestContext.Current.CancellationToken);
        Assert.NotNull(audio);
        Assert.True(audio.ConvertedPcm);
        Assert.Equal((ConsoleAudioFixtures.Rate, 1), (audio.SampleRate, audio.Channels));
        Assert.Equal(64.0 / ConsoleAudioFixtures.Rate, audio.DurationSeconds, 9);
        AssertPcmHeader(audio.Audio, ConsoleAudioFixtures.Rate, 1, 128);
        Assert.Equal(ConsoleAudioFixtures.MonoSamples(), ConsoleAudioFixtures.PcmSamples(audio.Audio));
    }

    /// <summary>
    ///     The Game of the Year disc holds an MP3 beside some waves of the same stem (a\m\bIdl_AM001.mp3 and .wav,
    ///     whose stem two INFOs store): the .wav is taken, decoded, and the MP3's bytes are not played. A stereo
    ///     wave keeps its two channels.
    /// </summary>
    [Fact]
    public async Task AnMp3BesideTheWave_TheWaveIsTaken()
    {
        var dataFiles = XboxDisc();
        byte[] mp3 = [0x49, 0x44, 0x33, 0x03, 0, 0, 0, 0, 0, 0];
        Write(@"a\m\bIdl_AM001.mp3", mp3);
        Write(@"a\m\bIdl_AM001.wav", ConsoleAudioFixtures.XboxWave(2, ConsoleAudioFixtures.StereoBlock()));
        await using var source = OpenDataFiles(dataFiles);
        var session = source.Session;

        var location = MorrowindVoiceLine.Locate(session.FileSystem, session.SourcePath, @"Vo\a\m\bIdl_AM001.mp3");
        Assert.NotNull(location);
        var audio = MorrowindVoiceLine.Read(session.FileSystem, session.SourcePath, location,
            TestContext.Current.CancellationToken);

        Assert.Equal(@"a\m\bIdl_AM001.wav", location.Path);
        Assert.NotNull(audio);
        Assert.Equal(2, audio.Channels);
        AssertPcmHeader(audio.Audio, ConsoleAudioFixtures.Rate, 2, 256);
        Assert.Equal(ConsoleAudioFixtures.StereoSamples(), ConsoleAudioFixtures.PcmSamples(audio.Audio));
    }

    /// <summary>
    ///     The PC: <c>Data Files\Sound\Vo\a\f\Hlo_AF000e.mp3</c> in the mount is found first and passes through as it
    ///     is (the platform player opens MP3), even with an Xbox-shaped wave above Data Files.
    /// </summary>
    [Fact]
    public async Task APcVoicedInfo_PlaysItsSoundMp3AsItIs()
    {
        var dataFiles = XboxDisc();
        byte[] mp3 = [0xFF, 0xFB, 0x52, 0xC4, 0, 0, 0x0A, 0xAC];
        Write(@"Data Files\Sound\Vo\a\f\Hlo_AF000e.mp3", mp3);
        Write(@"a\f\Hlo_AF000e.wav", ConsoleAudioFixtures.XboxWave(1, ConsoleAudioFixtures.MonoBlock()));
        await using var source = OpenDataFiles(dataFiles);
        var session = source.Session;

        var location = MorrowindVoiceLine.Locate(session.FileSystem, session.SourcePath, Stored);
        Assert.NotNull(location);
        var audio = MorrowindVoiceLine.Read(session.FileSystem, session.SourcePath, location,
            TestContext.Current.CancellationToken);

        Assert.Equal(@"Sound\Vo\a\f\Hlo_AF000e.mp3", location.Path);
        Assert.Equal(MorrowindVoiceLayout.DataFilesSound, location.Layout);
        Assert.NotNull(audio);
        Assert.False(audio.ConvertedPcm);
        Assert.Equal(mp3, audio.Audio);
        Assert.Equal((0, 0), (audio.SampleRate, audio.Channels));
    }

    /// <summary>
    ///     Nothing is found where neither layout holds the file, and the Xbox layout is asked only above a folder named
    ///     Data Files: a wave above a mounted folder named Data is not taken.
    /// </summary>
    [Fact]
    public async Task ALineNoLayoutHolds_IsLocatedNowhere()
    {
        var dataFiles = XboxDisc();
        await using (var source = OpenDataFiles(dataFiles))
        {
            Assert.Null(MorrowindVoiceLine.Locate(source.Session.FileSystem, source.Session.SourcePath, Stored));
        }

        var data = Path.Combine(_root, "Data");
        Directory.CreateDirectory(data);
        Write(@"a\f\Hlo_AF000e.wav", ConsoleAudioFixtures.XboxWave(1, ConsoleAudioFixtures.MonoBlock()));
        await using (var source = OpenDataFiles(data))
        {
            Assert.Null(MorrowindVoiceLine.Locate(source.Session.FileSystem, source.Session.SourcePath, Stored));
        }

        Assert.Null(MorrowindVoiceLine.DiscRootOf(data));
        Assert.Equal(Path.GetFullPath(_root), MorrowindVoiceLine.DiscRootOf(dataFiles + Path.DirectorySeparatorChar));
    }

    /// <summary>
    ///     A malformed Xbox wave (a block header's step index 89) is refused by Shared (InvalidDataException, whose
    ///     message the panel shows), never handed to the player.
    /// </summary>
    [Fact]
    public async Task AMalformedXboxWave_IsRefused()
    {
        var dataFiles = XboxDisc();
        var block = ConsoleAudioFixtures.MonoBlock();
        block[2] = 89;
        Write(@"a\f\Hlo_AF000e.wav", ConsoleAudioFixtures.XboxWave(1, block));
        await using var source = OpenDataFiles(dataFiles);
        var session = source.Session;
        var location = MorrowindVoiceLine.Locate(session.FileSystem, session.SourcePath, Stored);
        Assert.NotNull(location);

        Assert.Throws<InvalidDataException>(() => MorrowindVoiceLine.Read(session.FileSystem, session.SourcePath,
            location, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     The two layouts' paths: the PC's under <c>Sound\</c>; the Xbox's without <c>Vo\</c>, as .wav, whatever the
    ///     separators and the case of <c>vo</c> (3,700 of the 2002 master's 4,513 stored paths begin <c>vo\</c>, 813
    ///     <c>Vo\</c>); a path of another shape has no Xbox path.
    /// </summary>
    [Fact]
    public void Paths_FollowTheTwoLayouts()
    {
        Assert.Equal(@"Sound\Vo\a\f\Hlo_AF000e.mp3", MorrowindVoiceLine.DataFilesPath(Stored));
        Assert.Equal(@"a\f\Hlo_AF000e.wav", MorrowindVoiceLine.XboxDiscPath(Stored));
        Assert.Equal(@"w\m\Atk_WM006.wav", MorrowindVoiceLine.XboxDiscPath("vo/w/m/Atk_WM006.mp3"));
        Assert.Null(MorrowindVoiceLine.XboxDiscPath(@"Fx\envrn\cave_wind.wav"));
        Assert.Null(MorrowindVoiceLine.XboxDiscPath(@"Vo\.mp3"));
    }

    /// <summary>
    ///     The Play button: a Morrowind INFO offers it only when it names a voice file; another game's INFO is left to
    ///     its own route (no stored path, Play as before); the speech panel exists for Morrowind with a voice source.
    ///     Near miss: HEAD's panel rule, which had no Morrowind.
    /// </summary>
    [Fact]
    public void OnlyAVoicedMorrowindInfo_OffersPlay()
    {
        var unvoiced = Tes3DialogueExtractor.ToRecord(
            Tes3DialogueExtractor.BuildInfoDraft(0x21, 0x20, 0, Subrecords(null)), NoIds());
        var fallout = new DialogueRecord { FormId = 0x0001_2345 };

        Assert.True(MorrowindVoiceLine.OffersPlay(VoicedInfo(Stored)));
        Assert.False(MorrowindVoiceLine.OffersPlay(unvoiced));
        Assert.Null(MorrowindVoiceLine.StoredPath(unvoiced));
        Assert.True(MorrowindVoiceLine.OffersPlay(fallout));
        Assert.Null(MorrowindVoiceLine.StoredPath(fallout));
        Assert.True(DialoguePaneLayout.HasSpeech(BethesdaGame.Morrowind, hasVoiceSource: true));
    }

    /// <summary>
    ///     Every key the panel uses for a Morrowind line exists in the English resources, without an em or en dash, and
    ///     formats with the arguments the panel passes, each of them used.
    /// </summary>
    [Fact]
    public void Resources_AreAuthoredAndTakeTheirCallersArguments()
    {
        var arguments = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["DialogueAudio_VoiceLine"] = 1,
            ["DialogueAudio_VoiceLineDecoded"] = 3,
            ["DialogueAudio_VoiceLineMissing"] = 2,
            ["DialogueAudio_VoiceLineMissingPc"] = 1,
            ["DialogueAudio_VoiceLineAudioOnly"] = 0
        };

        foreach (var (key, count) in arguments)
        {
            var text = Assert.Contains(key, EnglishResources.All);
            Assert.False(string.IsNullOrWhiteSpace(text), key);
            Assert.DoesNotContain((char)0x2014, text);
            Assert.DoesNotContain((char)0x2013, text);
            // String sentinels: a string ignores N0 and F2, so each placeholder shows its own "<i>".
            object?[] sentinels = [.. Enumerable.Range(0, count).Select(Sentinel)];
            var formatted = string.Format(CultureInfo.InvariantCulture, text, sentinels);
            for (var i = 0; i < count; i++)
            {
                Assert.Contains(Sentinel(i), formatted, StringComparison.Ordinal);
            }
        }
    }

    /// <summary>A disc root holding an empty Data Files folder; returns that folder.</summary>
    private string XboxDisc()
    {
        var dataFiles = Path.Combine(_root, MorrowindVoiceLine.DataFilesFolder);
        Directory.CreateDirectory(dataFiles);
        return dataFiles;
    }

    private void Write(string relative, byte[] bytes)
    {
        var path = Path.Combine(_root, relative.Replace('\\', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    /// <summary>Explore's opening of a Morrowind Data Files folder: the planner's plan, then the source.</summary>
    private static BethesdaBrowseSource OpenDataFiles(string dataFiles) =>
        BethesdaBrowseSource.Open(new ExploreSourcePlan(dataFiles, dataFiles, ExploreAssetSourceKind.DataDirectory,
            null, AnalysisFileType.Unknown, []), cancellationToken: TestContext.Current.CancellationToken);

    /// <summary>A Voice INFO as the loader builds it from its subrecords, naming <paramref name="stored" />.</summary>
    private static DialogueRecord VoicedInfo(string stored) =>
        Tes3DialogueExtractor.ToRecord(Tes3DialogueExtractor.BuildInfoDraft(0x11, 0x10, 0, Subrecords(stored)),
            NoIds());

    private static Dictionary<string, Dictionary<string, uint>> NoIds() => new(StringComparer.Ordinal);

    /// <summary>INAM, a 12-byte DATA of dialog type 1 (Voice), NAME and, when given, SNAM.</summary>
    private static List<RawSubrecord> Subrecords(string? stored)
    {
        var data = new byte[12];
        data[0] = (byte)Tes3DialogType.Voice;
        var subrecords = new List<RawSubrecord>
        {
            new("INAM", Text("646015902180220935")),
            new("DATA", data),
            new("NAME", Text("Get out of here!"))
        };
        if (stored is not null)
        {
            subrecords.Add(new RawSubrecord("SNAM", Text(stored)));
        }

        return subrecords;
    }

    private static byte[] Text(string value) => Encoding.ASCII.GetBytes(value + "\0");

    private static string Sentinel(int index) => "<" + index.ToString(CultureInfo.InvariantCulture) + ">";

    /// <summary>The canonical 44-byte PCM header, read back by offset.</summary>
    private static void AssertPcmHeader(byte[] riff, int rate, int channels, int dataBytes)
    {
        Assert.Equal(44 + dataBytes, riff.Length);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(riff, 0, 4));
        Assert.Equal("WAVE", Encoding.ASCII.GetString(riff, 8, 4));
        Assert.Equal((ushort)1, BinaryPrimitives.ReadUInt16LittleEndian(riff.AsSpan(20)));
        Assert.Equal((ushort)channels, BinaryPrimitives.ReadUInt16LittleEndian(riff.AsSpan(22)));
        Assert.Equal(rate, BinaryPrimitives.ReadInt32LittleEndian(riff.AsSpan(24)));
        Assert.Equal(rate * 2 * channels, BinaryPrimitives.ReadInt32LittleEndian(riff.AsSpan(28)));
        Assert.Equal((ushort)16, BinaryPrimitives.ReadUInt16LittleEndian(riff.AsSpan(34)));
        Assert.Equal("data", Encoding.ASCII.GetString(riff, 36, 4));
        Assert.Equal(dataBytes, BinaryPrimitives.ReadInt32LittleEndian(riff.AsSpan(40)));
    }
}

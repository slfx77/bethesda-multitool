using System.Collections.Concurrent;
using System.Globalization;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Media.Music;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>A Daggerfall song an Assets leaf or a DMUS record names, read and classified, before any render.</summary>
/// <param name="Source">The decoded song and its identity.</param>
/// <param name="Device">The device class FALL.EXE's tables give it.</param>
internal sealed record AssetMusicSong(HmiMusicSource Source, DaggerfallSongDevice Device)
{
    /// <summary>The song's file name.</summary>
    public string Name => Source.Song.Name;

    /// <summary>Whether the song has a global loop, so its exports take a loop count (owner decision D2).</summary>
    public bool HasLoop => Source.Song.LoopEndTick is not null;

    /// <summary>
    ///     Whether its own device can preview it: FM requires the captured, allowlisted source-install data and never
    ///     falls back to the General MIDI synthesizer; the other classes use the existing General MIDI path.
    /// </summary>
    public bool CanPreview => Device.Class != DaggerfallSongDeviceClass.Fm || FmInstall is not null;

    /// <summary>Original allowlisted install data captured from this song's physical source, never another install.</summary>
    public HmiOpl2DriverInstall? FmInstall { get; init; }

    /// <summary>A named source-data refusal; MIDI remains available without the FM installation.</summary>
    public string? FmUnavailableReason { get; init; }
}

/// <summary>A song's General MIDI preview: the playable RIFF and what was rendered.</summary>
/// <param name="Audio">The canonical 16-bit PCM RIFF for the converted-PCM route.</param>
/// <param name="Song">The song.</param>
/// <param name="Render">The play and the render.</param>
/// <param name="Renderer">The renderer that made it.</param>
internal sealed record AssetMusicPreview(PlayableAudio Audio, AssetMusicSong Song, HmiGmPreview Render,
    GmRendererDescription Renderer);

/// <summary>Either device class's playable PCM plus status, with no UI or session ownership.</summary>
internal sealed record AssetMusicPlaybackPreview(PlayableAudio Audio, AssetMusicStatus Status);

/// <summary>
///     What a song preview's status line states (<see cref="AssetMusicSource.StatusLine" />), kept apart from the
///     render: a status line bound for the language and the player's volume holds this, never the audio.
/// </summary>
/// <param name="Device">The device class FALL.EXE's tables give the song.</param>
/// <param name="Synthesizer">The synthesizer and its version.</param>
/// <param name="LevelDb">The renderer's one fixed level against the synthesizer's own default (dB).</param>
/// <param name="Bank">The bank's name.</param>
/// <param name="MasterVolume">FALL.EXE's music master volume the preview plays at.</param>
/// <param name="ToTheLoopPoint">Whether the span ends at the loop point, else at the song's end.</param>
/// <param name="SongSeconds">The song's seconds, to its stop.</param>
/// <param name="TailSeconds">The release tail's seconds.</param>
/// <param name="PeakDbfs">The peak, or null for silence.</param>
/// <param name="ClippedSamples">Samples clipped to 16 bits.</param>
internal sealed record AssetMusicStatus(
    DaggerfallSongDevice Device,
    string Synthesizer,
    double LevelDb,
    string Bank,
    int MasterVolume,
    bool ToTheLoopPoint,
    double SongSeconds,
    double TailSeconds,
    double? PeakDbfs,
    long ClippedSamples);

/// <summary>
///     Daggerfall songs in the Assets pane and in Explore &gt; Data &gt; Records' DMUS records
///     (TestOutput/quiet-music-investigation-20261020/DESIGN.md section 3, S2): a song is read and classified by the
///     device FALL.EXE's tables give it (<see cref="DaggerfallSongDevices" />), with the identity a receipt names, the
///     same as the CLI's (the archive's file name, the entry and the archive's SHA-256, or the loose song's file name);
///     a General MIDI song, or one FALL.EXE does not name, previews as its General MIDI render
///     (<see cref="HmiMusicExport.RenderPreview" />: A000, master volume 127, once through, 16-bit PCM for the
///     converted-PCM route). An FM song uses the captured original A002 driver/banks and the bounded YM3812 render,
///     or is refused by name when that source data is unavailable (each song on its own device class). The status line names the device class, the synthesizer at its one fixed
///     level, the bank, the game's master volume, the span, the peak, the clipped samples, the player's volume (owner
///     decision D3: C9-A, 80 % when the player starts) and that nothing is normalized. This class's own texts are
///     resource-keyed (<see cref="ResourceKeys" />; Strings/en-US/Resources.resw), names and numbers raw; a refusal
///     from the player, the renderer or the bank reaches the pane as its own message, as the pane shows any
///     decoder's.
/// </summary>
internal static class AssetMusicSource
{
    /// <summary>The DMUS record's editor id ends in the song's extension, its dot made an underscore.</summary>
    private const string RecordSuffix = "_HMI";

    private const string Prefix = "AssetMusic_";

    /// <summary>The largest song the preview reads; MIDI.BSA's largest is a few tens of kilobytes.</summary>
    private const long MaximumSongBytes = 16L * 1024 * 1024;

    /// <summary>
    ///     Archive hashes by path, length and last write: an archive is hashed once, however many of its songs are
    ///     read.
    /// </summary>
    private static readonly ConcurrentDictionary<(string Path, long Length, DateTime Written), string> ContainerHashes =
        new();

    /// <summary>Every resource key the song preview and its exports use, so a test can hold the resources to them.</summary>
    internal static IReadOnlyList<string> ResourceKeys { get; } =
    [
        Key("Status"), Key("ClassGeneralMidi"), Key("ClassFm"), Key("ClassUnclassified"), Key("SiteRead"), Key("SiteInferred"),
        Key("SpanOnce"), Key("SpanToEnd"), Key("Peak"), Key("Silent"), Key("FmRefused"), Key("Rendering"),
        Key("NoLoop"), Key("WroteMidi"), Key("WroteWav"), Key("TooManyPasses"), Key("WavUnavailable"),
        "MusicRecord_Heading"
    ];

    /// <summary>Whether a node is a song the preview reads (an .HMI file); decided by name, reading nothing.</summary>
    /// <param name="node">The node.</param>
    /// <returns>True for an audio node named .HMI.</returns>
    public static bool IsSong(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.Kind == AssetNodeKind.Audio && HmiFile.IsHmiFileName(node.Name);
    }

    /// <summary>
    ///     The song a DMUS record names (<c>DaggerfallRecordSource.BuildMusicRecord</c>: its editor id is the MIDI.BSA
    ///     entry's name with the dot made an underscore), or null for any other object.
    /// </summary>
    /// <param name="record">A Data &gt; Records node's data object.</param>
    /// <returns>The song's file name, such as OVERSNOW.HMI.</returns>
    public static string? SongNameOf(object? record)
    {
        return record is GenericEsmRecord
        {
            RecordType: DaggerfallRecordSource.MusicRecordType, EditorId: { Length: > 4 } id
        } && id.EndsWith(RecordSuffix, StringComparison.Ordinal)
            ? string.Concat(id.AsSpan(0, id.Length - RecordSuffix.Length), ".HMI")
            : null;
    }

    /// <summary>
    ///     Reads and classifies the song at <paramref name="virtualPath" />, naming it as the CLI names what it read: a
    ///     song from an archive by the archive's file name, the entry and the archive's SHA-256 (hashed once per
    ///     archive), a loose song by its own file name. The layer the bytes came from decides which, not the tree.
    /// </summary>
    /// <param name="fileSystem">The source's file system.</param>
    /// <param name="virtualPath">The song's path in it.</param>
    /// <param name="cancellationToken">Cancels before the read.</param>
    /// <returns>The song.</returns>
    /// <exception cref="InvalidDataException">The file is missing or is not a song the decoder accepts.</exception>
    public static AssetMusicSong Read(IGameFileSystem fileSystem, string virtualPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentNullException.ThrowIfNull(virtualPath);
        cancellationToken.ThrowIfCancellationRequested();
        var name = Path.GetFileName(virtualPath.Replace('\\', '/'));
        var read = fileSystem.TryReadAllBytesBounded(virtualPath, MaximumSongBytes) ?? throw new InvalidDataException(
            string.Create(CultureInfo.InvariantCulture, $"{name}: no such song in this source."));
        var layer = read.Entry.Source;
        var music = File.Exists(layer)
            ? HmiMusicSource.FromBytes(read.Data, name, Path.GetFileName(layer), read.Entry.Path,
                ContainerSha256(layer))
            : HmiMusicSource.FromBytes(read.Data, name, name, null, null);
        var song = new AssetMusicSong(music, DaggerfallSongDevices.Classify(name));
        if (song.Device.Class == DaggerfallSongDeviceClass.Fm)
        {
            try
            {
                if (!Path.IsPathFullyQualified(layer))
                    throw new NotSupportedException("The song's physical source path is unavailable for FM install data.");
                song = song with { FmInstall = HmiOpl2DriverInstall.LoadForSource(layer, cancellationToken) };
            }
            catch (Exception exception) when (exception is IOException or NotSupportedException)
            {
                // The refusal shows the folder by its last name (FmRefusal); the log keeps the whole message.
                Logger.Instance.Info("[AssetMusic] {0}: no FM driver data: {1}", name, exception.Message);
                song = song with { FmUnavailableReason = exception.Message };
            }
        }
        return song;
    }

    /// <summary>Renders each admitted song on its own device, lazily loading the GM bank only for GM playback.</summary>
    public static AssetMusicPlaybackPreview RenderPlaybackPreview(AssetMusicSong song, Func<GmRenderer> loadGeneralMidi,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(song);
        ArgumentNullException.ThrowIfNull(loadGeneralMidi);
        cancellationToken.ThrowIfCancellationRequested();
        if (song.Device.Class != DaggerfallSongDeviceClass.Fm)
        {
            var preview = RenderPreview(song, loadGeneralMidi(), cancellationToken);
            return new AssetMusicPlaybackPreview(preview.Audio, StatusOf(preview));
        }
        var renderer = new FmRenderer(song.FmInstall ?? throw new NotSupportedException(
            song.FmUnavailableReason ?? "The song's original FM driver data is unavailable."));
        var fm = HmiMusicExport.RenderFmPreview(song.Source.Song, renderer, cancellationToken);
        return new AssetMusicPlaybackPreview(new PlayableAudio(fm.Riff, FmRenderer.DefaultRate, 16, 2),
            new AssetMusicStatus(song.Device, "ymfm YM3812 81aec25", 0, "MELODIC.BNK + DRUM.BNK",
                HmiPlayer.DefaultMasterVolume, fm.Plan.Playback.LoopApplied, fm.Render.SongSeconds,
                fm.Render.TailSeconds, fm.Render.PeakDbfs, fm.ClippedSamples));
    }

    /// <summary>Renders the preview of a song <see cref="AssetMusicSong.CanPreview" /> admits.</summary>
    /// <param name="song">The song.</param>
    /// <param name="renderer">The General MIDI renderer.</param>
    /// <param name="cancellationToken">Cancels the render.</param>
    /// <returns>The preview.</returns>
    /// <exception cref="InvalidOperationException">The song is an FM song.</exception>
    public static AssetMusicPreview RenderPreview(AssetMusicSong song, GmRenderer renderer,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(song);
        ArgumentNullException.ThrowIfNull(renderer);
        if (song.Device.Class == DaggerfallSongDeviceClass.Fm)
        {
            throw new InvalidOperationException(song.Name + " is an FM song; its preview waits for the FM renderer.");
        }

        var render = HmiMusicExport.RenderPreview(song.Source.Song, renderer, cancellationToken);
        var audio = new PlayableAudio(render.Riff, GmRenderer.SampleRate, 16, GmRenderer.Channels);
        return new AssetMusicPreview(audio, song, render, renderer.Description);
    }

    /// <summary>What a rendered preview's status line states, without its audio.</summary>
    /// <param name="preview">The preview.</param>
    /// <returns>The status.</returns>
    public static AssetMusicStatus StatusOf(AssetMusicPreview preview)
    {
        ArgumentNullException.ThrowIfNull(preview);
        var rendering = preview.Render.Rendering;
        var render = rendering.Render;
        return new AssetMusicStatus(preview.Song.Device, preview.Renderer.Synthesizer + " " + preview.Renderer.Version,
            preview.Renderer.MasterGainDb, preview.Renderer.Bank.Name, HmiRenderRequest.Preview.MasterVolume,
            rendering.Playback.LoopApplied, render.SongSeconds, render.TailSeconds, render.PeakDbfs,
            preview.Render.ClippedSamples);
    }

    /// <summary>The status line of a rendered preview, at the player's current volume.</summary>
    /// <param name="status">What the preview states (<see cref="StatusOf" />).</param>
    /// <param name="previewVolume">The player's volume, 0 to 1.</param>
    /// <param name="strings">The display catalog.</param>
    /// <returns>The text.</returns>
    public static string StatusLine(AssetMusicStatus status, double previewVolume, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(strings);
        var span = strings.Format(status.ToTheLoopPoint ? Key("SpanOnce") : Key("SpanToEnd"), status.SongSeconds,
            status.TailSeconds);
        var peak = status.PeakDbfs is { } dbfs ? strings.Format(Key("Peak"), dbfs) : strings.GetString(Key("Silent"));
        return strings.Format(Key("Status"), ClassPhrase(status.Device, strings), status.Synthesizer, status.LevelDb,
            status.Bank, status.MasterVolume, span, peak, status.ClippedSamples, previewVolume);
    }

    /// <summary>
    ///     Why an FM song does not preview, naming its General MIDI counterparts. The reason names a local folder (the
    ///     install's DAGGER directory the driver data was looked for in) by its last name, never by its drive path
    ///     (<see cref="SourcePathDisplay" />); <see cref="Read" /> logged it whole.
    /// </summary>
    /// <param name="song">An FM song.</param>
    /// <param name="strings">The display catalog.</param>
    /// <returns>The text.</returns>
    public static string FmRefusal(AssetMusicSong song, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(song);
        ArgumentNullException.ThrowIfNull(strings);
        return strings.Format(Key("FmRefused"), Site(song.Device, strings),
            string.Join(", ", song.Device.Counterparts),
            SourcePathDisplay.Shorten(song.FmUnavailableReason ?? string.Empty, null));
    }

    /// <summary>Why a song's exports take no loop count: it has no loop point.</summary>
    /// <param name="song">A song without a global loop.</param>
    /// <param name="strings">The display catalog.</param>
    /// <returns>The text.</returns>
    public static string NoLoop(AssetMusicSong song, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(song);
        ArgumentNullException.ThrowIfNull(strings);
        return strings.Format(Key("NoLoop"), song.Name);
    }

    /// <summary>The loop choice an export count asks for: 1 is once through, K passes otherwise.</summary>
    /// <param name="count">The count field's value; NaN or out of range is taken as its nearest valid count.</param>
    /// <returns>The loop choice.</returns>
    public static HmiLoopExport LoopFromCount(double count)
    {
        var passes = double.IsNaN(count) ? 1 : (int)Math.Clamp(Math.Round(count), 1, HmiLoopExport.MaximumPasses);
        return HmiLoopExport.ForPasses(passes);
    }

    /// <summary>The device class as the status line names it.</summary>
    private static string ClassPhrase(DaggerfallSongDevice device, IStringCatalog strings)
    {
        return device.Class switch
        {
            DaggerfallSongDeviceClass.GeneralMidi => strings.Format(Key("ClassGeneralMidi"), Site(device, strings)),
            DaggerfallSongDeviceClass.Fm => strings.Format(Key("ClassFm"), Site(device, strings)),
            _ => strings.GetString(Key("ClassUnclassified"))
        };
    }

    /// <summary>The first place FALL.EXE names the song, and whether that reading is read or inferred.</summary>
    private static string Site(DaggerfallSongDevice device, IStringCatalog strings)
    {
        var place = device.Sites.Count > 0 ? device.Sites[0].Place : string.Empty;
        return strings.Format(device.Evidence == DaggerfallSongEvidence.Read ? Key("SiteRead") : Key("SiteInferred"),
            place);
    }

    /// <summary>
    ///     An archive's SHA-256, hashed once per path, length and last write (<see cref="ContainerHashes" />).
    /// </summary>
    private static string ContainerSha256(string archivePath)
    {
        var file = new FileInfo(archivePath);
        return ContainerHashes.GetOrAdd((file.FullName, file.Length, file.LastWriteTimeUtc),
            static key => HmiMusicSource.Sha256OfFile(key.Path));
    }

    private static string Key(string name)
    {
        return Prefix + name;
    }
}

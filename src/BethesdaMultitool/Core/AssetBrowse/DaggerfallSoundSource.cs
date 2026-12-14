using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Xngine.Bsa;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Why a Daggerfall sound did not come out of a source.</summary>
internal enum DaggerfallSoundRefusal
{
    /// <summary>The sound was read.</summary>
    None,

    /// <summary>
    ///     The source mounts no single DAGGER.SND layer that opens as a numbered XnGine archive, or as the 1995 demos'
    ///     Arena-form archive with every entry uncompressed and named by its sound id in decimal.
    /// </summary>
    NoArchive,

    /// <summary>The archive holds no record at the index.</summary>
    NoRecord,

    /// <summary>The record is there and holds no samples (retail has one such record).</summary>
    NoSamples
}

/// <summary>
///     One DAGGER.SND record read for the player, or the reason it was not: the directory index, the sound id the
///     record carries, the RIFF/WAV and its length in seconds.
/// </summary>
/// <param name="Index">The record's DAGGER.SND directory index (the DSND record's FormID index).</param>
/// <param name="SoundId">The sound id the record carries, or null when no record was read.</param>
/// <param name="Refusal">Why there is no audio, or <see cref="DaggerfallSoundRefusal.None" />.</param>
/// <param name="Audio">The record as an 8-bit unsigned mono PCM RIFF/WAV, or null when refused.</param>
/// <param name="DurationSeconds">The record's length at the archive's rate; 0 when refused.</param>
internal sealed record DaggerfallSoundClip(
    int Index,
    uint? SoundId,
    DaggerfallSoundRefusal Refusal,
    PlayableAudio? Audio,
    double DurationSeconds);

/// <summary>
///     Explore &gt; Data &gt; Records' Play for a Daggerfall sound: a <c>DSND</c> record
///     (<see cref="DaggerfallRecordSource.BuildSoundRecord" />) names its DAGGER.SND directory index in its FormID,
///     and the record is read from Explore's source, from the one DAGGER.SND layer the classic mount holds
///     (<c>GameFileSystem.OpenGameRoot</c>: the loose ARENA2\DAGGER.SND, else the 1.0 CD's copy inside
///     ARENA2\PACKED.DAT, which the mount serves as a layer decoded in memory). The record's bytes are wrapped as a
///     PCM WAV at <see cref="DaggerfallSoundFile.SampleRate" />, 8-bit unsigned, mono, the bytes
///     <see cref="DaggerfallSoundFile.ToWav" /> and <c>audio decode -e &lt;id&gt;</c> write; nothing is resampled.
///     <para>
///         The record is taken by INDEX from that layer's directory, never by its listed name through the layered
///         file system: numbered XnGine archives share entry names (ARCH3D.BSA and BLOCKS.BSA list bare ids too, and
///         sort ahead of DAGGER.SND), and retail repeats sound id 220, so a name lookup can return another archive's
///         record or the other copy. Before this route a sound played only through <c>audio decode</c>: the Assets
///         pane lists DAGGER.SND's records but plays one file as one sound (<see cref="AssetAudioSource" />), and the
///         record view showed only the record's id, sample count, length and format.
///     </para>
///     <para>
///         The 1995 demos ship DAGGER.SND in Arena's container (<see cref="DaggerfallArenaFormArchive" />), which the
///         mount opens as an Arena BSA: 103 records named <c>001</c> to <c>103</c> in a stored order of their own
///         (<c>019</c> last). The DSND records of a demo are built over that stored order
///         (<see cref="DaggerfallSoundFile" />), so the index is the same directory position and the sound id is the
///         record's name read as <see cref="DaggerfallSoundFile.SoundIdOf" /> reads it; the archive is taken only when
///         every entry passes that rule uncompressed, as <see cref="DaggerfallSoundFile.Open" /> requires. Measured
///         2026-12-14 on both demos (CLASSIC-AUDIO-PLAY tools/measure_dagger_snd_demos.py): the two files are
///         identical, 103 decimal names from 001 to 103 with no gap, repeat, flag or empty record, and 97 of the 103
///         stored positions differ from id minus one. Until then a demo's DSND record was refused as
///         <see cref="DaggerfallSoundRefusal.NoArchive" />.
///     </para>
///     <para>
///         This class's texts are resource-keyed (<see cref="ResourceKeys" />; Strings/en-US/Resources.resw): what the
///         record player shows for a clip is <see cref="StatusOf" />, its key and its arguments, names and numbers raw.
///     </para>
/// </summary>
internal static class DaggerfallSoundSource
{
    /// <summary>A bound on one record's read: the longest retail record is 93,717 bytes (8.5 seconds).</summary>
    internal const long MaximumRecordBytes = 4L * 1024 * 1024;

    /// <summary>A bound on the layer walk: the classic mount is one level of layers.</summary>
    private const int MaximumLayerDepth = 8;

    /// <summary>The resource key of the heading the record player shows above a sound.</summary>
    internal const string HeadingKey = "SoundRecord_Heading";

    private const string ReadyKey = "SoundRecord_Ready";
    private const string NoArchiveKey = "SoundRecord_NoArchive";
    private const string NoRecordKey = "SoundRecord_NoRecord";
    private const string NoSamplesKey = "SoundRecord_NoSamples";

    /// <summary>Every resource key the sound player uses, so a test can hold the resources to them.</summary>
    internal static IReadOnlyList<string> ResourceKeys { get; } =
        [HeadingKey, ReadyKey, NoArchiveKey, NoRecordKey, NoSamplesKey];

    /// <summary>
    ///     The DAGGER.SND directory index a <c>DSND</c> record names (its FormID's index in
    ///     <see cref="DaggerfallRecordSource.SoundDomain" />), or null for any other object.
    /// </summary>
    /// <param name="record">A Data &gt; Records node's data object.</param>
    /// <returns>The directory index, such as 17 for SOUND19 on retail.</returns>
    public static int? IndexOf(object? record)
    {
        return record is GenericEsmRecord { RecordType: DaggerfallRecordSource.SoundRecordType } sound
               && ClassicFormIdScheme.DomainOf(sound.FormId) == DaggerfallRecordSource.SoundDomain
            ? (int)ClassicFormIdScheme.IndexOf(sound.FormId)
            : null;
    }

    /// <summary>Reads the DAGGER.SND record at <paramref name="index" /> from the source.</summary>
    /// <param name="fileSystem">The source's file system (Explore's classic mount).</param>
    /// <param name="index">The record's directory index.</param>
    /// <param name="cancellationToken">Observed before each read.</param>
    /// <returns>The sound, or the reason it was refused.</returns>
    /// <exception cref="InvalidDataException">
    ///     The record is larger than the read's bound or lies outside the archive.
    /// </exception>
    public static DaggerfallSoundClip Read(IGameFileSystem fileSystem, int index,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fileSystem);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        cancellationToken.ThrowIfCancellationRequested();

        if (UniqueLayer(fileSystem) is not { } layer || ReaderOf(layer) is not { } reader ||
            EntriesOf(reader) is not { } entries)
        {
            return Refused(index, null, DaggerfallSoundRefusal.NoArchive);
        }

        if (index >= entries.Count)
        {
            return Refused(index, null, DaggerfallSoundRefusal.NoRecord);
        }

        cancellationToken.ThrowIfCancellationRequested();
        var entry = entries[index];
        if (SoundIdOf(entry) is not { } id)
        {
            return Refused(index, null, DaggerfallSoundRefusal.NoRecord);
        }

        var samples = reader.ExtractBounded(entry, MaximumRecordBytes);
        cancellationToken.ThrowIfCancellationRequested();
        if (samples.Length == 0)
        {
            return Refused(index, id, DaggerfallSoundRefusal.NoSamples);
        }

        var riff = WavWriter.BuildPcm(samples, DaggerfallSoundFile.SampleRate, DaggerfallSoundFile.BitsPerSample,
            DaggerfallSoundFile.Channels);
        return new DaggerfallSoundClip(index, id, DaggerfallSoundRefusal.None,
            new PlayableAudio(riff, DaggerfallSoundFile.SampleRate, DaggerfallSoundFile.BitsPerSample,
                DaggerfallSoundFile.Channels),
            samples.Length / (double)DaggerfallSoundFile.SampleRate);
    }

    /// <summary>
    ///     What the record player's status line says for a clip: the ready line (the archive, the index, the sound id,
    ///     the rate, the depth and the length) or the refusal, as a resource key and its arguments.
    /// </summary>
    /// <param name="clip">The clip <see cref="Read" /> returned.</param>
    /// <returns>The key and its arguments.</returns>
    internal static (string Key, object?[] Arguments) StatusOf(DaggerfallSoundClip clip)
    {
        ArgumentNullException.ThrowIfNull(clip);
        const string archive = DaggerfallSoundFile.FileName;
        if (clip is { Refusal: DaggerfallSoundRefusal.None, Audio: { } audio })
        {
            return (ReadyKey, new object?[]
            {
                archive, clip.Index, clip.SoundId, audio.SampleRate, audio.BitsPerSample, clip.DurationSeconds
            });
        }

        return clip.Refusal switch
        {
            DaggerfallSoundRefusal.NoSamples => (NoSamplesKey, new object?[] { archive, clip.Index, clip.SoundId }),
            DaggerfallSoundRefusal.NoRecord => (NoRecordKey, new object?[] { archive, clip.Index }),
            _ => (NoArchiveKey, new object?[] { archive })
        };
    }

    /// <summary>
    ///     The one layer of the mount that is an archive named DAGGER.SND, or null when there is none or more than
    ///     one (as the quest preview's <c>UniqueMounted</c> requires): the label is the archive's path, or for a
    ///     packed copy the container's path, <c>|</c> and the entry path, both ending in the file name. The classic
    ///     mount adds the packed copy only when no loose one exists, so a second match is a mount this route does not
    ///     know.
    /// </summary>
    private static ArchiveFileSystem? UniqueLayer(IGameFileSystem fileSystem)
    {
        var matches = new List<ArchiveFileSystem>(1);
        CollectLayers(fileSystem, 0, matches);
        return matches.Count == 1 ? matches[0] : null;
    }

    /// <summary>Adds every archive layer named DAGGER.SND under <paramref name="fileSystem" />, in order.</summary>
    private static void CollectLayers(IGameFileSystem fileSystem, int depth, List<ArchiveFileSystem> matches)
    {
        if (fileSystem is ArchiveFileSystem archive)
        {
            if (string.Equals(EnginePath.FileName(archive.Label), DaggerfallSoundFile.FileName,
                    StringComparison.OrdinalIgnoreCase))
            {
                matches.Add(archive);
            }

            return;
        }

        if (fileSystem is not LayeredGameFileSystem layered || depth >= MaximumLayerDepth)
        {
            return;
        }

        foreach (var layer in layered.Layers)
        {
            CollectLayers(layer, depth + 1, matches);
        }
    }

    /// <summary>
    ///     The sound archive's directory in stored order, or null when the layer is not one: a numbered XnGine archive
    ///     (retail and the CDs), or an Arena-form archive (the 1995 demos) whose every entry is uncompressed and named by
    ///     a sound id in decimal (<see cref="DaggerfallSoundFile.SoundIdOf" />). One entry that fails the rule refuses the
    ///     whole archive, as <see cref="DaggerfallSoundFile.Open" /> refuses it, so no DSND record names it either.
    /// </summary>
    private static IReadOnlyList<ArchiveEntry>? EntriesOf(ArchiveHandle reader)
    {
        if (reader.Backend is XnGineBsaBackend)
        {
            return string.Equals(reader.FormatName, XnGineBsaBackend.NumberedFormatName, StringComparison.Ordinal)
                ? reader.ListFiles()
                : null;
        }

        if (reader.Backend is not ArenaBsaBackend)
        {
            return null;
        }

        var entries = reader.ListFiles();
        foreach (var entry in entries)
        {
            if (entry.Record is not ArenaBsaEntry { Flag: 0 } record || DaggerfallSoundFile.SoundIdOf(record.Name) is null)
            {
                return null;
            }
        }

        return entries;
    }

    /// <summary>The sound id an entry of <see cref="EntriesOf" /> carries: its XnGine id, or its Arena-form name's.</summary>
    private static uint? SoundIdOf(ArchiveEntry entry)
    {
        return entry.Record switch
        {
            XnGineBsaEntry { Id: { } id } => id,
            ArenaBsaEntry arena => DaggerfallSoundFile.SoundIdOf(arena.Name),
            _ => null
        };
    }

    /// <summary>
    ///     The layer's reader, or null when its deferred open failed (a PACKED.DAT that does not decode). A disposed
    ///     layer is not a failed open, so its exception passes through.
    /// </summary>
    private static ArchiveHandle? ReaderOf(ArchiveFileSystem layer)
    {
        try
        {
            return layer.Reader;
        }
        catch (InvalidOperationException error) when (error is not ObjectDisposedException)
        {
            return null;
        }
    }

    private static DaggerfallSoundClip Refused(int index, uint? soundId, DaggerfallSoundRefusal refusal)
    {
        return new DaggerfallSoundClip(index, soundId, refusal, null, 0);
    }
}

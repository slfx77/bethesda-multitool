using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Mp4;

/// <summary>
///     The index of an MP4 file, read by the ISO base media file format (ISO/IEC 14496-12) with the AVC file format
///     (14496-15) and the MPEG-4 sound sample entry (14496-14): the H.264 video track's pictures in decode and display
///     order, the key pictures a decode can start from, and the AAC sound track's frames. FFmpeg gets the pictures as
///     an H.264 stream (<see cref="InputFrom" />) and the sound as ADTS frames (<see cref="ReadSoundAdts" />), so a
///     file whose movie box follows its media, as the remaster's does, needs no seekable input.
/// </summary>
/// <remarks>
///     <para>
///         The strict profile is what Oblivion Remastered's <c>Content\Movies\ShaderLoadingScreen.mp4</c>, the one MP4
///         among the Bethesda games here, needs: one movie box and no fragments; one H.264 (<c>avc1</c>) video track
///         with at most one edit, which starts at the first picture shown; an AAC LC sound track. A file outside it is
///         refused with its reason, and a sound outside it (or one whose tables cannot be read) is listed with its
///         reason while the pictures play. Tracks other than video and sound are not read.
///     </para>
///     <para>
///         A sync sample is a key picture when its group of pictures is closed: every picture decoded before it shows
///         before it, and every picture decoded from it on shows from it on. The pictures before it in decode order are
///         then the pictures before it in display order, so its decode index is its display index, and a decode
///         started there shows the pictures from it on in display order. All three sync samples of the remaster's movie
///         are such pictures (0, 250 and 500 of 607).
///     </para>
///     <para>
///         Each picture shows from its composition time until the next one's, and the edit cuts the presentation: the
///         remaster's starts at the first picture's composition time (2,048, two pictures of B-frame delay) and runs
///         621,568 units (60.7 seconds). Its pictures are 1,024 units apart but for two steps of 2,048 at the end, so
///         picture 604 shows for 0.2 seconds and the 607th, at 624,640, falls after the edit: 606 pictures show, as
///         FFmpeg's own reading of the file shows them.
///     </para>
/// </remarks>
internal sealed class Mp4File
{
    private static readonly byte[] StartCode = [0, 0, 0, 1];

    /// <summary>The sample rates of an AAC sampling frequency index (ISO/IEC 14496-3, 1.6.3.4).</summary>
    private static readonly int[] SampleRates =
        [96000, 88200, 64000, 48000, 44100, 32000, 24000, 22050, 16000, 12000, 11025, 8000, 7350];

    private readonly byte[] _bytes;
    private readonly byte[] _parameterSets;
    private readonly (int Start, int Length)[] _units;
    private readonly int[] _firstUnit;
    private readonly int[] _keyPictures;
    private readonly long[] _pictureStarts;
    private readonly (int Start, int Length)[] _soundFrames;
    private readonly (int ObjectType, int FrequencyIndex, int ChannelConfiguration) _adts;

    private Mp4File(byte[] bytes, string name, Mp4VideoTrack video, Mp4Sound? sound, byte[] parameterSets,
        (int Start, int Length)[] units, int[] firstUnit, int[] keyPictures, long[] pictureStarts,
        (int Start, int Length)[] soundFrames, (int, int, int) adts)
    {
        _bytes = bytes;
        Name = name;
        Video = video;
        Sound = sound;
        _parameterSets = parameterSets;
        _units = units;
        _firstUnit = firstUnit;
        _keyPictures = keyPictures;
        _pictureStarts = pictureStarts;
        _soundFrames = soundFrames;
        _adts = adts;
    }

    /// <summary>The file name, for messages.</summary>
    internal string Name { get; }

    /// <summary>The video track.</summary>
    internal Mp4VideoTrack Video { get; }

    /// <summary>The first sound track, or null when there is none.</summary>
    internal Mp4Sound? Sound { get; }

    /// <summary>The pictures the presentation shows, each one frame, in display order.</summary>
    internal int PictureCount => _pictureStarts.Length - 1;

    /// <summary>
    ///     Where each shown picture starts, in the video's time scale from the presentation's start, then where the
    ///     last one ends: <see cref="PictureCount" /> + 1 rising values, the first 0.
    /// </summary>
    internal IReadOnlyList<long> PictureStarts => _pictureStarts;

    /// <summary>How long every picture lasts when all last the same, else null.</summary>
    internal long? PictureDuration
    {
        get
        {
            var first = _pictureStarts[1] - _pictureStarts[0];
            for (var picture = 1; picture < PictureCount; picture++)
            {
                if (_pictureStarts[picture + 1] - _pictureStarts[picture] != first)
                {
                    return null;
                }
            }

            return first;
        }
    }

    /// <summary>The key pictures: where a decode can start.</summary>
    internal int KeyPictureCount => _keyPictures.Length;

    /// <summary>How long the pictures last, in seconds.</summary>
    internal double DurationSeconds => (double)_pictureStarts[^1] / Video.Timescale;

    /// <summary>Whether bytes begin as an MP4 file does: a file type box first.</summary>
    /// <param name="data">The leading bytes.</param>
    /// <returns>True when the first box is <c>ftyp</c>.</returns>
    internal static bool IsMp4(ReadOnlySpan<byte> data) =>
        data.Length >= 8 && data.Slice(4, 4).SequenceEqual("ftyp"u8);

    /// <summary>Reads the index of a file.</summary>
    /// <param name="bytes">The whole file; retained, not copied, and never changed by the caller.</param>
    /// <param name="name">The file name, for messages.</param>
    /// <param name="cancellationToken">Observed between tracks and samples.</param>
    /// <returns>The index.</returns>
    /// <exception cref="InvalidDataException">The bytes are not a well-formed MP4 file.</exception>
    /// <exception cref="NotSupportedException">The file is outside the strict profile.</exception>
    internal static Mp4File Parse(byte[] bytes, string name, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (!IsMp4(bytes))
        {
            throw new InvalidDataException($"'{name}' is not an MP4 file: it does not begin with a file type box.");
        }

        var top = Boxes(bytes, 0, bytes.Length, name).ToList();
        if (top.Any(static box => box.Type == "moof"))
        {
            throw new NotSupportedException($"'{name}' is a fragmented MP4 file, which is not read.");
        }

        var movie = One(top, "moov", "the file", name);
        var movieTimescale = Timescale(bytes, One(Children(bytes, movie, name), "mvhd", "the movie box", name), name);
        if (movieTimescale == 0)
        {
            throw new InvalidDataException($"'{name}''s movie header has a time scale of 0.");
        }

        // Only the video and sound tracks are read: a text, timecode or hint track is left as stored.
        var tracks = Children(bytes, movie, name).Where(static box => box.Type == "trak")
            .Select(box => (Box: box, Handler: Handler(bytes, box, name))).ToList();
        var videos = tracks.Where(static track => track.Handler == "vide").ToList();
        if (videos.Count == 0)
        {
            throw new InvalidDataException($"'{name}' has no video track.");
        }

        if (videos.Count > 1)
        {
            throw new NotSupportedException($"'{name}' has {videos.Count} video tracks; only a single one is read.");
        }

        var (video, parameterSets, units, firstUnit, keys, starts) = ReadVideo(bytes,
            ReadTrack(bytes, videos[0].Box, name, cancellationToken), movieTimescale, name, cancellationToken);
        Mp4Sound? sound = null;
        (int, int)[] frames = [];
        (int, int, int) adts = default;
        if (tracks.Where(static track => track.Handler == "soun").Select(static track => (Box?)track.Box)
                .FirstOrDefault() is { } soundBox)
        {
            try
            {
                (sound, frames, adts) = ReadSound(bytes, ReadTrack(bytes, soundBox, name, cancellationToken),
                    movieTimescale, name);
            }
            catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
            {
                // The pictures play without it; the sound is listed with what stops it.
                sound = new Mp4Sound(0, 0, 0, 0, 0, exception.Message);
            }
        }

        return new Mp4File(bytes, name, video, sound, parameterSets, units, firstUnit, keys, starts, frames, adts);
    }

    /// <summary>The last key picture at or before a picture: where decoding to it starts.</summary>
    /// <param name="picture">A picture below <see cref="PictureCount" />.</param>
    /// <returns>The key picture's index.</returns>
    internal int KeyPictureAtOrBefore(int picture)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(picture);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(picture, PictureCount);
        var at = Array.BinarySearch(_keyPictures, picture);
        return _keyPictures[at >= 0 ? at : ~at - 1];
    }

    /// <summary>
    ///     The H.264 stream FFmpeg decodes from a key picture on: the track's sequence and picture parameter sets, then
    ///     every network abstraction layer unit of the pictures from the key picture to the end in decode order, each
    ///     after a four-byte start code (ISO/IEC 14496-10, Annex B).
    /// </summary>
    /// <param name="keyPicture">A key picture (<see cref="KeyPictureAtOrBefore" />).</param>
    /// <returns>The stream in pieces, most of them the stored units themselves.</returns>
    internal IReadOnlyList<ReadOnlyMemory<byte>> InputFrom(int keyPicture)
    {
        if (Array.BinarySearch(_keyPictures, keyPicture) < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(keyPicture), keyPicture, "Decoding starts at a key picture.");
        }

        List<ReadOnlyMemory<byte>> pieces = [_parameterSets];
        for (var unit = _firstUnit[keyPicture]; unit < _units.Length; unit++)
        {
            pieces.Add(StartCode);
            pieces.Add(_bytes.AsMemory(_units[unit].Start, _units[unit].Length));
        }

        return pieces;
    }

    /// <summary>The sound track's AAC frames, each after its seven-byte ADTS header (ISO/IEC 13818-7, 6.2).</summary>
    /// <returns>A new array.</returns>
    /// <exception cref="InvalidOperationException">The file has no sound track that plays.</exception>
    internal byte[] ReadSoundAdts()
    {
        if (Sound is not { UnavailableReason: null })
        {
            throw new InvalidOperationException($"'{Name}' has no sound track that plays.");
        }

        var stream = new byte[_soundFrames.Sum(static frame => 7L + frame.Length)];
        var at = 0;
        var (objectType, frequency, channels) = _adts;
        foreach (var (start, length) in _soundFrames)
        {
            var total = length + 7;
            stream[at] = 0xFF;
            stream[at + 1] = 0xF1;
            stream[at + 2] = (byte)(((objectType - 1) << 6) | (frequency << 2) | (channels >> 2));
            stream[at + 3] = (byte)(((channels & 3) << 6) | (total >> 11));
            stream[at + 4] = (byte)(total >> 3);
            stream[at + 5] = (byte)(((total & 7) << 5) | 0x1F);
            stream[at + 6] = 0xFC;
            _bytes.AsSpan(start, length).CopyTo(stream.AsSpan(at + 7));
            at += total;
        }

        return stream;
    }

    /// <summary>The video track, checked against the profile and indexed.</summary>
    private static (Mp4VideoTrack Video, byte[] ParameterSets, (int, int)[] Units, int[] FirstUnit, int[] Keys,
        long[] Starts) ReadVideo(byte[] bytes, Track track, uint movieTimescale, string name,
            CancellationToken cancellationToken)
    {
        var entry = track.Entry;
        if (entry.Type != "avc1")
        {
            throw new NotSupportedException(
                $"'{name}''s pictures are '{entry.Type}', which is not read: only H.264 in an 'avc1' entry is.");
        }

        // A visual sample entry holds 78 bytes before its boxes; width and height are its words at 24 and 26.
        if (entry.End - entry.Body < 78)
        {
            throw new InvalidDataException($"'{name}''s video sample entry is too short.");
        }

        var width = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(entry.Body + 24));
        var height = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(entry.Body + 26));
        var configuration = One(Boxes(bytes, entry.Body + 78, entry.End, name).ToList(), "avcC",
            "the video sample entry", name);
        var (lengthSize, parameterSets) = ReadAvcConfiguration(bytes, configuration, name);
        if (width == 0 || height == 0)
        {
            throw new InvalidDataException($"'{name}''s video sample entry has no size.");
        }

        var count = track.Samples.Length;
        var order = Enumerable.Range(0, count).ToArray();
        var composition = track.Composition;
        Array.Sort(order, (left, right) => composition[left].CompareTo(composition[right]));
        for (var shown = 1; shown < count; shown++)
        {
            if (composition[order[shown]] == composition[order[shown - 1]])
            {
                throw new InvalidDataException($"'{name}' shows two pictures at the same time.");
            }
        }

        if (width == 0 || height == 0 || (long)width * height * 4 > Array.MaxLength)
        {
            throw new NotSupportedException($"'{name}''s pictures of {width} x {height} are not read.");
        }

        if (track.Timescale > int.MaxValue)
        {
            throw new NotSupportedException($"'{name}''s video time scale of {track.Timescale:N0} is not read.");
        }

        // With an edit the movie starts at its first picture; without one at time 0 (or the first picture, when that
        // comes earlier), the first picture showing from then on, so the pictures keep step with the sound.
        var first = composition[order[0]];
        var start = track.Edits.Count > 0 ? first : Math.Min(first, 0);
        var end = PresentationEnd(track, first, composition[order[^1]] + track.Durations[order[^1]], movieTimescale,
            name);
        var shownCount = order.Count(sample => composition[sample] < end);
        if (shownCount == 0)
        {
            throw new NotSupportedException($"'{name}''s last picture has no duration, so no picture shows.");
        }

        var starts = new long[shownCount + 1];
        for (var shown = 1; shown < shownCount; shown++)
        {
            starts[shown] = composition[order[shown]] - start;
        }

        starts[shownCount] = end - start;
        var keys = KeyPictures(track, composition, name).Where(key => key < shownCount).ToArray();
        var (units, firstUnit) = SplitUnits(bytes, track.Samples, lengthSize, name, cancellationToken);
        var video = new Mp4VideoTrack(entry.Type, width, height, track.Timescale);
        return (video, parameterSets, units, firstUnit, keys, starts);
    }

    /// <summary>The AVC configuration: the unit length size and the parameter sets as a start-coded stream.</summary>
    private static (int LengthSize, byte[] ParameterSets) ReadAvcConfiguration(byte[] bytes, Box box, string name)
    {
        var data = bytes.AsSpan(box.Body, box.End - box.Body);
        if (data.Length < 7 || data[0] != 1)
        {
            throw new InvalidDataException($"'{name}''s AVC configuration is not version 1.");
        }

        var lengthSize = (data[4] & 3) + 1;
        if (lengthSize == 3)
        {
            throw new InvalidDataException($"'{name}''s AVC configuration declares three-byte unit lengths.");
        }

        using var stream = new MemoryStream();
        var at = 5;
        foreach (var mask in (ReadOnlySpan<int>)[0x1F, 0xFF])
        {
            var sets = data[at] & mask;
            at++;
            if (sets == 0)
            {
                throw new InvalidDataException($"'{name}''s AVC configuration lacks a parameter set.");
            }

            for (var set = 0; set < sets; set++)
            {
                if (at + 2 > data.Length || at + 2 + BinaryPrimitives.ReadUInt16BigEndian(data[at..]) > data.Length)
                {
                    throw new InvalidDataException($"'{name}''s AVC configuration ends inside a parameter set.");
                }

                var length = BinaryPrimitives.ReadUInt16BigEndian(data[at..]);
                stream.Write(StartCode);
                stream.Write(data.Slice(at + 2, length));
                at += 2 + length;
            }

            if (mask == 0x1F && at >= data.Length)
            {
                throw new InvalidDataException($"'{name}''s AVC configuration ends before its picture parameter sets.");
            }
        }

        return (lengthSize, stream.ToArray());
    }

    /// <summary>
    ///     Where the presentation ends, in the video's time scale: the edit's end, else where the last picture shown
    ///     ends by its own duration. The edit must start at the first picture shown and run at normal speed; pictures
    ///     from its end on do not show.
    /// </summary>
    private static long PresentationEnd(Track track, long first, long lastEnd, uint movieTimescale, string name)
    {
        if (track.Edits.Count == 0)
        {
            return lastEnd;
        }

        if (track.Edits.Count > 1)
        {
            throw new NotSupportedException(
                $"'{name}''s video has {track.Edits.Count} edits; only a single one is read.");
        }

        var (segment, mediaTime, rate) = track.Edits[0];
        var end = mediaTime + ToMedia(segment, track.Timescale, movieTimescale);
        return rate == 0x10000 && mediaTime == first && end > first
            ? end
            : throw new NotSupportedException(
                $"'{name}''s video edit does not start at the first picture or does not run at normal speed.");
    }

    /// <summary>The sync samples whose group of pictures is closed; the first picture decoded must be one.</summary>
    private static int[] KeyPictures(Track track, long[] composition, string name)
    {
        var count = composition.Length;
        var laterMinimum = new long[count + 1];
        laterMinimum[count] = long.MaxValue;
        for (var sample = count - 1; sample >= 0; sample--)
        {
            laterMinimum[sample] = Math.Min(laterMinimum[sample + 1], composition[sample]);
        }

        List<int> keys = [];
        var earlierMaximum = long.MinValue;
        var sync = track.Sync;
        var next = 0;
        for (var sample = 0; sample < count; sample++)
        {
            var isSync = sync is null || (next < sync.Length && sync[next] == sample);
            if (sync is not null && isSync)
            {
                next++;
            }

            if (isSync && earlierMaximum < composition[sample] && laterMinimum[sample] == composition[sample])
            {
                keys.Add(sample);
            }

            earlierMaximum = Math.Max(earlierMaximum, composition[sample]);
        }

        if (keys.Count == 0 || keys[0] != 0)
        {
            throw new NotSupportedException($"'{name}''s first picture is not a key picture that shows first.");
        }

        return [.. keys];
    }

    /// <summary>Every sample's units, by its length fields; each unit must end inside its sample.</summary>
    private static ((int, int)[] Units, int[] FirstUnit) SplitUnits(byte[] bytes, (int Start, int Length)[] samples,
        int lengthSize, string name, CancellationToken cancellationToken)
    {
        List<(int, int)> units = [];
        var firstUnit = new int[samples.Length + 1];
        for (var sample = 0; sample < samples.Length; sample++)
        {
            if ((sample & 0xFF) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            firstUnit[sample] = units.Count;
            var (at, length) = samples[sample];
            var end = at + length;
            while (at < end)
            {
                if (end - at < lengthSize)
                {
                    throw new InvalidDataException($"'{name}''s picture {sample} ends inside a unit length.");
                }

                var unit = 0L;
                for (var digit = 0; digit < lengthSize; digit++)
                {
                    unit = (unit << 8) | bytes[at + digit];
                }

                at += lengthSize;
                if (unit == 0 || unit > end - at)
                {
                    throw new InvalidDataException($"'{name}''s picture {sample} has a unit of {unit:N0} bytes.");
                }

                units.Add((at, (int)unit));
                at += (int)unit;
            }
        }

        firstUnit[samples.Length] = units.Count;
        return ([.. units], firstUnit);
    }

    /// <summary>The sound track: AAC LC frames whose presentation the edit, or the sample durations, give.</summary>
    private static (Mp4Sound Sound, (int, int)[] Frames, (int, int, int) Adts) ReadSound(byte[] bytes, Track track,
        uint movieTimescale, string name)
    {
        var entry = track.Entry;
        var frames = track.Samples.Length;
        if (entry.Type != "mp4a")
        {
            return (Unavailable($"its sound is '{entry.Type}', which is not read: only AAC in an 'mp4a' entry is."),
                [], (0, 0, 0));
        }

        // A sound sample entry holds 28 bytes before its boxes; version 0 has no QuickTime fields after them.
        if (entry.End - entry.Body < 28 || BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(entry.Body + 8)) != 0)
        {
            return (Unavailable("its sound sample entry is not version 0."), [], (0, 0, 0));
        }

        var descriptor = One(Boxes(bytes, entry.Body + 28, entry.End, name).ToList(), "esds",
            "the sound sample entry", name);
        if (ReadAudioConfiguration(bytes, descriptor) is not { } configuration)
        {
            return (Unavailable("its sound's AAC configuration cannot be read."), [], (0, 0, 0));
        }

        var (objectIndication, objectType, frequencyIndex, channels, shortFrames, spectralReplication) = configuration;
        var reason = ProfileReason();
        var rate = reason is null ? SampleRates[frequencyIndex] : 0;
        if (reason is null && track.Timescale != rate)
        {
            reason = "its sound's time scale is not its sample rate.";
        }

        // The edit's length is in the movie's milliseconds, so it ends at most where the media does: the remaster's
        // 60,488 ms come to 2,667,520.8 sample frames, where its frames last 2,667,520.
        var decoded = (long)frames * 1024;
        var media = track.Durations.Sum();
        var (skip, kept) = (0L, media);
        if (reason is null && track.Edits.Count > 0)
        {
            var (segment, mediaTime, editRate) = track.Edits[0];
            (skip, kept) = (mediaTime, Math.Min(ToMedia(segment, track.Timescale, movieTimescale), media - mediaTime));
            if (track.Edits.Count > 1)
            {
                reason = "its sound has more than one edit.";
            }
            else if (editRate != 0x10000 || mediaTime < 0)
            {
                reason = "its sound's edit is empty or not at normal speed.";
            }
        }

        if (reason is null && (frames == 0 || kept <= 0 || skip + kept > decoded))
        {
            reason = "its sound's presentation is longer than its frames.";
        }

        return reason is not null
            ? (Unavailable(reason), [], (0, 0, 0))
            : (new Mp4Sound(rate, channels, frames, skip, kept, null), track.Samples,
                (objectType, frequencyIndex, channels));

        Mp4Sound Unavailable(string why) => new(0, 0, frames, 0, 0, $"'{name}': {why}");

        string? ProfileReason()
        {
            if (objectIndication is not (0x40 or 0x67))
            {
                return $"its sound's object type indication is {objectIndication}.";
            }

            if (objectType != 2)
            {
                return $"its sound is AAC object type {objectType}; only AAC LC (2) plays.";
            }

            if (frequencyIndex >= SampleRates.Length)
            {
                return "its sound's sample rate is not one of the indexed rates.";
            }

            if (channels is not (1 or 2))
            {
                return $"its sound has channel configuration {channels}; only mono and stereo play.";
            }

            if (shortFrames)
            {
                return "its sound has 960-sample frames; only 1,024-sample frames play.";
            }

            // ADTS carries no SBR signal, so FFmpeg would decode such a sound at twice the rate the file states.
            if (spectralReplication)
            {
                return "its sound signals spectral band replication (HE-AAC); only AAC LC plays.";
            }

            return track.Samples.Any(static frame => frame.Length > 8191 - 7)
                ? "a sound frame is too long for ADTS."
                : null;
        }
    }

    /// <summary>
    ///     The elementary stream descriptor's object type indication and the AudioSpecificConfig's object type,
    ///     sampling frequency index, channel configuration and frame length flag, and whether a backward-compatible
    ///     extension after it signals spectral band replication (14496-3, 1.6.2.1); null when the descriptors do not
    ///     hold them.
    /// </summary>
    private static (int Indication, int ObjectType, int FrequencyIndex, int Channels, bool ShortFrames, bool Sbr)?
        ReadAudioConfiguration(byte[] bytes, Box box)
    {
        if (box.End - box.Body < 4)
        {
            return null;
        }

        var data = bytes.AsSpan(box.Body + 4, box.End - box.Body - 4);
        var at = 0;
        if (!Descriptor(data, ref at, 3, out _) || at + 3 > data.Length)
        {
            return null;
        }

        // After the stream's id and flags: a dependency id, a URL (its length first), an OCR stream id.
        var flags = data[at + 2];
        at += 3 + ((flags & 0x80) != 0 ? 2 : 0);
        if ((flags & 0x40) != 0)
        {
            at += at < data.Length ? 1 + data[at] : data.Length;
        }

        at += (flags & 0x20) != 0 ? 2 : 0;

        if (!Descriptor(data, ref at, 4, out _) || at + 13 > data.Length)
        {
            return null;
        }

        var indication = data[at];
        at += 13;
        if (!Descriptor(data, ref at, 5, out var length) || length < 2 || at + 2 > data.Length)
        {
            return null;
        }

        var configuration = data.Slice(at, Math.Min(length, data.Length - at));
        var bit = 0;
        var objectType = Bits(configuration, ref bit, 5);
        var frequencyIndex = Bits(configuration, ref bit, 4);
        var channels = Bits(configuration, ref bit, 4);
        var shortFrames = Bits(configuration, ref bit, 1) == 1;
        // GASpecificConfig: a core coder's 14-bit delay when it depends on one, then the extension flag. (Read the
        // flag first: a compound assignment would take the cursor before the read moved it.)
        var dependsOnCore = Bits(configuration, ref bit, 1) == 1;
        bit += dependsOnCore ? 15 : 1;
        var sbr = false;
        if ((configuration.Length * 8) - bit >= 16 && Bits(configuration, ref bit, 11) == 0x2B7 &&
            Bits(configuration, ref bit, 5) == 5)
        {
            sbr = Bits(configuration, ref bit, 1) == 1;
        }

        return (indication, objectType, frequencyIndex, channels, shortFrames, sbr);
    }

    /// <summary>The next bits of a configuration, most significant first; 0 past its end.</summary>
    private static int Bits(ReadOnlySpan<byte> data, ref int bit, int count)
    {
        var value = 0;
        for (var index = 0; index < count; index++, bit++)
        {
            var at = bit >> 3;
            value = (value << 1) | (at < data.Length ? (data[at] >> (7 - (bit & 7))) & 1 : 0);
        }

        return value;
    }

    /// <summary>Reads an MPEG-4 descriptor's tag and size (14496-1, 8.3.3) and leaves the cursor on its body.</summary>
    private static bool Descriptor(ReadOnlySpan<byte> data, ref int at, int tag, out int length)
    {
        length = 0;
        if (at >= data.Length || data[at] != tag)
        {
            return false;
        }

        at++;
        for (var digit = 0; digit < 4; digit++)
        {
            if (at >= data.Length)
            {
                return false;
            }

            var next = data[at++];
            length = (length << 7) | (next & 0x7F);
            if ((next & 0x80) == 0)
            {
                return at + length <= data.Length;
            }
        }

        return false;
    }

    /// <summary>A track's handler, sample entry and sample tables.</summary>
    private static Track ReadTrack(byte[] bytes, Box trak, string name, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var media = One(Children(bytes, trak, name), "mdia", "a track", name);
        var mediaBoxes = Children(bytes, media, name);
        var handler = Handler(bytes, trak, name);
        var timescale = Timescale(bytes, One(mediaBoxes, "mdhd", "a media box", name), name);
        if (timescale == 0)
        {
            throw new InvalidDataException($"'{name}' has a track whose time scale is 0.");
        }

        var information = One(mediaBoxes, "minf", "a media box", name);
        var table = One(Children(bytes, information, name), "stbl", "a media information box", name);
        var tables = Children(bytes, table, name);
        var description = One(tables, "stsd", "a sample table", name);
        if (description.End - description.Body < 8 ||
            BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(description.Body + 4)) != 1)
        {
            throw new NotSupportedException($"'{name}' has a track with more than one sample description.");
        }

        var entry = One(Boxes(bytes, description.Body + 8, description.End, name).ToList(), null,
            "a sample description", name);
        var sizes = ReadSizes(bytes, One(tables, "stsz", "a sample table", name), name);
        var durations = ReadDurations(bytes, One(tables, "stts", "a sample table", name), sizes.Length, name);
        var offsets = Optional(tables, "ctts", name) is { } shifts
            ? ReadCompositionOffsets(bytes, shifts, sizes.Length, name)
            : new long[sizes.Length];
        var chunkBox = Optional(tables, "stco", name) ?? Optional(tables, "co64", name) ??
            throw new InvalidDataException($"'{name}' has a track without chunk offsets.");
        var samples = PlaceSamples(bytes, One(tables, "stsc", "a sample table", name),
            ReadChunks(bytes, chunkBox, name), sizes, name);
        var composition = new long[sizes.Length];
        var decodeTime = 0L;
        for (var sample = 0; sample < sizes.Length; sample++)
        {
            composition[sample] = decodeTime + offsets[sample];
            decodeTime += durations[sample];
        }

        var sync = Optional(tables, "stss", name) is { } syncBox ? ReadSync(bytes, syncBox, sizes.Length, name) : null;
        var edits = Optional(Children(bytes, trak, name), "edts", name) is { } edts
            ? ReadEdits(bytes, One(Children(bytes, edts, name), "elst", "an edit box", name), name)
            : [];
        return new Track(handler, timescale, entry, samples, durations, composition, sync, edits);
    }

    private static int[] ReadSizes(byte[] bytes, Box box, string name)
    {
        var data = Body(bytes, box, 12, name);
        var size = BinaryPrimitives.ReadUInt32BigEndian(data[4..]);
        var count = BinaryPrimitives.ReadUInt32BigEndian(data[8..]);
        // Every sample lies in the file, so a constant size bounds the count by the file's length.
        if (count == 0 || count > int.MaxValue / 4 || (size == 0 && data.Length < 12 + (4 * count)) ||
            (long)size * count > bytes.Length)
        {
            throw new InvalidDataException(
                $"'{name}' has a sample size table of {count:N0} samples that does not fit.");
        }

        var sizes = new int[count];
        for (var sample = 0; sample < sizes.Length; sample++)
        {
            var value = size != 0 ? size : BinaryPrimitives.ReadUInt32BigEndian(data[(12 + (4 * sample))..]);
            sizes[sample] = value <= int.MaxValue
                ? (int)value
                : throw new InvalidDataException($"'{name}' has a sample of {value:N0} bytes.");
        }

        return sizes;
    }

    private static long[] ReadDurations(byte[] bytes, Box box, int samples, string name)
    {
        var runs = RunTable(bytes, box, 8, name);
        var durations = new long[samples];
        var at = 0;
        foreach (var run in runs)
        {
            var count = BinaryPrimitives.ReadUInt32BigEndian(run);
            var value = BinaryPrimitives.ReadUInt32BigEndian(run.AsSpan(4));
            if (count > samples - at)
            {
                throw new InvalidDataException($"'{name}''s time-to-sample table holds more samples than the track.");
            }

            durations.AsSpan(at, (int)count).Fill(value);
            at += (int)count;
        }

        return at == samples
            ? durations
            : throw new InvalidDataException($"'{name}''s time-to-sample table holds {at:N0} of {samples:N0} samples.");
    }

    private static long[] ReadCompositionOffsets(byte[] bytes, Box box, int samples, string name)
    {
        var runs = RunTable(bytes, box, 8, name);
        var offsets = new long[samples];
        var at = 0;
        foreach (var run in runs)
        {
            // Version 0 declares the offset unsigned and version 1 signed; players read both signed.
            var count = BinaryPrimitives.ReadUInt32BigEndian(run);
            var value = BinaryPrimitives.ReadInt32BigEndian(run.AsSpan(4));
            if (count > samples - at)
            {
                throw new InvalidDataException(
                    $"'{name}''s composition offset table holds more samples than the track.");
            }

            offsets.AsSpan(at, (int)count).Fill(value);
            at += (int)count;
        }

        return at == samples
            ? offsets
            : throw new InvalidDataException(
                $"'{name}''s composition offset table holds {at:N0} of {samples:N0} samples.");
    }

    private static long[] ReadChunks(byte[] bytes, Box box, string name)
    {
        var width = box.Type == "co64" ? 8 : 4;
        return RunTable(bytes, box, width, name).Select(entry => width == 8
            ? (long)BinaryPrimitives.ReadUInt64BigEndian(entry)
            : BinaryPrimitives.ReadUInt32BigEndian(entry)).ToArray();
    }

    /// <summary>Each sample's place in the file: the sample-to-chunk runs over the chunk offsets and sizes.</summary>
    private static (int, int)[] PlaceSamples(byte[] bytes, Box box, long[] chunks, int[] sizes, string name)
    {
        var runs = RunTable(bytes, box, 12, name).Select(static entry => (
            First: BinaryPrimitives.ReadUInt32BigEndian(entry),
            Count: BinaryPrimitives.ReadUInt32BigEndian(entry.AsSpan(4)),
            Description: BinaryPrimitives.ReadUInt32BigEndian(entry.AsSpan(8)))).ToList();
        if (runs.Count == 0 || runs[0].First != 1)
        {
            throw new InvalidDataException($"'{name}''s sample-to-chunk table does not start at the first chunk.");
        }

        var samples = new (int, int)[sizes.Length];
        var sample = 0;
        for (var run = 0; run < runs.Count; run++)
        {
            var last = run + 1 < runs.Count ? runs[run + 1].First - 1 : (uint)chunks.Length;
            if (runs[run].Description != 1 || last < runs[run].First || last > chunks.Length)
            {
                throw new InvalidDataException($"'{name}''s sample-to-chunk table is out of order.");
            }

            for (var chunk = runs[run].First; chunk <= last; chunk++)
            {
                var at = chunks[chunk - 1];
                for (var index = 0; index < runs[run].Count; index++)
                {
                    if (sample == sizes.Length || at < 0 || at + sizes[sample] > bytes.Length)
                    {
                        throw new InvalidDataException($"'{name}''s samples do not fit its chunks or the file.");
                    }

                    samples[sample] = ((int)at, sizes[sample]);
                    at += sizes[sample];
                    sample++;
                }
            }
        }

        return sample == sizes.Length
            ? samples
            : throw new InvalidDataException($"'{name}''s chunks hold {sample:N0} of {sizes.Length:N0} samples.");
    }

    private static int[] ReadSync(byte[] bytes, Box box, int samples, string name)
    {
        var numbers = RunTable(bytes, box, 4, name).Select(static entry => BinaryPrimitives.ReadUInt32BigEndian(entry))
            .ToArray();
        for (var at = 0; at < numbers.Length; at++)
        {
            if (numbers[at] == 0 || numbers[at] > samples || (at > 0 && numbers[at] <= numbers[at - 1]))
            {
                throw new InvalidDataException($"'{name}''s sync sample table is out of order or range.");
            }
        }

        return numbers.Select(static number => (int)number - 1).ToArray();
    }

    private static List<(long Segment, long MediaTime, int Rate)> ReadEdits(byte[] bytes, Box box, string name)
    {
        var version = FullBoxVersion(bytes, box);
        return RunTable(bytes, box, version == 1 ? 20 : 12, name).Select(entry => version == 1
            ? ((long)BinaryPrimitives.ReadUInt64BigEndian(entry), BinaryPrimitives.ReadInt64BigEndian(entry.AsSpan(8)),
                BinaryPrimitives.ReadInt32BigEndian(entry.AsSpan(16)))
            : (BinaryPrimitives.ReadUInt32BigEndian(entry), BinaryPrimitives.ReadInt32BigEndian(entry.AsSpan(4)),
                BinaryPrimitives.ReadInt32BigEndian(entry.AsSpan(8)))).ToList();
    }

    /// <summary>A full box's entries after its entry count, each of a fixed width.</summary>
    private static List<byte[]> RunTable(byte[] bytes, Box box, int width, string name)
    {
        var data = Body(bytes, box, 8, name);
        var count = BinaryPrimitives.ReadUInt32BigEndian(data[4..]);
        if (count > (data.Length - 8) / width)
        {
            throw new InvalidDataException($"'{name}''s '{box.Type}' table of {count:N0} entries does not fit.");
        }

        var entries = new List<byte[]>((int)count);
        for (var entry = 0; entry < count; entry++)
        {
            entries.Add(data.Slice(8 + (entry * width), width).ToArray());
        }

        return entries;
    }

    /// <summary>A segment duration in the movie's time scale, in the media's, rounded up.</summary>
    private static long ToMedia(long segment, uint mediaTimescale, uint movieTimescale)
    {
        var scaled = (((Int128)segment * mediaTimescale) + movieTimescale - 1) / movieTimescale;
        return scaled <= long.MaxValue / 2 ? (long)scaled : long.MaxValue / 2;
    }

    /// <summary>A track's handler type, from its media box's handler box; empty when that box is too short.</summary>
    private static string Handler(byte[] bytes, Box trak, string name)
    {
        var handler = One(Children(bytes, One(Children(bytes, trak, name), "mdia", "a track", name), name), "hdlr",
            "a media box", name);
        return handler.End - handler.Body >= 12 ? Ascii(bytes, handler.Body + 8) : string.Empty;
    }

    /// <summary>A movie or media header's time scale, after two times of 4 bytes (version 0) or 8 (1).</summary>
    private static uint Timescale(byte[] bytes, Box header, string name)
    {
        var at = FullBoxVersion(bytes, header) == 1 ? 20 : 12;
        return BinaryPrimitives.ReadUInt32BigEndian(Body(bytes, header, at + 4, name)[at..]);
    }

    private static ReadOnlySpan<byte> Body(byte[] bytes, Box box, int minimum, string name) =>
        box.End - box.Body >= minimum
            ? bytes.AsSpan(box.Body, box.End - box.Body)
            : throw new InvalidDataException($"'{name}''s '{box.Type}' box is too short.");

    private static int FullBoxVersion(byte[] bytes, Box box) =>
        box.End - box.Body >= 4 ? bytes[box.Body] : throw new InvalidDataException($"A '{box.Type}' box is empty.");

    private static List<Box> Children(byte[] bytes, Box parent, string name) =>
        Boxes(bytes, parent.Body, parent.End, name).ToList();

    /// <summary>The single box of a type (any type when <paramref name="type" /> is null).</summary>
    private static Box One(List<Box> boxes, string? type, string where, string name)
    {
        var found = boxes.Where(box => type is null || box.Type == type).ToList();
        return found.Count == 1
            ? found[0]
            : throw new InvalidDataException(
                $"'{name}' has {found.Count} '{type ?? "entry"}' boxes in {where} where one belongs.");
    }

    private static Box? Optional(List<Box> boxes, string type, string name)
    {
        var found = boxes.Where(box => box.Type == type).ToList();
        return found.Count switch
        {
            0 => null,
            1 => found[0],
            _ => throw new InvalidDataException($"'{name}' has {found.Count} '{type}' boxes where one belongs.")
        };
    }

    /// <summary>The boxes between two offsets; each must end inside them.</summary>
    private static IEnumerable<Box> Boxes(byte[] bytes, int start, int end, string name)
    {
        var at = (long)start;
        while (at < end)
        {
            if (end - at < 8)
            {
                throw new InvalidDataException($"'{name}' ends inside a box header at {at:N0}.");
            }

            var size = (long)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan((int)at));
            var header = 8;
            if (size == 1)
            {
                if (end - at < 16)
                {
                    throw new InvalidDataException($"'{name}' ends inside a box header at {at:N0}.");
                }

                var large = BinaryPrimitives.ReadUInt64BigEndian(bytes.AsSpan((int)at + 8));
                size = large <= long.MaxValue ? (long)large : long.MaxValue;
                header = 16;
            }
            else if (size == 0)
            {
                size = end - at;
            }

            if (size < header || size > end - at)
            {
                throw new InvalidDataException($"'{name}''s box at {at:N0} does not fit: {size:N0} bytes.");
            }

            yield return new Box(Ascii(bytes, (int)at + 4), (int)at + header, (int)(at + size));
            at += size;
        }
    }

    private static string Ascii(byte[] bytes, int at) => Encoding.Latin1.GetString(bytes, at, 4);

    /// <summary>A box: its type, the offset of its body and its end.</summary>
    private readonly record struct Box(string Type, int Body, int End);

    /// <summary>A track as its tables give it.</summary>
    private sealed record Track(
        string Handler,
        uint Timescale,
        Box Entry,
        (int Start, int Length)[] Samples,
        long[] Durations,
        long[] Composition,
        int[]? Sync,
        List<(long Segment, long MediaTime, int Rate)> Edits);
}

/// <summary>An MP4 file's video track.</summary>
/// <param name="Codec">The sample entry type: <c>avc1</c>.</param>
/// <param name="Width">The stored width.</param>
/// <param name="Height">The stored height.</param>
/// <param name="Timescale">The media's units a second.</param>
internal sealed record Mp4VideoTrack(string Codec, int Width, int Height, uint Timescale);

/// <summary>An MP4 file's first sound track.</summary>
/// <param name="SampleRate">Sample frames a second; 0 when the sound does not play.</param>
/// <param name="Channels">One or two; 0 when the sound does not play.</param>
/// <param name="FrameCount">The AAC frames, each 1,024 sample frames when decoded.</param>
/// <param name="SkipFrames">The decoded sample frames the edit skips at the start.</param>
/// <param name="SampleFrames">The sample frames the sound plays.</param>
/// <param name="UnavailableReason">Why the sound does not play, or null when it does.</param>
internal sealed record Mp4Sound(
    int SampleRate,
    int Channels,
    int FrameCount,
    long SkipFrames,
    long SampleFrames,
    string? UnavailableReason)
{
    /// <summary>How long the sound plays, in seconds.</summary>
    internal double DurationSeconds => SampleRate == 0 ? 0 : (double)SampleFrames / SampleRate;
}

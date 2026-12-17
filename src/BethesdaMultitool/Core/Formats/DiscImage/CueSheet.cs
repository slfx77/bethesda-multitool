// Ported from NeversoftMultitool, src/NeversoftMultitool/Core/Formats/DiscImage/
// CueSheet.cs at commit 314bc9e0 (2026-08-14).

namespace BethesdaMultitool.Core.Formats.DiscImage;

/// <summary>
///     Minimal cue sheet parser: <c>FILE</c>/<c>TRACK</c>/<c>INDEX</c> statements, one or more
///     BINARY files (redump-style one-file-per-track and single-file layouts) and tracks kept as sound files.
/// </summary>
internal sealed class CueSheet
{
    private CueSheet(IReadOnlyList<CueTrack> tracks)
    {
        Tracks = tracks;
    }

    public IReadOnlyList<CueTrack> Tracks { get; }

    public static CueSheet Parse(string cuePath)
    {
        return Parse(File.ReadAllLines(cuePath), Path.GetDirectoryName(cuePath) ?? "");
    }

    public static CueSheet Parse(IReadOnlyList<string> lines, string baseDirectory)
    {
        var tracks = new List<CueTrack>();
        string? currentFile = null;
        long currentFileLength = 0;
        var sectors = true;
        int? trackNumber = null;
        string? trackType = null;
        long index01 = 0;
        var haveIndex01 = false;

        void FlushTrack()
        {
            if (trackNumber == null || trackType == null || currentFile == null)
            {
                return;
            }

            tracks.Add(new CueTrack(
                trackNumber.Value,
                trackType,
                currentFile,
                currentFileLength,
                SectorSizeFor(trackType),
                haveIndex01 ? index01 : 0,
                sectors));
            trackNumber = null;
            trackType = null;
            index01 = 0;
            haveIndex01 = false;
        }

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (line.Length == 0)
            {
                continue;
            }

            if (line.StartsWith("FILE ", StringComparison.OrdinalIgnoreCase))
            {
                FlushTrack();
                var fileStatement = line[5..].Trim();
                var name = ExtractQuoted(fileStatement);
                if (fileStatement.StartsWith('"') && name == null)
                {
                    throw new InvalidDataException(
                        $"Invalid cue FILE statement: unterminated quoted filename in '{line}'.");
                }

                name ??= fileStatement.Split(' ')[0];
                currentFile = Path.Combine(baseDirectory, name);
                currentFileLength = File.Exists(currentFile) ? new FileInfo(currentFile).Length : 0;
                sectors = !IsSoundFile(fileStatement);
            }
            else if (line.StartsWith("TRACK ", StringComparison.OrdinalIgnoreCase))
            {
                FlushTrack();
                var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 3 && int.TryParse(parts[1], out var number))
                {
                    trackNumber = number;
                    trackType = parts[2];
                }
            }
            else if (line.StartsWith("INDEX ", StringComparison.OrdinalIgnoreCase))
            {
                var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length >= 3 && parts[1] == "01")
                {
                    index01 = ParseMsfFrames(parts[2]);
                    haveIndex01 = true;
                }
            }
        }

        FlushTrack();

        if (tracks.Count == 0)
        {
            throw new InvalidDataException("Cue sheet contains no tracks.");
        }

        return new CueSheet(tracks);
    }

    /// <summary>
    ///     Each track's region for the sector source, with its number. Files stack sequentially in LBA space (redump
    ///     layout); the first data track starts at LBA 0. Tracks that share one file (Redguard's
    ///     <c>REDGUARD.bin</c>: the data track and six of music) divide it at their INDEX 01 times, the first from the
    ///     file's first sector and the last to its end, so a pregap belongs to the track before it, where a CD player
    ///     plays it. A track whose FILE is a sound file of its own (Battlespire's <c>Track02.ogg</c>) holds no
    ///     sectors and has no region.
    /// </summary>
    /// <exception cref="InvalidDataException">A track starts before the one ahead of it or past the file.</exception>
    public List<(int Number, DiscTrackRegion Region)> BuildRegions()
    {
        var regions = new List<(int Number, DiscTrackRegion Region)>();
        long lba = 0;
        foreach (var file in Tracks.Where(track => track.IsSectorData && track.FileLength > 0)
                     .GroupBy(track => track.FilePath, StringComparer.OrdinalIgnoreCase))
        {
            var tracks = file.ToList();
            long offset = 0;
            for (var index = 0; index < tracks.Count; index++)
            {
                var track = tracks[index];
                var left = (track.FileLength - offset) / track.SectorSize;
                var count = index + 1 == tracks.Count
                    ? left
                    : tracks[index + 1].Index01Frames - (index == 0 ? 0 : track.Index01Frames);
                if (count < 0 || count > left)
                {
                    throw new InvalidDataException(
                        $"Cue track {track.Number} spans {count} sectors where its file holds {left}.");
                }

                regions.Add((track.Number, new DiscTrackRegion(lba, count, track.FilePath, offset, track.SectorSize,
                    track.IsAudio)));
                lba += count;
                offset += count * track.SectorSize;
            }
        }

        return regions;
    }

    /// <summary>Whether a FILE statement's type, its last word, names a sound file and not sectors.</summary>
    private static bool IsSoundFile(string fileStatement)
    {
        var type = fileStatement[(fileStatement.LastIndexOfAny([' ', '\t', '"']) + 1)..];
        return type.ToUpperInvariant() is "MP3" or "WAVE" or "AIFF" or "FLAC" or "OGG";
    }

    private static int SectorSizeFor(string trackType)
    {
        return trackType.ToUpperInvariant() switch
        {
            "MODE1/2048" => 2048,
            "MODE2/2336" => 2336,
            _ => 2352 // MODE1/2352, MODE2/2352, AUDIO, CDG…
        };
    }

    private static string? ExtractQuoted(string line)
    {
        var first = line.IndexOf('"');
        if (first < 0)
        {
            return null;
        }

        var second = line.IndexOf('"', first + 1);
        return second < 0 ? null : line.Substring(first + 1, second - first - 1);
    }

    private static long ParseMsfFrames(string msf)
    {
        var parts = msf.Split(':');
        if (parts.Length != 3 ||
            !int.TryParse(parts[0], out var m) ||
            !int.TryParse(parts[1], out var s) ||
            !int.TryParse(parts[2], out var f) ||
            m < 0 ||
            s is < 0 or >= 60 ||
            f is < 0 or >= 75)
        {
            throw new InvalidDataException($"Invalid cue INDEX 01 timestamp '{msf}'.");
        }

        return (m * 60L + s) * 75 + f;
    }
}

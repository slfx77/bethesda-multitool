using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.SaveGame;

/// <summary>
///     The header and plugin lists of a Skyrim save (<c>TESV_SAVEGAME</c>: the original release writes version 9,
///     Special Edition version 12) or a Fallout 4 save (<c>FO4_SAVEGAME</c>, version 15). LITTLE-endian throughout; a
///     string is a uint16 length and Windows-1252 bytes.
///     <para>
///         Layout: magic, uint32 header size, then the header: version, save number, player name, level, location,
///         played time (text), race EditorID, uint16 sex, float experience and the experience for the next level, a
///         FILETIME, screenshot width and height, and on Skyrim version 12 a uint16 compression type. The screenshot
///         follows (RGB on Skyrim version 9, RGBA on version 12 and on Fallout 4), then the form version (Fallout 4:
///         and the game version string), a uint32 plugin-info size, a uint8 plugin count with the plugin names, and a
///         uint16 light-plugin count with their names when the plugin-info size leaves room for them. On Skyrim
///         version 12 everything after the screenshot is a body stored as uint32 uncompressed and compressed lengths
///         and a raw LZ4 block (compression type 2).
///     </para>
///     <para>
///         Measured December 9, 2026 on 218 saves on this machine (15 original Skyrim, 146 in Special Edition's folder:
///         112 version 12 with an LZ4 body and 34 version 9; 57 Fallout 4): every header ends at its declared size,
///         every LZ4 body ends at the file's last byte and decodes to exactly its declared length, and every plugin
///         block ends at its declared size. Only compression type 2 occurs; another type is named and its body is not
///         read. The played-time text matches the hours and minutes in the game's own save file names
///         (<c>008.12.35</c> beside <c>_000812_</c>); Fallout 4 stores it doubled (<c>0d.6h.24m.0 days.6 hours.24
///         minutes</c>) and it is shown as stored. The FILETIME is UTC: on all 218 saves it lies within 52 seconds of
///         the file's modification time taken as UTC (and it equals the clock time in the file name), so it is shown
///         with "UTC" and not converted.
///     </para>
/// </summary>
internal static class PluginSaveHeaderFields
{
    private const int LzCompression = 2;
    private const int MaxBodyBytes = 512 * 1024 * 1024;

    private static ReadOnlySpan<byte> SkyrimMagic => "TESV_SAVEGAME"u8;
    private static ReadOnlySpan<byte> Fallout4Magic => "FO4_SAVEGAME"u8;

    /// <summary>The longest signature this reader recognizes, in bytes.</summary>
    public const int SignatureLength = 13;

    public static bool HasSignature(ReadOnlySpan<byte> prefix) =>
        prefix.StartsWith(SkyrimMagic) || prefix.StartsWith(Fallout4Magic);

    /// <summary>
    ///     The Saves folder the game keeps under My Games for the install that holds <paramref name="pluginPath" />
    ///     (a master in the install's Data folder, or the Data folder itself). The install's program names the edition:
    ///     SkyrimSE.exe writes to "Skyrim Special Edition", TESV.exe to "Skyrim", Fallout4.exe to "Fallout4" (the Steam
    ///     names; other stores' folder names were not measured). Null when nothing matches or the folder is missing.
    /// </summary>
    public static string? FindSaveFolder(BethesdaGame game, string pluginPath, string myDocuments)
    {
        if (game is not (BethesdaGame.Skyrim or BethesdaGame.Fallout4) || string.IsNullOrEmpty(pluginPath) ||
            string.IsNullOrEmpty(myDocuments))
        {
            return null;
        }

        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(pluginPath));
        var data = Directory.Exists(full) ? full : Path.GetDirectoryName(full);
        if (data is null || !Path.GetFileName(data).Equals("Data", StringComparison.OrdinalIgnoreCase) ||
            Path.GetDirectoryName(data) is not { } install)
        {
            return null;
        }

        var folder = game switch
        {
            BethesdaGame.Skyrim when File.Exists(Path.Combine(install, "SkyrimSE.exe")) => "Skyrim Special Edition",
            BethesdaGame.Skyrim when File.Exists(Path.Combine(install, "TESV.exe")) => "Skyrim",
            BethesdaGame.Fallout4 when File.Exists(Path.Combine(install, "Fallout4.exe")) => "Fallout4",
            _ => null
        };
        if (folder is null)
        {
            return null;
        }

        var saves = Path.Combine(myDocuments, "My Games", folder, "Saves");
        return Directory.Exists(saves) ? saves : null;
    }

    /// <summary>The saves directly in <paramref name="saveFolder" />: .ess for Skyrim, .fos for Fallout 4.</summary>
    public static IEnumerable<string> EnumeratePaths(BethesdaGame game, string saveFolder)
    {
        var extension = game switch
        {
            BethesdaGame.Skyrim => ".ess",
            BethesdaGame.Fallout4 => ".fos",
            _ => null
        };
        if (extension is null || !Directory.Exists(saveFolder))
        {
            return [];
        }

        // The script extenders' co-saves (.skse, .f4se) sit beside the saves under other extensions.
        return Directory.EnumerateFiles(saveFolder, "*" + extension, SearchOption.TopDirectoryOnly)
            .Where(path => Path.GetExtension(path).Equals(extension, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The save's fields, or null when the file does not begin with either signature.</summary>
    /// <exception cref="InvalidDataException">The file is truncated or a length runs past its end.</exception>
    public static ClassicSaveDetails? TryRead(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        var bytes = File.ReadAllBytes(path);
        var isSkyrim = bytes.AsSpan().StartsWith(SkyrimMagic);
        if (!isSkyrim && !bytes.AsSpan().StartsWith(Fallout4Magic))
        {
            return null;
        }

        var reader = new Reader(bytes, isSkyrim ? SkyrimMagic.Length : Fallout4Magic.Length);
        var headerSize = reader.UInt32();
        var headerStart = reader.Position;
        var version = reader.UInt32();
        var saveNumber = reader.UInt32();
        var name = reader.Text();
        var level = reader.UInt32();
        var location = reader.Text();
        var playedTime = reader.Text();
        var race = reader.Text();
        var sex = reader.UInt16();
        var experience = reader.Single();
        var nextLevel = reader.Single();
        var fileTime = reader.Int64();
        var width = reader.UInt32();
        var height = reader.UInt32();
        int? compression = isSkyrim && version >= 12 ? reader.UInt16() : null;
        if (reader.Position != headerStart + headerSize)
        {
            throw new InvalidDataException(
                $"Save header of '{path}' declares {headerSize} bytes, but its fields take " +
                $"{reader.Position - headerStart}.");
        }

        var game = isSkyrim ? BethesdaGame.Skyrim : BethesdaGame.Fallout4;
        var rgb = isSkyrim && version < 12;
        var fields = new List<ClassicSaveField>
        {
            new("Save", "Format", FormattableString.Invariant(
                $"{(isSkyrim ? "TESV_SAVEGAME" : "FO4_SAVEGAME")} version {version}")),
            new("Save", "Number", Number(saveNumber)),
            new("Save", "Saved", SavedTime(fileTime)),
            new("Save", "Played time", playedTime),
            new("Character", "Name", name),
            new("Character", "Level", Number(level)),
            new("Character", "Race", race),
            new("Character", "Sex", sex switch { 0 => "Male", 1 => "Female", _ => Number(sex) }),
            new("Character", "Experience", FormattableString.Invariant($"{experience:0.##} / {nextLevel:0.##}")),
            new("Location", "Location", location),
            new("Screenshot", "Size", FormattableString.Invariant($"{width} × {height}")),
            new("Screenshot", "Pixels", rgb ? "RGB" : "RGBA")
        };

        var shotBytes = (long)width * height * (rgb ? 3 : 4);
        reader.Skip(shotBytes);
        Reader body;
        if (compression is { } type)
        {
            fields.Add(new("Save", "Compression", type == LzCompression
                ? "LZ4"
                : FormattableString.Invariant($"{type} (not read)")));
            if (type != LzCompression)
            {
                return new ClassicSaveDetails(game, path, fields);
            }

            var uncompressed = reader.UInt32();
            var compressed = reader.UInt32();
            if (uncompressed > MaxBodyBytes)
            {
                throw new InvalidDataException($"Save body of '{path}' declares {uncompressed} bytes.");
            }

            // The compressed length is checked against the file before the output buffer is allocated.
            var block = reader.Take(compressed);
            var output = new byte[uncompressed];
            var written = Lz4BlockDecoder.DecodeBlock(block, output);
            if (written != uncompressed)
            {
                throw new InvalidDataException(
                    $"Save body of '{path}' decoded to {written} bytes, not the declared {uncompressed}.");
            }

            body = new Reader(output, 0);
        }
        else
        {
            body = reader;
        }

        fields.Add(new("Save", "Form version", Number(body.Byte())));
        if (!isSkyrim)
        {
            fields.Add(new("Save", "Game version", body.Text()));
        }

        var pluginInfoSize = body.UInt32();
        var pluginStart = body.Position;
        var count = body.Byte();
        for (var index = 0; index < count; index++)
        {
            fields.Add(new("Plugins", index.ToString("X2", CultureInfo.InvariantCulture), body.Text(),
                IsSourceName: true));
        }

        if (body.Position - pluginStart < pluginInfoSize)
        {
            var lightCount = body.UInt16();
            for (var index = 0; index < lightCount; index++)
            {
                fields.Add(new("Light plugins", FormattableString.Invariant($"FE {index:X3}"), body.Text(),
                    IsSourceName: true));
            }
        }

        if (body.Position - pluginStart != pluginInfoSize)
        {
            throw new InvalidDataException(
                $"Plugin lists of '{path}' declare {pluginInfoSize} bytes but take {body.Position - pluginStart}.");
        }

        return new ClassicSaveDetails(game, path, fields);
    }

    private static string Number(long value) => value.ToString("N0", CultureInfo.InvariantCulture);

    private static string SavedTime(long fileTime)
    {
        if (fileTime <= 0 || fileTime > DateTime.MaxValue.Ticks - new DateTime(1601, 1, 1).Ticks)
        {
            return Number(fileTime);
        }

        // A FILETIME is UTC (measured against the files' modification times): shown as stored, named UTC.
        return new DateTime(1601, 1, 1).AddTicks(fileTime)
            .ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " UTC";
    }

    private sealed class Reader(byte[] bytes, int position)
    {
        public int Position { get; private set; } = position;

        private ReadOnlySpan<byte> Next(long count)
        {
            if (count < 0 || Position + count > bytes.Length)
            {
                throw new InvalidDataException(
                    $"Save data ends at byte {bytes.Length}; {count} more were needed at {Position}.");
            }

            var span = bytes.AsSpan(Position, (int)count);
            Position += (int)count;
            return span;
        }

        public void Skip(long count) => Next(count);

        public ReadOnlySpan<byte> Take(long count) => Next(count);

        public byte Byte() => Next(1)[0];

        public ushort UInt16() => BinaryPrimitives.ReadUInt16LittleEndian(Next(2));

        public uint UInt32() => BinaryPrimitives.ReadUInt32LittleEndian(Next(4));

        public long Int64() => BinaryPrimitives.ReadInt64LittleEndian(Next(8));

        public float Single() => BinaryPrimitives.ReadSingleLittleEndian(Next(4));

        public string Text() => EsmStringUtils.DecodeGameText(Next(UInt16()));
    }
}

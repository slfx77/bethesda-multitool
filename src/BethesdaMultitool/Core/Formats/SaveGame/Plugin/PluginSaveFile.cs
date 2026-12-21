using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.SaveGame.Plugin;

/// <summary>
///     A Skyrim save (<c>TESV_SAVEGAME</c>: the original release writes version 9, Special Edition version 12) or a
///     Fallout 4 save (<c>FO4_SAVEGAME</c>, version 15): its header, its picture and its plugin lists.
///     <see cref="PluginSaveContents" /> reads what follows them.
///     <para>
///         Layout: magic, uint32 header size and the header (<see cref="PluginSaveHeader" />), the picture (RGB on
///         Skyrim version 9, RGBA on version 12 and on Fallout 4), then the form version (Fallout 4: and the game
///         version string), a uint32 plugin-info size, a uint8 plugin count with the plugin names, and a uint16
///         light-plugin count with their names when the plugin-info size leaves room for them. On Skyrim version 12
///         everything after the picture is a body stored as uint32 uncompressed and compressed lengths and a raw LZ4
///         block (compression type 2).
///     </para>
///     <para>
///         Measured December 9, 2026 on 218 saves on this machine (15 original Skyrim, 146 in Special Edition's folder:
///         112 version 12 with an LZ4 body and 34 version 9; 57 Fallout 4): every header ends at its declared size,
///         every LZ4 body ends at the file's last byte and decodes to exactly its declared length, and every plugin
///         block ends at its declared size. Only compression type 2 occurs; a body of another type is not read.
///     </para>
/// </summary>
internal sealed class PluginSaveFile
{
    private const int LzCompression = 2;
    private const int MaxBodyBytes = 512 * 1024 * 1024;

    /// <summary>The longest signature this reader recognizes, in bytes.</summary>
    public const int SignatureLength = 13;

    private readonly byte[] _bytes;
    private readonly (int Start, int Length) _picture;

    private PluginSaveFile(string path, byte[] bytes, bool isSkyrim)
    {
        (SourcePath, _bytes) = (path, bytes);
        Game = isSkyrim ? BethesdaGame.Skyrim : BethesdaGame.Fallout4;
        var reader = new PluginSaveReader(bytes, isSkyrim ? SkyrimMagic.Length : Fallout4Magic.Length);
        Header = PluginSaveHeader.Read(reader, isSkyrim, path);
        _picture = (reader.Position, (int)Math.Min(int.MaxValue,
            (long)Header.ScreenshotWidth * Header.ScreenshotHeight * PictureChannels));
        reader.Take(_picture.Length);
        if (ReadBody(reader) is not { } body)
        {
            return;
        }

        (Body, FormVersion) = (body.Bytes, body.Reader.Byte());
        BodyShift = body.Shift;
        GameVersion = isSkyrim ? null : body.Reader.Text();
        (Plugins, LightPlugins) = ReadPlugins(body.Reader, path);
        ContentsStart = body.Reader.Position;
    }

    private static ReadOnlySpan<byte> SkyrimMagic => "TESV_SAVEGAME"u8;
    private static ReadOnlySpan<byte> Fallout4Magic => "FO4_SAVEGAME"u8;

    public BethesdaGame Game { get; }

    public string SourcePath { get; }

    public PluginSaveHeader Header { get; }

    /// <summary>How many bytes a pixel of the picture takes.</summary>
    public int PictureChannels => Game == BethesdaGame.Skyrim && Header.Version < 12 ? 3 : 4;

    /// <summary>The record version the save was written with; null when the body could not be read.</summary>
    public byte? FormVersion { get; }

    /// <summary>The program version a Fallout 4 save names.</summary>
    public string? GameVersion { get; }

    public IReadOnlyList<string> Plugins { get; } = [];

    /// <summary>The light plugins, in the order of their load index behind 0xFE.</summary>
    public IReadOnlyList<string> LightPlugins { get; } = [];

    /// <summary>The bytes that hold the lists and everything after them, decompressed; null when not readable.</summary>
    internal byte[]? Body { get; }

    /// <summary>Where the contents begin in <see cref="Body" />.</summary>
    internal int ContentsStart { get; }

    /// <summary>What a stored offset has to lose to be one into <see cref="Body" />.</summary>
    internal int BodyShift { get; }

    public static bool HasSignature(ReadOnlySpan<byte> prefix) =>
        prefix.StartsWith(SkyrimMagic) || prefix.StartsWith(Fallout4Magic);

    /// <summary>Reads the save, or gives null when the file does not begin with either signature.</summary>
    /// <exception cref="InvalidDataException">The file is truncated or a length runs past its end.</exception>
    public static PluginSaveFile? TryRead(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        using (var input = File.OpenRead(path))
        {
            Span<byte> prefix = stackalloc byte[SignatureLength];
            var count = input.ReadAtLeast(prefix, prefix.Length, throwOnEndOfStream: false);
            if (!HasSignature(prefix[..count]))
            {
                return null;
            }
        }

        var bytes = File.ReadAllBytes(path);
        return HasSignature(bytes) ? new PluginSaveFile(path, bytes, bytes.AsSpan().StartsWith(SkyrimMagic)) : null;
    }

    /// <summary>The picture the save carries.</summary>
    public SaveScreenshot? ReadScreenshot() =>
        Header.ReadScreenshot(_bytes.AsSpan(_picture.Start, _picture.Length), PictureChannels);

    private (byte[] Bytes, PluginSaveReader Reader, int Shift)? ReadBody(PluginSaveReader reader)
    {
        if (Header.Compression is not { } type)
        {
            return (_bytes, reader, 0);
        }

        if (type != LzCompression)
        {
            return null;
        }

        // The stored offsets count the body from here, as if it stood in the file decompressed.
        var shift = reader.Position;
        var (uncompressed, compressed) = (reader.UInt32(), reader.UInt32());
        if (uncompressed > MaxBodyBytes)
        {
            throw new InvalidDataException($"Save body of '{SourcePath}' declares {uncompressed} bytes.");
        }

        // The compressed length is checked against the file before the output buffer is allocated.
        var block = reader.Take(compressed);
        var output = new byte[uncompressed];
        var written = Lz4BlockDecoder.DecodeBlock(block, output);
        return written == uncompressed
            ? (output, new PluginSaveReader(output), shift)
            : throw new InvalidDataException(
                $"Save body of '{SourcePath}' decoded to {written} bytes, not the declared {uncompressed}.");
    }

    private static (List<string> Full, List<string> Light) ReadPlugins(PluginSaveReader reader, string path)
    {
        var size = reader.UInt32();
        var start = reader.Position;
        var full = reader.List(reader.Byte(), item => item.Text());
        var light = reader.Position - start < size ? reader.List(reader.UInt16(), item => item.Text()) : [];
        return reader.Position - start == size
            ? (full, light)
            : throw new InvalidDataException(
                $"Plugin lists of '{path}' declare {size} bytes but take {reader.Position - start}.");
    }
}

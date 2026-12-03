using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Formats.Tactics;

/// <summary>
///     The portrait BOS.exe's speech window draws beside a Windowed line (TAC-SPEAKER-PICTURE,
///     TestOutput/matrix-plan-20261116/TAC-SPEAKER-PICTURE read sections 1 to 5). The window (<c>WSpeech</c>,
///     constructor <c>FUN_004cf4b0</c>) holds one <c>WPortrait</c> widget, 75 x 100 at (145, 12) of the 1,024 x 128
///     window (<c>FUN_004bbb30</c>, stored at window +0x148); each line hands it the speaking unit
///     (<c>FUN_004cfe00</c> calls <c>FUN_004bc020</c> at <c>0x4cffac</c>), whose picture is <c>gui/char/</c> and the
///     unit's <c>Display Name</c> key (<see cref="TacticsUnitDisplayNames" />). Floating lines, the briefing, world
///     texts and debriefs open no such window: they show no portrait.
///     <para>
///         The picture opens as stored, then with <c>.zar</c>, then with <c>.png</c> (the image cache's loader at
///         <c>0x6d35d0</c>, <c>0x6d3611</c>, <c>0x6d3695</c>); no file leaves the box empty (the draw returns at
///         <c>0x4bc7fe</c> when its image slot is empty). The archive device lowercases A to Z before its lookup
///         (<c>FUN_0073d2a0</c>), which BMT's mount matches by comparing ignoring case (<c>VfsPath.Comparer</c>; the
///         same on the ASCII retail keys).
///     </para>
///     <para>
///         It is one still image for the whole line, drawn 1:1 and centered, every palette color multiplied by the
///         window's tint (<c>FUN_004bc7d0</c>, <c>0x4bc8be</c> to <c>0x4bc927</c>): T = 0.75 x W + 0.25 x white, W the
///         window style's <c>color_consoleGreen</c>, whose default (60, 248, 0) / 255 holds because the mounted
///         <c>gui/def_style.cfg</c> names no such key. The shown palette is built per entry in float32
///         (<c>FUN_00708e70</c>): the byte times f32(1 / 255), times T, times 255, truncated and clamped. The files are
///         gray (all 108 speaker pictures), so the game shows them GREEN. The gray (+0x15c clear) and red (+0x13e)
///         states never apply to a line that plays and are not modelled.
///     </para>
/// </summary>
internal static class TacticsSpeakerPortrait
{
    /// <summary>The folder the portrait's key is joined to (string <c>0x899448</c>).</summary>
    public const string Folder = "gui/char/";

    /// <summary>The largest side drawn (ours; retail portraits are 75 x 100, <c>gui/char/big</c> 280 x 300).</summary>
    public const int MaximumSide = 512;

    /// <summary>The largest whole-pixel enlargement (ours).</summary>
    public const int MaximumScale = 4;

    /// <summary><c>color_consoleGreen</c>'s red as float bits: 60 / 255 (the default at <c>0x730dba</c>).</summary>
    public const uint ConsoleGreenRedBits = 0x3E70F0F1;

    /// <summary><c>color_consoleGreen</c>'s green as float bits: 248 / 255 (its blue is 0).</summary>
    public const uint ConsoleGreenGreenBits = 0x3F78F8F9;

    /// <summary>f32(1 / 255) as float bits, the palette builder's constant at <c>0x7fd78c</c>.</summary>
    public const uint InverseByteBits = 0x3B808081;

    /// <summary>White's weight in the tint (the constant at <c>0x7fd598</c>).</summary>
    public const float WhiteWeight = 0.25f;

    /// <summary>The style color's weight in the tint (the constant at <c>0x7fd784</c>).</summary>
    public const float StyleWeight = 0.75f;

    private static readonly byte[] RedTable = Table(Blend(BitConverter.UInt32BitsToSingle(ConsoleGreenRedBits)));

    private static readonly byte[] GreenTable = Table(Blend(BitConverter.UInt32BitsToSingle(ConsoleGreenGreenBits)));

    private static readonly byte[] BlueTable = Table(Blend(0f));

    /// <summary>The suffixes the loader tries after the name as stored: none, <c>.zar</c>, <c>.png</c>.</summary>
    public static IReadOnlyList<string> Suffixes { get; } = ["", ".zar", ".png"];

    /// <summary>
    ///     The speech window's tint T per channel, each step stored as a float: (0.426470578, 0.979411781, 0.25), bits
    ///     (0x3EDA5A5A, 0x3F7ABABB, 0x3E800000).
    /// </summary>
    public static (float Red, float Green, float Blue) SpeechTint =>
        (Blend(BitConverter.UInt32BitsToSingle(ConsoleGreenRedBits)),
            Blend(BitConverter.UInt32BitsToSingle(ConsoleGreenGreenBits)), Blend(0f));

    /// <summary>
    ///     A stored palette byte as the window shows it under <paramref name="tint" /> (<c>FUN_00708e70</c>): the byte
    ///     times f32(1 / 255) (<c>0x708fb1</c>), times the tint (<c>0x709141</c>), times 255 (<c>0x709293</c>), each
    ///     step a float, truncated (the control word's <c>or ah, 0xc</c> at <c>0x7092a3</c>) and clamped to 0..255.
    /// </summary>
    /// <param name="stored">The stored byte.</param>
    /// <param name="tint">One channel of the tint.</param>
    /// <returns>The shown byte.</returns>
    public static byte Shown(byte stored, float tint)
    {
        var unit = (float)(stored * BitConverter.UInt32BitsToSingle(InverseByteBits));
        var tinted = (float)(unit * tint);
        var scaled = (float)(tinted * 255f);
        return (byte)Math.Clamp((int)scaled, 0, 255);
    }

    /// <summary>
    ///     The mounted path of the picture a <c>Display Name</c> key opens: the first of <see cref="Folder" />, the key
    ///     and each of <see cref="Suffixes" /> the mount holds (ignoring case), spelled from the key; null for an empty
    ///     key or no file.
    /// </summary>
    /// <param name="files">The install's mount.</param>
    /// <param name="displayName">The unit's Display Name key.</param>
    /// <returns>The path, or null.</returns>
    public static string? PathOf(IGameFileSystem files, string displayName)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(displayName);
        if (displayName.Length == 0)
        {
            return null;
        }

        foreach (var suffix in Suffixes)
        {
            var path = Folder + displayName + suffix;
            if (files.Exists(path))
            {
                return path;
            }
        }

        return null;
    }

    /// <summary>
    ///     The portrait the speech window shows with a node's lines: for a Windowed node whose speakers
    ///     (<see cref="TacticsSpeechPlay.SpeakerDisplayNames" />) all open a picture, and all the same file (compared
    ///     ignoring case), the first speaker's path; null for a Floating node or any other mode, a node no unit says
    ///     (or only a selector no entity carries), a speaker with no picture, or speakers whose pictures differ (ours;
    ///     no retail Windowed node has such speakers).
    /// </summary>
    /// <param name="files">The install's mount.</param>
    /// <param name="play">The node as its mission plays it.</param>
    /// <returns>The path, or null.</returns>
    public static string? PictureOf(IGameFileSystem files, TacticsSpeechPlay play)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(play);
        if (play.Node.Mode != TacticsSpeechMode.Windowed || play.SpeakerDisplayNames.Count == 0)
        {
            return null;
        }

        string? first = null;
        foreach (var key in play.SpeakerDisplayNames)
        {
            if (PathOf(files, key) is not { } path)
            {
                return null;
            }

            if (first is null)
            {
                first = path;
            }
            else if (!VfsPath.Comparer.Equals(VfsPath.Normalize(first), VfsPath.Normalize(path)))
            {
                return null;
            }
        }

        return first;
    }

    /// <summary>
    ///     A portrait as the speech window shows it, top-down premultiplied B, G, R, A: the record decoded through its
    ///     own palette (<c>TacticsZarImage.Decode()</c>: mode 0 transparent black, mode 1 alpha 255, modes 2 and 3
    ///     their alpha), each pixel's R, G and B through the tint's tables (the game tints the palette; the decode
    ///     copies palette channels, so tinting the decoded channels is the same), premultiplied
    ///     (<see cref="PremultipliedBgra.FromRgba" />), then each pixel enlarged to a <paramref name="scale" /> x
    ///     <paramref name="scale" /> block (ours: the game draws it 1:1).
    /// </summary>
    /// <param name="image">The portrait's record.</param>
    /// <param name="scale">The whole-pixel enlargement, 1 to <see cref="MaximumScale" />.</param>
    /// <returns>The pixels: width x scale by height x scale, four bytes each.</returns>
    /// <exception cref="InvalidDataException">The record is empty, a side exceeds <see cref="MaximumSide" />, or its
    ///     pixel block does not tile.</exception>
    /// <exception cref="InvalidOperationException">The record carries no palette.</exception>
    public static byte[] ShownBgra(TacticsZarImage image, int scale)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentOutOfRangeException.ThrowIfLessThan(scale, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(scale, MaximumScale);
        if (!image.HasImage || image.Width > MaximumSide || image.Height > MaximumSide)
        {
            throw new InvalidDataException(
                $"A portrait of {image.Width} x {image.Height} is not drawn: each side must be 1 to {MaximumSide}.");
        }

        var decoded = image.Decode().Pixels;
        var tinted = new byte[decoded.Length];
        for (var i = 0; i < decoded.Length; i += PremultipliedBgra.BytesPerPixel)
        {
            tinted[i] = RedTable[decoded[i]];
            tinted[i + 1] = GreenTable[decoded[i + 1]];
            tinted[i + 2] = BlueTable[decoded[i + 2]];
            tinted[i + 3] = decoded[i + 3];
        }

        var shown = PremultipliedBgra.FromRgba(tinted);
        return scale == 1 ? shown : Enlarged(shown, image.Width, image.Height, scale);
    }

    /// <summary>
    ///     One channel of the tint (<c>0x4bc8be</c> to <c>0x4bc927</c>): the style's channel times 0.75, then plus
    ///     0.25, each step stored as a float.
    /// </summary>
    private static float Blend(float style)
    {
        var weighted = (float)(style * StyleWeight);
        return (float)(weighted + WhiteWeight);
    }

    /// <summary>The 256 shown bytes of one channel.</summary>
    private static byte[] Table(float tint)
    {
        var table = new byte[256];
        for (var stored = 0; stored < table.Length; stored++)
        {
            table[stored] = Shown((byte)stored, tint);
        }

        return table;
    }

    /// <summary>Each pixel as a <paramref name="scale" /> x <paramref name="scale" /> block, rows top-down.</summary>
    private static byte[] Enlarged(byte[] pixels, int width, int height, int scale)
    {
        const int bytes = PremultipliedBgra.BytesPerPixel;
        var rowLength = width * scale * bytes;
        var enlarged = new byte[rowLength * height * scale];
        for (var y = 0; y < height; y++)
        {
            var row = enlarged.AsSpan(y * scale * rowLength, rowLength);
            for (var x = 0; x < width; x++)
            {
                var pixel = pixels.AsSpan((y * width + x) * bytes, bytes);
                for (var copy = 0; copy < scale; copy++)
                {
                    pixel.CopyTo(row[((x * scale + copy) * bytes)..]);
                }
            }

            for (var copy = 1; copy < scale; copy++)
            {
                row.CopyTo(enlarged.AsSpan((y * scale + copy) * rowLength, rowLength));
            }
        }

        return enlarged;
    }
}

using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Ddx;
using BethesdaMultitool.Core.Formats.Nif;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The console format of one NIF model or DDX texture from its first bytes: which files are candidates (by name, with
///     no read), how many bytes to read, what the bytes say, the cell text and which values need converting. Used by the
///     header census (<see cref="AssetConsoleFormatCensus" />), the Details view's Format column and the Select console
///     files command.
///     <para>
///         A NIF opens with a header line ("Gamebryo File Format, Version 20.2.0.7" or "NetImmerse File Format, Version
///         4.0.0.2") ended by a newline, then the 4-byte version, which is little-endian in every file. From version
///         20.0.0.3 on, the endian byte follows (0 big-endian, 1 little-endian); an older file has none and is read here
///         as PC form. <see cref="NifHeaderFormat.Describe" /> reads the byte at newline + 5 for every version, so a
///         NetImmerse 4.0.0.2 file whose block count has a low byte of 0 would read as big-endian there: the version is
///         checked first, and only a file from 20.0.0.3 on is handed to it.
///     </para>
///     <para>
///         Big-endian bytes prove only that the file is in console form (Xbox 360 or PlayStation 3). The PlayStation 3 is
///         named only when the caller's test says the file's source is a PlayStation 3 install; no rule proves the Xbox
///         360, so every other big-endian NIF reads as console. A little-endian console NIF (Oblivion Xbox 360, 20.0.0.5;
///         Morrowind Xbox, 4.0.0.2) reads as PC form: its bytes need no endian conversion.
///     </para>
/// </summary>
internal static class AssetConsoleFormats
{
    /// <summary>The resource key of a big-endian NIF's cell: "Console (big-endian)".</summary>
    internal const string ConsoleBigEndianKey = "AssetFormat_ConsoleBigEndian";

    /// <summary>The resource key of a big-endian NIF from a PlayStation 3 install: "PlayStation 3".</summary>
    internal const string PlayStation3Key = "AssetFormat_Ps3";

    /// <summary>The resource key of a little-endian NIF's cell: "PC form (little-endian)".</summary>
    internal const string PcFormKey = "AssetFormat_PcForm";

    /// <summary>The resource key of first bytes that are no known header: "Not recognized".</summary>
    internal const string UnrecognizedKey = "AssetFormat_Unrecognized";

    /// <summary>The first NIF version (20.0.0.3) whose header carries the endian byte.</summary>
    internal const uint FirstEndianVersion = 0x14000003;

    /// <summary>The start of a Gamebryo NIF's header line.</summary>
    private static ReadOnlySpan<byte> GamebryoLine => "Gamebryo File Format"u8;

    /// <summary>The start of a NetImmerse NIF's header line.</summary>
    private static ReadOnlySpan<byte> NetImmerseLine => "NetImmerse File Format"u8;

    /// <summary>
    ///     Whether a node has a console format to read, decided by its name and kind only: a model named <c>.nif</c> that
    ///     is not a mesh recovered from a memory dump (that one is written as GLB), or a texture named <c>.ddx</c>.
    /// </summary>
    /// <param name="node">Any node.</param>
    /// <returns>True for a NIF model or a DDX texture.</returns>
    internal static bool IsCandidate(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.Kind switch
        {
            AssetNodeKind.Model => !node.IsRecoveredRuntimeMesh &&
                                   node.Name.EndsWith(".nif", StringComparison.OrdinalIgnoreCase),
            AssetNodeKind.Texture => node.Name.EndsWith(".ddx", StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }

    /// <summary>How many leading bytes the format is read from: 50 for a NIF, 4 for a DDX.</summary>
    /// <param name="node">A candidate (<see cref="IsCandidate" />).</param>
    /// <returns><see cref="NifHeaderFormat.RequiredHeaderBytes" /> or <see cref="DdxHeaderFormat.RequiredHeaderBytes" />.</returns>
    /// <exception cref="ArgumentException">The node is not a candidate.</exception>
    internal static int HeadBytes(AssetNode node)
    {
        RequireCandidate(node);
        return node.Kind == AssetNodeKind.Model ? NifHeaderFormat.RequiredHeaderBytes : DdxHeaderFormat.RequiredHeaderBytes;
    }

    /// <summary>
    ///     What a candidate's first bytes say. One rule for every head, a short one included: a DDX by its magic, a NIF by
    ///     its version and then its endian byte; a head too short or not a known header is
    ///     <see cref="AssetConsoleFormat.Unrecognized" />.
    /// </summary>
    /// <param name="node">A candidate (<see cref="IsCandidate" />).</param>
    /// <param name="head">The bytes read from the start of the file, at most <see cref="HeadBytes" /> needed.</param>
    /// <param name="isPs3Source">
    ///     Whether a source label (<see cref="AssetNode.Source" />) is a PlayStation 3 install; asked only for a big-endian
    ///     NIF.
    /// </param>
    /// <returns>The format; never <see cref="AssetConsoleFormat.None" />.</returns>
    /// <exception cref="ArgumentException">The node is not a candidate.</exception>
    internal static AssetConsoleFormat Describe(AssetNode node, ReadOnlySpan<byte> head, Func<string, bool> isPs3Source)
    {
        ArgumentNullException.ThrowIfNull(isPs3Source);
        RequireCandidate(node);
        if (node.Kind == AssetNodeKind.Texture)
        {
            return DdxHeaderFormat.Describe(head) switch
            {
                DdxHeaderFormat.Xdo => AssetConsoleFormat.Ddx3Xdo,
                DdxHeaderFormat.Xdr => AssetConsoleFormat.Ddx3Xdr,
                DdxHeaderFormat.Pzo => AssetConsoleFormat.Ddx3Pzo,
                _ => AssetConsoleFormat.Unrecognized
            };
        }

        var form = DescribeNif(head);
        return form == AssetConsoleFormat.ConsoleBigEndian && isPs3Source(node.Source)
            ? AssetConsoleFormat.PlayStation3
            : form;
    }

    /// <summary>
    ///     The cell text of a format: empty for <see cref="AssetConsoleFormat.None" />; the magic as read for the three DDX
    ///     kinds (data, like a file extension, not translated); the display catalog's text for the others.
    /// </summary>
    /// <param name="format">A format.</param>
    /// <param name="catalog">The display catalog.</param>
    /// <returns>The text.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The format is not defined.</exception>
    internal static string Text(AssetConsoleFormat format, IStringCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        return format switch
        {
            AssetConsoleFormat.None => string.Empty,
            AssetConsoleFormat.ConsoleBigEndian => catalog.GetString(ConsoleBigEndianKey),
            AssetConsoleFormat.PlayStation3 => catalog.GetString(PlayStation3Key),
            AssetConsoleFormat.PcForm => catalog.GetString(PcFormKey),
            AssetConsoleFormat.Ddx3Xdo => DdxHeaderFormat.Xdo,
            AssetConsoleFormat.Ddx3Xdr => DdxHeaderFormat.Xdr,
            AssetConsoleFormat.Ddx3Pzo => DdxHeaderFormat.Pzo,
            AssetConsoleFormat.Unrecognized => catalog.GetString(UnrecognizedKey),
            _ => throw new ArgumentOutOfRangeException(nameof(format), format, "Not a console format.")
        };
    }

    /// <summary>Whether a file in this format is one the extraction converts: a big-endian NIF or any DDX kind.</summary>
    /// <param name="format">A format.</param>
    /// <returns>True for console and PlayStation 3 NIFs and for 3XDO, 3XDR and 3PZO.</returns>
    internal static bool NeedsConversion(AssetConsoleFormat format) => format is AssetConsoleFormat.ConsoleBigEndian
        or AssetConsoleFormat.PlayStation3 or AssetConsoleFormat.Ddx3Xdo or AssetConsoleFormat.Ddx3Xdr
        or AssetConsoleFormat.Ddx3Pzo;

    /// <summary>
    ///     A NIF head: at least 50 bytes, a header line opening with a known name and ended by a newline with room for
    ///     the endian byte after it; then the version gate, then <see cref="NifHeaderFormat.Describe" />.
    /// </summary>
    /// <param name="head">The bytes read.</param>
    /// <returns>Big-endian (before the PlayStation 3 test), PC form or unrecognized.</returns>
    private static AssetConsoleFormat DescribeNif(ReadOnlySpan<byte> head)
    {
        if (head.Length < NifHeaderFormat.RequiredHeaderBytes)
        {
            return AssetConsoleFormat.Unrecognized;
        }

        var window = head[..NifHeaderFormat.RequiredHeaderBytes];
        var newline = window.IndexOf((byte)0x0A);
        if (newline <= 0 || newline + 5 >= window.Length ||
            !(window.StartsWith(GamebryoLine) || window.StartsWith(NetImmerseLine)))
        {
            return AssetConsoleFormat.Unrecognized;
        }

        if (BinaryPrimitives.ReadUInt32LittleEndian(window.Slice(newline + 1, 4)) < FirstEndianVersion)
        {
            return AssetConsoleFormat.PcForm;
        }

        return NifHeaderFormat.Describe(window) switch
        {
            NifHeaderFormat.Xbox360 => AssetConsoleFormat.ConsoleBigEndian,
            NifHeaderFormat.Pc => AssetConsoleFormat.PcForm,
            _ => AssetConsoleFormat.Unrecognized
        };
    }

    /// <summary>Refuses a node that has no console format to read.</summary>
    /// <param name="node">The candidate.</param>
    /// <exception cref="ArgumentException">The node is not a NIF model or a DDX texture.</exception>
    private static void RequireCandidate(AssetNode node)
    {
        if (!IsCandidate(node))
        {
            throw new ArgumentException("Only a NIF model or a DDX texture has a console format.", nameof(node));
        }
    }
}

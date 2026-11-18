using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The two claims every reader of an Oblivion PSP block resource (<see cref="OblivionPspBlockResource" />) proves
///     before it returns a model: the records, status bytes and strings it read tile the block EXACTLY (no byte twice, no
///     byte unread), and the pointer fields of its layout are exactly the fields the fixup table names.
/// </summary>
/// <remarks>
///     <para>
///         Why both (Measured by the layout studies of 2026-11-17; docs/formats/reference/oblivion-psp.md, "Oblivion PSP:
///         conversation and quest resources"): exact tiling shows the record SIZES, and the pointer set shows the field
///         SHAPES: a layout read with a neighbor's record table that spans the same bytes still names other pointer
///         fields than the table, so it is refused instead of read quietly wrong. The studies' scripted wrong layouts
///         were all refused, at the family, tiling, pointer-set or record-start checks.
///     </para>
///     <para>
///         A string (a C string of the pool, Latin-1, ended by its first 0x00) may be named by several pointers, so the
///         same string start may be claimed any number of times; a record range may be claimed once. Bounds: at most
///         <see cref="MaximumClaims" /> ranges (a resource of a retail reader holds at most 100,000 records, plus its
///         strings); closing sorts them once.
///     </para>
/// </remarks>
internal sealed class OblivionPspBlockClaims
{
    /// <summary>The most ranges one resource may claim.</summary>
    public const int MaximumClaims = 262_144;

    /// <summary>The most uncovered bytes a refusal shows in hex.</summary>
    private const int ShownBytes = 16;

    private readonly OblivionPspBlockResource _container;
    private readonly HashSet<int> _pointerFields = [];
    private readonly List<Claim> _ranges = [];
    private readonly Dictionary<int, string> _strings = [];

    /// <summary>Starts the claims of one container.</summary>
    /// <param name="container">The container the claims are about.</param>
    public OblivionPspBlockClaims(OblivionPspBlockResource container)
    {
        ArgumentNullException.ThrowIfNull(container);
        _container = container;
    }

    /// <summary>
    ///     Claims a record range (a type header, a record array, a status array): refused when it is not inside the block,
    ///     its length is negative, or the bound is reached. A range of length 0 claims nothing.
    /// </summary>
    /// <param name="start">The range's block offset.</param>
    /// <param name="length">The range's length in bytes.</param>
    /// <param name="what">What the range is, for a refusal (<c>State array</c>).</param>
    /// <param name="error">Why the claim is refused, or null.</param>
    /// <returns>Whether the range was claimed.</returns>
    public bool TryClaim(int start, int length, string what, out string? error)
    {
        ArgumentNullException.ThrowIfNull(what);
        if (start < 0 || length < 0 || (long)start + length > _container.BlockLength)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"The {what} at block offset {start} ({length} bytes) is not inside the {_container.BlockLength}-byte block.");
            return false;
        }

        if (length == 0)
        {
            error = null;
            return true;
        }

        return TryAdd(new Claim(start, length, what), out error);
    }

    /// <summary>
    ///     Claims the C string at a block offset and reads it: the bytes before the first 0x00 inside the block, Latin-1;
    ///     refused when there is no 0x00 before the block's end. The same start may be claimed again (its text is returned
    ///     again, and its range is counted once).
    /// </summary>
    /// <param name="start">The string's block offset.</param>
    /// <param name="what">What the string is, for a refusal (<c>Action text</c>).</param>
    /// <param name="text">The string, or empty when refused.</param>
    /// <param name="error">Why the claim is refused, or null.</param>
    /// <returns>Whether the string was claimed.</returns>
    public bool TryClaimString(int start, string what, out string text, out string? error)
    {
        ArgumentNullException.ThrowIfNull(what);
        text = string.Empty;
        if (_strings.TryGetValue(start, out var known))
        {
            text = known;
            error = null;
            return true;
        }

        if (start < 0 || start >= _container.BlockLength)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"The {what} string at block offset {start} is not inside the {_container.BlockLength}-byte block.");
            return false;
        }

        var bytes = _container.Block.Span[start..];
        var end = bytes.IndexOf((byte)0);
        if (end < 0)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"The {what} string at block offset 0x{start:X} has no 0x00 before the block's end.");
            return false;
        }

        if (!TryAdd(new Claim(start, end + 1, what), out error))
        {
            return false;
        }

        text = Encoding.Latin1.GetString(bytes[..end]);
        _strings.Add(start, text);
        return true;
    }

    /// <summary>Declares a pointer field of the layout; closing requires a pair for each, and a field for each pair.</summary>
    /// <param name="blockOffset">The field's block offset.</param>
    public void DeclarePointerField(int blockOffset)
    {
        _pointerFields.Add(blockOffset);
    }

    /// <summary>
    ///     Proves the claims, in this order: no two claimed ranges overlap (the refusal names both); no byte of the block is
    ///     unclaimed (the refusal names the first uncovered range, its length and up to 16 of its bytes in hex); every
    ///     declared pointer field has a pair (the first without one, by offset); every pair names a declared field (the
    ///     first that does not, by offset).
    /// </summary>
    /// <param name="error">Why the claims fail, or null.</param>
    /// <returns>Whether the claims hold.</returns>
    public bool TryClose(out string? error)
    {
        // A stable sort: of two equal ranges the one claimed first is named first.
        var ranges = _ranges.OrderBy(static range => range.Start).ThenBy(static range => range.Length).ToArray();

        error = OverlapOf(ranges) ?? GapOf(ranges) ?? PointerFieldWithoutPair() ?? PairWithoutPointerField();
        return error is null;
    }

    private bool TryAdd(Claim claim, out string? error)
    {
        if (_ranges.Count >= MaximumClaims)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"The {claim.What} at block offset 0x{claim.Start:X} would be range {MaximumClaims + 1}; a resource holds at most {MaximumClaims}.");
            return false;
        }

        _ranges.Add(claim);
        error = null;
        return true;
    }

    /// <summary>The first overlap in offset order, or null.</summary>
    private static string? OverlapOf(Claim[] ranges)
    {
        if (ranges.Length == 0)
        {
            return null;
        }

        var reach = ranges[0];
        for (var index = 1; index < ranges.Length; index++)
        {
            var range = ranges[index];
            if (range.Start < reach.End)
            {
                return range.Start == reach.Start && range.Length == reach.Length
                    ? string.Create(CultureInfo.InvariantCulture,
                        $"The block range 0x{range.Start:X} ({range.Length} bytes) is claimed twice: as the {reach.What} and as the {range.What}.")
                    : string.Create(CultureInfo.InvariantCulture,
                        $"The {range.What} at 0x{range.Start:X} ({range.Length} bytes) overlaps the {reach.What} at 0x{reach.Start:X} ({reach.Length} bytes).");
            }

            if (range.End > reach.End)
            {
                reach = range;
            }
        }

        return null;
    }

    /// <summary>The first uncovered range, or null (the ranges do not overlap here).</summary>
    private string? GapOf(Claim[] ranges)
    {
        var cursor = 0;
        foreach (var range in ranges)
        {
            if (range.Start > cursor)
            {
                return Gap(cursor, range.Start);
            }

            cursor = range.End;
        }

        return cursor < _container.BlockLength ? Gap(cursor, _container.BlockLength) : null;
    }

    private string Gap(int start, int end)
    {
        var shown = _container.Block.Span.Slice(start, Math.Min(end - start, ShownBytes));
        var more = end - start > ShownBytes ? " ..." : string.Empty;
        return string.Create(CultureInfo.InvariantCulture,
            $"The block bytes at 0x{start:X} ({end - start} bytes: {OblivionPspBlockResource.HexBytes(shown)}{more}) are claimed by no record or string.");
    }

    private string? PointerFieldWithoutPair()
    {
        foreach (var field in _pointerFields.Order())
        {
            if (!_container.TryGetFixup(field, out _))
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"The pointer field at block offset 0x{field:X} has no fixup pair.");
            }
        }

        return null;
    }

    private string? PairWithoutPointerField()
    {
        foreach (var fixup in _container.Fixups.OrderBy(static fixup => fixup.FieldOffset))
        {
            if (!_pointerFields.Contains(fixup.FieldOffset))
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"The fixup pair at field 0x{fixup.FieldOffset:X} names no pointer field of the layout.");
            }
        }

        return null;
    }

    /// <summary>One claimed range.</summary>
    /// <param name="Start">The block offset.</param>
    /// <param name="Length">The length, at least 1.</param>
    /// <param name="What">What it is, for a refusal.</param>
    private readonly record struct Claim(int Start, int Length, string What)
    {
        public int End => Start + Length;
    }
}

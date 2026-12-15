using System.Collections.Concurrent;
using System.Globalization;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Audio.Wwise;

/// <summary>
///     The Vorbis codebooks a Wwise sound names by number. A Wwise file leaves them out of its setup header; they are
///     in the program that plays it, so they are read from the user's own copy of the game and none ship with this app.
///     <para>
///         Measured December 15, 2026 in Starfield.exe 1.16.244.0 (and, the same bytes, in its Creation Kit): 598
///         codebooks in one run of 71,991 bytes, numbered from zero in the order they lie. Each is a Vorbis I codebook
///         with its sync pattern left out and its fields narrowed: 4 bits of dimensions, 14 of entries, the ordered
///         flag, then either the specification's ordered lengths, or a 3-bit width, the sparse flag and one length of
///         that width per entry; 1 bit instead of 4 for the lookup type, then the specification's lookup fields. A book
///         takes the whole bytes its bits need, and one more when they end on a byte boundary. All 598 are complete
///         prefix codes, which is the test a run has to pass here; the first book's eight bytes, which occur once in
///         each program, are only where to look.
///     </para>
///     <para>
///         Starfield's 362,085 Vorbis sounds use 18 setup headers between them. Other games' programs were not read.
///     </para>
/// </summary>
internal sealed class WwiseCodebookLibrary
{
    /// <summary>How many codebooks the library holds.</summary>
    public const int Count = 598;

    /// <summary>The game's program, which holds the codebooks.</summary>
    public const string ProgramName = "Starfield.exe";

    /// <summary>The programs looked for, in that order: the game's, then its editor's.</summary>
    private static readonly string[] ProgramNames = [ProgramName, "CreationKit.exe"];

    /// <summary>The "BCV" that opens every codebook of a standard setup header.</summary>
    private const uint SyncPattern = 0x564342;

    private const int ScanLength = 1 << 20;
    private const int MaximumRunLength = 1 << 18;

    private static readonly ConcurrentDictionary<(string Path, long Length, DateTime Written), WwiseCodebookLibrary?>
        Programs = new();

    private readonly byte[] _run;
    private readonly int[] _offsets;

    private WwiseCodebookLibrary(byte[] run, int[] offsets)
    {
        _run = run;
        _offsets = offsets;
    }

    /// <summary>Book 0, whole: one dimension, nine entries.</summary>
    internal static ReadOnlySpan<byte> FirstBook => [0x91, 0x00, 0x58, 0x53, 0x55, 0x75, 0x75, 0x00];

    /// <summary>
    ///     The codebooks of the game a sound belongs to: from the program in the sound's own folder or the nearest one
    ///     above it, as <c>Data</c> lies beside Starfield.exe. Read once per program and kept.
    /// </summary>
    /// <param name="source">The archive or file the sound is in, or the folder it was opened from.</param>
    /// <param name="cancellationToken">Observed while reading a program.</param>
    /// <returns>The codebooks, or null when no program is there or none holds them.</returns>
    public static WwiseCodebookLibrary? FindFor(string source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!Path.IsPathFullyQualified(source))
        {
            return null;
        }

        for (var folder = source; !string.IsNullOrEmpty(folder); folder = Path.GetDirectoryName(folder))
        {
            if (!Directory.Exists(folder))
            {
                continue;
            }

            foreach (var name in ProgramNames)
            {
                if (HostPath.TryResolveExisting(folder, name) is { } program &&
                    OfProgram(new FileInfo(program), cancellationToken) is { } library)
                {
                    return library;
                }
            }
        }

        return null;
    }

    /// <summary>Finds the codebooks in a program.</summary>
    /// <param name="program">The program's bytes, from their start; seekable.</param>
    /// <param name="cancellationToken">Observed between reads.</param>
    /// <returns>The codebooks, or null when the program holds no whole run of them.</returns>
    public static WwiseCodebookLibrary? TryRead(Stream program, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(program);
        var overlap = FirstBook.Length - 1;
        var window = new byte[ScanLength + overlap];
        for (long start = 0; start < program.Length; start += ScanLength)
        {
            cancellationToken.ThrowIfCancellationRequested();
            program.Position = start;
            var read = program.ReadAtLeast(window, window.Length, false);
            var at = 0;
            while (window.AsSpan(at, read - at).IndexOf(FirstBook) is var hit and >= 0)
            {
                at += hit;
                if (TryReadRun(program, start + at) is { } library)
                {
                    return library;
                }

                at++;
            }
        }

        return null;
    }

    /// <summary>Writes a codebook as a standard Vorbis I setup header holds it.</summary>
    /// <param name="number">The codebook's number, from zero.</param>
    /// <param name="setup">The header being written.</param>
    /// <exception cref="InvalidDataException">The library has no codebook of that number.</exception>
    public void WriteStandard(int number, WwiseBitWriter setup)
    {
        ArgumentNullException.ThrowIfNull(setup);
        if (number < 0 || number >= _offsets.Length)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"A Wwise Vorbis sound names codebook {number}; the library holds {_offsets.Length}."));
        }

        var book = new WwiseBitReader(_run.AsSpan(_offsets[number]));
        Read(ref book, setup);
    }

    private static WwiseCodebookLibrary? OfProgram(FileInfo program, CancellationToken cancellationToken)
    {
        var key = (program.FullName, program.Length, program.LastWriteTimeUtc);
        if (Programs.TryGetValue(key, out var known))
        {
            return known;
        }

        WwiseCodebookLibrary? library;
        try
        {
            using var stream = new FileStream(program.FullName, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            library = TryRead(stream, cancellationToken);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Not kept: the program may be readable the next time.
            return null;
        }

        return Programs.GetOrAdd(key, library);
    }

    private static WwiseCodebookLibrary? TryReadRun(Stream program, long start)
    {
        program.Position = start;
        var run = new byte[(int)Math.Min(MaximumRunLength, program.Length - start)];
        program.ReadExactly(run);
        var offsets = new int[Count];
        var next = 0;
        try
        {
            for (var number = 0; number < Count; number++)
            {
                offsets[number] = next;
                var book = new WwiseBitReader(run.AsSpan(next));
                if (!Read(ref book, null))
                {
                    return null;
                }

                next += book.Position / 8 + 1;
            }
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentOutOfRangeException)
        {
            return null;
        }

        return new WwiseCodebookLibrary(run[..next], offsets);
    }

    /// <summary>Reads one packed codebook, writing it out in the standard form when asked to.</summary>
    /// <param name="book">The packed book; left on the bit after its last.</param>
    /// <param name="standard">Where the standard form goes, or null to only read.</param>
    /// <returns>False when the lengths are no complete prefix code.</returns>
    private static bool Read(ref WwiseBitReader book, WwiseBitWriter? standard)
    {
        var dimensions = book.Read(4);
        var entries = (int)book.Read(14);
        standard?.Write(SyncPattern, 24);
        standard?.Write(dimensions, 16);
        standard?.Write((uint)entries, 24);
        var ordered = Pass(ref book, standard, 1, 1) != 0;
        if (dimensions == 0 || entries == 0 ||
            !(ordered ? ReadOrdered(ref book, standard, entries) : ReadLengths(ref book, standard, entries)))
        {
            return false;
        }

        if (Pass(ref book, standard, 1, 4) == 0)
        {
            return true;
        }

        // Lookup type 1: the smallest value, the step, the width of a multiplicand, the sequence flag, and one
        // multiplicand per lattice value.
        _ = Pass(ref book, standard, 32, 32);
        _ = Pass(ref book, standard, 32, 32);
        var width = (int)Pass(ref book, standard, 4, 4) + 1;
        _ = Pass(ref book, standard, 1, 1);
        for (var left = LatticeValues(entries, (int)dimensions); left > 0; left--)
        {
            _ = Pass(ref book, standard, width, width);
        }

        return true;
    }

    /// <summary>Codeword lengths in rising order: the first length, then how many entries have each.</summary>
    private static bool ReadOrdered(ref WwiseBitReader book, WwiseBitWriter? standard, int entries)
    {
        var length = (int)Pass(ref book, standard, 5, 5) + 1;
        ulong filled = 0;
        for (var entry = 0; entry < entries; length++)
        {
            var bits = BitLength(entries - entry);
            var count = (int)Pass(ref book, standard, bits, bits);
            if (length > 32 || count > entries - entry)
            {
                return false;
            }

            filled += (ulong)count << (32 - length);
            entry += count;
        }

        return filled == 1UL << 32;
    }

    /// <summary>One codeword length per entry, at a width the book states; a sparse book flags the used ones.</summary>
    private static bool ReadLengths(ref WwiseBitReader book, WwiseBitWriter? standard, int entries)
    {
        var width = (int)book.Read(3);
        var sparse = Pass(ref book, standard, 1, 1) != 0;
        if (width is 0 or > 5)
        {
            return false;
        }

        ulong filled = 0;
        for (var entry = 0; entry < entries; entry++)
        {
            if (!sparse || Pass(ref book, standard, 1, 1) != 0)
            {
                filled += 1UL << (31 - (int)Pass(ref book, standard, width, 5));
            }
        }

        return filled == 1UL << 32;
    }

    /// <summary>Reads a field and writes it at the standard's own width.</summary>
    private static uint Pass(ref WwiseBitReader book, WwiseBitWriter? standard, int packedBits, int standardBits)
    {
        var value = book.Read(packedBits);
        standard?.Write(value, standardBits);
        return value;
    }

    /// <summary>The specification's lookup1_values: the largest r for which r to the power of d is at most e.</summary>
    private static int LatticeValues(int entries, int dimensions)
    {
        var values = 1;
        while (Power(values + 1) <= entries)
        {
            values++;
        }

        return values;

        long Power(int value)
        {
            long power = 1;
            for (var dimension = 0; dimension < dimensions && power <= entries; dimension++)
            {
                power *= value;
            }

            return power;
        }
    }

    /// <summary>The specification's ilog: how many bits a number takes.</summary>
    private static int BitLength(int value)
    {
        return 32 - int.LeadingZeroCount(value);
    }
}

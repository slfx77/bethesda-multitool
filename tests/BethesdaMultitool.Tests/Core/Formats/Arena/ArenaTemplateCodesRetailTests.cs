using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     The code lists of <see cref="ArenaTemplateCodes" /> against the program's own bytes, and every code of
///     TEMPLATE.DAT against an independent reader (AR-TEMPLATE-CODES/oracle/ar_template_codes.py: it walks the lists
///     of the unpacked ACD.EXE and runs the matcher as the program's instructions do, over the file's text).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaTemplateCodesRetailTests
{
    private const string CdBuild = @"Builds\The Elder Scrolls - Arena (1994-10-18, PC - Final)";

    private const string FloppyAExe =
        @"Elder Scrolls, The - Arena (1994) (v1.04) (Bethesda Softworks LLC) (1.44M) (Disk 8) [!]\A.EXE";

    // A.EXE v1.04's lists: image paragraph 0x3180, letter table at 0x767B (AR-FLOPPY-CODES/oracle/cmp.out.txt).
    private const int FloppyListSegment = 0x3180;
    private const int FloppyLetterTableOffset = 0x767B;

    // The oracle's "CODE <code> <uses> -> %<replaced> <routine>" lines, most used first (73 codes, 3,475 uses).
    private const string CodeLinesSha256 = "ec6c0c68e87d80db46aa44e15e6e0dcfacc848d3f6dc2ace7a14c74411ffffef";

    /// <summary>
    ///     ACD.EXE v1.07 (the CD's; Steam's is the same file) stores every entry as the table holds it. Read 4 bytes
    ///     off, the same walk matches no list: the comparison can fail. Steam's A.EXE v1.06 holds the same letters in
    ///     a segment 0x20 paragraphs lower, with every routine at an offset 4 lower.
    /// </summary>
    [Theory]
    [InlineData("CD", "ACD.EXE", ArenaTemplateCodes.ListSegment, 0)]
    [InlineData("Steam", "ACD.EXE", ArenaTemplateCodes.ListSegment, 0)]
    [InlineData("Steam", "A.EXE", ArenaTemplateCodes.ListSegment - 0x20, -4)]
    public void StoredLists_EqualTheProgramsBytes(string release, string file, int segment, int routineShift)
    {
        var image = ArenaExeUnpacker.Unpack(File.ReadAllBytes(Require(release, file)), file);

        Assert.Equal(Expected(routineShift), Read(image, segment * 16, ArenaTemplateCodes.LetterTableOffset));
        Assert.NotEqual(Expected(routineShift), Read(image, segment * 16 + 4, ArenaTemplateCodes.LetterTableOffset));
    }

    /// <summary>
    ///     The v1.04 floppy's A.EXE (Disk 8) holds the same 124 entries in the same order, its letter table at
    ///     3180:767B, and its entries share a routine exactly where v1.07's do. Four of those routines have another
    ///     length: %amn, %de, %du and %ti (one routine) and %tl, as AR-FLOPPY-CODES/read/cmp.py found outside the app
    ///     (what each does: arena.md). Read with v1.07's table offset, the same walk matches no list.
    /// </summary>
    [Fact]
    public void FloppyV104_HoldsTheSameEntries_AndFourRoutinesOfOtherLength()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var disks = RealAssetPaths.Classics.ArenaFloppyDisks();
        var path = disks is null ? null : Path.Combine(disks, FloppyAExe);
        Assert.SkipWhen(path is null || !File.Exists(path), RealAssetPaths.SkipMessage("Arena v1.04 floppy A.EXE"));
        var image = ArenaExeUnpacker.Unpack(File.ReadAllBytes(path), "A.EXE");
        var stored = Expected(0);
        var read = Read(image, FloppyListSegment * 16, FloppyLetterTableOffset);

        Assert.Equal(Letters(stored), Letters(read));
        var offTable = Read(image, FloppyListSegment * 16, ArenaTemplateCodes.LetterTableOffset);
        Assert.NotEqual(Letters(stored), Letters(offTable));
        var routines = stored.Zip(read, static (v107, v104) => (V107: v107.Item3, V104: v104.Item3))
            .Distinct()
            .ToList();
        Assert.Equal(routines.Count, routines.Select(static pair => pair.V107).Distinct().Count());
        Assert.Equal(routines.Count, routines.Select(static pair => pair.V104).Distinct().Count());
        var lengths107 = Lengths(routines.Select(static pair => pair.V107));
        var lengths104 = Lengths(routines.Select(static pair => pair.V104));
        var other = routines
            .Where(pair => lengths107.GetValueOrDefault(pair.V107) != lengths104.GetValueOrDefault(pair.V104))
            .Select(pair => (pair.V107, lengths107[pair.V107], pair.V104, lengths104[pair.V104]))
            .OrderBy(static row => row.V107)
            .ToList();
        List<(int, int, int, int)> otherLength =
        [
            (0x01F9, 101, 0x01FD, 91),
            (0x0446, 32, 0x0440, 30),
            (0x058A, 29, 0x0582, 28),
            (0x0EB4, 323, 0x0EAB, 301)
        ];
        Assert.Equal(otherLength, other);
    }

    /// <summary>Each code of the CD's TEMPLATE.DAT resolves as the independent reader resolved it.</summary>
    [Fact]
    public void EveryTemplateCode_ResolvesAsTheIndependentReaderFound()
    {
        var text = Encoding.Latin1.GetString(File.ReadAllBytes(Require("CD", "TEMPLATE.DAT")));
        var uses = new Dictionary<string, int>(StringComparer.Ordinal);
        var resolved = new Dictionary<string, ArenaTemplateCodeMatch>(StringComparer.Ordinal);
        foreach (var (index, code) in Codes(text))
        {
            var match = ArenaTemplateCodes.Match(text.AsSpan(index + 1));
            Assert.Equal(resolved.GetValueOrDefault(code, match), match);
            resolved[code] = match;
            uses[code] = uses.GetValueOrDefault(code) + 1;
        }

        var lines = new StringBuilder();
        foreach (var (code, count) in uses.OrderByDescending(pair => pair.Value)
                     .ThenBy(pair => pair.Key, StringComparer.Ordinal))
        {
            var match = resolved[code];
            lines.Append(CultureInfo.InvariantCulture,
                $"CODE {code} {count} -> %{code.AsSpan(1, match.Replaced)} {match.Routine:X4}\n");
        }

        Assert.Equal((73, 3475), (uses.Count, uses.Values.Sum()));
        Assert.Equal(CodeLinesSha256,
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(lines.ToString()))));
    }

    private static List<(byte, byte, int)> Expected(int routineShift) =>
    [
        .. Enumerable.Range('a', 26).SelectMany(letter => ArenaTemplateCodes.StoredList((char)letter))
            .Select(entry => (ArenaTemplateCodeEntry.Stored(entry.Second), ArenaTemplateCodeEntry.Stored(entry.Third),
                entry.Routine + routineShift))
    ];

    private static List<(byte, byte)> Letters(List<(byte, byte, int)> entries) =>
        [.. entries.Select(static entry => (entry.Item1, entry.Item2))];

    // Each routine's length: the distance to the next routine the lists name (the last one has none).
    private static Dictionary<int, int> Lengths(IEnumerable<int> routines)
    {
        var sorted = routines.Distinct().Order().ToList();
        return sorted.Zip(sorted.Skip(1), static (start, next) => (Start: start, Length: next - start))
            .ToDictionary(static pair => pair.Start, static pair => pair.Length);
    }

    // The program's walk: each letter's word in the letter table points into the list segment; a list ends after the
    // entry whose second letter is 0xFF.
    private static List<(byte, byte, int)> Read(byte[] image, int segment, int tableOffset)
    {
        var entries = new List<(byte, byte, int)>();
        for (var letter = 0; letter < 26; letter++)
        {
            var at = segment + BinaryPrimitives.ReadUInt16LittleEndian(
                image.AsSpan(segment + tableOffset + 2 * letter));
            while (true)
            {
                entries.Add((image[at], image[at + 1], BinaryPrimitives.ReadUInt16LittleEndian(image.AsSpan(at + 2))));
                if (image[at] == 0xFF || entries.Count > 200)
                {
                    break;
                }

                at += 4;
            }
        }

        return entries;
    }

    private static string Require(string release, string file)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = release switch
        {
            "CD" => RealAssetPaths.SampleDirectory(CdBuild),
            "Steam" => RealAssetPaths.Classics.Arena(),
            _ => throw new ArgumentOutOfRangeException(nameof(release))
        };
        var path = root is null ? null : Path.Combine(root, file);
        Assert.SkipWhen(path is null || !File.Exists(path),
            RealAssetPaths.SkipMessage("Arena " + release + " " + file));
        return path;
    }

    // Each '%' followed by letters from a to z and then any digits, with its position, as the oracle finds them.
    private static IEnumerable<(int Index, string Code)> Codes(string text)
    {
        for (var i = text.IndexOf('%'); i >= 0; i = text.IndexOf('%', i + 1))
        {
            var end = i + 1;
            while (end < text.Length && text[end] is >= 'a' and <= 'z')
            {
                end++;
            }

            if (end == i + 1)
            {
                continue;
            }

            while (end < text.Length && char.IsAsciiDigit(text[end]))
            {
                end++;
            }

            yield return (i, text[i..end]);
        }
    }
}

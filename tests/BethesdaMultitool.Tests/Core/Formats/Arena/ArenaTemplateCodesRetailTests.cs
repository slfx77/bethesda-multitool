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

        Assert.Equal(Expected(routineShift), Read(image, segment * 16));
        Assert.NotEqual(Expected(routineShift), Read(image, segment * 16 + 4));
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

    // The program's walk: each letter's word in the letter table points into the list segment; a list ends after the
    // entry whose second letter is 0xFF.
    private static List<(byte, byte, int)> Read(byte[] image, int segment)
    {
        var entries = new List<(byte, byte, int)>();
        for (var letter = 0; letter < 26; letter++)
        {
            var at = segment + BinaryPrimitives.ReadUInt16LittleEndian(
                image.AsSpan(segment + ArenaTemplateCodes.LetterTableOffset + 2 * letter));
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

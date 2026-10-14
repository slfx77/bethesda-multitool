using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Xngine.Flic;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): every FLIC on the Arena CD decodes, the demos' partial palette updates
///     included. The figures were measured 2026-10-13 by an independent Python walk of the disc (NOTES.txt of
///     the arena-flic-xmi-fixes-20261013 package): 91 FLICs, found by content rather than extension (20 at the
///     root, 45 under the NCAA demo, the Delta-V demo's loose ANIM.001 and 25 entries of its GLOBAL.BSA), seven
///     of which the whole-palette reader refused as "truncated palette chunk".
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class FlicFileArenaCdRetailTests
{
    private const string ArenaCdBuild = @"Builds\The Elder Scrolls - Arena (1994-10-18, PC - Final)";

    private const string QtButton = @"DEMOS\DELTAV\GLOBAL.BSA::QT-BOTN.CEL";

    /// <summary>SHA-256 of QT-BOTN.CEL's 10,270 bytes: the digests below belong to this file.</summary>
    private const string QtButtonSourceHash = "04a558e75939544ba72387f687e4f95fe1b31e30060a1c54ef695dbd35bbb2cc";

    /// <summary>
    ///     SHA-256 of each of QT-BOTN.CEL's 23 display frames' indices (95 x 111, row-major), computed 2026-10-13 by
    ///     an independent Python decoder written from the rule that a bit-15-only control word sets the row's last
    ///     pixel and leaves the row where it is (flic_mirror.py, rule "autodesk", in the flic-qt-botn-20261013
    ///     package). Frames 17 to 22 are the ones the earlier reading drew with every line after that word one row
    ///     low (82, 68, 15, 71, 64 and 328 pixels different).
    /// </summary>
    private static readonly string[] QtButtonFrameHashes =
    [
        "8c1e8852ac505bc598ad0a336d7ffb7d508edc9f27bf2885718890dc732c5bd8",
        "906171b0514ae4bebee29c9a3f3a86281f80d4f9a4625a604231d12e46573f0d",
        "d7fa662e602f45479b91943c67ab8d3eb473e4e4483e000c3b3d3810f2dae4c8",
        "f731bec7e2decdbe1f554299335ab6bbf76b18338af5f58ab1d215d2d61bbda9",
        "4a9bca4c5695eda95b00b528d1586ac54a1a209735ad0a146d63837c7cb8538f",
        "8926f721375386b1e07e1da4a8fab646b50eea22a963c469b84dc6525b579ac3",
        "201f5437ce2c9bbdb03ebfdc9c8fc453f06156ccf9e444df2345b25823006fbf",
        "3eb2770bdb018f7e0b7316ed654a590ac0f1d38396f75302008b85daeaee9d2f",
        "72a3722b744a5f6c81508d17c7a29ab5160fc45742ec04877055205e7290e99d",
        "d59633b9b6f594a3e996c9b93473e500e18d4d8b67bd2e69af2c5df767ec04c0",
        "1376d0d5dbe02580c1831990aeeee4426c045b2c51e5a1aed4e420803498b073",
        "2945a266278aa48c18bbbf71ac4a908f3fd3697df93ff2cdd6c6c0b9c8e535e2",
        "b812fc1f7c29db5d03b33831b253a3e49b3692983a43b729a8b0f92fcb661cc0",
        "1e398a8f8b831dc7c69348636f7ad2487a9e0ba588c1c9592b3de2d688a839f6",
        "b1f94aa49e3f87aba2960612f93b2a46da956aaa39b7dabeb9141c16ee706234",
        "1b839f6a8212d333c9ec687232a39b62e5c9b4233c73e2a6ae231faae6eff0f3",
        "74fabbaa956fc636653cc579e5905f8e015a9cd64033566b84382c30971b6706",
        "8d07b9e2b8edc0944086ddaa0391ffcb6047c4e682ca041690ab61b859c1899d",
        "496692ba028d0b43acc0f0c6419a9c966adf8ea9c0e8d02a17422d51bc98df82",
        "ea71d81361419a7d060639d85becd8e82d39043705189dd1f6f89eaea46e8bd9",
        "a3fe4db557ad1ff5212666be84f8c8fc359af2d910e149862d80676733e4e4de",
        "2d99c605819711dd84139a0f12484d2ec4ec30ded9c73eda7db6f629e65c561f",
        "d4e7f8d6fdee5cfa7b2aa3b66f3d55008e316bec685c6fb773a4ce32209d73d6"
    ];

    /// <summary>The seven that need partial palette packets, with their measured geometry and display frames.</summary>
    private static readonly Dictionary<string, (int Width, int Height, int Frames)> PartialPaletteFlics =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [@"DEMOS\NCAA2\LOGO1.FLC"] = (320, 200, 37),
            [@"DEMOS\NCAA2\LOGO2.FLC"] = (320, 200, 25),
            [@"DEMOS\DELTAV\GLOBAL.BSA::REP-BOTN.CEL"] = (232, 89, 56),
            [@"DEMOS\DELTAV\GLOBAL.BSA::QT-BOTN.CEL"] = (95, 111, 23),
            [@"DEMOS\DELTAV\GLOBAL.BSA::NG-BOTN.CEL"] = (320, 117, 54),
            [@"DEMOS\DELTAV\GLOBAL.BSA::INTRO5.FLC"] = (320, 200, 9),
            [@"DEMOS\DELTAV\GLOBAL.BSA::DEATH15.FLC"] = (320, 200, 31)
        };

    /// <summary>
    ///     Every FLIC decodes to its declared frame count on the CLI's route, and the strict media route decodes
    ///     the same pixels and palettes for all 91, QT-BOTN.CEL included. That one used to be refused: blocks 17,
    ///     18 and 20 each seemed to write two pixels on row 111 of its 111-row canvas, because a last-pixel control
    ///     word earlier in each block was read as advancing the row. Read as the demo's player D.EXE reads it
    ///     (18D1:0989), the word leaves the row alone and those lines are on row 110.
    /// </summary>
    [Fact]
    public void EveryFlicOnTheDisc_DecodesToItsDeclaredFrameCount()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SampleDirectory(ArenaCdBuild);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Arena 1994-10-18 CD build"));

        var flics = 0;
        var partial = 0;
        var qtButtonChecked = false;
        foreach (var (label, bytes) in EnumerateFlics(root))
        {
            flics++;
            var flic = FlicFile.Parse(bytes, label);
            Assert.Equal(flic.DeclaredFrameCount, flic.Frames.Count);
            if (PartialPaletteFlics.TryGetValue(label, out var expected))
            {
                Assert.Equal(expected, (flic.Width, flic.Height, flic.Frames.Count));
                partial++;
            }

            // No refusal is expected: a strict-route exception names the file and fails the test.
            var bounded = FlicFile.ParseBounded(bytes, label, new FlicDecodeLimits());
            Assert.Equal(flic.Frames.Count, bounded.Frames.Count);
            for (var i = 0; i < flic.Frames.Count; i++)
            {
                Assert.Equal(flic.Frames[i].Image.Indices, bounded.Frames[i].Image.Indices);
                Assert.True(flic.Frames[i].Palette.Rgba.SequenceEqual(bounded.Frames[i].Palette.Rgba),
                    $"{label} frame {i}: the two routes disagree on the palette.");
            }

            if (label.Equals(QtButton, StringComparison.OrdinalIgnoreCase))
            {
                Assert.Equal(QtButtonSourceHash, Hash(bytes));
                Assert.Equal<string[]>(QtButtonFrameHashes,
                    [.. bounded.Frames.Select(static frame => Hash(frame.Image.Indices))]);
                qtButtonChecked = true;
            }
        }

        Assert.Equal(91, flics);
        Assert.Equal(PartialPaletteFlics.Count, partial);
        Assert.True(qtButtonChecked, $"{QtButton} was not found on the disc.");
    }

    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>
    ///     Loose files whose header carries a FLIC magic, then the entries of each GLOBAL.BSA, labeled by their
    ///     path under the build (an entry as <c>archive::entry</c>). One file is read at a time.
    /// </summary>
    private static IEnumerable<(string Label, byte[] Bytes)> EnumerateFlics(string root)
    {
        var files = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        foreach (var path in files)
        {
            var head = new byte[6];
            int read;
            using (var stream = File.OpenRead(path))
            {
                read = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
            }

            if (read == head.Length && FlicFile.IsFlic(head))
            {
                yield return (Path.GetRelativePath(root, path), File.ReadAllBytes(path));
            }
        }

        foreach (var path in files.Where(static f => Path.GetFileName(f).Equals("GLOBAL.BSA", StringComparison.OrdinalIgnoreCase)))
        {
            using var archive = ArchiveReader.Open(path);
            foreach (var entry in archive.ListFiles())
            {
                var bytes = archive.Extract(entry);
                if (FlicFile.IsFlic(bytes))
                {
                    yield return ($"{Path.GetRelativePath(root, path)}::{entry.Name}", bytes);
                }
            }
        }
    }
}

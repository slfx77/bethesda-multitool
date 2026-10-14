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
    ///     the same pixels and palettes for all but QT-BOTN.CEL. That one is refused for a reason unrelated to
    ///     its palette: three delta frames (17, 18 and 20) each write two pixels on row 111 of its 111-row canvas,
    ///     which the legacy route clips and the strict route refuses by design.
    /// </summary>
    [Fact]
    public void EveryFlicOnTheDisc_DecodesToItsDeclaredFrameCount()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SampleDirectory(ArenaCdBuild);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Arena 1994-10-18 CD build"));

        var flics = 0;
        var partial = 0;
        var strictRefusals = new List<string>();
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

            FlicFile bounded;
            try
            {
                bounded = FlicFile.ParseBounded(bytes, label, new FlicDecodeLimits());
            }
            catch (InvalidDataException)
            {
                strictRefusals.Add(label);
                continue;
            }

            Assert.Equal(flic.Frames.Count, bounded.Frames.Count);
            for (var i = 0; i < flic.Frames.Count; i++)
            {
                Assert.Equal(flic.Frames[i].Image.Indices, bounded.Frames[i].Image.Indices);
                Assert.True(flic.Frames[i].Palette.Rgba.SequenceEqual(bounded.Frames[i].Palette.Rgba),
                    $"{label} frame {i}: the two routes disagree on the palette.");
            }
        }

        Assert.Equal(91, flics);
        Assert.Equal(PartialPaletteFlics.Count, partial);
        Assert.Equal<string[]>([@"DEMOS\DELTAV\GLOBAL.BSA::QT-BOTN.CEL"], [.. strictRefusals]);
    }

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

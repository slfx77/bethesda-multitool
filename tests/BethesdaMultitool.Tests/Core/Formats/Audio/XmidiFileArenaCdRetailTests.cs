using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Audio;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): the XMIDI facts <c>audio info</c> reports, on the Arena CD's own files.
///     The figures were measured 2026-10-13 by an independent Python walk (NOTES.txt of the
///     arena-flic-xmi-fixes-20261013 package): 107 XMIDI files found by content (66 entries of the root
///     GLOBAL.BSA, 34 of the Delta-V demo's, 6 loose under the NCAA demo and WINGAME.XFM at the root), each a
///     single sequence whose TIMB tiles. The 33 root .XMI reproduce the 2026-09-06 census of the Arena board:
///     24,130 NOTE ONs and 209 tempo events.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class XmidiFileArenaCdRetailTests
{
    private const string ArenaCdBuild = @"Builds\The Elder Scrolls - Arena (1994-10-18, PC - Final)";

    [Fact]
    public void EveryXmidiOnTheDisc_ParsesAndSummarizes()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SampleDirectory(ArenaCdBuild);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Arena 1994-10-18 CD build"));

        var sequences = new Dictionary<string, XmidiSequence>(StringComparer.OrdinalIgnoreCase);
        foreach (var (label, bytes) in EnumerateXmidi(root))
        {
            var sequence = Assert.Single(XmidiFile.Parse(bytes, label).Sequences);
            Assert.InRange(sequence.TimbreCount ?? 0, 1, 23);
            sequences.Add(label, sequence);
        }

        Assert.Equal(107, sequences.Count);

        var rootXmi = sequences
            .Where(static s => s.Key.StartsWith("GLOBAL.BSA::", StringComparison.OrdinalIgnoreCase) &&
                               s.Key.EndsWith(".XMI", StringComparison.OrdinalIgnoreCase))
            .Select(static s => s.Value.Summarize(s.Key))
            .ToList();
        Assert.Equal(33, rootXmi.Count);
        Assert.Equal(24_130, rootXmi.Sum(static s => s.NoteCount));
        Assert.Equal(209, rootXmi.Sum(static s => s.Tempos.Count));

        // WINGAME.XMI: 22 tempo events between 60 and 240 BPM over 9,100 ticks.
        var wingame = sequences["GLOBAL.BSA::WINGAME.XMI"];
        Assert.Equal(11, wingame.TimbreCount);
        Assert.Equal(5_224, wingame.Events.Length);
        var summary = wingame.Summarize("WINGAME.XMI");
        Assert.Equal(961, summary.NoteCount);
        Assert.Equal(22, summary.Tempos.Count);
        Assert.Equal(250_000, summary.Tempos.Min(static t => t.MicrosecondsPerQuarter));
        Assert.Equal(1_000_000, summary.Tempos.Max(static t => t.MicrosecondsPerQuarter));
        Assert.Equal(9_100, summary.LengthTicks);
        Assert.Equal(75.833333333, summary.DurationSeconds, 9);

        // SUNNYDAY.XMI stores an unreachable 1,193,520-tick rest at the fixed 120 Hz: about two hours and 46 minutes
        // in storage; the default once-through export never reaches it.
        var sunnyday = sequences["GLOBAL.BSA::SUNNYDAY.XMI"].Summarize("SUNNYDAY.XMI");
        Assert.Equal(1_199_309, sunnyday.LengthTicks);
        Assert.Equal(9_994.241666667, sunnyday.DurationSeconds, 9);
        Assert.Equal(5_789, sunnyday.OnceThroughTicks);
        Assert.Equal(XmidiStop.Loop, sunnyday.OnceThroughStop);

        // But its last note ends on tick 5,787, and its FOR (count 0) at tick 29 and NEXT at tick 5,789 loop that span
        // forever: the rest begins at the NEXT. Daggerfall's SUNNYDAY.HMI loops over the same ticks (FALL.EXE).
        Assert.Equal(5_787, sunnyday.NotesEndTick);
        Assert.Equal(48.225, sunnyday.NotesEndSeconds ?? double.NaN, 9);
        var sunnydayLoop = Assert.Single(sunnyday.Loops);
        Assert.Equal((29L, 5_789L, 0), (sunnydayLoop.StartTick, sunnydayLoop.EndTick, sunnydayLoop.Count));
        Assert.Equal(48.241666667, sunnydayLoop.EndSeconds, 9);

        // NIGHT.XMI carries 86 tempo events, the slowest at 2,000,000 us per quarter (30 BPM).
        var night = sequences["GLOBAL.BSA::NIGHT.XMI"].Summarize("NIGHT.XMI");
        Assert.Equal(86, night.Tempos.Count);
        Assert.Equal(2_000_000, night.Tempos.Max(static t => t.MicrosecondsPerQuarter));

        // FOR/NEXT over the disc, measured 2026-10-14 by an independent Python walk: 93 of the 107 sequences hold
        // exactly one loop, every FOR of count 0; VILLAGE.XMI alone has controllers that pair with nothing (a NEXT
        // before its FOR on tick 37). OVERSNOW.XMI loops 14 to 9,779 ticks while its notes run to 30,507, so most of
        // its stored stream lies past the loop, unlike the default export.
        var summaries = sequences.ToDictionary(static s => s.Key, static s => s.Value.Summarize(s.Key),
            StringComparer.OrdinalIgnoreCase);
        Assert.Equal(93, summaries.Values.Count(static s => s.Loops.Count == 1));
        Assert.All(summaries.Values, static s => Assert.InRange(s.Loops.Count, 0, 1));
        Assert.All(summaries.Values.SelectMany(static s => s.Loops), static loop => Assert.Equal(0, loop.Count));
        var unmatched = Assert.Single(summaries, static s => s.Value.UnpairedLoopControllers.Count > 0);
        Assert.Equal("GLOBAL.BSA::VILLAGE.XMI", unmatched.Key, ignoreCase: true);
        Assert.Equal(2, unmatched.Value.UnpairedLoopControllers.Count);
        var oversnow = summaries["GLOBAL.BSA::OVERSNOW.XMI"];
        Assert.Equal((14L, 9_779L), (oversnow.Loops[0].StartTick, oversnow.Loops[0].EndTick));
        Assert.Equal(9_792, oversnow.OnceThroughTicks);
        Assert.Equal(30_507, oversnow.NotesEndTick);
    }

    /// <summary>
    ///     Loose files that open with FORM...XDIR, then the entries of each GLOBAL.BSA, labeled by their path under
    ///     the build (an entry as <c>archive::entry</c>). One file is read at a time.
    /// </summary>
    private static IEnumerable<(string Label, byte[] Bytes)> EnumerateXmidi(string root)
    {
        var files = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        foreach (var path in files)
        {
            var head = new byte[12];
            int read;
            using (var stream = File.OpenRead(path))
            {
                read = stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false);
            }

            if (read == head.Length && XmidiFile.IsXmidi(head))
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
                if (XmidiFile.IsXmidi(bytes))
                {
                    yield return ($"{Path.GetRelativePath(root, path)}::{entry.Name}", bytes);
                }
            }
        }
    }
}

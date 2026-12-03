using System.Diagnostics;
using System.Globalization;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Presentation;
using Xunit;
using static BethesdaMultitool.Tests.Core.Worlds.Travels.TravelsGameSpotTestData;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     Fill times of the Game lens's turning background (<see cref="TravelsGameBackground" /> with a spot, design d20 D7):
///     a refill runs on the renderer's thread whenever the warp's key changes, which a turn or a step off a game spot
///     does every frame until the fade is whole. Measured at the largest warp, 704 x 624 texels (a 1760 x 1560 viewport,
///     k = 4), over the column-coded floor of <see cref="TravelsGameSpotTestData" />: a pure yaw of 1 degree, and a yaw
///     of 3 degrees with a pitch of 2 (the general path: qPsi 524, qPhi 349, qFade 144), each after one warm-up fill.
/// </summary>
/// <remarks>
///     Reported, not asserted (a benchmark is no correctness gate): the stated budget is a median fill within 2 ms; a
///     median above it on the owner's machine is what asks Shared for a GPU path (design d20, REQUEST-LENS part (r)).
///     Synthetic, so it needs no install; explicit, so the default suite does not spend the time.
/// </remarks>
[Trait("Category", TestCategories.Benchmark)]
public sealed class TravelsGameBackgroundBenchmarks(ITestOutputHelper output)
{
    private const int Runs = 7;

    private const double BudgetMilliseconds = 2;

    /// <summary>The median and best of seven fills for each turn, against the stated budget.</summary>
    [Fact(Explicit = true)]
    public void Fill_TimesAgainstTheBudget()
    {
        var background = TravelsGameBackground.For(ColumnPictures(), ShownMap, Scene());
        output.WriteLine("image | turn | median ms | best ms | budget ms | within budget");
        foreach (var (name, yaw, pitch) in new[] { ("yaw 1 (pure yaw)", 1.0, 0.0), ("yaw 3, pitch 2", 3.0, 2.0) })
        {
            var request = Request(CanonicalNorth, Turned(1, Degrees(yaw), Degrees(pitch)));
            var image = background.Describe(request);
            Assert.Equal((704, 624), (image.Width, image.Height));
            var buffer = new uint[image.Width * image.Height];
            background.Fill(request, image, new ScreenBackgroundPixels(buffer, image.Width, image.Height));
            var times = new double[Runs];
            for (var run = 0; run < Runs; run++)
            {
                var clock = Stopwatch.StartNew();
                background.Fill(request, image, new ScreenBackgroundPixels(buffer, image.Width, image.Height));
                times[run] = clock.Elapsed.TotalMilliseconds;
            }

            Array.Sort(times);
            var median = times[Runs / 2];
            output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"{image.Width} x {image.Height} | {name} | {median:F3} | {times[0]:F3} | {BudgetMilliseconds:F0} | " +
                $"{(median <= BudgetMilliseconds ? "yes" : "no")}"));
            Assert.Contains(buffer, static pixel => pixel != 0xFF000000u);
        }
    }
}

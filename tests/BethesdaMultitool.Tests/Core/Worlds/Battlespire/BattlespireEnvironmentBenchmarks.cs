using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Worlds.Battlespire;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Presentation;
using Xunit;
using static BethesdaMultitool.Tests.Core.Worlds.Battlespire.BattlespireEnvironmentTestData;

namespace BethesdaMultitool.Tests.Core.Worlds.Battlespire;

/// <summary>
///     Fill times of the environment renderer (design review R-4): a refill runs on the renderer's thread whenever the
///     content key changes, which on a still camera over a sky and water line is when the sky steps (10 times a second at
///     the interface divisor 100) or the water's frame turns (7 times a second), 13 a second at most; a walk changes the
///     key only through the eye's height, the covered rows and the orientation. Measured over the synthetic line-3
///     renderer (sky and water, <see cref="BattlespireEnvironmentTestData.LakeRenderer" />) at 1920 x 1080 and
///     3840 x 2160, level (the row path) and rolled (the pixel path), after one warm-up fill.
/// </summary>
/// <remarks>
///     Reported, not asserted (a benchmark is no correctness gate): the stated budget is one refill within 33 ms at 1080p
///     (a 30 Hz frame) and 130 ms at 4K; the output says which measurement meets it. Synthetic, so it needs no install
///     (review R-15); explicit, so the default suite does not spend the time.
/// </remarks>
[Trait("Category", TestCategories.Benchmark)]
public sealed class BattlespireEnvironmentBenchmarks(ITestOutputHelper output)
{
    private const int Runs = 7;

    /// <summary>The median and best of seven fills for each view and camera, against the stated budget.</summary>
    [Fact(Explicit = true)]
    public void Fill_TimesAgainstTheBudget()
    {
        var renderer = LakeRenderer();
        output.WriteLine("view | camera | median ms | best ms | budget ms | within budget");
        foreach (var (width, height, budget) in new[] { (1920, 1080, 33.0), (3840, 2160, 130.0) })
        {
            foreach (var rolled in new[] { false, true })
            {
                var camera = rolled ? Rolled(width, height) : Camera(0, -72, 0, 30, 5, width, height);
                var image = renderer.Describe(width, height, camera, 1);
                Assert.Equal(!rolled, BattlespireEnvironmentRenderer.UsesRowPath(image));
                Assert.False(image.SkyRows.IsEmpty);
                Assert.False(image.WaterRows.IsEmpty);
                var buffer = new uint[image.Width * image.Height];
                renderer.Fill(image, new ScreenBackgroundPixels(buffer, image.Width, image.Height));
                var times = new double[Runs];
                for (var run = 0; run < Runs; run++)
                {
                    var clock = Stopwatch.StartNew();
                    renderer.Fill(image, new ScreenBackgroundPixels(buffer, image.Width, image.Height));
                    times[run] = clock.Elapsed.TotalMilliseconds;
                }

                Array.Sort(times);
                var median = times[Runs / 2];
                output.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"{image.Width} x {image.Height} | {(rolled ? "rolled (pixel path)" : "level (row path)")} | " +
                    $"{median:F1} | {times[0]:F1} | {budget:F0} | {(median <= budget ? "yes" : "no")}"));
                Assert.Contains(buffer, static pixel => pixel != 0);
            }
        }
    }

    /// <summary>A camera at the line's start height looking 5 degrees up, rolled by an up hint tilted off world up.</summary>
    private static CameraFrame Rolled(int width, int height)
    {
        var pose = new CameraPose(Document(0, -72, 0), Vector3.Normalize(new Vector3(0, 0.087f, -0.996f)),
            Vector3.Normalize(new Vector3(0.3f, 1, 0)));
        return new CameraFrame(pose, CameraLens.Perspective((float)FieldOfView, 16f, 1e9f), width / (float)height);
    }
}

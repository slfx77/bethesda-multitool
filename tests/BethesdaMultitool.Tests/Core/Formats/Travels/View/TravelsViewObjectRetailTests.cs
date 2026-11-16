using System.Security.Cryptography;
using BethesdaMultitool.CLI.Commands.Classic;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.View;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the object layer on the retail JARs: the object pictures the art tables
///     name exist and have their measured sizes, and the screen export WITH objects equals the frames captured from the
///     running games at the 41 positions of <see cref="TravelsViewRetailTests.RetailViews_EqualTheCapturedFrames" />.
/// </summary>
/// <remarks>
///     <para>
///         <b>What a capture can show.</b> No captured view frame shows a monster at its start cell, because monsters
///         move, and none shows a chest (TRAVELS-3D emulator/COMPARE-MAP.md section 3 and "What it does not establish"), so no frame of an object is
///         pinned here. The captured positions are views in which no object stood (emulator/COMPARE-VIEW.md, "What it
///         does not establish"): the export with objects must draw nothing there either, and a slot rule, a rotation, a
///         hiding rule or a person offer that puts something where the game drew nothing fails
///         <see cref="RetailViews_WithObjects_EqualTheCapturedFrames" />. A failure is a finding about the slot
///         specification or the port; the expected digests are D2's and are never edited to pass.
///     </para>
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class TravelsViewObjectRetailTests
{
    // Measured: TestOutput/mobile-20261111/TRAVELS-3D/measure/pictures-dawnstar.tsv, the line of each picture (name,
    // width, height in columns 2 to 4).
    private static readonly (string Name, int Width, int Height)[] DawnstarSizes =
    [
        ("ban_male_body.png", 144, 108), // line 11
        ("ban_male_heads.png", 72, 24), // line 14
        ("ban_male_gloves.png", 73, 44), // line 13
        ("ban_male_neck.png", 31, 21), // line 17
        ("ban_male_mask.png", 21, 11), // line 15
        ("ban_male_mid.png", 36, 96), // line 16
        ("ban_male_far.png", 18, 48), // line 12
        ("ban_fem_body.png", 102, 108), // line 4
        ("ban_fem_heads.png", 72, 24), // line 7
        ("ban_fem_gloves.png", 52, 28), // line 6
        ("ban_fem_mask.png", 23, 10), // line 9
        ("ban_fem_knife.png", 34, 18), // line 8
        ("ban_fem_mid.png", 36, 96), // line 10
        ("ban_fem_far.png", 18, 48), // line 5
        ("icebody.png", 216, 108), // line 26
        ("icepole.png", 16, 108), // line 28
        ("icebreastplate.png", 45, 59), // line 27
        ("iceshield.png", 32, 67), // line 29
        ("ice_mid.png", 36, 96), // line 25
        ("ice_far.png", 18, 48), // line 24
        ("trollbody.png", 324, 108), // line 35
        ("trollmid.png", 60, 96), // line 37
        ("trollfar.png", 30, 48), // line 36
        ("wardenbody.png", 220, 108), // line 41
        ("wardenmid.png", 60, 96), // line 43
        ("wardenfar.png", 30, 48), // line 42
        ("chestnearclosed.png", 55, 47), // line 20
        ("chestmidclosed.png", 27, 23), // line 19
        ("chestfarclosed.png", 13, 11) // line 18
    ];

    // Measured: TestOutput/mobile-20261111/BOARDS/stormhold-dawnstar/measure/measure_j2me-out.txt lines 43 to 45.
    private static readonly (string Name, int Width, int Height)[] StormholdHeadSizes =
    [
        ("trainer_male_heads.cus", 140, 49), // line 43
        ("trainerfemheads.cus", 212, 53), // line 44
        ("wardenheads4bit.cus", 137, 61) // line 45
    ];

    /// <summary>
    ///     Every picture of the game's art table (29 for Dawnstar: its 26 monster pictures and 3 chests; 31 for
    ///     Stormhold: its 28 named monster pictures and 3 chests) is in the install and decodes: Dawnstar's as members
    ///     of <c>imgfiles.lmp</c>, Stormhold's as loose <c>.cus</c> files (its five skipped names have no file, Measured:
    ///     measure_j2me-out.txt lines 57 and 58, and the table holds no entry for them). Control: a misspelled name in
    ///     the table is refused by the store.
    /// </summary>
    /// <param name="dawnstar">The game.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RetailArt_EveryPictureIsInTheInstall(bool dawnstar)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = Jar(dawnstar);
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage(What(dawnstar)));
        var view = View(dawnstar);
        var art = TravelsObjectArt.For(view.Game);
        var expected = 31;
        if (dawnstar)
        {
            expected = 29;
        }

        Assert.Equal(expected, art.PictureNames.Length);
        var pictures = TravelsObjectPictures.Read(view, jar, art.PictureNames);
        Assert.Equal(expected, pictures.Names.Count);
    }

    /// <summary>
    ///     Dawnstar's 26 monster pictures and 3 chest pictures read with the measured sizes (pictures-dawnstar.tsv);
    ///     the frame cuts of the near composition divide these widths. Control: a store that reads a loose file of
    ///     another size, or the wrong member, gives another size.
    /// </summary>
    [Fact]
    public void RetailDawnstar_PicturesHaveTheMeasuredSizes()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = RealAssetPaths.Travels.DawnstarJar();
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage(What(true)));
        var pictures = TravelsObjectPictures.Read(TravelsViewGame.Dawnstar, jar,
            DawnstarSizes.Select(static size => size.Name));

        foreach (var (name, width, height) in DawnstarSizes)
        {
            var picture = pictures[name];
            Assert.True((width, height) == (picture.Width, picture.Height),
                $"{name} reads {picture.Width} x {picture.Height}; measured {width} x {height}.");
        }
    }

    /// <summary>
    ///     Stormhold's three head sheets read with the measured sizes (measure_j2me-out.txt lines 43 to 45), so frame
    ///     widths 35, 53 and 45 (integer division by 4, 4 and 3). Control: a <c>.cus</c> read that swaps width and height.
    /// </summary>
    [Fact]
    public void RetailStormhold_HeadSheetsHaveTheMeasuredSizes()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = RealAssetPaths.Travels.StormholdJar();
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage(What(false)));
        var pictures = TravelsObjectPictures.Read(TravelsViewGame.Stormhold, jar,
            StormholdHeadSizes.Select(static size => size.Name));

        foreach (var (name, width, height) in StormholdHeadSizes)
        {
            var picture = pictures[name];
            Assert.True((width, height) == (picture.Width, picture.Height),
                $"{name} reads {picture.Width} x {picture.Height}; measured {width} x {height}.");
        }
    }

    /// <summary>
    ///     A CONSISTENCY CHECK: Dawnstar map 2 at (17, 30) facing north, with the install's own object tables, has its
    ///     objects placed and draws none of them, so the picture is the wall pass's (the chest at (17, 24) that the
    ///     in-game map shows blue, emulator/COMPARE-MAP.md line 20, is six cells ahead, outside every slot). Control: a
    ///     plan that offered objects by the cell bits instead of the records, or ignored the forward distance, would
    ///     draw the chest.
    /// </summary>
    [Fact]
    public void RetailDawnstarMap2_DrawsNoObjectFrom17_30()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = RealAssetPaths.Travels.DawnstarJar();
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage(What(true)));
        var world = TravelsWorldGame.Dawnstar;
        var data = TravelsWorldInstall.Read(world, jar, TestContext.Current.CancellationToken);
        Assert.NotNull(data.Graph);
        var interiors = TravelsWorldInteriors.Build(world, data.Graph, TestContext.Current.CancellationToken);
        var objects = TravelsWorldObjects.Build(world, data.Graph, interiors, data.ObjectTables,
            TestContext.Current.CancellationToken);
        var map = objects.Map(2);
        Assert.True(map.IsPlaced, map.Provenance.Refusal);
        Assert.Contains(map.Chests, static chest => chest.X == 17 && chest.Y == 24);
        var sampler = new TravelsCellSampler(world.Game, data.Graph,
            [.. objects.Maps.Select(static item => item.Grid!)]);
        Func<int, int, TravelsCellBits> sample = (x, y) => sampler.Sample(2, x, y);
        var walls = TravelsViewCompositor.Compose(TravelsPictureStore.Read(TravelsViewGame.Dawnstar, jar), sample, 2,
            17, 30, 1);

        var plan = TravelsViewObjectPass.Plan(TravelsViewGame.Dawnstar, map, sample, 2, 17, 30, 1);

        Assert.Empty(plan.Draws);
        Assert.Equal(walls.Rgba.ToArray(),
            TravelsViewObjectPass.Draw(walls, plan, new TravelsObjectPictures([])).Rgba.ToArray());
    }

    /// <summary>
    ///     Measured against the running games: at each of the 41 captured positions of
    ///     <see cref="TravelsViewRetailTests.RetailViews_EqualTheCapturedFrames" /> (Dawnstar 20, Stormhold 21:
    ///     emulator/COMPARE-VIEW.md lines 16 to 19), <c>classic screen export</c> WITH objects writes a PNG whose view
    ///     area, under the same overlay masks, has the captured frame's digest. The positions and digests are that test's
    ///     own tables (<see cref="TravelsViewRetailTests.DawnstarViews" />,
    ///     <see cref="TravelsViewRetailTests.StormholdViews" />, <see cref="TravelsViewRetailTests.OverlayRectangles" />),
    ///     never copied. No object stood in those views
    ///     (COMPARE-VIEW.md line 43). Expected to pass, by a walk of the design (Inferred): the town people of the 14
    ///     Dawnstar town positions fall in slots that rock hides or that are never drawn, no position has a person
    ///     straight ahead, Stormhold's camp people are drawn only straight ahead, and no monster or chest of map 2 lies
    ///     in x 15 to 19, y 25 to 33. Control: a slot rule that ignores the hiding pass would draw the town person at
    ///     (12, 8) from (9, 9) facing east.
    /// </summary>
    /// <param name="dawnstar">The game.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RetailViews_WithObjects_EqualTheCapturedFrames(bool dawnstar)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = Jar(dawnstar);
        Assert.SkipWhen(jar is null, RealAssetPaths.SkipMessage(What(dawnstar)));
        var positions = TravelsViewRetailTests.StormholdViews;
        if (dawnstar)
        {
            positions = TravelsViewRetailTests.DawnstarViews;
        }

        var output = Directory.CreateTempSubdirectory("bmt-travels-objects-retail-").FullName;
        try
        {
            var failures = new List<string>();
            foreach (var captured in positions)
            {
                var result = TravelsScreenExport.Export(jar, TravelsWorldIds.Map(captured.Map),
                    $"{captured.X},{captured.Y}", FacingLetter(captured.Facing), output, true,
                    TestContext.Current.CancellationToken);
                var rgba = PngImageDecoder.Decode(File.ReadAllBytes(result.PicturePath)).Pixels.AsSpan().ToArray();
                foreach (var (left, top, width, height) in TravelsViewRetailTests.OverlayRectangles)
                {
                    for (var row = top; row < top + height; row++)
                    {
                        for (var column = left; column < left + width; column++)
                        {
                            var at = 4 * (row * TravelsViewTable.Width + column);
                            rgba[at] = 0;
                            rgba[at + 1] = 0;
                            rgba[at + 2] = 0;
                        }
                    }
                }

                var masked = Convert.ToHexStringLower(SHA256.HashData(rgba));
                if (!string.Equals(captured.Masked, masked, StringComparison.Ordinal))
                {
                    failures.Add($"map {captured.Map}, cell ({captured.X}, {captured.Y}), facing {captured.Facing}: " +
                                 $"with objects, outside the overlays the picture's SHA-256 is {masked}, the captured " +
                                 $"frame's {captured.Masked}.");
                }
            }

            if (failures.Count > 0)
            {
                Assert.Fail(string.Join(Environment.NewLine, failures));
            }
        }
        finally
        {
            Directory.Delete(output, recursive: true);
        }
    }

    /// <summary>The retail JAR of a game, or null.</summary>
    private static string? Jar(bool dawnstar)
    {
        if (dawnstar)
        {
            return RealAssetPaths.Travels.DawnstarJar();
        }

        return RealAssetPaths.Travels.StormholdJar();
    }

    /// <summary>The fixture's name for the skip message.</summary>
    private static string What(bool dawnstar)
    {
        if (dawnstar)
        {
            return "TES Travels: Dawnstar";
        }

        return "TES Travels: Stormhold";
    }

    /// <summary>The view of a game.</summary>
    private static TravelsViewGame View(bool dawnstar)
    {
        if (dawnstar)
        {
            return TravelsViewGame.Dawnstar;
        }

        return TravelsViewGame.Stormhold;
    }

    /// <summary>The command's letter of a facing.</summary>
    private static string FacingLetter(int facing)
    {
        return facing switch
        {
            1 => "n",
            2 => "e",
            3 => "s",
            4 => "w",
            _ => throw new ArgumentOutOfRangeException(nameof(facing), facing, "A facing is 1 to 4.")
        };
    }
}

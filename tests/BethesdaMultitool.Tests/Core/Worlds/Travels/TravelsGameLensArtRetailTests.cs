using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>): the game lens's side art on the retail pictures of Stormhold and Dawnstar, against
///     the game's own screen of a straight corridor (the compositor, itself compared with captures of the running
///     games). The walk is <see cref="TravelsGameLensArtTests" />'s.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class TravelsGameLensArtRetailTests
{
    /// <summary>
    ///     On the retail art every side wall pixel of the corridor reads its own screen column at the promised row
    ///     (the walk states it), most of them their own pixel; where the lens draws the wall's top and bottom edge, the
    ///     art's first and last row of the column is read (the outline runs the whole length); the atlas of the lens's
    ///     ordinary picture and the art fits one palette. The numbers are printed first, then pinned (this code's own
    ///     output, 2026-11-29, so that a change shows): the art's size, the most rows a promised row lies from the
    ///     pixel's own, the palette's entries, and a floor under how many pixels read exactly their own pixel
    ///     (Stormhold at least 12,150 of 14,391, Dawnstar at least 11,280 of 13,976: about 84% and 81%; build 056
    ///     measured 12,217 and 11,353 before the guard grew to twelve columns). Dawnstar's left wall is its own
    ///     art: the walk covers both walls, and a mirrored read of the right wall would fail it.
    /// </summary>
    [Theory]
    [InlineData(false, 1183, 1050, 12150, 2, 213)]
    [InlineData(true, 1350, 1056, 11280, 5, 109)]
    public void TheRetailCorridor_ReadsTheGamesOwnSideWalls(bool dawnstar, int artWidth, int artHeight, int ownAtLeast,
        int largestShift, int paletteEntries)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var jar = dawnstar ? RealAssetPaths.Travels.DawnstarJar() : RealAssetPaths.Travels.StormholdJar();
        Assert.SkipWhen(jar is null,
            RealAssetPaths.SkipMessage(dawnstar ? "TES Travels: Dawnstar" : "TES Travels: Stormhold"));
        var pictures = TravelsPictureStore.Read(dawnstar ? TravelsViewGame.Dawnstar : TravelsViewGame.Stormhold, jar);
        var cut = TravelsSceneArt.Cut(pictures, 2);
        var face = cut.WallFace.WithoutEdges();
        var rows = TravelsGameLens.Measure(pictures, 2, cut.WallHeight, cut.EyeHeight);
        var art = TravelsGameLensArt.Build(pictures, 2, rows, cut.WallHeight, cut.EyeHeight, face.Width, face.Height);
        var lensFace = face.WithLensArt(art);
        var (frame, columns) = TravelsGameLensArtTests.Corridor(pictures);
        var walk = TravelsGameLensArtTests.Walk(art, frame, columns, rows, cut.WallHeight, cut.EyeHeight);
        var atlas = TravelsSceneFadeTable.TryIndexAtlas("wall", lensFace.ImageWidth, lensFace.ImageHeight,
            lensFace.ImageRgba(), art.AtlasArtFirst, art.AtlasArtLast);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"{pictures.Game.Game}: rows {rows}; art {art.Width} x {art.Height} (repeats {art.ColumnRepeat} x " +
            $"{art.RowRepeat} of {face.Width} x {face.Height}), point ({art.PointX:0.###}, {art.PointY:0.###}), slopes " +
            $"{art.SlopeLow:0.####} {art.SlopeHigh:0.####}, near {art.DistanceNear:0.##}, log {art.PeriodLog:0.####}, " +
            $"mirror {art.MirrorX}, right {art.RightColumns}, left {art.LeftColumns}, colors {art.Colors}; {walk}; " +
            $"palette entries {(atlas is { } made ? made.Image.Palette.Length : -1)}, art from " +
            $"{(atlas is { } indexed ? indexed.ArtEntry : -1)} (-1: over 256)");

        Assert.Equal(0, walk.Outside);
        Assert.True(walk.AsPromised == walk.Pixels,
            $"Only {walk.AsPromised} of {walk.Pixels} side wall pixels read the promised row of their column; the " +
            $"first that does not: {walk.FirstMiss}.");
        Assert.Equal(walk.Silhouette, walk.SilhouetteRead);
        Assert.Equal((72, 68), (walk.LeftColumns, walk.RightColumns));
        Assert.Equal(((108, 175), (0, 71)), (art.RightColumns, art.LeftColumns));
        Assert.NotNull(atlas);
        Assert.Equal((artWidth, artHeight), (art.Width, art.Height));
        Assert.True(walk.Own >= ownAtLeast,
            $"Only {walk.Own} of {walk.Pixels} side wall pixels read their own pixel; at least {ownAtLeast} did.");
        Assert.Equal(largestShift, walk.LargestShift);
        Assert.Equal(paletteEntries, atlas.Value.Image.Palette.Length);
    }
}

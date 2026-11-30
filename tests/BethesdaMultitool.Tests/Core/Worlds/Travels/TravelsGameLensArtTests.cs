using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The game lens's side art (<see cref="TravelsGameLensArt" />, <see cref="TravelsSceneLensArt" />) against the
///     game's own screen: the compositor's straight corridor is the reference, and Shared's art map is walked on the
///     CPU (<c>ScenePaletteLightArtMap.Coordinate</c>, the pixel stage's reference) from a screen position to the atlas
///     texel it reads.
/// </summary>
/// <remarks>
///     <para>
///         <b>The drawings.</b> Stormhold: the synthetic brick side wall (<see cref="TravelsSceneTestPictures.SideWall" />)
///         on its sheet, whose left wall the game draws as the right strips mirrored. Dawnstar: the same drawing on the
///         dungeon sheet's right side columns (90 to 161) and, on the left wall's own columns (158 to 229), its mirror
///         image with red and blue swapped: a left wall that is NOT the mirrored right wall, as Dawnstar's own art is
///         not (retail: 5,877 of 12,672 pixels differ).
///     </para>
///     <para>
///         <b>What a pixel must read.</b> The art's rows run between a screen column's own first and last wall row,
///         fitted to the lens's two lines, which are one fit over the whole wall: near the viewer a pixel reads a row
///         a few above or below its own (<see cref="Walk" /> states the promised row). So every side wall pixel must
///         read its own column at the promised row, and the wall's silhouette, where the lens itself draws it
///         (Shared's projection), must read the column's first and last row, the art's outline. On retail about 85% of
///         Stormhold's and 81% of Dawnstar's side wall pixels read exactly their own pixel (build 056: 12,217 of 14,391
///         and 11,353 of 13,976; <c>TravelsGameLensArtRetailTests</c>).
///     </para>
/// </remarks>
public sealed class TravelsGameLensArtTests
{
    private const int MapTwo = 2;

    private const int OrdinaryWidth = 92;

    private const int OrdinaryHeight = 176;

    /// <summary>
    ///     Every side wall pixel of the game's corridor, left and right: the art map lands in the atlas's art half, on a
    ///     texel of the pixel's own screen column, at the row the layout promises (see the type remarks) within one row;
    ///     and where the lens draws the wall's silhouette it reads the column's first and last row. Catches a wall read
    ///     from the other wall's art, a mirrored or shifted column, rows not fitted to the column, and an art placed
    ///     outside the half the art map reaches.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EverySideWallPixelOfTheCorridor_ReadsItsOwnScreenColumn(bool dawnstar)
    {
        var (pictures, art, frame, columns) = Make(dawnstar);
        var cut = TravelsSceneArt.Cut(pictures, MapTwo);
        var rows = TravelsGameLens.Measure(pictures, MapTwo, cut.WallHeight, cut.EyeHeight);

        var walk = Walk(art, frame, columns, rows, cut.WallHeight, cut.EyeHeight);

        // Both walls were walked: 72 columns on the left, 68 on the right (the screen cuts its last column to 14).
        Assert.Equal((72, 68), (walk.LeftColumns, walk.RightColumns));
        Assert.True(walk.Outside == 0, $"{walk.Outside} of {walk.Pixels} side wall pixels read outside the art half.");
        Assert.True(walk.AsPromised == walk.Pixels,
            $"Only {walk.AsPromised} of {walk.Pixels} side wall pixels of {pictures.Game.Game} read the promised row " +
            $"of their column; the first that does not: {walk.FirstMiss}.");
        Assert.True(walk.SilhouetteRead == walk.Silhouette,
            $"Only {walk.SilhouetteRead} of {walk.Silhouette} silhouette points read their column's edge row.");
        Assert.True(walk.Silhouette >= 120, $"Only {walk.Silhouette} silhouette points were walked.");
    }

    /// <summary>What <see cref="Walk" /> counted.</summary>
    /// <param name="Pixels">The side wall pixels of the corridor.</param>
    /// <param name="Own">Those that read their own screen pixel's color.</param>
    /// <param name="AsPromised">Those that read the promised row of their column, within one row.</param>
    /// <param name="Outside">Those the art map lands outside the art half.</param>
    /// <param name="Silhouette">The silhouette points walked: the top and the bottom of every unclipped column.</param>
    /// <param name="SilhouetteRead">Those that read the column's first or last wall row.</param>
    /// <param name="LeftColumns">The left wall's screen columns.</param>
    /// <param name="RightColumns">The right wall's screen columns.</param>
    /// <param name="LargestShift">The most rows a promised row lies from the pixel's own row.</param>
    /// <param name="FirstMiss">The first pixel that does not read its promised row, for the message; else empty.</param>
    internal sealed record WalkResult(int Pixels, int Own, int AsPromised, int Outside, int Silhouette,
        int SilhouetteRead, int LeftColumns, int RightColumns, int LargestShift, string FirstMiss);

    /// <summary>
    ///     Walks every side wall pixel of the game's corridor through the art map (the pixel stage's CPU reference) into
    ///     the art. The promised row of a pixel: in a column the screen clips (its wall reaches the first or the last
    ///     row), the pixel's own row; in any other column, the row at the pixel's share of the way between the lens's
    ///     top and bottom line there (Shared's own projection of the wall's top and floor at that column's depth),
    ///     taken between the column's own first and last wall row. The silhouette points lie 0.2 rows inside those two
    ///     lines.
    /// </summary>
    internal static WalkResult Walk(TravelsSceneLensArt art, byte[] frame, (int First, int Last)?[] columns,
        TravelsGameLensRows rows, float wallHeight, float eyeHeight)
    {
        var map = art.ArtMap("digest", TravelsViewTable.Width / 2f, TravelsViewTable.Height / 2f);
        var lens = TravelsGameLens.For(rows, 1);
        int pixels = 0, own = 0, promised = 0, outside = 0, silhouette = 0, silhouetteRead = 0, left = 0, right = 0;
        var largest = 0;
        var firstMiss = string.Empty;
        for (var x = 0; x < TravelsViewTable.Width; x++)
        {
            if (columns[x] is not { } column)
            {
                continue;
            }

            var isLeft = x < 88;
            if (isLeft)
            {
                left++;
            }
            else
            {
                right++;
            }

            // The depth whose wall the lens draws at this column's center: the right wall stands at column
            // 198 - D / 8, the left at -18 + D / 8, D from the eye's cell's back edge, which lies behind the eye.
            var depth = (isLeft ? 8f * (x + 0.5f + 18f) : 8f * (198f - (x + 0.5f))) -
                        TravelsSceneCamera.BackEdgeClearance;
            var side = isLeft ? -72f : 72f;
            var top = 78f + lens.Project(side, wallHeight - eyeHeight, depth).Item2;
            var bottom = 78f + lens.Project(side, -eyeHeight, depth).Item2;
            var clipped = column.First == 0 || column.Last == TravelsViewTable.Height - 1;
            var count = column.Last - column.First + 1;
            for (var y = column.First; y <= column.Last; y++)
            {
                pixels++;
                var read = Read(art, map, x + 0.5f, y + 0.5f, isLeft);
                if (read is null)
                {
                    outside++;
                    continue;
                }

                if (read == Pixel(frame, x, y))
                {
                    own++;
                }

                var row = y;
                if (!clipped)
                {
                    row = Math.Clamp(column.First + (int)MathF.Floor((y + 0.5f - top) / (bottom - top) * count),
                        column.First, column.Last);
                }

                largest = Math.Max(largest, Math.Abs(row - y));
                if (read == Pixel(frame, x, row) || read == Pixel(frame, x, Math.Max(column.First, row - 1)) ||
                    read == Pixel(frame, x, Math.Min(column.Last, row + 1)))
                {
                    promised++;
                }
                else if (firstMiss.Length == 0)
                {
                    firstMiss = $"({x}, {y}) reads {read}, promised row {row} holds {Pixel(frame, x, row)}";
                }
            }

            if (clipped)
            {
                continue;
            }

            silhouette += 2;
            if (Read(art, map, x + 0.5f, top + 0.2f, isLeft) == Pixel(frame, x, column.First))
            {
                silhouetteRead++;
            }

            if (Read(art, map, x + 0.5f, bottom - 0.2f, isLeft) == Pixel(frame, x, column.Last))
            {
                silhouetteRead++;
            }
        }

        return new WalkResult(pixels, own, promised, outside, silhouette, silhouetteRead, left, right, largest,
            firstMiss);
    }

    /// <summary>
    ///     Where the lens itself draws a wall's top and bottom edge (Shared's projection of the wall's top and floor at
    ///     the depth of a screen column), the art map reads the column's first and its last wall row: the outline the
    ///     art draws along the wall runs its whole length. Catches rows read by their screen position alone (the
    ///     stepped art then loses its outline wherever the lens's line cuts a step).
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheWallsSilhouette_ReadsTheColumnsFirstAndLastRow(bool dawnstar)
    {
        var (pictures, art, frame, columns) = Make(dawnstar);
        var cut = TravelsSceneArt.Cut(pictures, MapTwo);
        var lens = TravelsGameLens.For(TravelsGameLens.Measure(pictures, MapTwo, cut.WallHeight, cut.EyeHeight), 1);
        var map = art.ArtMap("digest", TravelsViewTable.Width / 2f, TravelsViewTable.Height / 2f);
        var walked = 0;
        for (var x = 0; x < TravelsViewTable.Width; x++)
        {
            if (columns[x] is not { } column || column.First == 0 || column.Last == TravelsViewTable.Height - 1)
            {
                continue;
            }

            // The depth whose wall the lens draws at this column's center: the right wall stands at column
            // 198 - D / 8, the left at -18 + D / 8, D from the eye's cell's back edge, 25 behind the eye.
            var left = x < 88;
            var depth = (left ? 8f * (x + 0.5f + 18f) : 8f * (198f - (x + 0.5f))) - TravelsSceneCamera.BackEdgeClearance;
            var side = left ? -72f : 72f;
            var (across, top, _) = lens.Project(side, cut.WallHeight - cut.EyeHeight, depth);
            var (_, bottom, _) = lens.Project(side, -cut.EyeHeight, depth);
            Assert.Equal(x + 0.5f, 88f + across, 2);

            Assert.Equal(Pixel(frame, x, column.First), Read(art, map, x + 0.5f, 78f + top + 0.2f, left));
            Assert.Equal(Pixel(frame, x, column.Last), Read(art, map, x + 0.5f, 78f + bottom - 0.2f, left));
            walked++;
        }

        Assert.True(walked >= 60, $"Only {walked} unclipped columns were walked.");
    }

    /// <summary>
    ///     Dawnstar's left wall is read from its own art, not from the right wall's mirror image: a left pixel whose
    ///     color differs from the mirrored right pixel reads the left one. And just past the fourth cell both walls
    ///     read black: the left one between the two walls' ranges, the right one past its far column (without that
    ///     the right wall read the ordinary half a few depth steps before the fade is black, a thin faded line).
    /// </summary>
    [Fact]
    public void TheLeftWallHasItsOwnArt_AndPastTheFourthCellNoArtIsRead()
    {
        var (_, art, frame, columns) = Make(dawnstar: true);
        var map = art.ArtMap("digest", TravelsViewTable.Width / 2f, TravelsViewTable.Height / 2f);
        var row = (int)art.PointY + 20;
        var left = Pixel(frame, 30, row);
        var mirrored = Pixel(frame, 179 - 30, row);
        Assert.NotNull(columns[30]);
        Assert.NotEqual(mirrored, left);
        Assert.Equal(left, Read(art, map, 30.5f, row + 0.5f, true));

        // Screen column 80 lies between the left wall's last column (71) and the point, and screen column 106 just
        // left of the right wall's far column (108): both past the fourth cell, both black in the art.
        Assert.Equal<(int R, int G, int B)?>((0, 0, 0), Read(art, map, 80.5f, art.PointY, true));
        Assert.Equal<(int R, int G, int B)?>((0, 0, 0), Read(art, map, 106.5f, art.PointY, false));
    }

    /// <summary>
    ///     The atlas: the ordinary picture in the left half, each texel repeated by the art's repeats, the art in the
    ///     right half; and the art gives a screen pixel at least two texels each way where it is coarsest (the left
    ///     wall's nearest column).
    /// </summary>
    [Fact]
    public void TheAtlas_HoldsTheOrdinaryPictureThenTheArt()
    {
        var (_, art, _, _) = Make(dawnstar: false);
        var ordinary = new byte[4 * OrdinaryWidth * OrdinaryHeight];
        for (var at = 0; at < ordinary.Length; at += 4)
        {
            var texel = at / 4;
            ordinary[at] = (byte)(texel % OrdinaryWidth);
            ordinary[at + 1] = (byte)(texel / OrdinaryWidth);
            ordinary[at + 2] = 7;
            ordinary[at + 3] = 255;
        }

        var atlas = art.Atlas(OrdinaryWidth, OrdinaryHeight, ordinary);

        Assert.Equal((art.ColumnRepeat * OrdinaryWidth, art.RowRepeat * OrdinaryHeight), (art.Width, art.Height));
        Assert.Equal(4 * art.AtlasWidth * art.Height, atlas.Length);
        var guard = TravelsSceneLensArt.GuardColumns;
        foreach (var (x, y) in new[]
                 {
                     (guard, 0), (art.Width - 1 - guard, art.Height - 1), (art.Width / 3, art.Height / 2)
                 })
        {
            var at = 4 * (y * art.AtlasWidth + x);
            Assert.Equal((x / art.ColumnRepeat, y / art.RowRepeat, 7),
                ((int)atlas[at], (int)atlas[at + 1], (int)atlas[at + 2]));
            var artAt = 4 * (y * art.AtlasWidth + art.Width + x);
            Assert.True(atlas.AsSpan(artAt, 4).SequenceEqual(art.Rgba.AsSpan(4 * (y * art.Width + x), 4)));
        }

        // The guard columns: after the ordinary picture its first columns again, before the atlas's end its last.
        for (var k = 0; k < guard; k++)
        {
            var row = 4 * (art.Height / 2) * art.AtlasWidth;
            Assert.True(atlas.AsSpan(row + 4 * (art.Width + k), 4).SequenceEqual(atlas.AsSpan(row + 4 * k, 4)));
            Assert.True(atlas.AsSpan(row + 4 * (art.AtlasWidth - guard + k), 4)
                .SequenceEqual(atlas.AsSpan(row + 4 * (art.Width - guard + k), 4)));
        }

        Assert.Equal((art.Width + guard, art.AtlasWidth - 1 - guard), (art.AtlasArtFirst, art.AtlasArtLast));

        // Independent of the constant: a face's own coordinate at its far edge (u = 0.5, the art half's first column)
        // and up to eleven columns past it, as multisampling extrapolates it, reads the ordinary picture's first
        // columns; just before the atlas's end (a coordinate below 0, wrapped) its last columns. A guard of fewer than
        // twelve columns fails here.
        var middle = art.Height / 2;
        foreach (var k in Enumerable.Range(0, 12))
        {
            var start = 4 * (middle * art.AtlasWidth + art.Width + k);
            Assert.Equal((k / art.ColumnRepeat, middle / art.RowRepeat, 7),
                ((int)atlas[start], (int)atlas[start + 1], (int)atlas[start + 2]));
            var end = 4 * (middle * art.AtlasWidth + art.AtlasWidth - 1 - k);
            Assert.Equal(((art.Width - 1 - k) / art.ColumnRepeat, middle / art.RowRepeat, 7),
                ((int)atlas[end], (int)atlas[end + 1], (int)atlas[end + 2]));
        }

        // Coarsest: two neighboring screen columns at the left wall's near end are at least two art columns apart.
        var map = art.ArtMap("digest", TravelsViewTable.Width / 2f, TravelsViewTable.Height / 2f);
        var first = map.Coordinate(0.5f, art.PointY, true)!.Value.U;
        var second = map.Coordinate(1.5f, art.PointY, true)!.Value.U;
        Assert.True(Math.Abs(second - first) * art.AtlasWidth >= TravelsGameLensArt.Oversample,
            $"One screen column is {Math.Abs(second - first) * art.AtlasWidth:0.00} art columns.");
        Assert.Throws<ArgumentException>(() => art.Atlas(OrdinaryWidth + 1, OrdinaryHeight, ordinary));
    }

    /// <summary>The pictures, the side art, the game's corridor and its side wall columns' first and last rows.</summary>
    private static (TravelsViewPictures Pictures, TravelsSceneLensArt Art, byte[] Frame, (int First, int Last)?[] Columns)
        Make(bool dawnstar)
    {
        var pictures = SyntheticPictures(dawnstar);
        var cut = TravelsSceneArt.Cut(pictures, MapTwo);
        var rows = TravelsGameLens.Measure(pictures, MapTwo, cut.WallHeight, cut.EyeHeight);
        var art = TravelsGameLensArt.Build(pictures, MapTwo, rows, cut.WallHeight, cut.EyeHeight, OrdinaryWidth,
            OrdinaryHeight);
        var (frame, columns) = Corridor(pictures);
        return (pictures, art, frame, columns);
    }

    /// <summary>The synthetic pictures of a game (see the type remarks).</summary>
    internal static TravelsViewPictures SyntheticPictures(bool dawnstar)
    {
        return dawnstar
            ? TravelsSceneTestPictures.Dawnstar(named: false, change: DawnstarWalls)
            : TravelsSceneTestPictures.Stormhold(named: false, change: TravelsSceneTestPictures.SideWall);
    }

    /// <summary>
    ///     The game's straight corridor of map 2 facing north as its compositor draws it, and each screen column's side
    ///     wall rows (first and last), null where the column shows no side wall.
    /// </summary>
    internal static (byte[] Frame, (int First, int Last)?[] Columns) Corridor(TravelsViewPictures pictures)
    {
        var corridor = TravelsViewCompositor.Compose(pictures,
            static (x, _) => x == 10 ? TravelsCellBits.Open : TravelsCellBits.Rock, MapTwo, 10, 20, 1);

        // The side wall's rows in each screen column, from the piece the game copied there (the test's own reading).
        var columns = new (int First, int Last)?[TravelsViewTable.Width];
        foreach (var draw in corridor.Columns)
        {
            if (draw.Hit is not { } hit || hit.Gate || hit.Row.Front)
            {
                continue;
            }

            var sheet = pictures[hit.Picture];
            for (var k = 0; k < draw.VisibleWidth; k++)
            {
                var source = hit.SourceStart + (hit.Mirrored ? -k : k);
                var opaque = Enumerable.Range(0, TravelsViewTable.Height)
                    .Where(y => y < sheet.Height && !sheet.IsTransparent(source, y)).ToArray();
                if (opaque.Length > 0)
                {
                    columns[draw.X + k] = (opaque[0], opaque[^1]);
                }
            }
        }

        return (corridor.Rgba.ToArray(), columns);
    }

    /// <summary>
    ///     Dawnstar's dungeon sheet: the synthetic brick side wall on the right wall's columns (wallsr.png's drawing, the
    ///     same columns), and on the left wall's own columns 158 to 229 its mirror image with red and blue swapped.
    /// </summary>
    private static (byte, byte, byte, byte)? DawnstarWalls(string name, int x, int y)
    {
        if (name != "wallsi.png")
        {
            return null;
        }

        if (x is >= 158 and <= 229)
        {
            if (TravelsSceneTestPictures.SideWall("wallsr.png", 161 - (x - 158), y) is not { } mirrored)
            {
                return null;
            }

            return (mirrored.Item3, mirrored.Item2, mirrored.Item1, mirrored.Item4);
        }

        return TravelsSceneTestPictures.SideWall("wallsr.png", x, y);
    }

    /// <summary>The color the art map reads at a screen position, or null when it lands outside the art half.</summary>
    internal static (int R, int G, int B)? Read(TravelsSceneLensArt art, Slfx77.Multitool.Core.Models.ScenePaletteLightArtMap map,
        float gx, float gy, bool left)
    {
        if (map.Coordinate(gx, gy, left) is not { } uv)
        {
            return null;
        }

        var u = uv.U - MathF.Floor(uv.U);
        var column = (int)(u * art.AtlasWidth) - art.Width;
        var row = Math.Min(art.Height - 1, (int)(uv.V * art.Height));

        // Outside the art: the ordinary half, or a guard column at either end of the art half.
        if (column < TravelsSceneLensArt.GuardColumns || column >= art.Width - TravelsSceneLensArt.GuardColumns)
        {
            return null;
        }

        var at = 4 * (row * art.Width + column);
        return (art.Rgba[at], art.Rgba[at + 1], art.Rgba[at + 2]);
    }

    /// <summary>A pixel of the game's 176-column screen.</summary>
    internal static (int R, int G, int B)? Pixel(byte[] frame, int x, int y)
    {
        var at = 4 * (y * TravelsViewTable.Width + x);
        return (frame[at], frame[at + 1], frame[at + 2]);
    }
}

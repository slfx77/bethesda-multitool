using System.Globalization;
using System.Numerics;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Rendering.TopDown;

/// <summary>
///     Renders a top view's levels from its surface set (textured 2D maps design, sections 3.3 to 3.5): the finest level
///     pixel by pixel, every coarser level as the reduction of the finest one, or directly from the per-cell table where the
///     set's direct path holds; each output is premultiplied RGBA8 with sRGB-encoded color, row 0 the smallest map y.
/// </summary>
/// <remarks>
///     <para>
///         <b>Finest level.</b> Pixel (i, j) of a render of the finest level from pixel (x, y) samples the map point at
///         its center (<see cref="TopDownLevelLadder.PixelCenter" />), in double precision relative to the render. A pixel
///         is covered when its center lies inside a triangle, edges included within
///         <see cref="TopDownTriangle.EdgeTolerance" /> of the barycentric weights. OPAQUE and MASK surfaces are
///         depth-tested in one pass: the highest wins, a height within <see cref="HeightTolerance" /> is a tie, broken by
///         the higher tie priority and then the earlier triangle; a MASK texel below the material's cutoff is a hole. BLEND
///         and ADDITIVE surfaces are composited over that result in a second pass, ascending by height and only where they
///         lie above it, a stated approximation for interpenetrating translucent faces.
///     </para>
///     <para>
///         <b>Sampling.</b> A triangle's footprint is the image of a pixel square under its affine texture map. When it
///         spans at most one texel along both axes the pixel takes the single texel under its center, after the sampler's
///         wrap (nearest, exact at 1:1 and when enlarged); otherwise it takes the box average of the texels the footprint's
///         bounding box covers, with fractional coverage at the edges, over premultiplied sRGB bytes, rounded half up.
///         Bounds within <see cref="TexelTolerance" /> of a whole texel are snapped to it: stored texture coordinates are
///         single precision, and a 320-texel world-mapped surface's u at x = 16,384 already carries about 1e-3 texel, so an
///         aligned 2 x 2 block must not be given slivers of its neighbors.
///     </para>
///     <para>
///         <b>Light pictures.</b> A material with a <see cref="TopDownDisplayLight" /> picture takes the light under
///         the pixel's center from it, filtered between texels; a light map is coarser than the textures it lights, so
///         its footprint is not averaged.
///     </para>
///     <para>
///         <b>Coarser levels</b> are the 2 x 2 reductions of the finest level (<see cref="TopDownImage.Reduce" />),
    ///         rendered in bounded parallel chunks of whole coarse pixels. The direct path (<see cref="RenderDirect" />) renders the same
///         bytes from the per-cell table.
///     </para>
///     <para>
///         <b>Bounded reduction</b> (bos-map-layers, design 3.A.2). A set whose options bound the reductions
///         (<see cref="TopDownBuildOptions.MaximumReductionSteps" /> = s) renders a level k above s as the 2^s box reduction
///         of level k - s sampled directly, pixel by pixel as the finest level is: the base level's frame maps by its own
///         density (<see cref="TopDownLevelLadder.PixelsPerUnit" />), its texture footprints are taken at that density, and
///         its triangles are those binned to the level-0 pixels its rectangle covers (the bins are level-0 tiles). Levels 0
///         to s are reductions of level 0 as before; an unbounded set renders every level as before, byte for byte.
///     </para>
///     <para>
///         <b>Height paint</b> (<see cref="RenderHeightsInto" />). The same pixels, the same base level and the same
///         reduction, but each covered pixel of the base render is the OPAQUE and MASK winner's height (the first pass's
///         result, before any BLEND or ADDITIVE fragment composites) encoded through a <see cref="TopDownHeightRamp" />
///         as an opaque color of the ramp's look, gray by default (<see cref="TopDownHeightRamp.Look" />), an uncovered pixel
///         transparent black; heights are encoded and colored before any reduction, so a reduced pixel is the premultiplied
///         mean of ramp colors (never the ramp color of a mean height, nor a look's color of a reduced gray). The direct path
///         never paints heights.
///     </para>
/// </remarks>
internal static class TopDownRasterizer
{
    /// <summary>Heights closer than this (in document units) tie.</summary>
    public const double HeightTolerance = 1e-6;

    /// <summary>
    ///     The texel tolerance of footprints: a footprint at most this much over one texel is a single texel, and a bound
    ///     this close to a whole texel is snapped to it.
    /// </summary>
    public const double TexelTolerance = 1.0 / 1024;

    /// <summary>The usual finest side of a reduction workspace; a coarser single pixel may need a larger side.</summary>
    private const int ReductionSide = 512;

    /// <summary>The bound FloorToInt clamps a pixel coordinate to: a quarter of the int range, so sums stay in range.</summary>
    private const int RowLimit = int.MaxValue / 4;

    /// <summary>
    ///     Whether a surface at a height and tie priority beats the one already drawn: higher by more than
    ///     <see cref="HeightTolerance" />, or tied and of a higher priority. An equal priority keeps the earlier triangle.
    /// </summary>
    /// <param name="height">The candidate's height.</param>
    /// <param name="priority">The candidate's tie priority.</param>
    /// <param name="bestHeight">The drawn surface's height.</param>
    /// <param name="bestPriority">The drawn surface's tie priority.</param>
    /// <returns>True when the candidate wins.</returns>
    public static bool Beats(double height, int priority, double bestHeight, int bestPriority)
    {
        if (height > bestHeight + HeightTolerance)
        {
            return true;
        }

        return height >= bestHeight - HeightTolerance && priority > bestPriority;
    }

    /// <summary>
    ///     Renders a rectangle of one level: directly from the per-cell table when the set's direct path holds, else as the
    ///     reduction of the finest level.
    /// </summary>
    /// <param name="set">The surface set.</param>
    /// <param name="level">The level, 0 being the finest.</param>
    /// <param name="x">The rectangle's first column at that level, from the ladder's origin.</param>
    /// <param name="y">The rectangle's first row.</param>
    /// <param name="width">The rectangle's width in pixels.</param>
    /// <param name="height">The rectangle's height in pixels.</param>
    /// <param name="cancellationToken">Cancels the render.</param>
    /// <returns>Premultiplied RGBA8, width x height, row-major.</returns>
    public static byte[] Render(TopDownSurfaceSet set, int level, int x, int y, int width, int height,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(set);
        RequireRectangle(set, level, width, height);
        var output = new byte[checked(width * height * 4)];
        RenderInto(set, level, x, y, width, height, output, cancellationToken);
        return output;
    }

    /// <summary>Renders directly into exact logical pixel memory, without allocating a final output array.</summary>
    /// <param name="set">The immutable surface set.</param>
    /// <param name="level">The level, zero being finest.</param>
    /// <param name="x">The rectangle's first column.</param>
    /// <param name="y">The rectangle's first row.</param>
    /// <param name="width">The positive pixel width.</param>
    /// <param name="height">The positive pixel height.</param>
    /// <param name="output">Exactly width x height x 4 writable bytes; the caller retains ownership.</param>
    /// <param name="cancellationToken">Cancels rendering; partial output must not be published.</param>
    /// <remarks>Reduction workers reuse bounded pixel and depth scratch; translucent fragments remain per region.</remarks>
    /// <exception cref="ArgumentException">The destination does not have the exact logical length.</exception>
    public static void RenderInto(TopDownSurfaceSet set, int level, int x, int y, int width, int height,
        Memory<byte> output, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(set);
        RequireRectangle(set, level, width, height);
        if (output.Length != checked(width * height * 4))
        {
            throw new ArgumentException("Render output must have the exact logical pixel length.", nameof(output));
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (set.HasDirectPath)
        {
            RenderDirectInto(set, level, x, y, width, height, output, cancellationToken);
        }
        else
        {
            RenderByReductionInto(set, level, x, y, width, height, output, null, cancellationToken);
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>Renders a rectangle of one level's height paint (see the type remarks), allocating the output.</summary>
    /// <param name="set">The surface set.</param>
    /// <param name="level">The level.</param>
    /// <param name="x">The first column.</param>
    /// <param name="y">The first row.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="ramp">The height ramp.</param>
    /// <param name="cancellationToken">Cancels the render.</param>
    /// <returns>
    ///     Premultiplied RGBA8: an opaque color of the ramp's look per covered pixel (gray by default), transparent black
    ///     elsewhere.
    /// </returns>
    public static byte[] RenderHeights(TopDownSurfaceSet set, int level, int x, int y, int width, int height,
        TopDownHeightRamp ramp, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(set);
        RequireRectangle(set, level, width, height);
        var output = new byte[checked(width * height * 4)];
        RenderHeightsInto(set, level, x, y, width, height, output, ramp, cancellationToken);
        return output;
    }

    /// <summary>
    ///     Renders a rectangle of one level's height paint into exact logical pixel memory (see the type remarks): the
    ///     reduction path at the set's reduction bound, never the direct path.
    /// </summary>
    /// <param name="set">The immutable surface set.</param>
    /// <param name="level">The level, zero being finest.</param>
    /// <param name="x">The rectangle's first column.</param>
    /// <param name="y">The rectangle's first row.</param>
    /// <param name="width">The positive pixel width.</param>
    /// <param name="height">The positive pixel height.</param>
    /// <param name="output">Exactly width x height x 4 writable bytes; the caller retains ownership.</param>
    /// <param name="ramp">The height ramp.</param>
    /// <param name="cancellationToken">Cancels rendering; partial output must not be published.</param>
    /// <exception cref="ArgumentException">The destination does not have the exact logical length.</exception>
    public static void RenderHeightsInto(TopDownSurfaceSet set, int level, int x, int y, int width, int height,
        Memory<byte> output, TopDownHeightRamp ramp, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(set);
        RequireRectangle(set, level, width, height);
        if (output.Length != checked(width * height * 4))
        {
            throw new ArgumentException("Render output must have the exact logical pixel length.", nameof(output));
        }

        cancellationToken.ThrowIfCancellationRequested();
        RenderByReductionInto(set, level, x, y, width, height, output, ramp, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>
    ///     How many 2 x 2 reductions a render of a level takes on the reduction path: the level itself, or the set's bound
    ///     when the level lies above it (see the type remarks).
    /// </summary>
    /// <param name="set">The surface set.</param>
    /// <param name="level">The level.</param>
    /// <returns>The steps; the base level is <paramref name="level" /> minus them.</returns>
    public static int ReductionSteps(TopDownSurfaceSet set, int level)
    {
        ArgumentNullException.ThrowIfNull(set);
        return set.MaximumReductionSteps is { } bound && level > bound ? bound : level;
    }

    /// <summary>Renders a rectangle of one level from the per-cell table (the set must hold its direct path).</summary>
    /// <param name="set">The surface set.</param>
    /// <param name="level">The level.</param>
    /// <param name="x">The first column.</param>
    /// <param name="y">The first row.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="cancellationToken">Cancels the render.</param>
    /// <returns>Premultiplied RGBA8.</returns>
    /// <exception cref="InvalidOperationException">The set's direct path does not hold.</exception>
    public static byte[] RenderDirect(TopDownSurfaceSet set, int level, int x, int y, int width, int height,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(set);
        RequireRectangle(set, level, width, height);
        _ = set.Direct ?? throw new InvalidOperationException(
            "The surface set renders by reduction: " + set.Census.DirectPathReason);
        var output = new byte[checked(width * height * 4)];
        RenderDirectInto(set, level, x, y, width, height, output, cancellationToken);
        return output;
    }

    private static void RenderDirectInto(TopDownSurfaceSet set, int level, int x, int y, int width, int height,
        Memory<byte> output, CancellationToken cancellationToken)
    {
        var direct = set.Direct ?? throw new InvalidOperationException(
            "The surface set renders by reduction: " + set.Census.DirectPathReason);
        Parallel.For(0, height, new ParallelOptions { CancellationToken = cancellationToken }, row =>
        {
            var pixels = output.Span.Slice(row * width * 4, width * 4);
            for (var column = 0; column < width; column++)
            {
                TopDownDirectPath.Write(pixels, column * 4, direct.Value(level, x + column, y + row));
            }
        });
    }

    /// <summary>
    ///     Renders a rectangle of one level as the reduction of its base level (the finest level unless the set bounds
    ///     the reductions; see the type remarks), in parallel chunks of whole pixels of the level, with scratch reused
    ///     within each worker.
    /// </summary>
    /// <param name="set">The surface set.</param>
    /// <param name="level">The level.</param>
    /// <param name="x">The first column.</param>
    /// <param name="y">The first row.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="cancellationToken">Cancels the render.</param>
    /// <returns>Premultiplied RGBA8.</returns>
    public static byte[] RenderByReduction(TopDownSurfaceSet set, int level, int x, int y, int width, int height,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(set);
        RequireRectangle(set, level, width, height);
        var output = new byte[checked(width * height * 4)];
        RenderByReductionInto(set, level, x, y, width, height, output, null, cancellationToken);
        return output;
    }

    private static void RenderByReductionInto(TopDownSurfaceSet set, int level, int x, int y, int width, int height,
        Memory<byte> output, TopDownHeightRamp? ramp, CancellationToken cancellationToken)
    {
        var steps = ReductionSteps(set, level);
        var baseLevel = level - steps;
        if (steps == 0)
        {
            RenderAtInto(set, baseLevel, x, y, width, height, output, null, ramp, cancellationToken);
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();
        output.Span.Clear();
        var scale = 1 << steps;
        var side = Math.Max(1, ReductionSide / scale);
        var columns = (width + side - 1) / side;
        var rows = (height + side - 1) / side;
        var capacity = checked(Math.Min(side, width) * scale * Math.Min(side, height) * scale);
        var count = checked(columns * rows);
        var workers = Math.Min(2, count);
        // Two fixed iterations own at most two scratch sets even if the scheduler moves work between threads.
        Parallel.For(0, workers,
            new ParallelOptions { CancellationToken = cancellationToken, MaxDegreeOfParallelism = workers }, worker =>
        {
            ReductionScratch? scratch = null;
            for (var chunk = worker; chunk < count; chunk += workers)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var left = chunk % columns * side;
                var top = chunk / columns * side;
                var chunkWidth = Math.Min(side, width - left);
                var chunkHeight = Math.Min(side, height - top);
                var fineWidth = checked(chunkWidth * scale);
                var fineHeight = checked(chunkHeight * scale);
                var fineX = checked((x + left) * scale);
                var fineY = checked((y + top) * scale);
                // Base-level pixels (level 0 for an unbounded set); the bins are queried at level 0 (TrianglesAt).
                var candidates = TrianglesAt(set, baseLevel, fineX, fineY, fineWidth, fineHeight);
                var frame = new Frame(set.Ladder, baseLevel, fineX, fineY);
                if (!CanDraw(set, candidates, frame, fineWidth, fineHeight, cancellationToken))
                {
                    continue;
                }

                scratch ??= new ReductionScratch(capacity);
                var pixels = scratch.Pixels.AsMemory(0, checked(fineWidth * fineHeight * 4));
                pixels.Span.Clear();
                DrawCandidates(set, candidates, frame, new Canvas(fineWidth, fineHeight, pixels, scratch), ramp,
                    cancellationToken);
                for (var step = 0; step < steps; step++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var reduced = (step % 2 == 0 ? scratch.Reduced : scratch.Pixels)
                        .AsMemory(0, checked(fineWidth / 2 * (fineHeight / 2) * 4));
                    TopDownImage.ReduceInto(pixels.Span, fineWidth, fineHeight, reduced.Span);
                    pixels = reduced;
                    fineWidth /= 2;
                    fineHeight /= 2;
                }

                for (var row = 0; row < chunkHeight; row++)
                {
                    pixels.Span.Slice(row * chunkWidth * 4, chunkWidth * 4)
                        .CopyTo(output.Span.Slice(((top + row) * width + left) * 4, chunkWidth * 4));
                }
            }
        });
    }

    /// <summary>Renders a rectangle of the finest level (see the type remarks).</summary>
    /// <param name="set">The surface set.</param>
    /// <param name="x">The first column at the finest level.</param>
    /// <param name="y">The first row.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="triangles">
    ///     The triangles to test, or null for those binned to the tiles the rectangle overlaps (the bins never change the
    ///     result, only how many triangles are tested).
    /// </param>
    /// <param name="cancellationToken">Cancels the render.</param>
    /// <returns>Premultiplied RGBA8.</returns>
    public static byte[] RenderFinest(TopDownSurfaceSet set, int x, int y, int width, int height,
        IReadOnlyList<int>? triangles = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(set);
        RequireRectangle(set, 0, width, height);
        var output = new byte[checked(width * height * 4)];
        RenderAtInto(set, 0, x, y, width, height, output, triangles, null, cancellationToken);
        return output;
    }

    /// <summary>
    ///     Renders a rectangle of one level directly, pixel by pixel as the finest level is (see the type remarks): the
    ///     level's frame and footprint density, the triangles binned to the level-0 pixels it covers; with a ramp, the
    ///     first pass's heights instead of the composited colors.
    /// </summary>
    private static void RenderAtInto(TopDownSurfaceSet set, int level, int x, int y, int width, int height,
        Memory<byte> output, IReadOnlyList<int>? triangles, TopDownHeightRamp? ramp,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        output.Span.Clear(); // A rented prefix must also initialize uncovered and no-triangle pixels.
        var candidates = triangles is null ? TrianglesAt(set, level, x, y, width, height) : SortedDistinct(triangles);
        var frame = new Frame(set.Ladder, level, x, y);
        if (!CanDraw(set, candidates, frame, width, height, cancellationToken))
        {
            return;
        }

        DrawCandidates(set, candidates, frame, new Canvas(width, height, output), ramp, cancellationToken);
    }

    /// <summary>Rejects only regions whose triangles have empty scans under the unchanged coverage rule.</summary>
    /// <param name="set">The immutable surfaces.</param>
    /// <param name="candidates">The region's conservatively binned triangle indices.</param>
    /// <param name="frame">The pixel frame of the level drawn (the finest, or a bounded reduction's base level).</param>
    /// <param name="width">The region width.</param>
    /// <param name="height">The region height.</param>
    /// <param name="cancellationToken">Cancels a dense empty-region scan between triangle batches.</param>
    /// <returns>Whether any triangle can scan a pixel; no ladder-bound clipping discards authored spill.</returns>
    private static bool CanDraw(TopDownSurfaceSet set, int[] candidates, Frame frame, int width, int height,
        CancellationToken cancellationToken)
    {
        for (var k = 0; k < candidates.Length; k++)
        {
            if ((k & 0xFF) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            if (!new Scan(set.Triangle(candidates[k]), frame, width, height).IsEmpty)
            {
                return true;
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        return false;
    }

    /// <summary>
    ///     Draws the ordered candidates into initialized color and depth storage; with a ramp, the first pass's heights
    ///     instead of the composited colors (see the type remarks).
    /// </summary>
    /// <param name="set">The immutable surfaces.</param>
    /// <param name="candidates">The region's sorted triangle indices.</param>
    /// <param name="frame">The pixel frame of the level drawn (the finest, or a bounded reduction's base level).</param>
    /// <param name="canvas">The output and depth storage, private to this worker.</param>
    /// <param name="ramp">The height ramp, or null for the composited colors.</param>
    /// <param name="cancellationToken">Cancels drawing between triangle batches.</param>
    private static void DrawCandidates(TopDownSurfaceSet set, int[] candidates, Frame frame, Canvas canvas,
        TopDownHeightRamp? ramp, CancellationToken cancellationToken)
    {
        List<int>? blended = null;
        for (var k = 0; k < candidates.Length; k++)
        {
            if ((k & 0xFF) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var index = candidates[k];
            var material = set.Materials[set.Triangle(index).Material];
            if (material.AlphaMode is SceneAlphaMode.Blend or SceneAlphaMode.Additive)
            {
                if (ramp is null)
                {
                    blended ??= [];
                    blended.Add(index);
                }

                continue;
            }

            DrawOpaque(set, index, frame, canvas);
        }

        if (ramp is { } heights)
        {
            PaintHeights(canvas, heights);
        }
        else if (blended is not null)
        {
            Composite(set, blended, frame, canvas);
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>
    ///     The triangles a rectangle of a level can show: those binned to the level-0 tiles its pixels cover (the bins are
    ///     level-0 tiles, so a coarser rectangle is scaled to level 0 first).
    /// </summary>
    private static int[] TrianglesAt(TopDownSurfaceSet set, int level, int x, int y, int width, int height)
    {
        if (level == 0)
        {
            return set.TrianglesIn(x, y, width, height);
        }

        var scale = 1L << level;
        return set.TrianglesIn(FinestPixel(x * scale), FinestPixel(y * scale), FinestPixel(width * scale),
            FinestPixel(height * scale));
    }

    /// <summary>A level-0 pixel coordinate or extent, clamped so the bin query's sums stay in range.</summary>
    private static int FinestPixel(long value)
    {
        return (int)Math.Clamp(value, -RowLimit, RowLimit);
    }

    /// <summary>
    ///     The height paint of a drawn canvas: each covered pixel's height as an opaque color of the ramp's look, gray by
    ///     default (see the type remarks).
    /// </summary>
    private static void PaintHeights(Canvas canvas, TopDownHeightRamp ramp)
    {
        var pixels = canvas.Pixels;
        var look = ramp.Look;
        // Reused scratch is longer than the canvas: only the canvas's own pixels carry this region's coverage.
        var count = canvas.Width * canvas.Height;
        for (var pixel = 0; pixel < count; pixel++)
        {
            if (!canvas.Covered[pixel])
            {
                continue;
            }

            var code = ramp.Encode(canvas.Heights[pixel]);
            (byte R, byte G, byte B) color = look is null ? (code, code, code) : look.Color(code);
            var offset = pixel * 4;
            pixels[offset] = color.R;
            pixels[offset + 1] = color.G;
            pixels[offset + 2] = color.B;
            pixels[offset + 3] = byte.MaxValue;
        }
    }

    /// <summary>Renders a whole level (the interim raster's form), in parallel strips of <paramref name="stripRows" />.</summary>
    /// <param name="set">The surface set.</param>
    /// <param name="level">The level.</param>
    /// <param name="stripRows">The rows a strip holds.</param>
    /// <param name="cancellationToken">Cancels the render.</param>
    /// <returns>Premultiplied RGBA8 of the level's whole extent.</returns>
    public static byte[] RenderLevel(TopDownSurfaceSet set, int level, int stripRows = 256,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(stripRows);
        var width = set.Ladder.PixelWidth(level);
        var height = set.Ladder.PixelHeight(level);
        var output = new byte[checked(width * height * 4)];
        var strips = (height + stripRows - 1) / stripRows;
        Parallel.For(0, strips, new ParallelOptions { CancellationToken = cancellationToken }, strip =>
        {
            var first = strip * stripRows;
            var rows = Math.Min(stripRows, height - first);
            Render(set, level, 0, first, width, rows, cancellationToken).CopyTo(output, first * width * 4);
        });
        return output;
    }

    /// <summary>
    ///     Whether a triangle's finest-level pixel spans more than one texel along an axis (the box average, counted by the
    ///     census as minified at the finest level).
    /// </summary>
    /// <param name="triangle">The triangle.</param>
    /// <param name="image">Its material's image, or null.</param>
    /// <param name="density">The finest level's pixels per map unit.</param>
    /// <returns>True when minified.</returns>
    public static bool IsMinified(in TopDownTriangle triangle, TopDownImage? image, double density)
    {
        if (image is null)
        {
            return false;
        }

        var footprint = Footprint.Of(triangle, image, density);
        return !footprint.Nearest;
    }

    /// <summary>Premultiplied RGBA8 as straight RGBA8, in place: each color channel times 255 over alpha, rounded half up.</summary>
    /// <param name="pixels">The pixels.</param>
    public static void Unpremultiply(Span<byte> pixels)
    {
        for (var offset = 0; offset + 3 < pixels.Length; offset += 4)
        {
            var alpha = pixels[offset + 3];
            if (alpha == 255)
            {
                continue;
            }

            if (alpha == 0)
            {
                pixels[offset] = 0;
                pixels[offset + 1] = 0;
                pixels[offset + 2] = 0;
                continue;
            }

            for (var channel = 0; channel < 3; channel++)
            {
                pixels[offset + channel] = TopDownImage.RoundToByte(pixels[offset + channel] * 255.0 / alpha);
            }
        }
    }

    /// <summary>The alpha a MASK triangle shows at given barycentric weights (its nearest texel's, shaded).</summary>
    internal static double MaskAlpha(TopDownSurfaceSet set, in TopDownTriangle triangle, TopDownMaterial material,
        double w0, double w1, double w2)
    {
        var image = set.Image(material.Image);
        var color = Interpolate(set.Colors(triangle.Colors), w0, w1, w2);
        if (image is null)
        {
            return material.Shade(uint.MaxValue, color).Alpha;
        }

        var u = w0 * triangle.U0 + w1 * triangle.U1 + w2 * triangle.U2;
        var v = w0 * triangle.V0 + w1 * triangle.V1 + w2 * triangle.V2;
        var texelX = TopDownImage.Wrap(FloorToInt(u * image.Width), image.Width, material.WrapU);
        var texelY = TopDownImage.Wrap(FloorToInt(v * image.Height), image.Height, material.WrapV);
        return material.Shade(image.Texel(texelX, texelY), color).Alpha;
    }

    /// <summary>
    ///     The box average of a footprint's texels (see the type remarks), shaded, premultiplied, on the 0 to 255 scale:
    ///     red, green and blue times alpha, and alpha times 255.
    /// </summary>
    /// <param name="material">The material.</param>
    /// <param name="image">Its image.</param>
    /// <param name="sMin">The footprint's smallest texel x.</param>
    /// <param name="sMax">Its largest texel x.</param>
    /// <param name="tMin">Its smallest texel y.</param>
    /// <param name="tMax">Its largest texel y.</param>
    /// <param name="color">The vertex color at the pixel's center, linear.</param>
    /// <returns>The premultiplied average.</returns>
    internal static (double R, double G, double B, double A) Box(TopDownMaterial material, TopDownImage image,
        double sMin, double sMax, double tMin, double tMax, Vector4 color)
    {
        sMin = Snap(sMin);
        sMax = Snap(sMax);
        tMin = Snap(tMin);
        tMax = Snap(tMax);
        var firstX = FloorToInt(sMin);
        var lastX = FloorToInt(Math.Ceiling(sMax));
        var firstY = FloorToInt(tMin);
        var lastY = FloorToInt(Math.Ceiling(tMax));
        double red = 0;
        double green = 0;
        double blue = 0;
        double alpha = 0;
        double total = 0;
        for (var y = firstY; y < lastY; y++)
        {
            var weightY = Math.Min(y + 1, tMax) - Math.Max(y, tMin);
            if (!(weightY > 0))
            {
                continue;
            }

            var row = TopDownImage.Wrap(y, image.Height, material.WrapV);
            for (var x = firstX; x < lastX; x++)
            {
                var weightX = Math.Min(x + 1, sMax) - Math.Max(x, sMin);
                if (!(weightX > 0))
                {
                    continue;
                }

                var (r, g, b, a) = material.Shade(image.Texel(TopDownImage.Wrap(x, image.Width, material.WrapU), row),
                    color);
                var weight = weightX * weightY;
                red += weight * r * a;
                green += weight * g * a;
                blue += weight * b * a;
                alpha += weight * a * 255;
                total += weight;
            }
        }

        return total > 0 ? (red / total, green / total, blue / total, alpha / total) : (0, 0, 0, 0);
    }

    /// <summary>A premultiplied average of an OPAQUE material as a packed opaque pixel.</summary>
    internal static uint BoxOpaque(TopDownMaterial material, TopDownImage image, double sMin, double sMax, double tMin,
        double tMax, Vector4 color)
    {
        var (r, g, b, _) = Box(material, image, sMin, sMax, tMin, tMax, color);
        return TopDownDirectPath.Pack(TopDownImage.RoundToByte(r), TopDownImage.RoundToByte(g),
            TopDownImage.RoundToByte(b));
    }

    private static void DrawOpaque(TopDownSurfaceSet set, int index, Frame frame, Canvas canvas)
    {
        ref readonly var triangle = ref set.Triangle(index);
        var scan = new Scan(triangle, frame, canvas.Width, canvas.Height);
        if (scan.IsEmpty)
        {
            return;
        }

        var material = set.Materials[triangle.Material];
        var image = set.Image(material.Image);
        var light = set.Image(material.Light?.Image ?? -1);
        var footprint = image is null ? default : Footprint.Of(triangle, image, frame.Density);
        var colors = set.Colors(triangle.Colors);
        var white = triangle.Colors < 0;
        for (var j = scan.FirstRow; j <= scan.LastRow; j++)
        {
            for (var i = scan.FirstColumn; i <= scan.LastColumn; i++)
            {
                if (!scan.Weights(i, j, out var w0, out var w1, out var w2))
                {
                    continue;
                }

                var height = w0 * triangle.H0 + w1 * triangle.H1 + w2 * triangle.H2;
                var pixel = j * canvas.Width + i;
                if (canvas.Covered[pixel] &&
                    !Beats(height, triangle.TiePriority, canvas.Heights[pixel], canvas.Priorities[pixel]))
                {
                    continue;
                }

                var color = white ? Vector4.One : Interpolate(colors, w0, w1, w2);
                color = light?.Lit(color) ?? color;
                var (r, g, b, alpha) = Sample(material, image, footprint, triangle, w0, w1, w2, color);
                if (material.AlphaMode == SceneAlphaMode.Mask && alpha < material.AlphaCutoff)
                {
                    continue;
                }

                canvas.Set(pixel, r, g, b, height, triangle.TiePriority);
            }
        }
    }

    /// <summary>The second pass: BLEND and ADDITIVE fragments above the opaque result, ascending by height.</summary>
    private static void Composite(TopDownSurfaceSet set, List<int> blended, Frame frame, Canvas canvas)
    {
        var fragments = new List<Fragment>();
        foreach (var index in blended)
        {
            ref readonly var triangle = ref set.Triangle(index);
            var scan = new Scan(triangle, frame, canvas.Width, canvas.Height);
            if (scan.IsEmpty)
            {
                continue;
            }

            var material = set.Materials[triangle.Material];
            var image = set.Image(material.Image);
            var light = set.Image(material.Light?.Image ?? -1);
            var footprint = image is null ? default : Footprint.Of(triangle, image, frame.Density);
            var colors = set.Colors(triangle.Colors);
            for (var j = scan.FirstRow; j <= scan.LastRow; j++)
            {
                for (var i = scan.FirstColumn; i <= scan.LastColumn; i++)
                {
                    if (!scan.Weights(i, j, out var w0, out var w1, out var w2))
                    {
                        continue;
                    }

                    var height = w0 * triangle.H0 + w1 * triangle.H1 + w2 * triangle.H2;
                    var pixel = j * canvas.Width + i;
                    if (canvas.Covered[pixel] && height <= canvas.Heights[pixel] + HeightTolerance)
                    {
                        continue;
                    }

                    var color = Interpolate(colors, w0, w1, w2);
                    var (r, g, b, alpha) = Sample(material, image, footprint, triangle, w0, w1, w2,
                        light?.Lit(color) ?? color);
                    fragments.Add(new Fragment(pixel, height, index, r * alpha / 255, g * alpha / 255,
                        b * alpha / 255, alpha, material.AlphaMode == SceneAlphaMode.Additive));
                }
            }
        }

        fragments.Sort(CompareFragments);
        var position = 0;
        while (position < fragments.Count)
        {
            var pixel = fragments[position].Pixel;
            var offset = pixel * 4;
            var red = canvas.Pixels[offset] / 255.0;
            var green = canvas.Pixels[offset + 1] / 255.0;
            var blue = canvas.Pixels[offset + 2] / 255.0;
            var alpha = canvas.Pixels[offset + 3] / 255.0;
            for (; position < fragments.Count && fragments[position].Pixel == pixel; position++)
            {
                var fragment = fragments[position];
                if (fragment.Additive)
                {
                    red = Math.Min(1, red + fragment.Red);
                    green = Math.Min(1, green + fragment.Green);
                    blue = Math.Min(1, blue + fragment.Blue);
                    alpha = Math.Min(1, alpha + fragment.Alpha);
                }
                else
                {
                    var keep = 1 - fragment.Alpha;
                    red = fragment.Red + red * keep;
                    green = fragment.Green + green * keep;
                    blue = fragment.Blue + blue * keep;
                    alpha = fragment.Alpha + alpha * keep;
                }
            }

            canvas.Pixels[offset] = TopDownImage.RoundToByte(red * 255);
            canvas.Pixels[offset + 1] = TopDownImage.RoundToByte(green * 255);
            canvas.Pixels[offset + 2] = TopDownImage.RoundToByte(blue * 255);
            canvas.Pixels[offset + 3] = TopDownImage.RoundToByte(alpha * 255);
        }
    }

    private static int CompareFragments(Fragment left, Fragment right)
    {
        var byPixel = left.Pixel.CompareTo(right.Pixel);
        if (byPixel != 0)
        {
            return byPixel;
        }

        var byHeight = left.Height.CompareTo(right.Height);
        return byHeight != 0 ? byHeight : left.Order.CompareTo(right.Order);
    }

    /// <summary>One sample of a material at a pixel: straight color bytes and alpha, 0 to 1.</summary>
    private static (byte R, byte G, byte B, double Alpha) Sample(TopDownMaterial material, TopDownImage? image,
        Footprint footprint, in TopDownTriangle triangle, double w0, double w1, double w2, Vector4 color)
    {
        if (image is null)
        {
            return material.Shade(uint.MaxValue, color);
        }

        var s = (w0 * triangle.U0 + w1 * triangle.U1 + w2 * triangle.U2) * image.Width;
        var t = (w0 * triangle.V0 + w1 * triangle.V1 + w2 * triangle.V2) * image.Height;
        if (footprint.Nearest)
        {
            var texelX = TopDownImage.Wrap(FloorToInt(s), image.Width, material.WrapU);
            var texelY = TopDownImage.Wrap(FloorToInt(t), image.Height, material.WrapV);
            return material.Shade(image.Texel(texelX, texelY), color);
        }

        var (red, green, blue, alpha) = Box(material, image, s - footprint.HalfWidth, s + footprint.HalfWidth,
            t - footprint.HalfHeight, t + footprint.HalfHeight, color);
        if (!(alpha > 0))
        {
            return (0, 0, 0, 0);
        }

        var straight = 255 / alpha;
        return (TopDownImage.RoundToByte(red * straight), TopDownImage.RoundToByte(green * straight),
            TopDownImage.RoundToByte(blue * straight), alpha / 255);
    }

    private static Vector4 Interpolate((Vector4 A, Vector4 B, Vector4 C) colors, double w0, double w1, double w2)
    {
        return colors.A * (float)w0 + colors.B * (float)w1 + colors.C * (float)w2;
    }

    private static double Snap(double value)
    {
        var nearest = Math.Round(value);
        return Math.Abs(value - nearest) <= TexelTolerance ? nearest : value;
    }

    private static int FloorToInt(double value)
    {
        var floor = Math.Floor(value);
        if (!double.IsFinite(floor))
        {
            return 0;
        }

        return (int)Math.Clamp(floor, -RowLimit - 1, RowLimit);
    }

    private static int[] SortedDistinct(IReadOnlyList<int> triangles)
    {
        var sorted = new SortedSet<int>(triangles);
        var indices = new int[sorted.Count];
        sorted.CopyTo(indices);
        return indices;
    }

    private static void RequireRectangle(TopDownSurfaceSet set, int level, int width, int height)
    {
        if (level < 0 || level >= set.Ladder.LevelCount)
        {
            throw new ArgumentOutOfRangeException(nameof(level), level, string.Create(CultureInfo.InvariantCulture,
                $"The ladder holds levels 0 to {set.Ladder.LevelCount - 1}."));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
    }

    /// <summary>
    ///     A render's frame: the ladder's origin, the density of the level it samples (the finest level's, or a bounded
    ///     reduction's base level's) and the render's first pixel at that level.
    /// </summary>
    private readonly record struct Frame(double OriginX, double OriginY, double Density, int FirstX, int FirstY)
    {
        public Frame(TopDownLevelLadder ladder, int level, int firstX, int firstY)
            : this(ladder.Origin.X, ladder.Origin.Y, ladder.PixelsPerUnit(level), firstX, firstY)
        {
        }

        /// <summary>A map x in the render's pixel space (pixel i's center at i + 0.5).</summary>
        public double PixelX(double mapX)
        {
            return (mapX - OriginX) * Density - FirstX;
        }

        /// <summary>A map y in the render's pixel space.</summary>
        public double PixelY(double mapY)
        {
            return (mapY - OriginY) * Density - FirstY;
        }
    }

    /// <summary>A triangle's corners in a render's pixel space and the pixel rows and columns its centers can cover.</summary>
    private readonly struct Scan
    {
        private readonly double _ax;
        private readonly double _ay;
        private readonly double _bx;
        private readonly double _by;
        private readonly double _cx;
        private readonly double _cy;
        private readonly double _area;

        public Scan(in TopDownTriangle triangle, Frame frame, int width, int height)
        {
            _ax = frame.PixelX(triangle.X0);
            _ay = frame.PixelY(triangle.Y0);
            _bx = frame.PixelX(triangle.X1);
            _by = frame.PixelY(triangle.Y1);
            _cx = frame.PixelX(triangle.X2);
            _cy = frame.PixelY(triangle.Y2);
            _area = (_bx - _ax) * (_cy - _ay) - (_by - _ay) * (_cx - _ax);
            // One pixel of slack on each side: the barycentric test decides, edges included within its tolerance.
            FirstColumn = Bound(Math.Floor(Math.Min(_ax, Math.Min(_bx, _cx)) - 0.5) - 1, width);
            LastColumn = Bound(Math.Ceiling(Math.Max(_ax, Math.Max(_bx, _cx)) - 0.5) + 1, width) - 1;
            FirstRow = Bound(Math.Floor(Math.Min(_ay, Math.Min(_by, _cy)) - 0.5) - 1, height);
            LastRow = Bound(Math.Ceiling(Math.Max(_ay, Math.Max(_by, _cy)) - 0.5) + 1, height) - 1;
        }

        public int FirstColumn { get; }

        public int LastColumn { get; }

        public int FirstRow { get; }

        public int LastRow { get; }

        public bool IsEmpty => !(Math.Abs(_area) > 1e-12) || !double.IsFinite(_area) || FirstColumn > LastColumn ||
                               FirstRow > LastRow;

        /// <summary>Whether pixel (i, j)'s center is covered, and its barycentric weights.</summary>
        public bool Weights(int i, int j, out double w0, out double w1, out double w2)
        {
            var px = i + 0.5;
            var py = j + 0.5;
            w0 = ((_bx - px) * (_cy - py) - (_by - py) * (_cx - px)) / _area;
            w1 = ((_cx - px) * (_ay - py) - (_cy - py) * (_ax - px)) / _area;
            w2 = 1 - w0 - w1;
            return w0 >= -TopDownTriangle.EdgeTolerance && w1 >= -TopDownTriangle.EdgeTolerance &&
                   w2 >= -TopDownTriangle.EdgeTolerance;
        }

        /// <summary>
        ///     A pixel bound clamped to 0 to <paramref name="count" />: a first index as it is, a last index plus one (so a
        ///     triangle wholly outside the render scans nothing).
        /// </summary>
        private static int Bound(double value, int count)
        {
            if (double.IsNaN(value))
            {
                return 0;
            }

            return (int)Math.Clamp(value, 0, count);
        }
    }

    /// <summary>A triangle's footprint per finest pixel: whether it is one texel, else the half extents of its box.</summary>
    private readonly record struct Footprint(bool Nearest, double HalfWidth, double HalfHeight)
    {
        public static Footprint Of(in TopDownTriangle triangle, TopDownImage image, double density)
        {
            var (duDx, duDy, dvDx, dvDy) = triangle.Gradients();
            var width = (Math.Abs(duDx) + Math.Abs(duDy)) * image.Width / density;
            var height = (Math.Abs(dvDx) + Math.Abs(dvDy)) * image.Height / density;
            var nearest = width <= 1 + TexelTolerance && height <= 1 + TexelTolerance;
            return new Footprint(nearest, width / 2, height / 2);
        }
    }

    /// <summary>One BLEND or ADDITIVE fragment: premultiplied color 0 to 1.</summary>
    private readonly record struct Fragment(
        int Pixel,
        double Height,
        int Order,
        double Red,
        double Green,
        double Blue,
        double Alpha,
        bool Additive);

    /// <summary>Private scratch reused by one reduction worker, never exposed as a completed tile.</summary>
    /// <param name="capacity">The maximum finest pixels in one region.</param>
    private sealed class ReductionScratch(int capacity)
    {
        /// <summary>The finest RGBA pixels, also reused for alternating smaller reductions.</summary>
        public byte[] Pixels { get; } = new byte[checked(capacity * 4)];

        /// <summary>The first 2 x 2 reduction's maximum RGBA bytes, reused for alternate levels.</summary>
        public byte[] Reduced { get; } = new byte[capacity];

        /// <summary>The current region's highest opaque depth, valid only where covered.</summary>
        public double[] Heights { get; } = new double[capacity];

        /// <summary>The current opaque depth tie priorities, valid only where covered.</summary>
        public int[] Priorities { get; } = new int[capacity];

        /// <summary>Coverage cleared on every region, so prior depths cannot affect later chunks.</summary>
        public bool[] Covered { get; } = new bool[capacity];
    }

    /// <summary>The finest-level render being drawn: premultiplied pixels and the depth state of each.</summary>
    private sealed class Canvas
    {
        private readonly Memory<byte> _pixels;

        public Canvas(int width, int height, Memory<byte> pixels, ReductionScratch? scratch = null)
        {
            Width = width;
            Height = height;
            _pixels = pixels;
            Heights = scratch?.Heights ?? new double[width * height];
            Priorities = scratch?.Priorities ?? new int[width * height];
            Covered = scratch?.Covered ?? new bool[width * height];
            // Stale heights and priorities are ignored until this region writes coverage.
            if (scratch is not null)
            {
                Covered.AsSpan(0, width * height).Clear();
            }
        }

        public int Width { get; }

        public int Height { get; }

        public Span<byte> Pixels => _pixels.Span;

        public double[] Heights { get; }

        public int[] Priorities { get; }

        public bool[] Covered { get; }

        public void Set(int pixel, byte r, byte g, byte b, double height, int priority)
        {
            var offset = pixel * 4;
            Pixels[offset] = r;
            Pixels[offset + 1] = g;
            Pixels[offset + 2] = b;
            Pixels[offset + 3] = 255;
            Heights[pixel] = height;
            Priorities[pixel] = priority;
            Covered[pixel] = true;
        }
    }
}

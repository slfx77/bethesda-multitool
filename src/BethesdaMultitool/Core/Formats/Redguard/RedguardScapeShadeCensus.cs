using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     The light rows a terrain's polygons land on under one world's light, counted as RG.EXE draws them
///     (<see cref="RedguardScapeShading" />): every one of the 255 x 255 cells is one planar polygon, or two triangles
///     when <see cref="RedguardScapeShading.IsSplit" /> holds. The B6 verifier's census (<c>v1b_wrap_census.json</c>) counts
///     the same way: ISLAND under world 1 is 74,847 polygons, 72,085 facing the sun, 107 of them wrapped.
/// </summary>
internal sealed class RedguardScapeShadeCensus
{
    private readonly int[] _rows;

    private RedguardScapeShadeCensus(int[] rows, int polygons, int facingSun, int wrapped)
    {
        _rows = rows;
        Polygons = polygons;
        FacingSun = facingSun;
        Wrapped = wrapped;
    }

    /// <summary>The polygons, as RG.EXE draws them.</summary>
    public int Polygons { get; }

    /// <summary>The polygons the sun term applies to (sun . n &lt; 0 under a positive brightness).</summary>
    public int FacingSun { get; }

    /// <summary>The polygons whose 32-bit product wraps in RG.EXE (drawn unshaded here, <see cref="RedguardScapeShade.Wrapped" />).</summary>
    public int Wrapped { get; }

    /// <summary>The polygons drawn with their raw texels (row 63 or more, the wrapped ones included).</summary>
    public int Unshaded => _rows[RedguardScapeShading.UnshadedRow];

    /// <summary>
    ///     The polygon count per <see cref="RedguardScapeShade.VariantRow" />: entries 0 to 62 count the rows below the
    ///     unshaded row, entry 63 every unshaded polygon.
    /// </summary>
    public IReadOnlyList<int> Rows => _rows;

    /// <summary>Counts a terrain's polygons under a light.</summary>
    /// <param name="world">The terrain.</param>
    /// <param name="light">The world's light.</param>
    /// <param name="cancellationToken">Cancels between cell rows.</param>
    /// <returns>The census.</returns>
    public static RedguardScapeShadeCensus Measure(RedguardWldFile world, RedguardScapeLight light,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(light);
        var rows = new int[RedguardScapeShading.UnshadedRow + 1];
        int polygons = 0, facing = 0, wrapped = 0;
        for (var cellZ = 0; cellZ < RedguardWldFile.MapSize - 1; cellZ++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var cellX = 0; cellX < RedguardWldFile.MapSize - 1; cellX++)
            {
                Count(RedguardScapeShading.Shade(light, RedguardScapeShading.NormalAdc(world, cellX, cellZ)));
                if (RedguardScapeShading.IsSplit(world, cellX, cellZ))
                {
                    Count(RedguardScapeShading.Shade(light, RedguardScapeShading.NormalAcb(world, cellX, cellZ)));
                }
            }
        }

        return new RedguardScapeShadeCensus(rows, polygons, facing, wrapped);

        void Count(RedguardScapeShade shade)
        {
            polygons++;
            rows[shade.VariantRow]++;
            if (shade.FacesSun)
            {
                facing++;
            }

            if (shade.Wrapped)
            {
                wrapped++;
            }
        }
    }

    /// <summary>The nonzero rows as <c>row: count</c>, ascending, then the unshaded count.</summary>
    /// <returns>For example <c>36: 2,942; 37: 132; ...; unshaded 8,428</c>.</returns>
    public string DescribeRows()
    {
        var parts = new List<string>();
        for (var row = 0; row < RedguardScapeShading.UnshadedRow; row++)
        {
            if (_rows[row] > 0)
            {
                parts.Add(string.Create(CultureInfo.InvariantCulture, $"{row}: {_rows[row]:N0}"));
            }
        }

        parts.Add(string.Create(CultureInfo.InvariantCulture, $"unshaded {Unshaded:N0}"));
        return string.Join("; ", parts);
    }
}

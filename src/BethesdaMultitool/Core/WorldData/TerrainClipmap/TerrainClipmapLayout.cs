using System.Globalization;
using BethesdaMultitool.Core.WorldData.ObjectLod;

namespace BethesdaMultitool.Core.WorldData.TerrainClipmap;

/// <summary>An axis of the ground plane: X runs east, Y runs north.</summary>
internal enum TerrainClipmapAxis
{
    /// <summary>World X (east).</summary>
    X,

    /// <summary>World Y (north).</summary>
    Y
}

/// <summary>
///     The fixed layout of Fallout 76's five terrain grids (the clipmap levels of <c>BGSLODTerrain</c>) for one world:
///     each level's snap step and origin, from the world's <c>.lod</c> file and the BTD's sample resolution (design r2
///     2.1 and 5.2; FO76-CLIPMAP verify/VERDICT.md row 8, Read + Emulated).
///     <para>
///         Units: a level center is held in 512-unit units (one level-4 sample, 16 file samples); a file sample is 32
///         world units; level L's texel g is file sample g &lt;&lt; L. Each level's center snaps to the NEAREST
///         multiple of its step from its origin: steps 8, 16, 32, 64 and max(128, 8 F5) 512-unit units (1, 2, 4, 8 and,
///         for Appalachia, 32 cells), F5 the <c>.lod</c> file's fifth field
///         (<see cref="ObjectLodSettings.MaxLevel" />). The origins are o_L = (sw rem F5) x 8 - 60 + {0, 4, 12, 28,
///         60}[L], sw the <c>.lod</c> file's int16 south-west cell on that axis and rem the C remainder (the sign of
///         the dividend; Read: 0x551B558 holds the table). Appalachia, (-190, -221, 512, 4, 32): x -300 / -296 / -288 /
///         -272 / -240, y -292 / -288 / -280 / -264 / -232.
///     </para>
///     <para>
///         The game computes the snap in float32 (constants 1/512, 1.0 and 0.5 at 0x4156DDC, 0x4109DE0, 0x4109778);
///         BMT computes it in double. No difference can arise for these magnitudes (cam / 512 below 2^10 in
///         Appalachia, Inferred; the float32 read is pinned only if a test ever shows one).
///     </para>
/// </summary>
internal sealed class TerrainClipmapLayout
{
    /// <summary>The number of grids (clipmap levels 0 to 4).</summary>
    public const int LevelCount = 5;

    /// <summary>The coarsest level, the one whose step follows the <c>.lod</c> file's fifth field.</summary>
    public const int CoarsestLevel = LevelCount - 1;

    /// <summary>A level's window side in its own texels at the game's width (Read, CLIPMAP row 6).</summary>
    public const int WindowTexels = 1024;

    /// <summary>
    ///     A patch's side in its level's texels (16 x 16 texels, 17 vertices a side; Read, CLIPMAP row 10).
    /// </summary>
    public const int PatchTexels = 16;

    /// <summary>A level's patches a side at the game's width (64).</summary>
    public const int PatchesPerSide = WindowTexels / PatchTexels;

    /// <summary>World units per level-0 file sample.</summary>
    public const int UnitsPerSample = 32;

    /// <summary>World units per snap unit (one level-4 texel): the unit a level center is held in.</summary>
    public const int UnitsPerSnapUnit = 512;

    /// <summary>Level-0 file samples per snap unit (16).</summary>
    public const int SamplesPerSnapUnit = UnitsPerSnapUnit / UnitsPerSample;

    /// <summary>World units per cell.</summary>
    public const int UnitsPerCell = 4096;

    /// <summary>Level-0 file samples per cell (128).</summary>
    public const int SamplesPerCell = UnitsPerCell / UnitsPerSample;

    /// <summary>
    ///     The largest fifth field this layout takes: 512, the largest level <see cref="ObjectLodSettings.TryParse" />
    ///     accepts (every retail file holds 32). BMT's bound, so that every center, sample and world coordinate of a
    ///     frame stays exact in int arithmetic.
    /// </summary>
    public const int LargestFifthField = ObjectLodSettings.LargestLevel;

    /// <summary>
    ///     The largest sample resolution this layout takes (2^24; Appalachia's is 25,728): BMT's bound for exact int
    ///     arithmetic, as <see cref="LargestFifthField" />.
    /// </summary>
    public const int LargestResolution = 1 << 24;

    /// <summary>The smallest level-4 step in snap units (the max(128, 8 F5) rule's floor).</summary>
    private const int SmallestCoarsestStep = 128;

    /// <summary>The origin table at 0x551B558, per level (x and y equal; Read).</summary>
    private static readonly int[] OriginOffsets = [0, 4, 12, 28, 60];

    /// <summary>The steps of levels 0 to 3 in snap units (1, 2, 4 and 8 cells; Read).</summary>
    private static readonly int[] FineSteps = [8, 16, 32, 64];

    private readonly int[] _originsX;

    private readonly int[] _originsY;

    private readonly int[] _steps;

    /// <summary>Builds the layout of one world.</summary>
    /// <param name="settings">The world's <c>.lod</c> file (south-west cell and the fifth field).</param>
    /// <param name="sampleResolutionX">The BTD header's level-0 sample resolution on X.</param>
    /// <param name="sampleResolutionY">The BTD header's level-0 sample resolution on Y.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     The fifth field is not a positive power of two (or exceeds <see cref="LargestFifthField" />), or a
    ///     resolution is not a positive multiple of 128 (the BTD reader's own refusal for Fallout 76 files: with it
    ///     res/2 is a multiple of 64 and every level's window starts on a whole texel) or exceeds
    ///     <see cref="LargestResolution" />.
    /// </exception>
    public TerrainClipmapLayout(ObjectLodSettings settings, int sampleResolutionX, int sampleResolutionY)
    {
        var fifth = settings.MaxLevel;
        if (fifth <= 0 || fifth > LargestFifthField || (fifth & (fifth - 1)) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(settings), fifth,
                string.Create(CultureInfo.InvariantCulture,
                    $"the .lod file's fifth field is {fifth}, not a positive power of two up to {LargestFifthField}"));
        }

        ValidateResolution(sampleResolutionX, nameof(sampleResolutionX));
        ValidateResolution(sampleResolutionY, nameof(sampleResolutionY));

        Settings = settings;
        SampleResolutionX = sampleResolutionX;
        SampleResolutionY = sampleResolutionY;
        _steps = [FineSteps[0], FineSteps[1], FineSteps[2], FineSteps[3], Math.Max(SmallestCoarsestStep, 8 * fifth)];
        _originsX = Origins(settings.SwX, fifth);
        _originsY = Origins(settings.SwY, fifth);
    }

    /// <summary>The world's <c>.lod</c> file.</summary>
    public ObjectLodSettings Settings { get; }

    /// <summary>The BTD's level-0 sample resolution on X.</summary>
    public int SampleResolutionX { get; }

    /// <summary>The BTD's level-0 sample resolution on Y.</summary>
    public int SampleResolutionY { get; }

    /// <summary>The BTD's level-0 sample resolution on one axis.</summary>
    /// <param name="axis">The axis.</param>
    /// <returns>The resolution.</returns>
    public int SampleResolution(TerrainClipmapAxis axis)
    {
        return axis == TerrainClipmapAxis.X ? SampleResolutionX : SampleResolutionY;
    }

    /// <summary>
    ///     The file sample at world 0 on one axis: res/2 (world x = 32 (s - res/2); cell c starts at res/2 + 128c,
    ///     <c>BtdFile.CellOriginSampleX</c>; Read, CLIPMAP row 4).
    /// </summary>
    /// <param name="axis">The axis.</param>
    /// <returns>res/2.</returns>
    public int HalfResolution(TerrainClipmapAxis axis)
    {
        return SampleResolution(axis) >> 1;
    }

    /// <summary>A level's snap step in snap units: 8, 16, 32, 64 and max(128, 8 F5) (256 for Appalachia).</summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <returns>The step.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is not 0 to 4.</exception>
    public int Step(int level)
    {
        ValidateLevel(level);
        return _steps[level];
    }

    /// <summary>
    ///     A level's snap origin on one axis in snap units: (sw rem F5) x 8 - 60 + {0, 4, 12, 28, 60}[L].
    /// </summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <param name="axis">The axis (X takes the <c>.lod</c> file's SwX, Y its SwY).</param>
    /// <returns>The origin.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level is not 0 to 4.</exception>
    public int Origin(int level, TerrainClipmapAxis axis)
    {
        ValidateLevel(level);
        return axis == TerrainClipmapAxis.X ? _originsX[level] : _originsY[level];
    }

    /// <summary>
    ///     A level's center on one axis for a camera coordinate: C_L = floor((cam / 512 - o_L) / step_L + 0.5) x step_L
    ///     + o_L, the nearest multiple of the step from the origin, a tie rounding up (Read, CLIPMAP row 8).
    /// </summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <param name="axis">The axis.</param>
    /// <param name="camera">The camera's world coordinate on that axis.</param>
    /// <returns>The center in snap units (512 world units).</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     The level is not 0 to 4, or the camera is not finite or its center does not fit an int.
    /// </exception>
    public int Snap(int level, TerrainClipmapAxis axis, double camera)
    {
        var origin = Origin(level, axis);
        var step = _steps[level];
        var center = (Math.Floor((((camera / UnitsPerSnapUnit) - origin) / step) + 0.5) * step) + origin;
        if (!(center >= int.MinValue && center <= int.MaxValue))
        {
            throw new ArgumentOutOfRangeException(nameof(camera), camera,
                "the camera coordinate must be finite and its grid center must fit an int");
        }

        return (int)center;
    }

    /// <summary>Throws unless <paramref name="level" /> is 0 to 4.</summary>
    /// <param name="level">A level.</param>
    /// <exception cref="ArgumentOutOfRangeException">The level is not 0 to 4.</exception>
    internal static void ValidateLevel(int level)
    {
        if (level is < 0 or > CoarsestLevel)
        {
            throw new ArgumentOutOfRangeException(nameof(level), level, "a terrain grid level is 0 to 4");
        }
    }

    private static int[] Origins(short southWestCell, int fifth)
    {
        // C# % is the C remainder (the sign of the dividend), the game's: -190 rem 32 = -30, -221 rem 32 = -29.
        var baseOrigin = ((southWestCell % fifth) * 8) - OriginOffsets[CoarsestLevel];
        var origins = new int[LevelCount];
        for (var level = 0; level < LevelCount; level++)
        {
            origins[level] = baseOrigin + OriginOffsets[level];
        }

        return origins;
    }

    private static void ValidateResolution(int resolution, string name)
    {
        if (resolution <= 0 || resolution > LargestResolution || (resolution & 127) != 0)
        {
            throw new ArgumentOutOfRangeException(name, resolution,
                "a Fallout 76 BTD resolution is a positive multiple of 128 (here at most 2^24)");
        }
    }
}

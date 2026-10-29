using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Vegetation;

/// <summary>
///     Oblivion.exe 1.2.0416's grass placement, as pure functions: the area parameters 0x004C0640 builds for a LAND,
///     CreateGrass 0x004EA8A0 for one (eval cell, parameter) and AddGrass 0x007C4F50 for the instances it placed, in
///     0x004EB3F0's order. Docs: docs/formats/oblivion-grass-creategrass-20261028.md; evidence
///     TestOutput/re-wave-20261028/OB-GRASS (investigator, verifier, design, review).
///     <para>
///         Every rule here is the verifier's CONFIRMED read (C1 to C6, C8 to C11, C13, C15, corrections K1 to K4)
///         unless its remark names a stated approximation (SA). The float discipline is the executable's at x87
///         control word 0x027F (SA-3): every value the executable stores as a float is a (float) cast of a value
///         computed in double. With the stream started at <see cref="Tes4GrassRandom.CellStartState" /> and every
///         eval cell built, this code is pinned to the executable's own instance lists on three Tamriel cells
///         (emulated in the verifier's rig) by Tes4GrassPlacementRetailTests; the package's Python mirror of this
///         code reproduces all 10,592 rows (positions, W values and dimmers).
///     </para>
/// </summary>
internal static class Tes4GrassPlacementRules
{
    /// <summary>0x004C0640 stops a cell's list at 16 parameters (edi &lt; 0x10).</summary>
    internal const int MaxParamsPerEvalCell = 16;

    /// <summary>
    ///     A layer joins an eval cell only when one of the nine vertices around its center has an opacity above
    ///     this: the qword at 0x00A2FC80, which is (double)0.1f, so an opacity of exactly 0.1f does NOT join.
    /// </summary>
    internal const double LayerActivationOpacity = 0.10000000149011612;

    /// <summary>The qword at 0x00A3D8E8: a density neighbor is blended in only when its fraction exceeds it (a double, not 0.01f).</summary>
    internal const double NeighborFractionMinimum = 0.01;

    /// <summary>The packed normal ceiling, the float at 0x00A34F5C (compared against its double twin 0x00A46B18).</summary>
    internal const float PackedComponentMaximum = 0.97f;

    private static readonly int[] NeighborOffsets = [-18, -17, -16, -1, 0, 1, 16, 17, 18];

    /// <summary>
    ///     0x004C0640: the area parameters of every eval cell, in 0x004EB3F0's order (quadrant 0..3, then the eval
    ///     column, then the row). Per quadrant the eval cells are centered at quadrant columns and rows
    ///     size, 3 x size, ... below 16 (2, 6, 10 and 14 for iGrassDensityEvalSize 2; any size but 1, 2, 4 and 8 is
    ///     forced to 2, 0x004C06CD..0x004C06EB). A cell's list is the base texture (weight 1 - the layer opacities),
    ///     then each resolved layer slot with an opacity above 0.1f at one of the nine vertices around the center,
    ///     each texture taking its GNAM grasses in record order: a GNAM that names no GRAS with DATA is skipped and
    ///     not counted (Inferred from TESLandTexture::InitItem; none in Oblivion.esm), the loop stops when more than
    ///     iMaxGrassTypesPerTexure (2) were taken (`jg`, so three) or at 16 parameters. A parameter's 3 x 3 grid is
    ///     the GRAS DATA density / 100 where the vertex's texture weight exceeds fTexturePctThreshold (0.3 in the
    ///     image; below 0 is clamped to 0 and above 1 to 0.9, 0x004C0687..0x004C06BB), else 0, and the grid is
    ///     cleared when the mean of its nine (float-accumulated) values is below the threshold. A cleared parameter
    ///     is still appended: it counts toward the three and the sixteen.
    /// </summary>
    internal static IReadOnlyList<Tes4GrassEvalCell> BuildAreaParams(
        Tes4GrassLand land,
        IReadOnlyDictionary<uint, LandscapeTextureRecord> landTextures,
        IReadOnlyDictionary<uint, GrassRecord> grasses,
        GrassScatterProfile profile)
    {
        ArgumentNullException.ThrowIfNull(land);
        ArgumentNullException.ThrowIfNull(landTextures);
        ArgumentNullException.ThrowIfNull(grasses);
        var evalSize = ResolveEvalSize(profile.EvalRadius);
        var threshold = ClampThreshold(profile.TexturePercentageThreshold);
        var entryLimit = profile.MaxGrassEntriesPerTexture - 1;
        var cells = new List<Tes4GrassEvalCell>(64);
        for (var quadrant = 0; quadrant < Tes4GrassLand.QuadrantCount; quadrant++)
        {
            for (var column = evalSize; column < 16; column += evalSize * 2)
            {
                for (var row = evalSize; row < 16; row += evalSize * 2)
                {
                    var center = row * Tes4GrassLand.QuadrantEdge + column;
                    var parameters = new List<Tes4GrassAreaParam>();
                    var baseTexture = land.BaseTexture(quadrant);
                    if (baseTexture != 0 && landTextures.TryGetValue(baseTexture, out var baseRecord))
                    {
                        TakeGrasses(land, quadrant, center, -1, baseRecord, grasses, threshold, entryLimit,
                            parameters);
                    }

                    for (var slot = 0; slot < Tes4GrassLand.LayerSlots; slot++)
                    {
                        var layerTexture = land.LayerTexture(quadrant, slot);
                        if (layerTexture == 0 || !landTextures.TryGetValue(layerTexture, out var layerRecord) ||
                            !LayerIsActive(land, quadrant, center, slot))
                        {
                            continue;
                        }

                        TakeGrasses(land, quadrant, center, slot, layerRecord, grasses, threshold, entryLimit,
                            parameters);
                    }

                    cells.Add(new Tes4GrassEvalCell(quadrant, center, parameters));
                }
            }
        }

        return cells;
    }

    /// <summary>
    ///     CreateGrass 0x004EA8A0 for one (eval cell, parameter): appends the placed instances to
    ///     <paramref name="into" /> (W left 0 for <see cref="AddGrass" />) and returns how many it placed.
    ///     <list type="bullet">
    ///         <item>
    ///             Count (C4): count = trunc(cellUnits / posRange) &amp; 0xFFFF (cellUnits = evalSize &lt;&lt; 8 = 512;
    ///             the x87 integer indefinite for a quotient outside 32 bits). When it exceeds
    ///             minCount = cellUnits / iMinGrassSize (6), every density of the PARAMETER is divided in place by
    ///             f32(minCount / count), which RAISES it (density creep on every rebuild of the cell), and the count
    ///             becomes minCount.
    ///         </item>
    ///         <item>
    ///             Candidates (C5, C8, C9): (c0 outer, c1 inner) over count x count; g = f32(c x f32(3 / count)),
    ///             index = round to nearest even (FISTP under the ambient control word; Inferred, SA-4), the
    ///             fraction g - index may be negative; the one-sided blend of <see cref="BlendDensity" />;
    ///             chance = trunc(density x 32768): 0 skips with no draw, else a draw at least the chance rejects;
    ///             x = f32(u x posRange + f32(origin + c0 x spacing)) and y likewise, u from
    ///             <see cref="Tes4GrassRandom.SignedUnit" />, origin = the center vertex - 256, spacing =
    ///             f32(cellUnits / count); x and y floored.
    ///         </item>
    ///         <item>
    ///             Terrain (C10, C11, C13, K1, K2): the own land's triangle, else the land of the cell under
    ///             ((int)x &gt;&gt; 12, (int)y &gt;&gt; 12) through <paramref name="neighbor" /> (TES 0x00440590); with no
    ///             such land the candidate is dropped and counted (SA-5; the engine would stand it at -2048 with
    ///             normal (0, 0, 1)). The plane height, then the water gate on it
    ///             (<see cref="GrassPlacementBuilder.PassesWaterGate" />, the eval cell's water height: SA-7), then
    ///             z = floor(height). The normal is the key vertex's stored VNML (C12), renormalized as
    ///             normalize3(2n) with fit to slope and no vertex lighting (GRAS flags bit 2 without bit 0), and the
    ///             slope gate is cos(maxSlope) &lt;= n.z &lt;= cos(minSlope), each bound f32(cos(f32(byte x
    ///             0.01745329238474369))).
    ///         </item>
    ///         <item>
    ///             Packing and color (C14, PARTIAL: its confirmed list): min(f32(n x 0.5 + 0.5), 0.97) added to the
    ///             floored x, y and z; the dimmer f32(0.31 R + 0.37 G + 0.32 B) of the key vertex's VCLR on the own
    ///             land, else of <see cref="Tes4GrassLand.InterpolatedColor" /> at the PACKED position on the other
    ///             land (K1 triangle, fmod fractions).
    ///         </item>
    ///     </list>
    /// </summary>
    internal static int CreateGrass(
        Tes4GrassLand land,
        Tes4GrassEvalCell cell,
        Tes4GrassAreaParam param,
        ref Tes4GrassRandom random,
        Func<int, int, Tes4GrassLand?>? neighbor,
        float? waterHeight,
        GrassScatterProfile profile,
        List<Tes4GrassInstance> into,
        ref Tes4GrassBuildStatistics statistics)
    {
        ArgumentNullException.ThrowIfNull(land);
        ArgumentNullException.ThrowIfNull(cell);
        ArgumentNullException.ThrowIfNull(param);
        ArgumentNullException.ThrowIfNull(into);
        var data = param.Data;
        var cosMin = SlopeCosine(data.MinSlope);
        var cosMax = SlopeCosine(data.MaxSlope);
        var evalSize = ResolveEvalSize(profile.EvalRadius);
        var cellUnits = evalSize << 8;
        var count = CandidateCount(data.PositionRange, cellUnits);
        var minCount = cellUnits / Math.Max(1, (int)profile.MinGrassSize);
        var density = param.Density;
        if (minCount < count)
        {
            var scale = (float)((double)minCount / count);
            for (var i = 0; i < density.Length; i++)
            {
                density[i] = (float)((double)density[i] / scale);
            }

            count = minCount & 0xFFFF;
        }

        if (count == 0)
        {
            return 0;
        }

        var step3 = (float)(3.0 / count);
        var spacing = (float)((double)cellUnits / count);
        var centerVertex = land.VertexWorldXY(cell.Quadrant, cell.Center);
        var originX = (float)(centerVertex.X - 256.0);
        var originY = (float)(centerVertex.Y - 256.0);
        var fitToSlope = (data.Flags & 0x04) != 0;
        var vertexLighting = (data.Flags & 0x01) != 0;
        var placed = 0;
        for (var c0 = 0; c0 < count; c0++)
        {
            var gx = (float)(c0 * (double)step3);
            var baseX = (float)(originX + c0 * (double)spacing);
            for (var c1 = 0; c1 < count; c1++)
            {
                statistics.Candidates++;
                var baseY = (float)(c1 * (double)spacing + originY);
                var gy = (float)(c1 * (double)step3);
                var candidateDensity = BlendDensity(density, gx, gy);
                var chance = unchecked((int)(long)(candidateDensity * 32768.0));
                if (chance == 0)
                {
                    statistics.DensityZero++;
                    continue;
                }

                if (random.RandChance() >= chance)
                {
                    statistics.ChanceRejected++;
                    continue;
                }

                var x = (float)(random.SignedUnit() * (double)data.PositionRange + baseX);
                var y = (float)(random.SignedUnit() * (double)data.PositionRange + baseY);
                x = (float)Math.Floor(x);
                y = (float)Math.Floor(y);

                Tes4GrassLand source;
                Tes4LandTriangle triangle;
                var own = land.FindTriangle(x, y);
                var outside = !own.HasValue;
                if (own.HasValue)
                {
                    source = land;
                    triangle = own.Value;
                }
                else
                {
                    statistics.NeighborLand++;
                    var neighborLand = neighbor?.Invoke((int)x >> 12, (int)y >> 12);
                    var other = neighborLand?.FindTriangle(x, y);
                    if (neighborLand is null || !other.HasValue)
                    {
                        statistics.NeighborMissing++;
                        continue;
                    }

                    source = neighborLand;
                    triangle = other.Value;
                }

                var height = source.Height(triangle);
                if (!GrassPlacementBuilder.PassesWaterGate(height, waterHeight, data.UnitsFromWaterAmount,
                        data.UnitsFromWaterType))
                {
                    statistics.WaterRejected++;
                    continue;
                }

                var z = (float)Math.Floor(height);
                var normal = source.KeyNormal(triangle);
                if (fitToSlope && !vertexLighting)
                {
                    normal = Tes4GrassLand.Normalize3(new Vector3(
                        (float)((double)normal.X + normal.X),
                        (float)((double)normal.Y + normal.Y),
                        (float)((double)normal.Z + normal.Z)));
                }

                if (!(cosMax <= normal.Z && normal.Z <= cosMin))
                {
                    statistics.SlopeRejected++;
                    continue;
                }

                var packed = new Vector3(
                    (float)((double)x + PackComponent(normal.X)),
                    (float)((double)y + PackComponent(normal.Y)),
                    (float)((double)z + PackComponent(normal.Z)));
                var color = outside
                    ? source.InterpolatedColor(packed.X, packed.Y) ?? Vector3.Zero
                    : source.KeyColor(triangle);
                var dimmer = (float)(color.X * 0.31 + color.Y * 0.37 + color.Z * 0.32);
                into.Add(new Tes4GrassInstance(param.Grass.FormId, packed, 0f, dimmer, normal, outside,
                    triangle.LatticeKey));
                statistics.Placed++;
                placed++;
            }
        }

        return placed;
    }

    /// <summary>
    ///     AddGrass 0x007C4F50 over the instances CreateGrass placed from <paramref name="start" /> on (C15): per
    ///     instance srand(<see cref="InstanceKey" />), then r1 gives t = f32(r1 / 65534 - 1) and
    ///     v = f32((cr x 0.5 x t + (1 - cr)) x dimmer), 0.99 when at least 1 and 0 below 0; r2 gives
    ///     u = f32((r2 / 32767) x 2 - 1) and W = f32(floor(f32(hr x u x 100)) + v). The dimmer kept on the instance
    ///     stays CreateGrass's (the digest hashes it), not v.
    /// </summary>
    internal static void AddGrass(
        Tes4GrassAreaParam param,
        List<Tes4GrassInstance> instances,
        int start,
        ref Tes4GrassRandom random)
    {
        ArgumentNullException.ThrowIfNull(param);
        ArgumentNullException.ThrowIfNull(instances);
        double colorRange = param.Data.ColorRange;
        double heightRange = param.Data.HeightRange;
        for (var i = start; i < instances.Count; i++)
        {
            var instance = instances[i];
            random.Srand(InstanceKey(instance.Packed));
            var first = random.Rand();
            var t = (float)(first / 65534.0 - 1.0);
            var tint = (float)((colorRange * 0.5 * t + (1.0 - colorRange)) * instance.Dimmer);
            if (tint >= 1f)
            {
                tint = 0.99f;
            }
            else if (tint < 0f)
            {
                tint = 0f;
            }

            var second = random.Rand();
            var u = (float)(second / 32767.0 * 2.0 - 1.0);
            var heightTerm = (float)(heightRange * u * 100.0);
            instances[i] = instance with { W = (float)(Math.Floor(heightTerm) + tint) };
        }
    }

    /// <summary>
    ///     0x004EB3F0's order over a LAND (C8, C18): every eval cell, each parameter in list order, CreateGrass then
    ///     AddGrass over what it placed (only when it placed any). BMT builds every eval cell (no camera gate:
    ///     SA-2) and starts the stream at <paramref name="startState" /> (SA-1). <paramref name="builds" /> above 1
    ///     replays the eval loop over the SAME parameters, each build restarting the stream, and returns the last
    ///     build: the engine's density creep (a test seam; production builds once).
    /// </summary>
    internal static Tes4GrassBuildResult Run(
        Tes4GrassLand land,
        IReadOnlyDictionary<uint, LandscapeTextureRecord> landTextures,
        IReadOnlyDictionary<uint, GrassRecord> grasses,
        Func<int, int, Tes4GrassLand?>? neighbor,
        float? waterHeight,
        GrassScatterProfile profile,
        int builds = 1,
        uint startState = Tes4GrassRandom.CellStartState)
    {
        var cells = BuildAreaParams(land, landTextures, grasses, profile);
        var instances = new List<Tes4GrassInstance>();
        var statistics = default(Tes4GrassBuildStatistics);
        for (var build = 0; build < Math.Max(1, builds); build++)
        {
            var random = new Tes4GrassRandom(startState);
            instances = new List<Tes4GrassInstance>(1024);
            statistics = default;
            foreach (var cell in cells)
            {
                foreach (var param in cell.Params)
                {
                    var start = instances.Count;
                    if (CreateGrass(land, cell, param, ref random, neighbor, waterHeight, profile, instances,
                            ref statistics) > 0)
                    {
                        AddGrass(param, instances, start, ref random);
                    }
                }
            }

            statistics.RandCalls = random.Calls;
        }

        foreach (var cell in cells)
        {
            foreach (var param in cell.Params)
            {
                statistics.Params++;
                if (param.IsAllZero)
                {
                    statistics.AllZeroParams++;
                }
            }
        }

        return new Tes4GrassBuildResult(instances, statistics);
    }

    /// <summary>
    ///     CreateGrass's count before the iMinGrassSize clamp: trunc(cellUnits / posRange) &amp; 0xFFFF, the
    ///     quotient formed in double and truncated by FISTP under control word | 0xC00; a quotient FISTP cannot
    ///     store (infinite, NaN or outside 32 bits) is the x87 integer indefinite 0x80000000, whose low 16 bits are 0.
    /// </summary>
    internal static int CandidateCount(float positionRange, int cellUnits)
    {
        var quotient = cellUnits / (double)positionRange;
        var raw = double.IsFinite(quotient) && quotient >= -2147483648.0 && quotient < 2147483648.0
            ? (int)quotient
            : int.MinValue;
        return raw & 0xFFFF;
    }

    /// <summary>The density index of candidate <paramref name="candidate" /> on one axis: RNE(f32(c x f32(3 / count))).</summary>
    internal static int DensityIndex(int candidate, int count)
    {
        var step3 = (float)(3.0 / count);
        return RoundDensityIndex((float)(candidate * (double)step3));
    }

    /// <summary>
    ///     The one rounding CreateGrass applies to a grid position, round to nearest even (SA-4, Inferred). Both
    ///     <see cref="DensityIndex" /> and <see cref="BlendDensity" /> take it, so a test of either pins the other.
    /// </summary>
    internal static int RoundDensityIndex(float grid)
    {
        return (int)Math.Round(grid, MidpointRounding.ToEven);
    }

    /// <summary>
    ///     The density CreateGrass blends for a candidate at grid position (gx, gy) (C5; 0x004EAAA7..0x004EABA5):
    ///     b = RNE(g), f = f32(g - b) (negative below the index); d00 = the grid at 3 b1 + b0; dX (the next column,
    ///     or the cell itself at index 2) only when fx &gt; 0.01, dXY only when both fractions exceed 0.01, dY only when
    ///     fy &gt; 0.01; density = f32((fx dXY + (1 - fx) dY) fy + (dX fx + d00 (1 - fx)) (1 - fy)).
    /// </summary>
    internal static float BlendDensity(float[] density, float gx, float gy)
    {
        ArgumentNullException.ThrowIfNull(density);
        var b0 = RoundDensityIndex(gx);
        var b1 = RoundDensityIndex(gy);
        double fx = (float)((double)gx - b0);
        double fy = (float)((double)gy - b1);
        var index = b1 * 3 + b0;
        double d00 = density[index];
        double dx;
        double dxy;
        if (fx <= NeighborFractionMinimum)
        {
            dx = 0.0;
            dxy = 0.0;
        }
        else
        {
            dx = b0 < 2 ? density[index + 1] : density[index];
            if (fy <= NeighborFractionMinimum)
            {
                dxy = 0.0;
            }
            else if (b1 < 2)
            {
                dxy = b0 < 2 ? density[index + 4] : density[index + 3];
            }
            else
            {
                dxy = b0 < 2 ? density[index + 1] : density[index];
            }
        }

        double dy;
        if (fy <= NeighborFractionMinimum)
        {
            dy = 0.0;
        }
        else
        {
            dy = b1 < 2 ? density[index + 3] : density[index];
        }

        return (float)((fx * dxy + (1.0 - fx) * dy) * fy + (dx * fx + d00 * (1.0 - fx)) * (1.0 - fy));
    }

    /// <summary>The density blended for candidate (c0, c1) of a count x count grid (<see cref="BlendDensity" />).</summary>
    internal static float CandidateDensity(float[] density, int c0, int c1, int count)
    {
        var step3 = (float)(3.0 / count);
        return BlendDensity(density, (float)(c0 * (double)step3), (float)(c1 * (double)step3));
    }

    /// <summary>One packed normal component: min(f32(n x 0.5 + 0.5), 0.97) (0x004EAF11..0x004EAFA4).</summary>
    internal static float PackComponent(float component)
    {
        var packed = (float)(component * 0.5 + 0.5);
        return packed >= PackedComponentMaximum ? PackedComponentMaximum : packed;
    }

    /// <summary>
    ///     AddGrass's seed (0x007C2990): (int)floor(x) &lt;&lt; 16 | (int)floor(y) &amp; 0xFFFF over the packed
    ///     position.
    /// </summary>
    internal static uint InstanceKey(Vector3 packed)
    {
        return unchecked((uint)(((int)Math.Floor(packed.X) << 16) | ((int)Math.Floor(packed.Y) & 0xFFFF)));
    }

    /// <summary>A slope bound: f32(cos(f32(byte x 0.01745329238474369))) (0x004EA8DB..0x004EA93C).</summary>
    internal static float SlopeCosine(byte degrees)
    {
        return (float)Math.Cos((float)(degrees * 0.01745329238474369));
    }

    private static int ResolveEvalSize(int evalRadius)
    {
        return evalRadius is 1 or 2 or 4 or 8 ? evalRadius : 2;
    }

    private static double ClampThreshold(float threshold)
    {
        if (threshold < 0f)
        {
            return 0.0;
        }

        return threshold > 1f ? 0.9 : threshold;
    }

    private static bool LayerIsActive(Tes4GrassLand land, int quadrant, int center, int slot)
    {
        foreach (var offset in NeighborOffsets)
        {
            if (land.Opacity(quadrant, center + offset, slot) > LayerActivationOpacity)
            {
                return true;
            }
        }

        return false;
    }

    private static void TakeGrasses(
        Tes4GrassLand land,
        int quadrant,
        int center,
        int slot,
        LandscapeTextureRecord texture,
        IReadOnlyDictionary<uint, GrassRecord> grasses,
        double threshold,
        int entryLimit,
        List<Tes4GrassAreaParam> into)
    {
        var taken = 0;
        foreach (var grassFormId in texture.GrassFormIds)
        {
            if (into.Count >= MaxParamsPerEvalCell || taken > entryLimit)
            {
                break;
            }

            if (!grasses.TryGetValue(grassFormId, out var grass) || grass.Data is not { } data)
            {
                continue;
            }

            taken++;
            var authored = (float)(data.Density / 100.0);
            var grid = new float[NeighborOffsets.Length];
            var accumulated = 0f;
            for (var k = 0; k < grid.Length; k++)
            {
                var vertex = center + NeighborOffsets[k];
                var weight = slot < 0 ? land.BaseRemaining(quadrant, vertex) : land.Opacity(quadrant, vertex, slot);
                grid[k] = weight > threshold ? authored : 0f;
                accumulated = (float)((double)grid[k] + accumulated);
            }

            if (accumulated / 9.0 < threshold)
            {
                Array.Clear(grid);
            }

            into.Add(new Tes4GrassAreaParam(grass, data, grid, texture.FormId, slot >= 0));
        }
    }
}

/// <summary>
///     One TESGrassAreaParam: the GRAS, its DATA and the 3 x 3 density grid (dx fastest over -1..1, then dy), which
///     CreateGrass rescales IN PLACE (density creep), so a second build of the same parameters places more grass.
/// </summary>
internal sealed class Tes4GrassAreaParam
{
    internal Tes4GrassAreaParam(GrassRecord grass, GrassData data, float[] density, uint sourceTexture, bool fromLayer)
    {
        Grass = grass;
        Data = data;
        Density = density;
        SourceTexture = sourceTexture;
        FromLayer = fromLayer;
    }

    internal GrassRecord Grass { get; }

    internal GrassData Data { get; }

    /// <summary>The nine densities; CreateGrass writes its rescale back here.</summary>
    internal float[] Density { get; }

    /// <summary>The LTEX whose GNAM list named the GRAS.</summary>
    internal uint SourceTexture { get; }

    /// <summary>True for an ATXT layer's parameter, false for the base texture's.</summary>
    internal bool FromLayer { get; }

    /// <summary>True when every density is 0 (a cleared grid; it still counted toward the limits).</summary>
    internal bool IsAllZero
    {
        get
        {
            foreach (var value in Density)
            {
                if (value != 0f)
                {
                    return false;
                }
            }

            return true;
        }
    }
}

/// <summary>One eval cell: its quadrant, its center vertex (row x 17 + column) and its parameters in list order.</summary>
internal sealed record Tes4GrassEvalCell(int Quadrant, int Center, IReadOnlyList<Tes4GrassAreaParam> Params);

/// <summary>
///     One placed grass instance: the GRAS, the packed position P (floored x, y and z plus the packed normal), the
///     AddGrass W (integer height step plus the color term), CreateGrass's dimmer, the key normal it packed, whether
///     it stood on another cell's land, and whether its key vertex was the lattice vertex.
/// </summary>
internal readonly record struct Tes4GrassInstance(
    uint GrassFormId,
    Vector3 Packed,
    float W,
    float Dimmer,
    Vector3 KeyNormal,
    bool OutsideOwnLand,
    bool LatticeKey);

/// <summary>Counters of one build (the retail pins assert several of them).</summary>
internal record struct Tes4GrassBuildStatistics(
    int Params,
    int AllZeroParams,
    int Candidates,
    int DensityZero,
    int ChanceRejected,
    int NeighborLand,
    int NeighborMissing,
    int WaterRejected,
    int SlopeRejected,
    int Placed,
    int RandCalls);

/// <summary>A build's instances in emission order and its counters.</summary>
internal sealed record Tes4GrassBuildResult(
    IReadOnlyList<Tes4GrassInstance> Instances,
    Tes4GrassBuildStatistics Statistics);

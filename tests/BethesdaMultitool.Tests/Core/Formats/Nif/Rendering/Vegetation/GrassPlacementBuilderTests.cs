using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Vegetation;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Vegetation;

public sealed class GrassPlacementBuilderTests
{
    [Theory]
    [InlineData(BethesdaGame.Fallout3, 80f)]
    [InlineData(BethesdaGame.FalloutNewVegas, 80f)]
    [InlineData(BethesdaGame.Skyrim, 20f)]
    [InlineData(BethesdaGame.Fallout4, 20f)]
    public void Profile_UsesRecoveredShippingDefaults(BethesdaGame game, float expectedMinimumSize)
    {
        var profile = GrassScatterProfile.ForGame(game);
        var falloutPair = game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas;

        Assert.True(profile.Supported);
        Assert.Equal(expectedMinimumSize, profile.MinGrassSize);
        Assert.Equal(2, profile.EvalRadius);
        Assert.Equal(3, profile.MaxGrassEntriesPerTexture);
        Assert.Equal(0f, profile.TexturePercentageThreshold);
        Assert.Equal(
            falloutPair
                ? GrassPositionQuantization.FloorWorldUnits
                : GrassPositionQuantization.HalfRelativeToTwelveCellBlock,
            profile.PositionQuantization);
        // Fallout 3, New Vegas and Skyrim stand grass on the drawn checkerboard triangle (Skyrim: CreateGrass in the
        // TESV.map image, docs/formats/landscape-triangulation-20261027.md); Fallout 4's terrain source is unread.
        // Near misses: Skyrim null (bilinear, as before), and Fallout 4 set too.
        Assert.Equal(
            falloutPair || game == BethesdaGame.Skyrim
                ? TerrainTriangleTopology.AlternatingCheckerboard
                : null,
            profile.TerrainTopology);
        Assert.Equal(falloutPair, profile.FloorSampledHeight);
        // On an interior grid line Skyrim's grass takes GetCoordData's square, the one before the line (ev-15);
        // Fallout 3 and New Vegas keep the square after it (SA-3, owner call OC-4), and Fallout 4 samples bilinearly.
        // Near misses: Skyrim on the square after the line (BMT before 2026-11-20), and the Fallout pair moved along
        // with Skyrim.
        Assert.Equal(
            game == BethesdaGame.Skyrim ? TerrainGridLineOwner.PreviousSquare : TerrainGridLineOwner.NextSquare,
            profile.GridLineOwner);
    }

    [Fact]
    public void Profile_OblivionUsesTheReadCreateGrassValues()
    {
        // Oblivion.exe 1.2.0416's [Grass] values (OB-GRASS C1): iMinGrassSize 80, iGrassDensityEvalSize 2,
        // iMaxGrassTypesPerTexure 2 (`jg`: three entries), fTexturePctThreshold 0x3E99999A and an END distance 3000
        // over the start 2000. X and Y floored, the checkerboard plane, z floored after the water gate
        // (Tes4GrassPlacementRules). Near misses: BMT's former threshold 0, no quantization, bilinear, unfloored.
        var profile = GrassScatterProfile.ForGame(BethesdaGame.Oblivion);

        Assert.True(profile.Supported);
        Assert.Equal(80f, profile.MinGrassSize);
        Assert.Equal(2, profile.EvalRadius);
        Assert.Equal(3, profile.MaxGrassEntriesPerTexture);
        Assert.Equal(0x3E99999A, BitConverter.SingleToInt32Bits(profile.TexturePercentageThreshold));
        Assert.Equal(GrassPositionQuantization.FloorWorldUnits, profile.PositionQuantization);
        Assert.Equal(TerrainTriangleTopology.AlternatingCheckerboard, profile.TerrainTopology);
        // K1: a lattice line goes to the previous square (Tes4GrassLand applies it; the profile records it).
        Assert.Equal(TerrainGridLineOwner.PreviousSquare, profile.GridLineOwner);
        Assert.True(profile.FloorSampledHeight);
        Assert.Equal(2000f, profile.DistanceEnvelope.FadeStart);
        Assert.Equal(1000f, profile.DistanceEnvelope.FadeRange);
        Assert.Equal(3000f, profile.DistanceEnvelope.HardEnd);
    }

    [Fact]
    public void Build_OblivionFloorsHeightAndPacksTheNormal()
    {
        // Oblivion dispatches to Tes4GrassPlacementBuilder: a flat BMT height 123.456 loads as round(15.432) x 8 = 120
        // (the VHGT unit), floors to 120 and packs the flat normal's 0.97, so every translation z is 120.97 and the
        // decoded normal's z lane (M34) is 0.94. Near misses: 123.97 without the unit rounding, 123.456 with BMT's
        // former generic transform.
        var heights = Enumerable.Repeat(123.456f, 33 * 33).ToArray();
        var fixture = CreateFixture(heights, 100, 512f);

        var placements = Build(fixture, BethesdaGame.Oblivion);

        Assert.Equal(56, placements.Count);
        Assert.All(placements, p =>
        {
            Assert.Equal(0f, p.GrassWaveMultiplier);
            Assert.Equal(120.970001f, p.WorldMatrix.Translation.Z);
            Assert.Equal(0.940002441f, p.WorldMatrix.M34);
        });
    }

    [Fact]
    public void Build_InclusiveEngineLimitConsumesThreeGrassLinks()
    {
        var fixture = CreateFixture(CreateFlatHeights(), 100, 512f);
        var grass2 = fixture.Grass with { FormId = fixture.Grass.FormId + 1 };
        var grass3 = fixture.Grass with { FormId = fixture.Grass.FormId + 2 };
        var grass4 = fixture.Grass with { FormId = fixture.Grass.FormId + 3 };
        var landTexture = fixture.LandTexture with
        {
            GrassFormIds = [fixture.Grass.FormId, grass2.FormId, grass3.FormId, grass4.FormId]
        };

        var placements = GrassPlacementBuilder.Build(
            fixture.Cell,
            fixture.Heights,
            new Dictionary<uint, LandscapeTextureRecord> { [landTexture.FormId] = landTexture },
            new Dictionary<uint, GrassRecord>
            {
                [fixture.Grass.FormId] = fixture.Grass,
                [grass2.FormId] = grass2,
                [grass3.FormId] = grass3,
                [grass4.FormId] = grass4
            },
            BethesdaGame.FalloutNewVegas,
            null);

        Assert.Equal(64 * 3, placements.Count);
        Assert.Contains(placements, p => p.FormId == fixture.Grass.FormId);
        Assert.Contains(placements, p => p.FormId == grass2.FormId);
        Assert.Contains(placements, p => p.FormId == grass3.FormId);
        Assert.DoesNotContain(placements, p => p.FormId == grass4.FormId);
    }

    [Fact]
    public void Build_FullDensityBaseTexture_ProducesOneCandidatePerEvaluationChunk()
    {
        var fixture = CreateFixture(CreateFlatHeights(), 100, 512f);

        var placements = Build(fixture, BethesdaGame.FalloutNewVegas);

        // Four 2048-unit quadrants, each evaluated at q=2,6,10,14 on both axes: 4*4*4 = 64.
        Assert.Equal(64, placements.Count);
        Assert.All(placements, p =>
        {
            Assert.True(p.IsGrass);
            Assert.Equal(10f, p.GrassWaveMultiplier);
            Assert.Equal(fixture.Grass.FormId, p.FormId);
            Assert.Equal(fixture.Grass.ModelPath, p.ModelPath);
            Assert.InRange(p.WorldMatrix.Translation.X, 0f, 4096f);
            Assert.InRange(p.WorldMatrix.Translation.Y, 0f, 4096f);
            Assert.Equal(MathF.Floor(p.WorldMatrix.Translation.X), p.WorldMatrix.Translation.X);
            Assert.Equal(MathF.Floor(p.WorldMatrix.Translation.Y), p.WorldMatrix.Translation.Y);
            Assert.Equal(0f, p.WorldMatrix.Translation.Z, 5);
        });
    }

    [Fact]
    public void Build_SkyrimRoundTripsPositionsThroughBlockRelativeHalfPrecision()
    {
        var heights = Enumerable.Repeat(123.456f, 33 * 33).ToArray();
        var fixture = CreateFixture(heights, 100, 512f);

        var placements = Build(fixture, BethesdaGame.Skyrim);

        Assert.NotEmpty(placements);
        Assert.All(placements, p =>
        {
            Assert.Equal(0f, p.GrassWaveMultiplier);
            Assert.Equal((float)(Half)p.WorldMatrix.Translation.X, p.WorldMatrix.Translation.X);
            Assert.Equal((float)(Half)p.WorldMatrix.Translation.Y, p.WorldMatrix.Translation.Y);
            Assert.Equal((float)(Half)123.456f, p.WorldMatrix.Translation.Z);
        });
    }

    [Fact]
    public void Build_FnvUsesCheckerboardTrianglePlaneAndFloorsReturnedHeight()
    {
        var heights = new float[33 * 33];
        for (var y = 0; y < 33; y++)
        {
            for (var x = 0; x < 33; x++)
            {
                heights[y * 33 + x] = ((x + y) & 1) == 0 ? 0f : 80.75f;
            }
        }

        var fixture = CreateFixture(
            heights,
            100,
            512f,
            maxSlope: 90,
            flags: 0x06);

        var placements = Build(fixture, BethesdaGame.FalloutNewVegas);

        Assert.Equal(64, placements.Count);
        var fractionalSamples = 0;
        foreach (var placement in placements)
        {
            var position = placement.WorldMatrix.Translation;
            Assert.True(TerrainSurfaceTopology.TrySampleTriangle(
                heights,
                33,
                position.X,
                position.Y,
                128f,
                TerrainTriangleTopology.AlternatingCheckerboard,
                out var sampledHeight,
                out var sampledNormal));

            if (MathF.Abs(sampledHeight - MathF.Floor(sampledHeight)) > 1e-4f)
                fractionalSamples++;
            Assert.Equal(MathF.Floor(sampledHeight), position.Z);
            Assert.Equal(position, placement.BoundsCenter);

            var placedUp = Vector3.Normalize(new Vector3(
                placement.WorldMatrix.M31,
                placement.WorldMatrix.M32,
                placement.WorldMatrix.M33));
            Assert.InRange(Vector3.Distance(sampledNormal, placedUp), 0f, 1e-5f);
        }

        Assert.True(fractionalSamples > 0);
    }

    [Fact]
    public void Build_SkyrimStandsOnTheCheckerboardTriangleAndItsFaceNormal()
    {
        // Every square twisted: on even squares the zero corners are v00 and v11 (the drawn diagonal), on odd squares
        // v10 and v01. Skyrim's CreateGrass stands a blade on the plane of the triangle GetCoordData chose and fits it
        // to that triangle's unit face normal (TESV.map image; docs/formats/landscape-triangulation-20261027.md). Near
        // misses: the bilinear profile (before the change) puts Z off the plane and tilts the blade by the patch
        // gradient; the fixed diagonal stands it on the wrong plane on every even square. On an interior grid line the
        // blade takes the square before the line (GetCoordData, ev-15); a staging model of BMT's scatter puts one of
        // the 64 on the line y = 1152, where the floor's square (24, 9) leans another way than square (24, 8).
        var heights = new float[33 * 33];
        for (var y = 0; y < 33; y++)
        {
            for (var x = 0; x < 33; x++)
            {
                heights[y * 33 + x] = ((x + y) & 1) == 0 ? 0f : 256f;
            }
        }

        var fixture = CreateFixture(heights, 100, 512f, maxSlope: 90, flags: 0x04);
        var placements = Build(fixture, BethesdaGame.Skyrim);

        Assert.Equal(64, placements.Count);
        var offTheFixedDiagonal = 0;
        var offBilinear = 0;
        foreach (var placement in placements)
        {
            var position = placement.WorldMatrix.Translation;
            Assert.True(TerrainSurfaceTopology.TrySampleTriangle(heights, 33, position.X, position.Y, 128f,
                TerrainTriangleTopology.AlternatingCheckerboard, TerrainGridLineOwner.PreviousSquare,
                out var height, out var normal));
            Assert.Equal((float)(Half)height, position.Z);
            var placedUp = Vector3.Normalize(new Vector3(
                placement.WorldMatrix.M31,
                placement.WorldMatrix.M32,
                placement.WorldMatrix.M33));
            Assert.InRange(Vector3.Distance(normal, placedUp), 0f, 1e-5f);

            Assert.True(TerrainSurfaceTopology.TrySampleTriangle(heights, 33, position.X, position.Y, 128f,
                TerrainTriangleTopology.FixedSouthEastNorthWest, out var fixedHeight, out _));
            if (MathF.Abs((float)(Half)fixedHeight - position.Z) >= 1f)
            {
                offTheFixedDiagonal++;
            }

            if (MathF.Abs((float)(Half)Bilinear(heights, position.X, position.Y) - position.Z) >= 1f)
            {
                offBilinear++;
            }
        }

        // Discrimination guards: somewhere the fixture tells the drawn triangle from both other readings.
        Assert.True(offTheFixedDiagonal > 0, "no placement tells the checkerboard from the fixed diagonal");
        Assert.True(offBilinear > 0, "no placement tells the checkerboard from bilinear interpolation");
    }

    [Fact]
    public void Build_SkyrimTakesThePreviousSquareOnAGridLineAndTheUnitBandAfterIt()
    {
        // Every square planar, slopes alternating: vertex (i, j) stands at (i & 1) x 64 + (j & 1) x 32, so square
        // (c, r) rises 0.5 a unit east when c is even and falls 0.5 when odd, and rises 0.25 a unit north when r is
        // even and falls 0.25 when odd: the two squares beside a grid line lean opposite ways. Skyrim's CreateGrass
        // takes GetCoordData's square, the one BEFORE an interior grid line, for the line and the one-unit band after
        // it (docs/formats/landscape-triangulation-20261027.md, section 2, ev-15). The square, height and slope are
        // worked here from that rule, without TerrainSurfaceTopology. Range 32 gives 16 x 16 candidates a chunk, and
        // the binary16 positions of cell (0, 0) put some on a line and a few in a band (a staging model of BMT's
        // scatter: 339 of 16,384 placements change square, 23 their binary16 height). Near miss: BMT before 2026-11-20
        // (the floor, the square after the line) leans each of those blades the other way and stands a band blade
        // at the next square's height.
        var heights = new float[33 * 33];
        for (var j = 0; j < 33; j++)
        {
            for (var i = 0; i < 33; i++)
            {
                heights[j * 33 + i] = (i & 1) * 64f + (j & 1) * 32f;
            }
        }

        var fixture = CreateFixture(heights, 100, 32f, maxSlope: 90, flags: 0x04);
        var placements = Build(fixture, BethesdaGame.Skyrim);

        Assert.NotEmpty(placements);
        var verticalLineNearMisses = 0;
        var horizontalLineNearMisses = 0;
        var bandHeightNearMisses = 0;
        foreach (var placement in placements)
        {
            var position = placement.WorldMatrix.Translation;
            var column = EngineSquare(position.X);
            var row = EngineSquare(position.Y);
            Assert.Equal((float)(Half)PlaneHeight(column, row, position.X, position.Y), position.Z);
            var placedUp = Vector3.Normalize(new Vector3(
                placement.WorldMatrix.M31,
                placement.WorldMatrix.M32,
                placement.WorldMatrix.M33));
            Assert.InRange(Vector3.Distance(FaceNormal(column, row), placedUp), 0f, 1e-5f);

            var floorColumn = Math.Min((int)(position.X / 128f), 31);
            var floorRow = Math.Min((int)(position.Y / 128f), 31);
            if (floorColumn != column)
            {
                verticalLineNearMisses++;
            }

            if (floorRow != row)
            {
                horizontalLineNearMisses++;
            }

            if (MathF.Abs((float)(Half)PlaneHeight(floorColumn, floorRow, position.X, position.Y) - position.Z) > 0f)
            {
                bandHeightNearMisses++;
            }
        }

        Assert.True(verticalLineNearMisses > 0, "no blade sits on an interior grid line x = 128 k");
        Assert.True(horizontalLineNearMisses > 0, "no blade sits on an interior grid line y = 128 k");
        Assert.True(bandHeightNearMisses > 0, "no blade sits in the one-unit band after a grid line");

        // GetCoordData's index: trunc(v / 128), less one when trunc(v) is a non-zero multiple of 128.
        static int EngineSquare(float local)
        {
            var whole = (int)local;
            var index = whole / 128;
            return whole != 0 && whole % 128 == 0 ? index - 1 : index;
        }

        static float SlopeEast(int column) => (column & 1) == 0 ? 0.5f : -0.5f;

        static float SlopeNorth(int row) => (row & 1) == 0 ? 0.25f : -0.25f;

        static float PlaneHeight(int column, int row, float x, float y) =>
            (column & 1) * 64f + (row & 1) * 32f + SlopeEast(column) * (x - column * 128f) +
            SlopeNorth(row) * (y - row * 128f);

        static Vector3 FaceNormal(int column, int row) =>
            Vector3.Normalize(new Vector3(-SlopeEast(column), -SlopeNorth(row), 1f));
    }

    [Theory]
    [InlineData(0f, 0.42f, 0.58f)]
    [InlineData(0.4f, 0.42f, 0.91f)]
    [InlineData(0.6f, 0.42f, 1.08f)]
    [InlineData(1f, 0.42f, 1.42f)]
    public void ComputeFnvHeightScale_ReplaysPackedIntegerHeightComponent(
        float random01,
        float heightRange,
        float expected)
    {
        var actual = GrassPlacementBuilder.ComputeFnvHeightScale(random01, heightRange);

        Assert.Equal(expected, actual, 5);
    }

    [Fact]
    public void ComposeFnvWorldMatrix_ReplaysPackedNormalBasisAndTieSelection()
    {
        var sloped = GrassPlacementBuilder.ComposeFnvWorldMatrix(
            new Vector3(10f, 20f, 30f),
            new Vector3(0.8f, 0f, 0.6f),
            true,
            1.25f,
            false,
            new Vector3(0.1f, 0.2f, 0.97f),
            0.5f);

        // |X| is not the smallest component, so GRASS2002 chooses N cross Y for T.
        AssertAxis(sloped, 1, new Vector3(0f, 1f, 0f));
        AssertAxis(sloped, 2, new Vector3(-0.6f, 0f, 0.8f));
        AssertAxis(sloped, 3, new Vector3(1f, 0f, 0.75f));
        Assert.Equal(new Vector3(10f, 20f, 30f), sloped.Translation);

        var flat = GrassPlacementBuilder.ComposeFnvWorldMatrix(
            Vector3.Zero,
            Vector3.UnitZ,
            true,
            1.2f,
            true,
            Vector3.UnitZ,
            0f);

        // abs(Y) >= abs(X) is true on the 0 == 0 tie. The packed normal's upper clamp decodes
        // retail +Z as 0.94, and the resulting flat basis is the shader's deterministic 180° turn.
        AssertAxis(flat, 1, new Vector3(-0.94f * 1.2f, 0f, 0f));
        AssertAxis(flat, 2, new Vector3(0f, -1.2f, 0f));
        AssertAxis(flat, 3, new Vector3(0f, 0f, 0.94f * 1.2f));
    }

    [Fact]
    public void ComposeFnvWorldMatrix_CarriesTheLightingPayloadInTheMatrixWLanes()
    {
        var world = GrassPlacementBuilder.ComposeFnvWorldMatrix(
            new Vector3(5f, 6f, 7f),
            Vector3.UnitZ,
            false,
            1f,
            true,
            new Vector3(0.25f, -0.5f, 0.99f),
            0.625f);

        // xyz = the lighting normal under the engine's packing clamp (min(N, 0.94), component-wise
        // and deliberately not renormalized); w = the baked light. The basis and translation are
        // untouched by the payload.
        Assert.Equal(0.25f, world.M14, 5);
        Assert.Equal(-0.5f, world.M24, 5);
        Assert.Equal(0.94f, world.M34, 5);
        Assert.Equal(0.625f, world.M44, 5);
        Assert.Equal(new Vector3(5f, 6f, 7f), world.Translation);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(2f)]
    [InlineData(-1f)]
    public void ComposeFnvWorldMatrix_ClampsTheBakedLightSoTheMatrixStaysFinite(float bakedLight)
    {
        var world = GrassPlacementBuilder.ComposeFnvWorldMatrix(
            Vector3.Zero,
            Vector3.UnitZ,
            false,
            1f,
            true,
            Vector3.UnitZ,
            bakedLight);

        // GeometryDrawValidator12 rejects a non-finite instance matrix outright, and the shader's
        // frac() would alias an out-of-range value into the wrong brightness.
        Assert.True(float.IsFinite(world.M44));
        Assert.InRange(world.M44, 0f, FnvGrassLighting.BakedLightMaximum);
    }

    [Fact]
    public void Build_FnvConsumesHeightDrawWithoutYawAndMapsUniformScaleFlag()
    {
        var fixture = CreateFixture(
            CreateFlatHeights(),
            100,
            512f,
            flags: 0,
            heightRange: 0.42f);
        var uniformFixture = fixture with
        {
            Grass = fixture.Grass with
            {
                Data = fixture.Grass.Data! with { Flags = 0x02 }
            }
        };

        var verticalOnly = Build(fixture, BethesdaGame.FalloutNewVegas);
        var uniform = Build(uniformFixture, BethesdaGame.FalloutNewVegas);

        Assert.Equal(64, verticalOnly.Count);
        Assert.Equal(verticalOnly.Count, uniform.Count);
        Assert.Equal(verticalOnly[0].WorldMatrix.Translation, uniform[0].WorldMatrix.Translation);

        // For the first deterministic candidate the fourth draw (after density/X/Y) packs -39,
        // yielding 1 + 0.01 * -39 = 0.61. Consuming an invented yaw first would instead use the
        // fifth draw and produce 1.12, so this assertion pins the FNV draw count as well as flooring.
        AssertAxis(verticalOnly[0].WorldMatrix, 1, Vector3.UnitX);
        AssertAxis(verticalOnly[0].WorldMatrix, 2, Vector3.UnitY);
        AssertAxis(verticalOnly[0].WorldMatrix, 3, new Vector3(0f, 0f, 0.61f));
        AssertAxis(uniform[0].WorldMatrix, 1, new Vector3(0.61f, 0f, 0f));
        AssertAxis(uniform[0].WorldMatrix, 2, new Vector3(0f, 0.61f, 0f));
        AssertAxis(uniform[0].WorldMatrix, 3, new Vector3(0f, 0f, 0.61f));

        Assert.All(verticalOnly, placement =>
        {
            Assert.Equal(0f, placement.WorldMatrix.M12);
            Assert.Equal(0f, placement.WorldMatrix.M21);
        });
    }

    [Fact]
    public void QuantizePosition_NegativeCellsUseRecoveredTruncatingTwelveCellBlockOrigin()
    {
        var x = -4001.25f;
        var y = -52000.75f;

        GrassPositionQuantizer.Quantize(
            ref x,
            ref y,
            -1,
            -13,
            4096f,
            GrassPositionQuantization.HalfRelativeToTwelveCellBlock);

        // Signed engine division truncates: -1 / 12 -> 0, while -13 / 12 -> -1.
        Assert.Equal((float)(Half)(-4001.25f), x);
        Assert.Equal(-49152f + (float)(Half)(-52000.75f + 49152f), y);
    }

    [Fact]
    public void Build_RecoveredYawSamplingUsesPositiveSquareRootHalfCircle()
    {
        var fixture = CreateFixture(CreateFlatHeights(), 100, 512f);

        var placements = Build(fixture, BethesdaGame.Skyrim);

        Assert.NotEmpty(placements);
        // CreateGrass samples cos in [-1,1] and derives sin as the positive sqrt(1-cos^2).
        Assert.All(placements, placement => Assert.True(placement.WorldMatrix.M11 >= 0f));
        Assert.Contains(placements, placement => placement.WorldMatrix.M12 < 0f);
        Assert.Contains(placements, placement => placement.WorldMatrix.M12 > 0f);
    }

    [Fact]
    public void Build_IsDeterministicForTheSameCellAndRecords()
    {
        var fixture = CreateFixture(CreateFlatHeights(), 47, 256f);

        var first = Build(fixture, BethesdaGame.Skyrim);
        var second = Build(fixture, BethesdaGame.Skyrim);

        Assert.NotEmpty(first);
        Assert.Equal(first.Count, second.Count);
        for (var i = 0; i < first.Count; i++)
        {
            Assert.Equal(first[i].WorldMatrix, second[i].WorldMatrix);
            Assert.Equal(first[i].MeshId, second[i].MeshId);
        }
    }

    [Fact]
    public void Build_ZeroDensitySuppressesEveryCandidate()
    {
        var fixture = CreateFixture(CreateFlatHeights(), 0, 512f);

        Assert.Empty(Build(fixture, BethesdaGame.Skyrim));
    }

    [Fact]
    public void Build_AppliesRecoveredSlopeGate()
    {
        var heights = CreatePlanarHeights(1f);
        var tooSteep = CreateFixture(heights, 100, 512f, maxSlope: 30);
        var accepted = CreateFixture(heights, 100, 512f, maxSlope: 60);

        Assert.Empty(Build(tooSteep, BethesdaGame.Skyrim));
        Assert.Equal(64, Build(accepted, BethesdaGame.Skyrim).Count);
    }

    [Fact]
    public void Build_FitToSlopeAlignsTheLocalUpAxisWithTerrainNormal()
    {
        var fixture = CreateFixture(
            CreatePlanarHeights(1f),
            100,
            512f,
            maxSlope: 90,
            flags: 0x04);

        var placement = Assert.Single(Build(fixture, BethesdaGame.Skyrim).Take(1));
        var up = Vector3.Normalize(new Vector3(
            placement.WorldMatrix.M31,
            placement.WorldMatrix.M32,
            placement.WorldMatrix.M33));

        Assert.Equal(-MathF.Sqrt(0.5f), up.X, 5);
        Assert.Equal(0f, up.Y, 5);
        Assert.Equal(MathF.Sqrt(0.5f), up.Z, 5);
    }

    [Fact]
    public void Build_AppliesWaterStateBeforeEmittingInstances()
    {
        var belowOnly = CreateFixture(
            CreateFlatHeights(),
            100,
            512f,
            waterAmount: 20,
            waterState: 2);
        var aboveOnly = CreateFixture(
            CreateFlatHeights(),
            100,
            512f,
            waterAmount: 20,
            waterState: 1);

        Assert.Equal(64, Build(belowOnly, BethesdaGame.Fallout4, 100f).Count);
        Assert.Empty(Build(aboveOnly, BethesdaGame.Fallout4, 100f));
    }

    [Fact]
    public void Build_UnsupportedGameDoesNotScatterGrass()
    {
        var fixture = CreateFixture(CreateFlatHeights(), 100, 512f);

        Assert.Empty(Build(fixture, BethesdaGame.Morrowind));
    }

    private static IReadOnlyList<RenderableReference> Build(
        Fixture fixture,
        BethesdaGame game,
        float? waterHeight = null)
    {
        return GrassPlacementBuilder.Build(
            fixture.Cell,
            fixture.Heights,
            new Dictionary<uint, LandscapeTextureRecord> { [fixture.LandTexture.FormId] = fixture.LandTexture },
            new Dictionary<uint, GrassRecord> { [fixture.Grass.FormId] = fixture.Grass },
            game,
            waterHeight);
    }

    private static Fixture CreateFixture(
        float[] heights,
        byte density,
        float positionRange,
        byte minSlope = 0,
        byte maxSlope = 90,
        byte flags = 0,
        ushort waterAmount = 0,
        uint waterState = 0,
        float heightRange = 0f)
    {
        const uint ltexFormId = 0x01000001;
        const uint grassFormId = 0x01000002;
        var layers = Enumerable.Range(0, 4)
            .Select(q => new LandTextureLayer
            {
                Kind = LandTextureLayerKind.Base,
                TextureFormId = ltexFormId,
                Quadrant = (byte)q
            })
            .ToList();
        var cell = new CellRecord
        {
            FormId = 0x01000003,
            GridX = 0,
            GridY = 0,
            CellWorldSize = 4096f,
            LandVisualData = new LandVisualData { TextureLayers = layers }
        };
        var landTexture = new LandscapeTextureRecord
        {
            FormId = ltexFormId,
            GrassFormIds = [grassFormId]
        };
        var grass = new GrassRecord
        {
            FormId = grassFormId,
            ModelPath = "meshes/landscape/grass/testgrass.nif",
            ModelBound = 32f,
            Data = new GrassData
            {
                Density = density,
                MinSlope = minSlope,
                MaxSlope = maxSlope,
                UnitsFromWaterAmount = waterAmount,
                UnitsFromWaterType = waterState,
                PositionRange = positionRange,
                HeightRange = heightRange,
                ColorRange = 0.5f,
                WavePeriod = 10f,
                Flags = flags
            }
        };
        return new Fixture(cell, heights, landTexture, grass);
    }

    private static float[] CreateFlatHeights()
    {
        return new float[33 * 33];
    }

    private static float[] CreatePlanarHeights(float dzdx)
    {
        var heights = new float[33 * 33];
        for (var y = 0; y < 33; y++)
        {
            for (var x = 0; x < 33; x++)
            {
                heights[y * 33 + x] = x * 128f * dzdx;
            }
        }

        return heights;
    }

    /// <summary>The bilinear height the Skyrim profile sampled before it took the checkerboard.</summary>
    private static float Bilinear(float[] heights, float x, float y)
    {
        var vx = x / 128f;
        var vy = y / 128f;
        var x0 = Math.Min((int)vx, 31);
        var y0 = Math.Min((int)vy, 31);
        var fx = vx - x0;
        var fy = vy - y0;
        var south = heights[y0 * 33 + x0] * (1f - fx) + heights[y0 * 33 + x0 + 1] * fx;
        var north = heights[(y0 + 1) * 33 + x0] * (1f - fx) + heights[(y0 + 1) * 33 + x0 + 1] * fx;
        return south * (1f - fy) + north * fy;
    }

    private static void AssertAxis(Matrix4x4 matrix, int row, Vector3 expected)
    {
        var actual = row switch
        {
            1 => new Vector3(matrix.M11, matrix.M12, matrix.M13),
            2 => new Vector3(matrix.M21, matrix.M22, matrix.M23),
            3 => new Vector3(matrix.M31, matrix.M32, matrix.M33),
            _ => throw new ArgumentOutOfRangeException(nameof(row))
        };
        Assert.Equal(expected.X, actual.X, 5);
        Assert.Equal(expected.Y, actual.Y, 5);
        Assert.Equal(expected.Z, actual.Z, 5);
    }

    private sealed record Fixture(
        CellRecord Cell,
        float[] Heights,
        LandscapeTextureRecord LandTexture,
        GrassRecord Grass);
}
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Atmosphere;

/// <summary>
///     Fallout 76's exterior sky term (Fallout76ExteriorAmbient) and its per-frame resolver. Every expected value is
///     synthetic and comes from the FO76-AMBIENT-FIX design's e1_design_numbers.txt, from the FO76-SKY-LEVEL
///     verifier's v64_level.txt (test 2b), or from hand arithmetic on the scales the test writes. The colors are
///     PREDICTIONS of BMT's term, never parity with the game.
/// </summary>
public sealed class Fallout76ExteriorAmbientTests
{
    private static readonly AtmosphereState.ClimateTiming Timing = new(5f, 7f, 17f, 19f);

    // ---- Test 1 ----------------------------------------------------------------------------------------------

    /// <summary>
    ///     Level 1 and one sky color white: up, wall and down (Constant + Up, Constant, Constant - Up) of the red
    ///     channel are the constants' own sums (alpha +- beta), so this pins CreateTerm's wiring, not the constants'
    ///     values (tests 2b and the Bucket B retail test do). Catches: the lower half dropped (round two: Horizon
    ///     0.0177 / 0.0164 / 0.0151, Sky-Lower 0.2816 / 0.1843 / 0.0870); a band reading the wrong color (Horizon given
    ///     Sky-Upper's: 0.6991 against 0.0431); a lower beta subtracted instead of added (Sky-Lower down 0.2555
    ///     instead of 1.0571).
    /// </summary>
    [Fact]
    public void CreateTerm_OneHotColorsReturnTheDomeMoments()
    {
        var white = Vector3.One;
        var black = Vector3.Zero;

        // e1 line 17: "one-hot Horizon   up 0.0431 wall 0.0437 down 0.0443".
        AssertUpWallDown(Fallout76ExteriorAmbient.CreateTerm(white, black, black, 1f), 0.0431, 0.0437, 0.0443);
        // e1 line 18: "one-hot Sky-Lower up 0.2555 wall 0.6563 down 1.0571".
        AssertUpWallDown(Fallout76ExteriorAmbient.CreateTerm(black, white, black, 1f), 0.2555, 0.6563, 1.0571);
        // e1 line 19: "one-hot Sky-Upper up 0.6991 wall 0.2989 down -0.1013".
        AssertUpWallDown(Fallout76ExteriorAmbient.CreateTerm(black, black, white, 1f), 0.6991, 0.2989, -0.1013);

        static void AssertUpWallDown(Fallout76SkyAmbientTerm term, double up, double wall, double down)
        {
            Assert.Equal(up, term.Constant.X + term.UpCoefficient.X, 1e-4);
            Assert.Equal(wall, term.Constant.X, 1e-4);
            Assert.Equal(down, term.Constant.X - term.UpCoefficient.X, 1e-4);
        }
    }

    // ---- Test 2 ----------------------------------------------------------------------------------------------

    /// <summary>
    ///     A NORMALIZATION CHECK. The test integrates, on its own 512 x 1024 theta-phi grid, the projection of a
    ///     radiance of 1 with XMSH's basis (0.2820948, 0.4886025 z) and the cosine factors (1, 2/3), divided by pi;
    ///     each half's three production weights must sum to that half's projection within 0.003 (the quadrature
    ///     against four-digit constants). It integrates a radiance of 1, so it checks only the sums. Catches: the
    ///     2/3 missing in the constants (an oracle without it: up 1.25001, down -0.25000), a wrong 1/4pi or 1/2pi
    ///     normalization, an unconvolved L1, the lower half dropped from CreateTerm (wall 0.49890 against 1). It does
    ///     NOT catch moments swapped between bands within a half, or a lower beta moved between bands: the sums are
    ///     unchanged (test 2b and the retail test catch those).
    /// </summary>
    [Fact]
    public void Moments_AreNormalizedPerHalf()
    {
        const int thetaSteps = 512;
        const int phiSteps = 1024;
        const double y00 = 0.2820948;
        const double y10 = 0.4886025;
        var dTheta = Math.PI / thetaSteps;
        var dPhi = 2.0 * Math.PI / phiSteps;
        double upperC0 = 0;
        double upperC1 = 0;
        double lowerC0 = 0;
        double lowerC1 = 0;
        for (var i = 0; i < thetaSteps; i++)
        {
            var theta = (i + 0.5) * dTheta;
            var z = Math.Cos(theta);
            var solidAngle = Math.Sin(theta) * dTheta * dPhi;
            for (var j = 0; j < phiSteps; j++)
            {
                if (z > 0)
                {
                    upperC0 += y00 * solidAngle;
                    upperC1 += y10 * z * solidAngle;
                }
                else
                {
                    lowerC0 += y00 * solidAngle;
                    lowerC1 += y10 * z * solidAngle;
                }
            }
        }

        // Irradiance / pi at a normal with z component nz: c0 Y00 + (2/3) c1 Y10(nz).
        static double Oracle(double c0, double c1, double nz)
        {
            return c0 * y00 + 2.0 / 3.0 * c1 * y10 * nz;
        }

        // e1 lines 7 to 9: upper (1.00000, 0.50000, 0.00000), lower (0.00000, 0.50000, 1.00000), whole (1, 1, 1).
        var upper = (Up: Oracle(upperC0, upperC1, 1), Wall: Oracle(upperC0, upperC1, 0),
            Down: Oracle(upperC0, upperC1, -1));
        var lower = (Up: Oracle(lowerC0, lowerC1, 1), Wall: Oracle(lowerC0, lowerC1, 0),
            Down: Oracle(lowerC0, lowerC1, -1));
        Assert.Equal(1.0, upper.Up, 1e-4);
        Assert.Equal(0.5, upper.Wall, 1e-4);
        Assert.Equal(0.0, upper.Down, 1e-4);
        Assert.Equal(0.0, lower.Up, 1e-4);
        Assert.Equal(0.5, lower.Wall, 1e-4);
        Assert.Equal(1.0, lower.Down, 1e-4);

        // e1 line 11: production upper (0.99790, 0.49900, 0.00010); line 12: lower (-0.00020, 0.49990, 1.00000).
        AssertHalf(Fallout76ExteriorAmbient.UpperConstantMoments, Fallout76ExteriorAmbient.UpperUpMoments, upper);
        AssertHalf(Fallout76ExteriorAmbient.LowerConstantMoments, Fallout76ExteriorAmbient.LowerUpMoments, lower);

        // e1 line 13: CreateTerm with all three colors 1 at level 1 (0.99770, 0.99890, 1.00010) against (1, 1, 1).
        var term = Fallout76ExteriorAmbient.CreateTerm(Vector3.One, Vector3.One, Vector3.One, 1f);
        Assert.Equal(upper.Up + lower.Up, term.Constant.X + term.UpCoefficient.X, 0.003);
        Assert.Equal(upper.Wall + lower.Wall, term.Constant.X, 0.003);
        Assert.Equal(upper.Down + lower.Down, term.Constant.X - term.UpCoefficient.X, 0.003);

        static void AssertHalf(Vector3 constant, Vector3 up, (double Up, double Wall, double Down) oracle)
        {
            var c = constant.X + constant.Y + constant.Z;
            var u = up.X + up.Y + up.Z;
            Assert.Equal(oracle.Up, c + u, 0.003);
            Assert.Equal(oracle.Wall, c, 0.003);
            Assert.Equal(oracle.Down, c - u, 0.003);
        }
    }

    // ---- Test 2b ---------------------------------------------------------------------------------------------

    /// <summary>
    ///     An independent number: the FO76-SKY-LEVEL verifier ray-cast the dome with its own NIF reader and gave, for
    ///     NewWeatherClear_i at 12:00 with no ground (verify/v64_level.txt line 5; game units, Sky Scale 100 x float 11
    ///     1.0) up (14.98, 26.43, 57.60), wall (22.56, 34.61, 63.98), down (30.14, 42.80, 70.36). These are the
    ///     game's numbers (Emulated over Measured geometry), not BMT's. CreateTerm at level 100 matches within 0.02
    ///     (production's largest error 0.011, e3_review_literals.txt line 2). Near misses (largest error, e3): Horizon
    ///     and Sky-Lower swapped in the upper half 1.731, in the lower half 6.211, in both 6.685; Sky-Lower and
    ///     Sky-Upper swapped 23.556; the lower half dropped 68.725; the lower beta's sign flipped 68.714; the
    ///     investigator's lower Sky-Lower (0.4601, -0.4746) 2.424; a lower beta moved between Horizon and Sky-Upper
    ///     0.041 (caught narrowly; the retail test catches it at 0.001).
    /// </summary>
    [Fact]
    public void CreateTerm_MatchesTheVerifiersDomeOnlyEnvShAtClearNoon()
    {
        var term = Fallout76ExteriorAmbient.CreateTerm(
            new Vector3(154f, 181f, 217f) / 255f,
            new Vector3(143f, 169f, 215f) / 255f,
            new Vector3(86f, 123f, 191f) / 255f,
            100f);

        // e3_review_literals.txt line 1: "Verifier v64 dome only: up [14.98 26.43 57.6 ] wall [22.56 34.61 63.98]
        // down [30.14 42.8  70.36]".
        AssertChannels(new Vector3(14.98f, 26.43f, 57.60f), term.Constant + term.UpCoefficient);
        AssertChannels(new Vector3(22.56f, 34.61f, 63.98f), term.Constant);
        AssertChannels(new Vector3(30.14f, 42.80f, 70.36f), term.Constant - term.UpCoefficient);

        static void AssertChannels(Vector3 expected, Vector3 actual)
        {
            Assert.Equal(expected.X, actual.X, 0.02);
            Assert.Equal(expected.Y, actual.Y, 0.02);
            Assert.Equal(expected.Z, actual.Z, 0.02);
        }
    }

    // ---- Test 3 ----------------------------------------------------------------------------------------------

    /// <summary>
    ///     K = SkyScale x float 11 / SunlightScale, through Fallout76SkyLightScales.Level. Unequal grays per band
    ///     (64, 128, 192) because one gray in all three rows gives Up -0.000088 under the continued dome. Near misses
    ///     at (300, 100, 1) (e1 line 25): the level inverted (Sun / Sky = 3) Constant 0.918786; no scale (level 1)
    ///     0.306262; the 2.2 step missing 0.188486; the lower half dropped Constant 0.067006, Up 0.078620.
    /// </summary>
    [Fact]
    public void CreateTerm_LevelIsSkyScaleTimesEmittanceOverSunlightScale()
    {
        // e1 line 21: "(300, 100, 1) K 0.333333: Constant 0.102087 Up 0.042117".
        AssertTerm(Term(300f, 100f, 1f), 0.102087, 0.042117);
        // e1 lines 22 and 23: "(300, 200, 1) K 0.666667" and "(150, 100, 1) K 0.666667": 0.204175, 0.084234.
        AssertTerm(Term(300f, 200f, 1f), 0.204175, 0.084234);
        AssertTerm(Term(150f, 100f, 1f), 0.204175, 0.084234);
        // e1 line 24: "(300, 100, 3.4) K 1.133333: Constant 0.347097 Up 0.143198".
        AssertTerm(Term(300f, 100f, 3.4f), 0.347097, 0.143198);

        static void AssertTerm(Fallout76SkyAmbientTerm term, double constant, double up)
        {
            foreach (var (c, u) in new[]
                     {
                         (term.Constant.X, term.UpCoefficient.X), (term.Constant.Y, term.UpCoefficient.Y),
                         (term.Constant.Z, term.UpCoefficient.Z)
                     })
            {
                Assert.Equal(constant, c, 1e-5);
                Assert.Equal(up, u, 1e-5);
            }
        }
    }

    // ---- Test 4 ----------------------------------------------------------------------------------------------

    /// <summary>
    ///     The term of test 3 at (300, 100, 1) with ExteriorFactor (0.847059): the rows evaluate up (0, 0, 1) to
    ///     0.384548 and both walls to 0.328675 in every channel; Row W 0.328675, Row Z 0.055874, x and y columns 0.
    ///     Near misses (e1 line 27): factor 0.6 (the composite dropped) wall 0.280991, up 0.328759; factor 1 wall
    ///     0.354432; the factor applied after the 1/2.2 wall 0.300225; the 2.2 step missing wall 0.086474. Also pins
    ///     ExteriorFactor (e1 line 4: "float32 0.847058833").
    /// </summary>
    [Fact]
    public void StoredRows_AreExactAtUpAndWallAndCarryTheExteriorFactor()
    {
        Assert.Equal(0.6f * 1.2f / 0.85f, Fallout76ExteriorAmbient.ExteriorFactor);
        Assert.Equal(0.847058833, Fallout76ExteriorAmbient.ExteriorFactor, 1e-7);

        var rows = Fallout76ExteriorAmbient.StoredRows(Term(300f, 100f, 1f), Fallout76ExteriorAmbient.ExteriorFactor);

        // e1 line 26: "up 0.384548 wall 0.328675 ... -> Row W 0.328675 Row Z 0.055874".
        foreach (var row in new[] { rows.Row0, rows.Row1, rows.Row2 })
        {
            Assert.Equal(0f, row.X);
            Assert.Equal(0f, row.Y);
            Assert.Equal(0.055874, row.Z, 1e-5);
            Assert.Equal(0.328675, row.W, 1e-5);
        }

        AssertAllChannels(0.384548, rows.EvaluateUnitNormal(Vector3.UnitZ));
        AssertAllChannels(0.328675, rows.EvaluateUnitNormal(Vector3.UnitX));
        AssertAllChannels(0.328675, rows.EvaluateUnitNormal(Vector3.UnitY));

        static void AssertAllChannels(double expected, Vector3 actual)
        {
            Assert.Equal(expected, actual.X, 1e-5);
            Assert.Equal(expected, actual.Y, 1e-5);
            Assert.Equal(expected, actual.Z, 1e-5);
        }
    }

    // ---- Tests 5, 6, 7, 7b, 7c: ResolveScales -------------------------------------------------------------------

    /// <summary>
    ///     An 8-band IMSP whose Day slot names A (300, 100, 1.0) at 12:00: (300, 100, 1), Defaulted None. Catches a
    ///     reader of ModernHdr (null for Fallout 76 after P1: it would give the defaults and NoImageSpace) and a fixed
    ///     constant.
    /// </summary>
    [Fact]
    public void ResolveScales_DayBandReadsTheRecordFloats()
    {
        var a = Space(0xA, "TestImageSpaceA", 300f, 100f, 1f);
        var weather = new WeatherRecord
        {
            FormId = 0x100,
            EditorId = "TestWeather",
            Colors = SkyColors(),
            ImageSpaceModifiers = new WeatherTimeBands<uint>(0xC, 0xA, 0xC, 0xC)
            {
                EarlySunrise = 0xC, LateSunrise = 0xC, EarlySunset = 0xC, LateSunset = 0xC
            }
        };

        var scales = Scales(12f, weather, null, 1f, Spaces(a, Space(0xC, "TestImageSpaceC", 10f, 10f, 1f)));

        Assert.Equal(new Fallout76SkyLightScales(300f, 100f, 1f, Fallout76SkyLightDefaults.None), scales);
        // Hand arithmetic: 100 x 1 / 300.
        AssertLevel(100.0 / 300.0, scales.Level);
    }

    /// <summary>
    ///     Current A (300, 100, 1) at weight 0.25, outgoing B (100, 50, 2), 12:00: the floats blend first (Sun 150,
    ///     Sky 62.5, Emittance 1.75, Level 0.729167). BMT's choice: Fallout 76's own blend is not read (Open); the game's
    ///     consumers read the blended slot fields (Read) and the WeightedAdd blend is Inferred. Near miss: blending
    ///     each weather's level gives 0.25 x 0.333333 + 0.75 x 1 = 0.833333.
    /// </summary>
    [Fact]
    public void ResolveScales_BlendsTheFloatsNotTheLevel()
    {
        var spaces = Spaces(Space(0xA, "TestImageSpaceA", 300f, 100f, 1f), Space(0xB, "TestImageSpaceB", 100f, 50f, 2f));
        var current = FourBandWeather(0x100, "TestWeatherA", day: 0xA);
        var outgoing = FourBandWeather(0x200, "TestWeatherB", day: 0xB);

        var scales = Scales(12f, current, outgoing, 0.25f, spaces);

        // Hand arithmetic: 0.25 x 300 + 0.75 x 100 = 150; 0.25 x 100 + 0.75 x 50 = 62.5; 0.25 x 1 + 0.75 x 2 = 1.75;
        // 62.5 x 1.75 / 150 = 0.729167.
        Assert.Equal(150f, scales.SunlightScale);
        Assert.Equal(62.5f, scales.SkyScale);
        Assert.Equal(1.75f, scales.SkyEmittanceScale);
        AssertLevel(62.5 * 1.75 / 150.0, scales.Level);
        Assert.Equal(Fallout76SkyLightDefaults.None, scales.Defaulted);
    }

    /// <summary>
    ///     (a) Day IMGS with sky lighting (425, 80, null): Emittance 2 (the engine slot's), Defaulted
    ///     SkyEmittanceScale, Level 0.376471 (near miss, emittance 1: 0.188235); (b) Day slot 0: DefaultScales (1,
    ///     0.15, 2), Level 0.30, Defaulted NoImageSpace; (c) a weather with no IMSP: the same; (d) slot 0 blended with
    ///     a record: the defaults weigh in (Level 0.580157). Catches a silent 1.0, a missing flag and a skipped
    ///     no-record contribution.
    /// </summary>
    [Fact]
    public void ResolveScales_MissingFieldsTakeTheEngineSlotDefaultsAndSayWhich()
    {
        var spaces = Spaces(Space(0xA, "TestImageSpaceA", 425f, 80f, null));

        var missingEmittance = Scales(12f, FourBandWeather(0x100, "TestWeather", day: 0xA), null, 1f, spaces);
        Assert.Equal(2f, missingEmittance.SkyEmittanceScale);
        Assert.Equal(Fallout76SkyLightDefaults.SkyEmittanceScale, missingEmittance.Defaulted);
        // Hand arithmetic: 80 x 2 / 425 = 0.376471.
        AssertLevel(80.0 * 2.0 / 425.0, missingEmittance.Level);

        var slotZero = Scales(12f, FourBandWeather(0x100, "TestWeather", day: 0), null, 1f, spaces);
        Assert.Equal(Fallout76ExteriorAmbient.DefaultScales, slotZero);
        Assert.Equal(Fallout76SkyLightDefaults.NoImageSpace, slotZero.Defaulted);
        // e1 line 29 and section 5: the default K 0.30 = 0.15 x 2 / 1.
        AssertLevel(0.30, slotZero.Level);

        var noImsp = new WeatherRecord { FormId = 0x100, EditorId = "TestWeather", Colors = SkyColors() };
        var none = Scales(12f, noImsp, null, 1f, spaces);
        Assert.Equal(Fallout76ExteriorAmbient.DefaultScales, none);
        Assert.Equal(Fallout76SkyLightDefaults.NoImageSpace, none.Defaulted);

        // (d) A no-record contribution blended with a record: the current weather's Day names B (300, 100, 1) at
        // weight 0.25, the outgoing weather's Day is slot 0 at 0.75, so the slot defaults (1, 0.15, 2) blend at 0.75.
        // Catches a resolver that skips the no-record contribution (it gives (300, 100, 1), Level 0.333333).
        // Hand arithmetic: Sun 0.25 x 300 + 0.75 x 1 = 75.75; Sky 0.25 x 100 + 0.75 x 0.15 = 25.1125; float 11
        // 0.25 x 1 + 0.75 x 2 = 1.75; Level 25.1125 x 1.75 / 75.75 = 43.946875 / 75.75 = 0.580157.
        var mixedSpaces = Spaces(Space(0xB, "TestImageSpaceB", 300f, 100f, 1f));
        var mixed = Scales(12f, FourBandWeather(0x100, "TestWeatherA", day: 0xB),
            FourBandWeather(0x200, "TestWeatherB", day: 0), 0.25f, mixedSpaces);
        Assert.Equal(75.75f, mixed.SunlightScale, 1e-4f);
        Assert.Equal(25.1125f, mixed.SkyScale, 1e-4f);
        Assert.Equal(1.75f, mixed.SkyEmittanceScale);
        Assert.Equal(Fallout76SkyLightDefaults.NoImageSpace, mixed.Defaulted);
        AssertLevel(43.946875 / 75.75, mixed.Level);
    }

    /// <summary>
    ///     The 8-band sunrise at 06:25 (timing 5, 7, 17, 19): Sunrise and LateSunrise weigh 0.5 each. Sunrise names A
    ///     (300, 100, 1), LateSunrise B (100, 50, 2), the six others C (10, 10, 1): Sun 200, Sky 75, Emittance 1.5,
    ///     Level 0.5625 (e1 line 34). Near misses: Sunrise alone 0.333333; the four-band rule 0.340659; blending
    ///     levels 0.666667.
    /// </summary>
    [Fact]
    public void ResolveScales_BlendsAcrossTheFiveBandSunrise()
    {
        var spaces = Spaces(
            Space(0xA, "TestImageSpaceA", 300f, 100f, 1f),
            Space(0xB, "TestImageSpaceB", 100f, 50f, 2f),
            Space(0xC, "TestImageSpaceC", 10f, 10f, 1f));
        var weather = EightBandWeather(0x100, "TestWeather", sunrise: 0xA, lateSunrise: 0xB, others: 0xC);

        var scales = Scales(6.25f, weather, null, 1f, spaces);

        // e1 line 34: "test 7b (unchanged): hour 6.25 -> Sun 200 Sky 75 f11 1.5 K 0.5625".
        Assert.Equal(200f, scales.SunlightScale);
        Assert.Equal(75f, scales.SkyScale);
        Assert.Equal(1.5f, scales.SkyEmittanceScale);
        AssertLevel(0.5625, scales.Level);
        Assert.Equal(Fallout76SkyLightDefaults.None, scales.Defaulted);
    }

    /// <summary>
    ///     Condition 3: nonfinite and invalid scale combinations are resolved before any division or upload; a zero
    ///     sky stays zero; there is no upper clamp. Catches: round two's <c>&lt;= 0</c> test (NaN and infinity pass it
    ///     and reach the rows), a zero sky replaced by the default, an upper clamp, a division by a zero sun, a zero
    ///     sun reported as three missing fields, a NaN in the new rows or flat value.
    /// </summary>
    [Fact]
    public void ResolveScales_InvalidValuesFallBackAndZeroSkyStaysZero()
    {
        // (a) A NaN Sky Scale takes the slot's 0.15: Level 0.15 x 1 / 300 = 0.0005.
        var nanSky = DayScales(300f, float.NaN, 1f);
        Assert.Equal(0.15f, nanSky.SkyScale);
        Assert.Equal(Fallout76SkyLightDefaults.SkyScale | Fallout76SkyLightDefaults.Invalid, nanSky.Defaulted);
        AssertLevel(0.15 * 1.0 / 300.0, nanSky.Level);

        // (b) An infinite float 11 takes the slot's 2: Level 100 x 2 / 300 = 0.666667.
        var infiniteEmittance = DayScales(300f, 100f, float.PositiveInfinity);
        Assert.Equal(2f, infiniteEmittance.SkyEmittanceScale);
        Assert.Equal(Fallout76SkyLightDefaults.SkyEmittanceScale | Fallout76SkyLightDefaults.Invalid,
            infiniteEmittance.Defaulted);
        AssertLevel(100.0 * 2.0 / 300.0, infiniteEmittance.Level);

        // (c) A negative Sky Scale: as (a).
        var negativeSky = DayScales(300f, -5f, 1f);
        Assert.Equal(0.15f, negativeSky.SkyScale);
        Assert.Equal(Fallout76SkyLightDefaults.SkyScale | Fallout76SkyLightDefaults.Invalid, negativeSky.Defaulted);
        AssertLevel(0.15 * 1.0 / 300.0, negativeSky.Level);

        // (d) ZERO IS VALID: Sky Scale 0 gives Level exactly 0 and exactly zero rows and flat value (e1 line 33:
        // "zero SkyScale (300, 0, 1): K 0 -> StoredFlat 0 exactly").
        var zeroSky = DayScales(300f, 0f, 1f);
        Assert.Equal(0f, zeroSky.Level);
        Assert.Equal(Fallout76SkyLightDefaults.None, zeroSky.Defaulted);
        var black = Fallout76ExteriorAmbient.CreateTerm(
            new Vector3(0.6f, 0.7f, 0.85f), new Vector3(0.56f, 0.66f, 0.84f), new Vector3(0.34f, 0.48f, 0.75f),
            zeroSky.Level);
        Assert.Equal(Vector3.Zero, black.Constant);
        Assert.Equal(Vector3.Zero, black.UpCoefficient);
        AssertZeroUpload(black);

        // (e) A zero Sunlight Scale: no division; the valid Sky 100 and float 11 1 are discarded and the flag says why.
        var zeroSun = DayScales(0f, 100f, 1f);
        Assert.Equal(Fallout76ExteriorAmbient.DefaultScales with { Defaulted = Fallout76SkyLightDefaults.ZeroSunlight },
            zeroSun);
        Assert.Equal(Fallout76SkyLightDefaults.ZeroSunlight, zeroSun.Defaulted);
        AssertLevel(0.30, zeroSun.Level);

        // (f) A NaN transition weight: both contributions are skipped; the defaults with NoImageSpace | Invalid.
        var spaces = Spaces(Space(0xA, "TestImageSpaceA", 300f, 100f, 1f), Space(0xB, "TestImageSpaceB", 100f, 50f, 2f));
        var nanWeight = Scales(12f, FourBandWeather(0x100, "TestWeatherA", day: 0xA),
            FourBandWeather(0x200, "TestWeatherB", day: 0xB), float.NaN, spaces);
        Assert.Equal(1f, nanWeight.SunlightScale);
        Assert.Equal(0.15f, nanWeight.SkyScale);
        Assert.Equal(2f, nanWeight.SkyEmittanceScale);
        Assert.Equal(Fallout76SkyLightDefaults.NoImageSpace | Fallout76SkyLightDefaults.Invalid, nanWeight.Defaulted);

        // (g) The level overflows in float (e1 line 33: "huge (1e-30 sun, 1e30 sky, 1e30 f11) K float32 = inf"): the
        // defaults with exactly Invalid (no flag claims a missing field).
        var overflow = DayScales(1e-30f, 1e30f, 1e30f);
        Assert.Equal(Fallout76ExteriorAmbient.DefaultScales with { Defaulted = Fallout76SkyLightDefaults.Invalid },
            overflow);

        // (h) The file's largest float 7 and float 11 pass through: 20000 x 6 / 300 = 400 exactly, no clamp.
        var largest = DayScales(300f, 20000f, 6f);
        Assert.Equal(400f, largest.Level);
        Assert.Equal(Fallout76SkyLightDefaults.None, largest.Defaulted);

        // (h2) The largest finite float passes through too: (1, float.MaxValue, 1) gives float.MaxValue x 1 / 1 =
        // float.MaxValue exactly (the blend at weight 1 and both divisions by 1 are exact). Catches any upper clamp on
        // Sky Scale or on K, whatever its value: (h) sees none above 400, and (g) and test 18 none below the overflow.
        var largestFinite = DayScales(1f, float.MaxValue, 1f);
        Assert.Equal(float.MaxValue, largestFinite.Level);
        Assert.Equal(Fallout76SkyLightDefaults.None, largestFinite.Defaulted);

        // (h3) The same for Sunlight Scale: (float.MaxValue, float.MaxValue, 1) gives float.MaxValue x 1 /
        // float.MaxValue = 1 exactly. Catches an upper clamp on Sunlight Scale at any C: it gives float.MaxValue / C.
        var largestSun = DayScales(float.MaxValue, float.MaxValue, 1f);
        Assert.Equal(1f, largestSun.Level);
        Assert.Equal(Fallout76SkyLightDefaults.None, largestSun.Defaulted);

        // (h4) The same for float 11: (1, 1, float.MaxValue) gives 1 x float.MaxValue / 1 = float.MaxValue exactly.
        // Catches an upper clamp on Sky Emittance Scale at any C: it gives C.
        var largestEmittance = DayScales(1f, 1f, float.MaxValue);
        Assert.Equal(float.MaxValue, largestEmittance.Level);
        Assert.Equal(Fallout76SkyLightDefaults.None, largestEmittance.Defaulted);

        // (i) A NaN or infinite term never reaches the new rows or the flat value.
        AssertZeroUpload(new Fallout76SkyAmbientTerm(new Vector3(float.NaN), new Vector3(float.NaN)));
        AssertZeroUpload(new Fallout76SkyAmbientTerm(new Vector3(float.PositiveInfinity), new Vector3(float.NaN)));

        static void AssertZeroUpload(Fallout76SkyAmbientTerm term)
        {
            var rows = Fallout76ExteriorAmbient.StoredRows(term, Fallout76ExteriorAmbient.ExteriorFactor);
            Assert.Equal(Vector4.Zero, rows.Row0);
            Assert.Equal(Vector4.Zero, rows.Row1);
            Assert.Equal(Vector4.Zero, rows.Row2);
            Assert.Equal(Vector3.Zero, Fallout76ExteriorAmbient.StoredFlat(term));
        }
    }

    // ---- Test 8 ----------------------------------------------------------------------------------------------

    /// <summary>
    ///     Apply reads AuthoredHorizonColor, not the glow-shaped SkyHorizonColor: Horizon (1, 0, 0) and SkyHorizonColor
    ///     (0, 0, 1) at level 1 give a red Constant 0.0437 (e1 line 28) and blue 0 (it would be 0.0437 blue with
    ///     SkyHorizonColor). AppliesTo holds only for Fallout 76 with NAM0 colors; Apply changes nothing unless it holds
    ///     for the current or the outgoing weather. Catches the wrong horizon, a leak to Fallout 4, Skyrim or
    ///     Starfield, a gate on the current weather alone, and a term computed but not stored.
    /// </summary>
    [Fact]
    public void Apply_UsesTheUnglowedHorizonAndOnlyForFallout76WithWeather()
    {
        var withColors = FourBandWeather(0x100, "TestWeather", day: 0);
        var noColors = new WeatherRecord { FormId = 0x200, EditorId = "TestWeatherNoColors" };
        var resolved = AtmosphereState.Resolve(12f) with
        {
            AuthoredHorizonColor = new Vector3(1f, 0f, 0f),
            SkyHorizonColor = new Vector3(0f, 0f, 1f),
            SkyLowerColor = Vector3.Zero,
            SkyTopColor = Vector3.Zero
        };
        var levelOne = new Fallout76SkyLightScales(1f, 1f, 1f, Fallout76SkyLightDefaults.None);

        Assert.True(Fallout76ExteriorAmbient.AppliesTo(BethesdaGame.Fallout76, withColors));
        Assert.False(Fallout76ExteriorAmbient.AppliesTo(BethesdaGame.Fallout76, null));
        Assert.False(Fallout76ExteriorAmbient.AppliesTo(BethesdaGame.Fallout76, noColors));
        Assert.False(Fallout76ExteriorAmbient.AppliesTo(BethesdaGame.Fallout4, withColors));
        Assert.False(Fallout76ExteriorAmbient.AppliesTo(BethesdaGame.Skyrim, withColors));
        Assert.False(Fallout76ExteriorAmbient.AppliesTo(BethesdaGame.Starfield, withColors));

        var applied = Fallout76ExteriorAmbient.Apply(resolved, BethesdaGame.Fallout76, withColors, null, levelOne);
        Assert.NotNull(applied.Fallout76SkyAmbient);
        var term = applied.Fallout76SkyAmbient.GetValueOrDefault();
        Assert.Equal(0.0437, term.Constant.X, 1e-4);
        Assert.Equal(0f, term.Constant.Z);
        Assert.Equal(Fallout76ExteriorAmbient.CreateTerm(
            resolved.AuthoredHorizonColor, resolved.SkyLowerColor, resolved.SkyTopColor, 1f), term);
        Assert.Equal(Fallout76ExteriorAmbient.StoredFlat(term), applied.AmbientColor);

        var outgoingOnly = Fallout76ExteriorAmbient.Apply(resolved, BethesdaGame.Fallout76, null, withColors, levelOne);
        Assert.NotNull(outgoingOnly.Fallout76SkyAmbient);
        Assert.Equal(term, outgoingOnly.Fallout76SkyAmbient.GetValueOrDefault());

        Assert.Equal(resolved,
            Fallout76ExteriorAmbient.Apply(resolved, BethesdaGame.Fallout76, noColors, noColors, levelOne));
        Assert.Equal(resolved,
            Fallout76ExteriorAmbient.Apply(resolved, BethesdaGame.Fallout4, withColors, withColors, levelOne));
        Assert.Equal(resolved,
            Fallout76ExteriorAmbient.Apply(resolved, BethesdaGame.Skyrim, withColors, null, levelOne));
    }

    // ---- Tests 17 and 18: Fallout76SkyLightResolver (condition 5) ------------------------------------------------

    /// <summary>
    ///     The cache key holds the weathers and the image-space dictionary by reference, plus hour, weight and timing.
    ///     Catches: a key without the dictionary (D2 would return 0.333333), a key on FormIDs only (D2 and the
    ///     <c>with</c> copy share FormIDs with what they replace), a cache that never misses (the repeated call would
    ///     count 2), a key without the timing (the retimed call would count 4).
    /// </summary>
    [Fact]
    public void SkyLightResolver_ReevaluatesOnlyWhenAnInputOrTheSourceChanges()
    {
        var resolver = new Fallout76SkyLightResolver();
        var d1 = Spaces(Space(0xA, "TestImageSpaceA", 300f, 100f, 1f));
        var w = FourBandWeather(0x100, "TestWeather", day: 0xA);

        // Hand arithmetic: 100 x 1 / 300 = 0.333333.
        var first = resolver.Resolve(12f, Timing, w, null, 1f, d1, out _);
        Assert.Equal(1, resolver.EvaluationCount);
        AssertLevel(100.0 / 300.0, first.Level);

        resolver.Resolve(12f, Timing, w, null, 1f, d1, out _);
        Assert.Equal(1, resolver.EvaluationCount);

        var laterInTheBand = resolver.Resolve(12.5f, Timing, w, null, 1f, d1, out _);
        Assert.Equal(2, resolver.EvaluationCount);
        Assert.Equal(first.Level, laterInTheBand.Level);

        // A new dictionary, same FormIDs: A' (300, 200, 1) gives 200 x 1 / 300 = 0.666667. It also holds C, so the
        // next step changes only the weather.
        var d2 = Spaces(Space(0xA, "TestImageSpaceA", 300f, 200f, 1f), Space(0xC, "TestImageSpaceC", 10f, 10f, 1f));
        var replaced = resolver.Resolve(12.5f, Timing, w, null, 1f, d2, out _);
        Assert.Equal(3, resolver.EvaluationCount);
        AssertLevel(200.0 / 300.0, replaced.Level);

        // A with copy of W (same FormID) whose Day names C (10, 10, 1): 10 x 1 / 10 = 1.
        var copy = w with { ImageSpaceModifiers = new WeatherTimeBands<uint>(0, 0xC, 0, 0) };
        var copied = resolver.Resolve(12.5f, Timing, copy, null, 1f, d2, out _);
        Assert.Equal(4, resolver.EvaluationCount);
        AssertLevel(1.0, copied.Level);

        // A new climate timing alone (a worldspace change in the GUI): hour, weathers, weight and dictionary stay.
        // Sunrise now begins at 13:00, so 12:30 is solid Night, whose slot is 0: no record, the engine slot's defaults
        // (1, 0.15, 2), Level 0.15 x 2 / 1 = 0.3 (e1 line 29, "the default K 0.30"), flagged NoImageSpace. Catches a
        // key without the timing (count stays 4, Level 1).
        var retimed = resolver.Resolve(12.5f, new AtmosphereState.ClimateTiming(13f, 14f, 17f, 19f), copy, null, 1f,
            d2, out _);
        Assert.Equal(5, resolver.EvaluationCount);
        AssertLevel(0.3, retimed.Level);
        Assert.Equal(Fallout76SkyLightDefaults.NoImageSpace, retimed.Defaulted);
    }

    /// <summary>
    ///     The log key is the dictionary's identity, the contributing (weather, band, IMGS) records and the flags.
    ///     Catches: a log keyed on the blended floats (a line at weight 0.4), a log that ignores a new source (no line
    ///     for the equal-content dictionary), a log that never repeats a flag change (no line when only the flags
    ///     change).
    /// </summary>
    [Fact]
    public void SkyLightResolver_LogsWhenTheContributingRecordsOrTheSourceChange()
    {
        var resolver = new Fallout76SkyLightResolver();
        var a = Space(0xA, "TestImageSpaceA", 300f, 100f, 1f);
        var b = Space(0xB, "TestImageSpaceB", 100f, 50f, 2f);
        var d1 = Spaces(a, b);
        var w = FourBandWeather(0x100, "TestWeather", day: 0xA);
        var w2 = FourBandWeather(0x200, "TestWeatherB", day: 0xB);

        resolver.Resolve(12f, Timing, w, null, 1f, d1, out var line);
        Assert.NotNull(line);
        Assert.StartsWith("[FO76SkyLight]", line, StringComparison.Ordinal);
        Assert.Contains("TestWeather", line, StringComparison.Ordinal);
        Assert.Contains("TestImageSpaceA", line, StringComparison.Ordinal);
        Assert.Contains("Day", line, StringComparison.Ordinal);
        Assert.Contains("K 0.3333", line, StringComparison.Ordinal);
        Assert.Contains("defaulted None", line, StringComparison.Ordinal);

        resolver.Resolve(12f, Timing, w, null, 1f, d1, out line);
        Assert.Null(line);
        resolver.Resolve(12.5f, Timing, w, null, 1f, d1, out line);
        Assert.Null(line);

        // A transition: W2's Day (B) joins the contributing records.
        var quarter = resolver.Resolve(12f, Timing, w, w2, 0.25f, d1, out line);
        Assert.NotNull(line);
        Assert.Contains("TestWeatherB", line, StringComparison.Ordinal);
        Assert.Contains("TestImageSpaceB", line, StringComparison.Ordinal);

        // A weight change inside the transition: the scales differ (0.729167 against 0.622222), no line.
        var forty = resolver.Resolve(12f, Timing, w, w2, 0.4f, d1, out line);
        Assert.Null(line);
        Assert.NotEqual(quarter.Level, forty.Level);

        // A record replaced by one without float 11 (a new dictionary): a line that names the flag.
        var d3 = Spaces(Space(0xA, "TestImageSpaceA", 300f, 100f, null), b);
        resolver.Resolve(12f, Timing, w, w2, 0.4f, d3, out line);
        Assert.NotNull(line);
        Assert.Contains("defaulted SkyEmittanceScale", line, StringComparison.Ordinal);

        // A new dictionary with equal content: a new source, a line.
        var d4 = Spaces(Space(0xA, "TestImageSpaceA", 300f, 100f, null), b);
        resolver.Resolve(12f, Timing, w, w2, 0.4f, d4, out line);
        Assert.NotNull(line);

        // A band change (18:00, timing 5, 7, 17, 19: solid Sunset; both Sunset slots 0): a line.
        resolver.Resolve(18f, Timing, w, w2, 0.4f, d4, out line);
        Assert.NotNull(line);
        Assert.Contains("Sunset", line, StringComparison.Ordinal);
        resolver.Resolve(18f, Timing, w, w2, 0.4f, d4, out line);
        Assert.Null(line);

        // A flag change with the same contributing records and dictionary: H (1e-30, 1e30, 1e30) blended with B. At
        // weight 1e-20 the level is finite (Defaulted None); at 0.5 it overflows (Invalid).
        var d5 = Spaces(Space(0xA, "TestImageSpaceA", 1e-30f, 1e30f, 1e30f), b);
        resolver.Resolve(12f, Timing, w, w2, 1e-20f, d5, out line);
        Assert.NotNull(line);
        Assert.Contains("defaulted None", line, StringComparison.Ordinal);
        resolver.Resolve(12f, Timing, w, w2, 0.5f, d5, out line);
        Assert.NotNull(line);
        Assert.Contains("defaulted Invalid", line, StringComparison.Ordinal);
    }

    // ---- Helpers ---------------------------------------------------------------------------------------------

    // Test 3's colors: Horizon 64 / 255, Sky-Lower 128 / 255, Sky-Upper 192 / 255 in all channels, at the level of the
    // scales (Sunlight, Sky, float 11).
    private static Fallout76SkyAmbientTerm Term(float sunlight, float sky, float emittance)
    {
        var level = new Fallout76SkyLightScales(sunlight, sky, emittance, Fallout76SkyLightDefaults.None).Level;
        return Fallout76ExteriorAmbient.CreateTerm(
            new Vector3(64f / 255f), new Vector3(128f / 255f), new Vector3(192f / 255f), level);
    }

    // Levels: 1e-6 relative (float32 arithmetic against the double hand arithmetic or e1's float64).
    private static void AssertLevel(double expected, float actual)
    {
        Assert.Equal(expected, actual, Math.Abs(expected) * 1e-6);
    }

    private static Fallout76SkyLightScales Scales(float hour, WeatherRecord? current, WeatherRecord? outgoing,
        float weight, IReadOnlyDictionary<uint, ImageSpaceRecord> spaces)
    {
        return Fallout76ExteriorAmbient.ResolveScales(hour, Timing, current, outgoing, weight, spaces, out _);
    }

    // One weather whose Day slot names A with the given floats, at 12:00.
    private static Fallout76SkyLightScales DayScales(float sunlight, float sky, float? emittance)
    {
        var spaces = Spaces(Space(0xA, "TestImageSpaceA", sunlight, sky, emittance));
        return Scales(12f, FourBandWeather(0x100, "TestWeather", day: 0xA), null, 1f, spaces);
    }

    private static ImageSpaceRecord Space(uint formId, string editorId, float sunlight, float sky, float? emittance)
    {
        return new ImageSpaceRecord
        {
            FormId = formId,
            EditorId = editorId,
            Fallout76SkyLighting = new ImageSpaceSkyLighting
            {
                SunlightScale = sunlight, SkyScale = sky, SkyEmittanceScale = emittance
            }
        };
    }

    private static Dictionary<uint, ImageSpaceRecord> Spaces(params ImageSpaceRecord[] records)
    {
        return records.ToDictionary(static r => r.FormId);
    }

    private static WeatherRecord FourBandWeather(uint formId, string editorId, uint day)
    {
        return new WeatherRecord
        {
            FormId = formId,
            EditorId = editorId,
            Colors = SkyColors(),
            ImageSpaceModifiers = new WeatherTimeBands<uint>(0, day, 0, 0)
        };
    }

    private static WeatherRecord EightBandWeather(uint formId, string editorId, uint sunrise, uint lateSunrise,
        uint others)
    {
        return new WeatherRecord
        {
            FormId = formId,
            EditorId = editorId,
            Colors = SkyColors(),
            ImageSpaceModifiers = new WeatherTimeBands<uint>(sunrise, others, others, others)
            {
                EarlySunrise = others, LateSunrise = lateSunrise, EarlySunset = others, LateSunset = others
            }
        };
    }

    // Nine NAM0 rows (Sky-Upper 0 to Horizon 8), so AppliesTo holds; ResolveScales reads no color.
    private static WeatherColor[] SkyColors()
    {
        var gray = new WeatherRgba(128, 128, 128, 255);
        var colors = new WeatherColor[9];
        for (var i = 0; i < colors.Length; i++)
        {
            colors[i] = new WeatherColor(gray, gray, gray, gray);
        }

        return colors;
    }
}

using BethesdaMultitool.Core.Formats.Redguard;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     RG.EXE's sky band at any image size (<see cref="RedguardSkyBand" />), pinned to the binding verdicts with synthetic
///     inputs (no game data): the five checks of the 2026-10-19 verdict's item 9 and the shipped values of the 2026-10-15
///     verdict.
/// </summary>
/// <remarks>
///     <para>
///         The oracles are independent of the production code (<see cref="RedguardSkyReference" />): RG.EXE's 32-bit band
///         loop as the 2026-10-15 verdict states it ([RE] Q3 with [V] C1 and C2: 288 of 288 emulated retail frames), the
///         adaptive rule in exact fractions ([R] 4.1: 141 of 141 emulated frames at magnification 1), the near misses of
///         C10d, and the data-free integer vectors of TestOutput/redguard-sky-adaptive-re-20261016-verify/out/t_vectors.json.
///     </para>
///     <para>
///         RG.EXE's own frames are pinned too, as index-frame digests (<see cref="RedguardSkyTestData.IndexSha256" />):
///         the sky dispatcher 0xA2237 run under unicorn on exactly these synthetic inputs (the 2026-10-19 verifier's
///         runner, TestOutput/redguard-sky-adaptive-re-20261016-verify/scripts/skycore.py, driven by
///         TestOutput/redguard-sky-digests-20261019/scripts/d_emit.py; RG.EXE sha256 43450fb0...255097; never computed by
///         BMT's code), for every native state in all three modes (<see cref="NativeDigests" />), the lattice states'
///         native frames (<see cref="LatticeDigests" />) and the widening frames, RG.EXE at 426 x 400 and 854 x 480 screens
///         included (<see cref="WideningDigests" />). With RedguardSkyRetailTests' golden sets (320 x 200 included) that
///         meets the verdict's item 9 (a): native equality against RG.EXE digests in all three modes, with the controls of
///         C10a scored against those digests.
///     </para>
///     <para>
///         Negative rotates (in the domain, |xr| and |yr| at most 127) were first emulated for these digests: RG.EXE's
///         frames equal the transcription, which follows the listing: it divides with <c>idiv</c> (0xA26AE for ddv,
///         0xA26CE for ddu: truncating toward zero) and halves with <c>sar</c> (0xA2708..0xA2714 at 640 wide,
///         0xA2760..0xA2763 for 400 rows: rounding toward minus infinity).
///     </para>
///     <para>
///         Textures and HAZE tables are the verifiers' xorshift32 stream (<see cref="RedguardSkyTestData.Xorshift" />).
///     </para>
/// </remarks>
public sealed class RedguardSkyBandTests
{
    /// <summary>
    ///     States over the three modes: retail-like, reduced scales, raw 32-bit words, n at or above 2^31, sky_move 0, 1
    ///     and 2, 256-wide skies; negative rotates, where <c>idiv</c> truncates and <c>sar</c> halves (scale 204 with
    ///     -17 and -63: ddu -21 where a floor division gives -22, ddv -79 halved to -40 where a truncating halving gives
    ///     -39; scale 230 with -3 and -40: ddv -44 where a floor division gives -45, ddu -3 halved to -2 at 640 wide);
    ///     and sky_move 1 with an odd n at or above 2^31, whose drift in the 320 modes is ((int)n &gt;&gt; 1) &amp; m = 1
    ///     for 0x80000403 where a truncating halving gives 2.
    /// </summary>
    private static readonly SkyCase[] NativeCases = Cases(
        (256, 0, 0, 1u, 1, 3, 40, 2, 512, 1u),
        (204, 1999, 77, 98_765u, 1, 3, 20, 171, 512, 2u),
        (153, unchecked((int)0x8000_1234), unchecked((int)0xFFFF_F000), 0x8000_0403u, 2, 17, 63, 189, 512, 3u),
        (230, 37, 1500, 777u, 0, 9, 100, 2, 256, 4u),
        (128, 1023, 2047, 4321u, 2, 3, 40, 2, 512, 5u),
        (217, 129, 1700, 4321u, 1, 3, 127, 0, 256, 6u),
        (204, 700, 300, 98_765u, 1, -17, -63, 171, 512, 7u),
        (230, 37, 1500, 0xFFFF_FFFFu, 2, -3, -40, 2, 256, 8u),
        (256, 0, 0, 0x8000_0403u, 1, 3, 40, 2, 512, 9u));

    /// <summary>
    ///     RG.EXE's own frame of each <see cref="NativeCases" /> state in each of <see cref="Modes" />, in that order: the
    ///     SHA-256 of the W x H index frame RG.EXE's 0xA2237 writes into the 3D view, emulated on the case's xorshift32
    ///     image and HAZE table (TestOutput/redguard-sky-digests-20261019, digests.json group "native"; the comments give
    ///     W x H). Every one was also checked there against a second run under another random fill, the 2026-10-15
    ///     verifier's own runner and a write audit (no byte outside the 3D view).
    /// </summary>
    private static readonly string[][] NativeDigests =
    [
        [
            "62c91b9310ed92825d9b33a19fd55ddddde773c031b8f9304a5de40bfd8ab030", // case 0, 320 x 200
            "d2e700cfa1a621f9d88a9a5e1a0384d1af5d7768acef04ee5fca15e3828cd566", // case 1, 254 x 158
            "31cb5f09106b20030865a98b181a03d5b4ae560fa33ce66e83d1b738da5dfa2e", // case 2, 190 x 118
            "4622fbea45840cfb0044cbd8f43806eb2adf27b38975277a4b37123015cca3cf", // case 3, 286 x 178
            "498a47c5a42ec31fc9bb92e97743344c56238f75c26fe7a46ee7b90bde0500d1", // case 4, 160 x 100
            "14ccef6f5edd450f31fced14ffccbb6a6b66ffd626b0ef311bea338b1cba4480", // case 5, 270 x 168
            "2fc01ce8cd5fe1b5334d37a7f149e047f7a5be0d96c5395598408cfb4190c6e6", // case 6, 254 x 158
            "868859a547ed5aea3e46d99789efdfe30d71c6808be0398d88f4dc01e0a2dc0f", // case 7, 286 x 178
            "88f2a4b66454a173b8523fe9a77ee436d73cd6307c3b609fca55f4338aeb035a" // case 8, 320 x 200
        ],
        [
            "87dcf6b210f7c04c8bd023fbdfb549dc920350a3ce347d97bbfa875ac632b311", // case 0, 320 x 400
            "04976b8ae884f254a6a75d9408532924f9581d368e2fcd19d33176353965cdb5", // case 1, 254 x 318
            "dbe3f211fe4c2af5fad66831690dec20f1d9a6c4ad6949014667c708df8dc219", // case 2, 190 x 238
            "83de9242d4908726fdabb4d1ee9544eea6c70d8f1ad476b31c72dac89abf9758", // case 3, 286 x 358
            "ac1d4f1910cedab5265893902bab22fe715a0538de97c33067bc5afdf8721b4c", // case 4, 160 x 200
            "4834b09b709ff131976703b26361094af8dee443fa3c685e2d5c85f9faf7fe10", // case 5, 270 x 338
            "5f5f2691b4714892699d0b3465749f4c8a69e14e88141d312ca8cd93d55457c6", // case 6, 254 x 318
            "f4f140d2c5f270b6c9db4f6a72c292682223e18a6677aad2985a62741902a369", // case 7, 286 x 358
            "2a929bdeee0be0319ec6ee9fc343a306423ee202cf9f92e422c6b73a27c10665" // case 8, 320 x 400
        ],
        [
            "6a0e27a75b0074c3ef99e2c8c753656aff0354ea842a6842bbb77f4f12ef8a77", // case 0, 640 x 480
            "5d79611db327ba19501ae1eeaf3c6c5c7b373c1e5be701b2a690b189b2b42dc4", // case 1, 510 x 382
            "d128c0bd3ae7fe9467f92ad69f0394a6fef254084b04ef9457bd5244ade954c7", // case 2, 382 x 286
            "f689c6732b7dc01e685f28d12bebcfc203bbc45d08d3931554262d12d110ef44", // case 3, 574 x 430
            "79b396b44bf7253459bf92eb94581c36e65775303291388f6d59f4136b43a225", // case 4, 320 x 240
            "7fcc7dc04541faffcc3a64bb8de63acd14d2d51b44accd26eab227a1c56c5dc1", // case 5, 542 x 406
            "fd14bff38d07f2537e848548f40a4e00c695111ab90719f5c44dcdfe5e30f998", // case 6, 510 x 382
            "e467336922fa9f6f7ee8174831eb40fb1537b48d28be1b09dca35f1df2d35b4e", // case 7, 574 x 430
            "e0d8bcacdb73b27e0aa5ea119ab0566f70f7b736ad984821b04789b4799cd849" // case 8, 640 x 480
        ]
    ];

    /// <summary>
    ///     The lattice states: a retail-like one; one with raw words, a reduced scale, n past 2^31 and a 256-wide sky; and
    ///     two with negative rotates (the inputs of the two negative-rotate native states, with seeds of their own).
    /// </summary>
    private static readonly SkyCase[] LatticeCases = Cases(
        (256, 37, 1500, 777u, 1, 3, 40, 2, 512, 11u),
        (204, unchecked((int)0x9E37_79B9), 0x7F4A_7C15, 0x8000_0403u, 2, 17, 63, 171, 256, 12u),
        (204, 700, 300, 98_765u, 1, -17, -63, 171, 512, 13u),
        (230, 37, 1500, 0xFFFF_FFFFu, 2, -3, -40, 2, 256, 14u));

    /// <summary>
    ///     RG.EXE's own frame of each <see cref="LatticeCases" /> state in each of <see cref="Modes" />, in that order (the
    ///     native frame the lattice must hold; digests.json group "lattice", emulated as <see cref="NativeDigests" />).
    /// </summary>
    private static readonly string[][] LatticeDigests =
    [
        [
            "c4e57876fecad73edb0169ab9c3eb28c0d671a842d7933606f26bf91bdf473c2", // case 0, 320 x 200
            "7b4a5cedfe19001e4c47525c19cbc0b5270200664a9930e7b4e073b710dba690", // case 1, 254 x 158
            "f01c73c2e9cedad23a7813eea2f4fcfaa27890f43f909f5fa96e09e03c89dcd6", // case 2, 254 x 158
            "04fb5648cf5f1a10968550979d386867b6d7294eec6cb24d1d535f7f33a153ec" // case 3, 286 x 178
        ],
        [
            "21ed80329e7dd6b8e62e27f9df78975c97d828ed9d21be0f18c3e74d5fbddb60", // case 0, 320 x 400
            "589fbd77b7f59697d9fedfae90f2fb2cd2cc35a54748075cdc3abdf9e1f923d5", // case 1, 254 x 318
            "7072c9ba452a4e1754b65236d7af41524ca65c2493660e6b1c98d1946ad3e996", // case 2, 254 x 318
            "c8bcc910a6efa2330d53c993a883d4cf43e4b85279a2d48415f94be777b57f90" // case 3, 286 x 358
        ],
        [
            "63a9dec897c63bd22b9879498b347c4fbd1bc8ff342c8e5fd27fc6718d68db86", // case 0, 640 x 480
            "659223a5dc4f06c0c7ad2bb822cdf614817d3c7bb166a80ed1004374352c6d43", // case 1, 510 x 382
            "4f59e9f71b15544dcfdca1cdcbd97206556b660105f7ba70e8583dcc3f996143", // case 2, 510 x 382
            "12b8e00f2d4f62d10861f28f7f9cf134476b3498415fdce57adb0db52fa605f6" // case 3, 574 x 430
        ]
    ];

    /// <summary>The magnifications of the verdict's C10b: 3x3, 5x5, 3x5 and 5x3.</summary>
    private static readonly (int X, int Y)[] Magnifications = [(3, 3), (5, 5), (3, 5), (5, 3)];

    private static readonly RedguardScreenMode[] Modes =
        [RedguardScreenMode.Mode320x200, RedguardScreenMode.Mode320x400, RedguardScreenMode.Mode640x480];

    /// <summary>The rational-form near misses (the engine-form ones are every <see cref="SkyEngineFormVariant" />).</summary>
    private static readonly SkyRuleVariant[] RuleNearMisses =
        [SkyRuleVariant.Edge, SkyRuleVariant.HazeViewport, SkyRuleVariant.NoPhase];

    /// <summary>The cameras of the verdict's widening check (C10g): (A, B, n).</summary>
    private static readonly (int Pitch, int Yaw, uint Counter)[] WideningCameras = [(0, 0, 1), (100, 1000, 5555), (1900, 2047, 77)];

    /// <summary>
    ///     RG.EXE's own frames for each of <see cref="WideningCameras" /> (<see cref="NativeCases" />[0]'s inputs at that
    ///     camera; digests.json group "widening"): its band at a 426 x 400 screen (the 400-row branch) and at an 854 x 480
    ///     screen (the generic branch), and the native 320 x 400 and 640 x 480 frames, each the 3D view's W x H.
    /// </summary>
    private static readonly (string Screen426x400, string Native320x400, string Screen854x480, string Native640x480)[]
        WideningDigests =
        [
            (
                "79ba419877ad6ddf401e51cc1351bf45a362180436d43c92a56c28e10190daae",
                "87dcf6b210f7c04c8bd023fbdfb549dc920350a3ce347d97bbfa875ac632b311",
                "44400ebc5ec1cb3a52c836f514f3bc60163a8b64934ebce992f78761c68f8ff8",
                "6a0e27a75b0074c3ef99e2c8c753656aff0354ea842a6842bbb77f4f12ef8a77"),
            (
                "bb3af6f5d97a82f835f5ebc2cf285b4a53902f32eb3b84af9bbda0267534bf73",
                "6e81d36d3708938d34bbb105d9166c773c2113db020350fa1464481633ffb5ba",
                "c8a7ce19628ee81e3b1f66d16539674b644c85de2302e9c317dfcd1932853512",
                "43a232559cbffe0417f658ee488b1064f38c241f2a7aaba62f23b3b72c94f80c"),
            (
                "d8bf156e7c58b78585575af79f5af61f395a0464b59231b9ba1e088411a3d2b0",
                "bfb7e753fb2ce732a1f6021d4c9bc7aa44fc6812e92877ca899ce40f27260f88",
                "8365d08687ea916b2d68d59fdedddf7fd9b8592c402e6da8cb3f45cb7a6976e3",
                "8104801bdf983551ac070807e63774c77b5935cd51b6f6804bb55a904725b170")
        ];

    /// <summary>
    ///     (a) At the pixel grid the integer form is RG.EXE's band in all three modes: every frame hashes to RG.EXE's own
    ///     emulated frame (<see cref="NativeDigests" />) and equals the independent transcription; and the verdict's C10a
    ///     controls, scored against RG.EXE's digests, fail exactly where they must: the 400-row halving applied everywhere
    ///     fails exactly the 320 x 200 frames, generic constants everywhere fail exactly the 320 x 400 and 640 x 480 frames,
    ///     and a truthy sky_move fails exactly the frames with sky_move 2.
    /// </summary>
    [Fact]
    public void NativeFrame_IsRgExesBand_AndTheControlsFailExactlyWhereTheyMust()
    {
        var halving = new List<SkyCase>();
        var generic = new List<SkyCase>();
        var truthy = new List<SkyCase>();
        var all = new List<SkyCase>();
        Assert.Equal(Modes.Length, NativeDigests.Length);
        for (var m = 0; m < Modes.Length; m++)
        {
            Assert.Equal(NativeCases.Length, NativeDigests[m].Length);
            for (var i = 0; i < NativeCases.Length; i++)
            {
                var c = NativeCases[i] with { Mode = Modes[m] };
                all.Add(c);
                var rgExe = NativeDigests[m][i];
                var (tables, image) = Sky(c);
                var constants = RedguardSkyConstants.Of(FrameOf(c));
                var native = Native(c, tables, constants);

                Assert.Equal((c.ToString(), rgExe), (c.ToString(), RedguardSkyTestData.IndexSha256(native)));
                Assert.True(RedguardSkyReference.Engine(State(c), image).AsSpan().SequenceEqual(native), c.ToString());
                if (Digest(c, tables, HalvedEverywhere(constants)) != rgExe)
                {
                    halving.Add(c);
                }

                if (Digest(c, tables, GenericEverywhere(c, constants)) != rgExe)
                {
                    generic.Add(c);
                }

                if (Digest(c, tables, TruthySkyMove(c, constants)) != rgExe)
                {
                    truthy.Add(c);
                }
            }
        }

        Assert.Equal(all.Where(static c => c.Mode == RedguardScreenMode.Mode320x200), halving);
        Assert.Equal(all.Where(static c => c.Mode != RedguardScreenMode.Mode320x200), generic);
        Assert.Equal(all.Where(static c => c.SkyMove == 2), truthy);
        Assert.NotEmpty(truthy);
    }

    /// <summary>
    ///     (b) At odd magnifications (3x3, 5x5, 3x5, 5x3) the native frame, RG.EXE's own (<see cref="LatticeDigests" />), is
    ///     the adaptive image sampled at the block centers (rows my k + (my - 1) / 2, columns mx x + (mx - 1) / 2), in all
    ///     three modes, and every near miss of the verdict's C10d fails every comparison: every increment divided once, ddu
    ///     divided by fx only, ddv divided by fy not fy^2, the HAZE step recomputed at the viewport, no half-pixel terms,
    ///     RG.EXE's own band at the viewport size, and edge sampling. (All but the one without half-pixel terms, which also
    ///     fails at magnification 1, equal RG.EXE at magnification 1, so only this lattice separates them.)
    /// </summary>
    [Fact]
    public void OddLattice_HoldsTheNativeFrame_AndEveryNearMissFails()
    {
        var matches = new Dictionary<string, int>(StringComparer.Ordinal);
        var comparisons = 0;
        Assert.Equal(Modes.Length, LatticeDigests.Length);
        for (var m = 0; m < Modes.Length; m++)
        {
            Assert.Equal(LatticeCases.Length, LatticeDigests[m].Length);
            for (var i = 0; i < LatticeCases.Length; i++)
            {
                var c = LatticeCases[i] with { Mode = Modes[m] };
                var (tables, image) = Sky(c);
                var constants = RedguardSkyConstants.Of(FrameOf(c));
                var native = Native(c, tables, constants);
                Assert.Equal((c.ToString(), LatticeDigests[m][i]),
                    (c.ToString(), RedguardSkyTestData.IndexSha256(native)));
                var reference = RedguardSkyReference.Constants(State(c), c.Size);
                foreach (var (mx, my) in Magnifications)
                {
                    comparisons++;
                    var width = mx * constants.Width;
                    var height = my * constants.Height;
                    var rows = Centers(constants.Height, my);
                    var columns = Centers(constants.Width, mx);
                    var presentation = RedguardSkyPresentation.Magnified(mx, 1, my, 1);
                    Assert.True(native.AsSpan().SequenceEqual(Sample(c, tables, constants, presentation, width, rows,
                        columns)), $"{c} at {mx}x{my}");

                    var view = new SkyView(width, height, mx, my);
                    Assert.True(native.AsSpan().SequenceEqual(RedguardSkyReference.Rule(reference, image, c.Background,
                        view, SkyRuleVariant.Rule, rows, columns)), $"the reference rule, {c} at {mx}x{my}");
                    foreach (var variant in RuleNearMisses)
                    {
                        Count(matches, variant.ToString(), native, RedguardSkyReference.Rule(reference, image,
                            c.Background, view, variant, rows, columns));
                    }

                    foreach (var variant in Enum.GetValues<SkyEngineFormVariant>())
                    {
                        Count(matches, variant.ToString(), native, RedguardSkyReference.EngineForm(reference, image,
                            c.Background, view, variant, rows, columns));
                    }

                    var engine = RedguardSkyReference.Engine(State(c) with
                    {
                        ScreenWidth = width,
                        ScreenHeight = height,
                        Scale = 256
                    }, image);
                    Count(matches, "EngineAtViewport", native, Pick(engine, width, rows, columns));
                }
            }
        }

        Assert.Equal(48, comparisons);
        Assert.Equal(7, matches.Count);
        Assert.Empty(matches.Where(static pair => pair.Value != 0).Select(static pair => pair.Key));
    }

    /// <summary>
    ///     (c) The 64-bit integer form equals the exact rational rule pixel for pixel at non-integer magnifications,
    ///     including 1001 x 777 (fx 259/80, fy 777/400), the default presentation at 1920 x 1080 in two modes, a
    ///     downscale, a 256-wide sky and a reduced screen scale.
    /// </summary>
    [Fact]
    public void IntegerForm_EqualsTheExactRationalRule()
    {
        var sky = NativeCases[1] with { Pitch = 129, Yaw = 1700, Frame = 4321, SkyMove = 1, Scale = 256 };
        (RedguardScreenMode Mode, int Width, int Height, RedguardSkyPresentation? Fixed, SkyCase Case)[] cases =
        [
            (RedguardScreenMode.Mode320x400, 1920, 1080, null, sky),
            (RedguardScreenMode.Mode320x400, 1001, 777, null, sky with { Size = 256, Seed = 31 }),
            (RedguardScreenMode.Mode640x480, 1920, 1080, null, sky),
            (RedguardScreenMode.Mode320x200, 1600, 1200, null, sky),
            (RedguardScreenMode.Mode320x400, 500, 300, null, sky),
            (RedguardScreenMode.Mode640x480, 427, 241, RedguardSkyPresentation.Magnified(241, 480, 241, 480), sky),
            (RedguardScreenMode.Mode320x400, 1366, 768, null, sky with { Scale = 179, YRotate = 63 })
        ];
        foreach (var (mode, width, height, fixedPresentation, template) in cases)
        {
            var c = template with { Mode = mode };
            var (tables, image) = Sky(c);
            var constants = RedguardSkyConstants.Of(FrameOf(c));
            var presentation = fixedPresentation ??
                               RedguardSkyPresentation.Adaptive(mode, constants.Height, height);
            var actual = RedguardSkyBand.RenderIndices(constants, presentation, tables, c.Background, width, height);
            var view = new SkyView(width, height, Fraction.Of(presentation.Nx, presentation.Dx),
                Fraction.Of(presentation.Ny, presentation.Dy));
            var expected = RedguardSkyReference.Rule(RedguardSkyReference.Constants(State(c), c.Size), image,
                c.Background, view, SkyRuleVariant.Rule, Enumerable.Range(0, height).ToArray(),
                Enumerable.Range(0, width).ToArray());

            Assert.True(expected.AsSpan().SequenceEqual(actual), $"{mode} at {width} x {height}");
        }
    }

    /// <summary>
    ///     (d) The verifier's data-free vectors (out/t_vectors.json): per pixel, the band test, V, the texture row, the
    ///     accumulator, the HAZE row, u and the texture column, with Yn, Yd, dn, D and the column step, equal to its
    ///     rational and integer computations; and the constants and magnifications of each case.
    /// </summary>
    [Fact]
    public void DataFreeVectors_MatchTheVerifiersValues()
    {
        foreach (var vector in Vectors)
        {
            var frame = new RedguardSkyFrame
            {
                Mode = vector.Mode,
                ScreenScale = 256,
                Pitch = vector.Pitch,
                Yaw = vector.Yaw,
                Counter = vector.Counter,
                SkyMove = 1,
                XRotate = 3,
                YRotate = 40,
                TextureSize = 512
            };
            var constants = RedguardSkyConstants.Of(frame);
            Assert.Equal(vector.Constants, (constants.Width, constants.Rows, constants.V0, constants.Dv0,
                constants.Ddv, constants.Du0, constants.Ddu, constants.Uc, constants.Step, constants.Mask));
            var presentation = RedguardSkyPresentation.Adaptive(vector.Mode, constants.Height, vector.ViewportHeight);
            Assert.Equal(vector.Magnification, (presentation.Nx, presentation.Dx, presentation.Ny, presentation.Dy));

            foreach (var point in vector.Points)
            {
                var row = RedguardSkyBand.Row(constants, presentation, vector.ViewportWidth, point.K);
                var label = $"{vector.Mode} pixel ({point.X}, {point.K})";
                Assert.Equal((label, point.Band), (label, row.IsBand));
                if (!point.Band)
                {
                    continue;
                }

                var span = new RedguardSkySpan(row, constants.Uc);
                for (var x = 0; x < point.X; x++)
                {
                    span.Advance();
                }

                Assert.Equal((point.V, point.Row, point.Accumulator, point.HazeRow, point.U, point.Column),
                    (row.V, row.TextureRow, row.Accumulator, row.HazeRow, span.U, span.Column(constants.Mask)));
                Assert.Equal((point.Yn, point.Yd, point.Dn, point.Denominator, point.Increment),
                    (row.Yn, row.Yd, row.Dn, row.Denominator,
                        row.Increment * row.Denominator + row.IncrementRemainder));
            }
        }
    }

    /// <summary>
    ///     (e) The widening identity: the integer form at the pixel grid on a 426 x 400 image (320 x 400 constants) is
    ///     RG.EXE's band at a 426 x 400 screen, which takes the 400-row branch (its emulated frame,
    ///     <see cref="WideningDigests" />), and its central 320 columns are the native 320 x 400 frame. Control: at 854 x 480
    ///     RG.EXE takes the generic branch, and its emulated frame differs from the widened 640 x 480 image, whose central
    ///     640 columns are still the native 640 x 480 frame.
    /// </summary>
    [Fact]
    public void WidenedImage_IsRgExesBandAt426x400_AndHoldsTheNativeFrame()
    {
        Assert.Equal(WideningCameras.Length, WideningDigests.Length);
        for (var w = 0; w < WideningCameras.Length; w++)
        {
            var (pitch, yaw, counter) = WideningCameras[w];
            var digests = WideningDigests[w];
            var c = NativeCases[0] with { Mode = RedguardScreenMode.Mode320x400, Pitch = pitch, Yaw = yaw, Frame = counter };
            var (tables, image) = Sky(c);
            var constants = RedguardSkyConstants.Of(FrameOf(c));
            var widened = RedguardSkyBand.RenderIndices(constants, RedguardSkyPresentation.PixelGrid, tables,
                c.Background, 426, 400);
            Assert.Equal((c.ToString(), digests.Screen426x400), (c.ToString(), RedguardSkyTestData.IndexSha256(widened)));
            var engine = RedguardSkyReference.Engine(State(c) with { ScreenWidth = 426 }, image);
            Assert.True(engine.AsSpan().SequenceEqual(widened), c.ToString());
            var native = Native(c, tables, constants);
            Assert.Equal((c.ToString(), digests.Native320x400), (c.ToString(), RedguardSkyTestData.IndexSha256(native)));
            Assert.True(native.AsSpan().SequenceEqual(Crop(widened, 426, 53, 320)), c.ToString());

            var wide = c with { Mode = RedguardScreenMode.Mode640x480 };
            var wideConstants = RedguardSkyConstants.Of(FrameOf(wide));
            var wideImage = RedguardSkyBand.RenderIndices(wideConstants, RedguardSkyPresentation.PixelGrid, tables,
                wide.Background, 854, 480);
            var wideEngine = RedguardSkyReference.Engine(State(wide) with { ScreenWidth = 854 }, image);
            Assert.Equal((wide.ToString(), digests.Screen854x480),
                (wide.ToString(), RedguardSkyTestData.IndexSha256(wideEngine)));
            Assert.NotEqual(digests.Screen854x480, RedguardSkyTestData.IndexSha256(wideImage));
            Assert.False(wideEngine.AsSpan().SequenceEqual(wideImage), wide.ToString());
            var wideNative = Native(wide, tables, wideConstants);
            Assert.Equal((wide.ToString(), digests.Native640x480),
                (wide.ToString(), RedguardSkyTestData.IndexSha256(wideNative)));
            Assert.True(wideNative.AsSpan().SequenceEqual(Crop(wideImage, 854, 107, 640)), wide.ToString());
        }
    }

    /// <summary>
    ///     The constants of the three shipped modes at scale 256 with rotates 3 and 40 (20 for world 6), as the 2026-10-15
    ///     verdict's table gives them (out/shipped_tables_verify.json): W, R, du0, ddu, dv0, ddv and the HAZE step.
    /// </summary>
    [Fact]
    public void ShippedConstants_MatchTheVerifiersTable()
    {
        (RedguardScreenMode Mode, int W, int R, int Du0, int Ddu, int Dv0, int Ddv40, int Ddv20, int Step)[] table =
        [
            (RedguardScreenMode.Mode320x400, 320, 200, 256, 3, 128, 20, 10, 81),
            (RedguardScreenMode.Mode640x480, 640, 240, 128, 1, 128, 20, 10, 68),
            (RedguardScreenMode.Mode320x200, 320, 100, 256, 3, 256, 40, 20, 163)
        ];
        foreach (var row in table)
        {
            var frame = FrameOf(NativeCases[0] with { Mode = row.Mode });
            var constants = RedguardSkyConstants.Of(frame);
            var world6 = RedguardSkyConstants.Of(frame with { YRotate = 20 });
            Assert.Equal((row.W, row.R, row.Du0, row.Ddu, row.Dv0, row.Ddv40, row.Ddv20, row.Step),
                (constants.Width, constants.Rows, constants.Du0, constants.Ddu, constants.Dv0, constants.Ddv,
                    world6.Ddv, constants.Step));
        }
    }

    /// <summary>
    ///     The HAZE ramp keeps its native ends at scale 256 (the verdict's C13): the first band row reads HAZE row 63 and the
    ///     last row 0 at the native size and at 800 x 600 up to 3840 x 2160 and 1001 x 777 in all three modes, the band
    ///     taking floor(Vh / 2) rows; the 321 x 241 downscale starts on row 62 in 320 x 400 and 640 x 480 and on 63 in
    ///     320 x 200, where fy is above 1. Not at every scale: over every scale, mode and height from H to 4,096 the first
    ///     row is always 63, but 320 x 200 at scales 128 to 130 (H 100, step 327) ends on row 1 at heights 101 and 103.
    /// </summary>
    [Fact]
    public void Haze_RunsFrom63AtTheTopTo0AtTheFoot()
    {
        (int Width, int Height)[] viewports =
            [(800, 600), (1024, 768), (1280, 960), (1600, 1200), (1920, 1080), (2560, 1440), (3840, 2160), (1001, 777)];
        foreach (var mode in Modes)
        {
            var constants = RedguardSkyConstants.Of(FrameOf(NativeCases[0] with { Mode = mode }));
            var native = RedguardSkyPresentation.PixelGrid;
            Assert.Equal(63, RedguardSkyBand.Row(constants, native, constants.Width, 0).HazeRow);
            Assert.Equal(0, RedguardSkyBand.Row(constants, native, constants.Width, constants.Rows - 1).HazeRow);
            Assert.False(RedguardSkyBand.Row(constants, native, constants.Width, constants.Rows).IsBand);
            foreach (var (width, height) in viewports)
            {
                var presentation = RedguardSkyPresentation.Adaptive(mode, constants.Height, height);
                var last = height / 2 - 1;
                Assert.Equal(63, RedguardSkyBand.Row(constants, presentation, width, 0).HazeRow);
                Assert.Equal(0, RedguardSkyBand.Row(constants, presentation, width, last).HazeRow);
                Assert.True(RedguardSkyBand.Row(constants, presentation, width, last).IsBand);
                Assert.False(RedguardSkyBand.Row(constants, presentation, width, last + 1).IsBand);
            }

            var small = RedguardSkyPresentation.Adaptive(mode, constants.Height, 241);
            Assert.Equal(mode == RedguardScreenMode.Mode320x200 ? 63 : 62,
                RedguardSkyBand.Row(constants, small, 321, 0).HazeRow);
        }

        var lowest = RedguardSkyConstants.Of(FrameOf(NativeCases[0] with
        {
            Mode = RedguardScreenMode.Mode320x200,
            Scale = 128
        }));
        Assert.Equal((100, 327), (lowest.Height, lowest.Step));
        (int Height, long Accumulator)[] feet = [(101, 265L), (103, 258L)];
        foreach (var (height, accumulator) in feet)
        {
            var presentation = RedguardSkyPresentation.Adaptive(RedguardScreenMode.Mode320x200, lowest.Height, height);
            var foot = RedguardSkyBand.Row(lowest, presentation, 135, height / 2 - 1);
            Assert.Equal((true, accumulator, 1), (foot.IsBand, foot.Accumulator, foot.HazeRow));
        }
    }

    /// <summary>
    ///     Pitch and drift enter only through V0 (the verdict's C13): A + 2 and n + 2 add exactly 256 to V0 in the 320 modes,
    ///     while at 640 x 480 A + 2 subtracts 256 (the reversed pitch) and n + 1 adds 256; and the image for A + 2 is the
    ///     image with V0 + 256, pixel for pixel.
    /// </summary>
    [Fact]
    public void PitchAndDrift_EnterOnlyThroughV0()
    {
        var c = NativeCases[0] with { Pitch = 100, Yaw = 512, Frame = 1000 };
        var (tables, _) = Sky(c);
        foreach (var mode in Modes)
        {
            var frame = FrameOf(c with { Mode = mode });
            var origin = RedguardSkyConstants.Of(frame);
            var pitched = RedguardSkyConstants.Of(frame with { Pitch = frame.Pitch + 2 });
            var wide = mode == RedguardScreenMode.Mode640x480;
            Assert.Equal(origin.V0 + (wide ? -256 : 256), pitched.V0);
            var drifted = RedguardSkyConstants.Of(frame with { Counter = frame.Counter + (wide ? 1u : 2u) });
            Assert.Equal(origin.V0 + 256, drifted.V0);

            var presentation = RedguardSkyPresentation.Adaptive(mode, origin.Height, 300);
            var shifted = RedguardSkyBand.RenderIndices(origin with { V0 = origin.V0 + (wide ? -256 : 256) },
                presentation, tables, c.Background, 400, 300);
            Assert.True(shifted.AsSpan().SequenceEqual(RedguardSkyBand.RenderIndices(pitched, presentation, tables,
                c.Background, 400, 300)), mode.ToString());
        }
    }

    /// <summary>The color sink is the palette of the index sink, pixel for pixel (one loop, two sinks).</summary>
    [Fact]
    public void ColorSink_IsThePaletteOfTheIndexSink()
    {
        var c = NativeCases[1] with { Mode = RedguardScreenMode.Mode320x400 };
        var (tables, _) = Sky(c);
        var constants = RedguardSkyConstants.Of(FrameOf(c));
        var presentation = RedguardSkyPresentation.Adaptive(c.Mode, constants.Height, 360);
        var indices = RedguardSkyBand.RenderIndices(constants, presentation, tables, c.Background, 640, 360);
        var row = new uint[640];
        var palette = RedguardSkyTestData.DistinctRgb();
        for (var y = 0; y < 360; y++)
        {
            RedguardSkyBand.RenderRow(constants, presentation, tables, 640, y, row.AsSpan(),
                new RedguardSkyColorLookup(tables, c.Background));
            for (var x = 0; x < 640; x++)
            {
                var index = indices[y * 640 + x];
                Assert.Equal(RedguardSkyTables.Pack(palette[3 * index], palette[3 * index + 1], palette[3 * index + 2]),
                    row[x]);
            }
        }
    }

    /// <summary>
    ///     The proved domain is enforced (the verdict, item 6): screen_scale outside 128 to 256, a rotate above 127 in
    ///     magnitude (int.MinValue included, which has no magnitude in 32 bits), a sky neither 512 nor 256 wide, a
    ///     magnification term of 0, an image wider than 16,384 and an invalid presentation are refused; the tables refuse a
    ///     mask that does not match the constants. The clear's constants need only the mode and the scale, and are the
    ///     band's view.
    /// </summary>
    [Fact]
    public void Domain_IsEnforced()
    {
        var frame = FrameOf(NativeCases[0]);
        Assert.Throws<ArgumentOutOfRangeException>(() => RedguardSkyConstants.Of(frame with { ScreenScale = 127 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => RedguardSkyConstants.Of(frame with { ScreenScale = 257 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => RedguardSkyConstants.Of(frame with { XRotate = 128 }));
        Assert.Throws<ArgumentOutOfRangeException>(() => RedguardSkyConstants.Of(frame with { YRotate = -128 }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            RedguardSkyConstants.Of(frame with { XRotate = int.MinValue }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            RedguardSkyConstants.Of(frame with { YRotate = int.MinValue }));
        var edge = RedguardSkyConstants.Of(frame with { XRotate = -127, YRotate = 127 });
        Assert.Equal((-127, 63), (edge.Ddu, edge.Ddv));
        Assert.Throws<ArgumentOutOfRangeException>(() => RedguardSkyConstants.Of(frame with { TextureSize = 384 }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            RedguardSkyConstants.OfClear(RedguardScreenMode.Mode320x400, 257));
        foreach (var mode in Modes)
        {
            var band = RedguardSkyConstants.Of(frame with { Mode = mode, ScreenScale = 204 });
            var clear = RedguardSkyConstants.OfClear(mode, 204);
            Assert.Equal((band.ScreenWidth, band.ScreenHeight, band.Width, band.Height),
                (clear.ScreenWidth, clear.ScreenHeight, clear.Width, clear.Height));
            Assert.Equal((0, 0, 0, 0, 0), (clear.V0, clear.Dv0, clear.Ddv, clear.Ddu, clear.Uc));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => RedguardSkyPresentation.Magnified(0, 1, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => RedguardSkyPresentation.Magnified(1, 1, 1, 65_537));
        var constants = RedguardSkyConstants.Of(frame);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            RedguardSkyBand.Row(constants, RedguardSkyPresentation.PixelGrid, 16_385, 0));
        Assert.Throws<ArgumentException>(() => RedguardSkyBand.Row(constants, default, 320, 0));
        var small = RedguardSkyTestData.Tables(1, 256);
        Assert.Throws<ArgumentException>(() =>
            RedguardSkyBand.RenderIndices(constants, RedguardSkyPresentation.PixelGrid, small, 0, 320, 400));
    }

    private static SkyCase[] Cases(
        params (int Scale, int Pitch, int Yaw, uint Frame, int Move, int X, int Y, byte Background, int Size, uint Seed)[]
            rows)
    {
        return
        [
            .. rows.Select(static row => new SkyCase(RedguardScreenMode.Mode320x400, row.Scale, row.Pitch, row.Yaw,
                row.Frame, row.Move, row.X, row.Y, row.Background, row.Size, row.Seed))
        ];
    }

    private static RedguardSkyFrame FrameOf(SkyCase c)
    {
        return new RedguardSkyFrame
        {
            Mode = c.Mode,
            ScreenScale = c.Scale,
            Pitch = c.Pitch,
            Yaw = c.Yaw,
            Counter = c.Frame,
            SkyMove = c.SkyMove,
            XRotate = c.XRotate,
            YRotate = c.YRotate,
            TextureSize = c.Size
        };
    }

    private static SkyState State(SkyCase c)
    {
        return new SkyState(c.Mode.Width(), c.Mode.Height(), c.Scale, c.Pitch, c.Yaw, c.Frame, c.SkyMove, c.XRotate,
            c.YRotate, c.Background);
    }

    private static (RedguardSkyTables Tables, SkyImage Image) Sky(SkyCase c)
    {
        var (texels, haze) = RedguardSkyTestData.Xorshift(c.Seed, c.Size);
        return (RedguardSkyTables.Create(c.Size, texels, haze, RedguardSkyTestData.DistinctPalette()),
            new SkyImage(texels, c.Size, haze));
    }

    private static byte[] Native(SkyCase c, RedguardSkyTables tables, RedguardSkyConstants constants)
    {
        return RedguardSkyBand.RenderIndices(constants, RedguardSkyPresentation.PixelGrid, tables, c.Background,
            constants.Width, constants.Height);
    }

    /// <summary>The index-frame digest of <see cref="Native" />, the form RG.EXE's frames are pinned in.</summary>
    private static string Digest(SkyCase c, RedguardSkyTables tables, RedguardSkyConstants constants)
    {
        return RedguardSkyTestData.IndexSha256(Native(c, tables, constants));
    }

    /// <summary>C10a's first control: the 400-row halving of dv0 and ddv applied in the generic mode too.</summary>
    private static RedguardSkyConstants HalvedEverywhere(RedguardSkyConstants constants)
    {
        return constants is { ScreenWidth: 320, ScreenHeight: 200 }
            ? constants with { Dv0 = constants.Dv0 >> 1, Ddv = constants.Ddv >> 1 }
            : constants;
    }

    /// <summary>C10a's second control: the generic constants (no 640 or 400-row adjustment) in every mode.</summary>
    private static RedguardSkyConstants GenericEverywhere(SkyCase c, RedguardSkyConstants constants)
    {
        unchecked
        {
            var mask = c.Size - 1;
            var p = -c.Pitch & 2047;
            var pitchRow = ((-p << 9) >> 10) & mask;
            var drift = c.SkyMove == 1 ? ((int)c.Frame >> 1) & mask : 0;
            var ddu = (c.XRotate << 9) / (2 * c.Scale);
            return constants with
            {
                V0 = (pitchRow + drift) << 8,
                Dv0 = 524288 / (8 * c.Scale),
                Ddv = (c.YRotate << 12) / (16 * c.Scale),
                Ddu = ddu,
                Du0 = 256 + (constants.ScreenHeight - constants.Height) / 2 * ddu,
                Uc = (c.Yaw & 2047) << 8
            };
        }
    }

    /// <summary>C10a's third control: any non-zero sky_move drifts the sky.</summary>
    private static RedguardSkyConstants TruthySkyMove(SkyCase c, RedguardSkyConstants constants)
    {
        return c.SkyMove is 0 or 1 ? constants : RedguardSkyConstants.Of(FrameOf(c with { SkyMove = 1 }));
    }

    /// <summary>The block centers of n cells magnified m times: m i + (m - 1) / 2.</summary>
    private static int[] Centers(int count, int magnification)
    {
        return [.. Enumerable.Range(0, count).Select(i => magnification * i + (magnification - 1) / 2)];
    }

    /// <summary>The production image at the given rows and columns, row major.</summary>
    private static byte[] Sample(SkyCase c, RedguardSkyTables tables, RedguardSkyConstants constants,
        RedguardSkyPresentation presentation, int width, int[] rows, int[] columns)
    {
        var line = new byte[width];
        var sample = new byte[rows.Length * columns.Length];
        var lookup = new RedguardSkyIndexLookup(tables, c.Background);
        for (var i = 0; i < rows.Length; i++)
        {
            RedguardSkyBand.RenderRow(constants, presentation, tables, width, rows[i], line.AsSpan(), lookup);
            for (var j = 0; j < columns.Length; j++)
            {
                sample[i * columns.Length + j] = line[columns[j]];
            }
        }

        return sample;
    }

    private static byte[] Pick(byte[] frame, int width, int[] rows, int[] columns)
    {
        var sample = new byte[rows.Length * columns.Length];
        for (var i = 0; i < rows.Length; i++)
        {
            for (var j = 0; j < columns.Length; j++)
            {
                sample[i * columns.Length + j] = frame[rows[i] * width + columns[j]];
            }
        }

        return sample;
    }

    private static byte[] Crop(byte[] image, int width, int left, int columns)
    {
        var height = image.Length / width;
        var crop = new byte[columns * height];
        for (var y = 0; y < height; y++)
        {
            image.AsSpan(y * width + left, columns).CopyTo(crop.AsSpan(y * columns));
        }

        return crop;
    }

    private static void Count(Dictionary<string, int> matches, string name, byte[] native, byte[] variant)
    {
        matches[name] = matches.GetValueOrDefault(name) + (native.AsSpan().SequenceEqual(variant) ? 1 : 0);
    }

    /// <summary>One synthetic state: the mode, the engine inputs, the background, the sky's width and its xorshift seed.</summary>
    private sealed record SkyCase(
        RedguardScreenMode Mode,
        int Scale,
        int Pitch,
        int Yaw,
        uint Frame,
        int SkyMove,
        int XRotate,
        int YRotate,
        byte Background,
        int Size,
        uint Seed);

    /// <summary>One pixel of a data-free vector.</summary>
    private sealed record VectorPoint(
        int X,
        int K,
        bool Band,
        long V = 0,
        int Row = 0,
        long Accumulator = 0,
        int HazeRow = 0,
        long U = 0,
        int Column = 0,
        long Yn = 0,
        long Yd = 0,
        long Dn = 0,
        long Denominator = 0,
        long Increment = 0);

    /// <summary>One case of out/t_vectors.json: the mode, camera, viewport, constants, magnifications and pixels.</summary>
    private sealed record VectorCase(
        RedguardScreenMode Mode,
        int Pitch,
        int Yaw,
        uint Counter,
        int ViewportWidth,
        int ViewportHeight,
        (int W, int R, int V0, int Dv0, int Ddv, int Du0, int Ddu, int Uc, int Step, int Mask) Constants,
        (long Nx, long Dx, long Ny, long Dy) Magnification,
        VectorPoint[] Points);

    /// <summary>
    ///     TestOutput/redguard-sky-adaptive-re-20261016-verify/out/t_vectors.json (scale 256, sky_move 1, rotates 3 and 40),
    ///     every point's rational and integer values agreeing there.
    /// </summary>
    private static readonly VectorCase[] Vectors =
    [
        new(RedguardScreenMode.Mode320x400, 0, 0, 1, 1920, 1080, (320, 200, 0, 128, 20, 256, 3, 0, 81, 511), (9, 2, 27, 10),
        [
            new(0, 0, true, 85, 0, 16153, 63, -54895, 297, 37, 54, 13935, 972, 55740),
            new(960, 0, true, 85, 0, 16153, 63, 157, 0, 37, 54, 13935, 972, 55740),
            new(1919, 0, true, 85, 0, 16153, 63, 55152, 215, 37, 54, 13935, 972, 55740),
            new(0, 539, true, 424897, 123, -17, 0, -182292, 311, 10817, 54, 46275, 972, 185100),
            new(640, 270, true, 113255, 442, 8053, 31, -39343, 358, 5437, 54, 30135, 972, 120540),
            new(1919, 539, true, 424897, 123, -17, 0, 183148, 203, 10817, 54, 46275, 972, 185100),
            new(0, 540, false)
        ]),
        new(RedguardScreenMode.Mode320x400, 129, 1700, 4321, 1920, 1080, (320, 200, 45056, 128, 20, 256, 3, 435200, 81, 511),
            (9, 2, 27, 10),
        [
            new(0, 0, true, 45141, 176, 16153, 63, 380305, 461, 37, 54, 13935, 972, 55740),
            new(960, 0, true, 45141, 176, 16153, 63, 435357, 164, 37, 54, 13935, 972, 55740),
            new(1919, 0, true, 45141, 176, 16153, 63, 490352, 379, 37, 54, 13935, 972, 55740),
            new(0, 539, true, 469953, 299, -17, 0, 252908, 475, 10817, 54, 46275, 972, 185100),
            new(640, 270, true, 158311, 106, 8053, 31, 395857, 10, 5437, 54, 30135, 972, 120540),
            new(1919, 539, true, 469953, 299, -17, 0, 618348, 367, 10817, 54, 46275, 972, 185100),
            new(0, 540, false)
        ]),
        new(RedguardScreenMode.Mode640x480, 0, 0, 1, 1920, 1080, (640, 240, 256, 128, 20, 128, 1, 0, 68, 511), (9, 4, 9, 4),
        [
            new(0, 0, true, 346, 1, 16146, 63, -54829, 297, 13, 18, 2317, 324, 18536),
            new(960, 0, true, 346, 1, 16146, 63, 92, 0, 13, 18, 2317, 324, 18536),
            new(1919, 0, true, 346, 1, 16146, 63, 54957, 214, 13, 18, 2317, 324, 18536),
            new(0, 539, true, 605942, 318, -143, 0, -156866, 411, 4325, 18, 6629, 324, 53032),
            new(640, 270, true, 160239, 113, 7986, 31, -35195, 374, 2173, 18, 4477, 324, 35816),
            new(1919, 539, true, 605942, 318, -143, 0, 157234, 102, 4325, 18, 6629, 324, 53032),
            new(0, 540, false)
        ]),
        new(RedguardScreenMode.Mode320x200, 37, 2000, 99, 1001, 777, (320, 100, 17152, 256, 40, 256, 3, 512000, 163, 511),
            (259, 80, 777, 200),
        [
            new(0, 0, true, 17308, 67, 16188, 63, 472300, 308, 977, 1554, 400755, 804972, 64120800),
            new(500, 0, true, 17308, 67, 16188, 63, 512128, 464, 977, 1554, 400755, 804972, 64120800),
            new(1000, 0, true, 17308, 67, 16188, 63, 551956, 108, 977, 1554, 400755, 804972, 64120800),
            new(0, 387, true, 241780, 432, -49, 0, 426297, 129, 155777, 1554, 865155, 804972, 138424800),
            new(333, 194, true, 80220, 313, 8049, 31, 491173, 382, 78577, 1554, 633555, 804972, 101368800),
            new(1000, 387, true, 241780, 432, -49, 0, 598259, 288, 155777, 1554, 865155, 804972, 138424800),
            new(0, 388, false)
        ])
    ];
}

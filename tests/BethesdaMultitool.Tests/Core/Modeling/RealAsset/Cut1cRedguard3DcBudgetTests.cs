using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Tests.Core.Modeling.Redguard;
using BethesdaMultitool.Tests.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using SharpGLTF.Schema2;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     Bucket B for the slice-7 follow-up to cut-1c slice 6 (open item 1): Blender's native-animation budget on every one
///     of the 147 retail Redguard <c>.3DC</c> files, and what the GLB writer does with the per-target pose curves.
/// </summary>
/// <remarks>
///     <para>
///         The budget is Shared's, at the pin (<c>78c4ef42</c>, canonical main as the gitlink moves to it; the same
///         arithmetic at the committed <c>63433c06</c>): <c>BlendAnimationAdmission.Validate</c>
///         (<c>src/Slfx77.Multitool.Media.Blender/BlendAnimationAdmission.cs</c>) charges every emitted channel keys x
///         (1 + width) x 4 numeric bytes plus keys x width x fanout x 80 native bytes (fanout = the node mesh's primitive
///         count), plus the morph owner's rest reset, targets x fanout x 80, once per clip, and refuses the whole Blender
///         plan past 128 MiB (134,217,728 bytes); the importer repeats the same check (<c>_animation_owner_reserve</c> and
///         <c>_animation_prepare</c> in <c>Python/import_model.py</c>). The slice-6 clip, one (N - 1)-wide Step track of N +
///         1 keys, therefore cost 4N(N + 1) + 80 x primitives x (N - 1)(N + 2) bytes and exceeded the budget on CYRSA001,
///         CYRSA013 and THUGA005; the slice-7 clip, N - 1 scalar Step curves of 3 keys, costs (N - 1) x (24 + 320 x
///         primitives), at most 3,066,176 bytes (CYRSA013). Every row below was measured by the slice-7 pass
///         (<c>measure_slice7.py</c>, receipt <c>measure_slice7.json</c>, kept under
///         <c>TestOutput/cut1c-20261002/scratch/slice7/</c> and <c>receipts/slice7/</c>) through the independent gate-1c
///         oracle <c>rg3dc_probe.py</c> (frames, and primitives as the distinct texture keys, since no retail <c>.3DC</c>
///         plane is omitted), and reproduced row for row by the re-staging's fresh oracle run on 2026-10-02
///         (<c>scratch/measure_restage_glb.py</c>, receipt <c>receipts/measure_restage_glb.json</c>). The test checks
///         each pin two ways: the restated formula over the reader's own document
///         (<see cref="Redguard3DcModelTestSupport.BlenderAnimationBytes" />), and Shared's actual Blender planning (the
///         per-target clip carried natively on all 147; the one-hot control refused exactly where it exceeds the budget,
///         and carried on the five files between 96 MiB and the budget).
///     </para>
///     <para>
///         The GLB writer packs the per-target curves into one Step weights sampler per node over their shared knots, the
///         sampler the one-hot track wrote, value for value (Converted, zero packing error). It also records each curve's
///         declaration in its animation metadata, reserving 1,024 bytes per curve against the same four MiB carrier the
///         per-morph-target fidelity rows fill on many retail files. Since SA-K4 (Shared <c>303ce00</c>, on the pin) the
///         writer no longer refuses a carrier past that reservation: it groups the repeated per-target morph rows into a
///         schema-2 summary (<c>ModelGltfFidelitySummary</c>; here one group per primitive and feature) and reserves
///         again, and only a summary still past four MiB is refused. Restated from the writer's reservation arithmetic
///         (<c>ModelGltfCarriers.ReserveMetadata</c>) over the oracle's frame and primitive counts, with slice 7's 25 KiB
///         +/- 15 KiB band for the rows not restated (receipt <c>measure_restage_glb.json</c>, 2026-10-02): no retail
///         <c>.3DC</c> is refused under either clip form (the largest summary reservation is 1,852,822 bytes), 76 of the
///         147 per-target GLBs carry the summary (74 of the one-hot controls), and the per-curve metadata is what moves
///         GREMA001 (98 curves, 19 primitives) and ISZAA001 (42 curves, 39 primitives) from the schema-1 carrier to the
///         summary: their per-target reservations exceed four MiB by 18 to 49 KiB and 8 to 39 KiB across the band, their
///         one-hot ones fall short of it by 59 to 89 KiB and 11 to 42 KiB. The per-curve reservation itself is not
///         summarized (the widened SA-K4 ask); it no longer costs a GLB. Those two carrier-form pins are estimates within
///         the band; the first owner run confirms them.
///     </para>
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Cut1cRedguard3DcBudgetTests : IDisposable
{
    /// <summary>
    ///     The one-hot controls planned through Shared as well as by the formula: every file whose one-hot clip passes
    ///     96 MiB.
    /// </summary>
    private const long NearBudget = 96L * 1024 * 1024;

    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-cut1c-3dc-budget-").FullName;

    public void Dispose()
    {
        Directory.Delete(_directory, recursive: true);
    }

    /// <summary>
    ///     Every retail <c>.3DC</c>: file name, frames, primitives, the per-target clip's Blender bytes and the slice-6
    ///     one-hot clip's Blender bytes (see the type remarks for the formula).
    /// </summary>
    private static readonly (string Name, int Frames, int Primitives, long PerTarget, long OneHot)[] Budgets =
    [
        ("AVIKA001.3DC", 124, 40, 1577352L, 49655600L),
        ("BASIA001.3DC", 125, 46, 1828256L, 58015640L),
        ("BAT.3DC", 4, 5, 4872L, 7280L),
        ("BEAMA001.3DC", 4, 1, 1032L, 1520L),
        ("BLOBA001.3DC", 2, 3, 984L, 984L),
        ("BMANA001.3DC", 70, 19, 421176L, 7571240L),
        ("BULLA001.3DC", 22, 19, 128184L, 768104L),
        ("BWAGA001.3DC", 7, 10, 19344L, 43424L),
        ("CANAA001.3DC", 5, 2, 2656L, 4600L),
        ("CANAA002.3DC", 5, 2, 2656L, 4600L),
        ("CLAVA001.3DC", 113, 44, 1579648L, 45389128L),
        ("COYLA001.3DC", 97, 30, 923904L, 22847624L),
        ("COYLA002.3DC", 48, 30, 452328L, 5649408L),
        ("CRENA001.3DC", 115, 34, 1243056L, 36332720L),
        ("CVFTL001.3DC", 13, 1, 4128L, 15128L),
        ("CV_EXPL1.3DC", 3, 3, 1968L, 2448L),
        ("CV_FISH.3DC", 9, 4, 10432L, 28520L),
        ("CV_MUSH1.3DC", 6, 3, 4920L, 9768L),
        ("CV_MUSH2.3DC", 3, 3, 1968L, 2448L),
        ("CV_ROPE.3DC", 45, 1, 15136L, 173720L),
        ("CV_SKUL3.3DC", 45, 1, 15136L, 173720L),
        ("CYRSA001.3DC", 181, 52, 2999520L, 137162168L),
        ("CYRSA002.3DC", 122, 52, 2016344L, 62476664L),
        ("CYRSA003.3DC", 92, 52, 1516424L, 35618864L),
        ("CYRSA004.3DC", 96, 52, 1583080L, 38766848L),
        ("CYRSA005.3DC", 42, 55, 722584L, 7944824L),
        ("CYRSA006.3DC", 120, 52, 1983016L, 60452960L),
        ("CYRSA007.3DC", 60, 52, 983176L, 15231920L),
        ("CYRSA008.3DC", 90, 52, 1483096L, 34094840L),
        ("CYRSA009.3DC", 49, 52, 799872L, 10193480L),
        ("CYRSA010.3DC", 21, 52, 333280L, 1915448L),
        ("CYRSA011.3DC", 27, 52, 433264L, 3139664L),
        ("CYRSA012.3DC", 130, 52, 2149656L, 70904600L),
        ("CYRSA013.3DC", 185, 52, 3066176L, 143274920L),
        ("CYRSA014.3DC", 131, 52, 2166320L, 71995568L),
        ("CYRSA015.3DC", 42, 52, 683224L, 7511864L),
        ("CYRSA016.3DC", 22, 54, 363384L, 2179304L),
        ("CYRSA017.3DC", 12, 1, 3784L, 12944L),
        ("CYRSA018.3DC", 27, 52, 433264L, 3139664L),
        ("CYRSA019.3DC", 35, 52, 566576L, 5238320L),
        ("CYRSA020.3DC", 4, 52, 49992L, 74960L),
        ("CYRSA021.3DC", 44, 52, 716552L, 8236400L),
        ("CYRSA022.3DC", 6, 52, 83320L, 166568L),
        ("CYRSA023.3DC", 13, 52, 199968L, 749528L),
        ("DEAD.3DC", 128, 32, 1303528L, 42331648L),
        ("DGOLA001.3DC", 40, 45, 562536L, 5903360L),
        ("DOGA001.3DC", 38, 12, 142968L, 1426728L),
        ("DRAMA001.3DC", 128, 41, 1669288L, 54218848L),
        ("DRAMA002.3DC", 48, 41, 617768L, 7717408L),
        ("DRAMA003.3DC", 13, 1, 4128L, 15128L),
        ("DREKA001.3DC", 158, 27, 1360248L, 54359688L),
        ("DR_SPIKE.3DC", 11, 1, 3440L, 10928L),
        ("EFCTA001.3DC", 26, 4, 32600L, 226808L),
        ("ERASA001.3DC", 198, 36, 2274168L, 113629608L),
        ("FALIA001.3DC", 184, 45, 2639592L, 122672960L),
        ("FIDOA001.3DC", 15, 12, 54096L, 229440L),
        ("FLAGA01.3DC", 41, 1, 13760L, 144488L),
        ("FVPRA001.3DC", 63, 33, 656208L, 10655328L),
        ("FVPRA002.3DC", 59, 33, 613872L, 9354480L),
        ("GARDA001.3DC", 100, 33, 1047816L, 26699120L),
        ("GARDA002.3DC", 182, 36, 2089464L, 96048744L),
        ("GARDA003.3DC", 14, 33, 137592L, 549960L),
        ("GARDA004.3DC", 23, 33, 232848L, 1454208L),
        ("GBLNA001.3DC", 126, 42, 1683000L, 53824008L),
        ("GBLNA002.3DC", 54, 42, 713592L, 9984360L),
        ("GBLNA003.3DC", 27, 42, 350064L, 2536464L),
        ("GERRA001.3DC", 81, 32, 821120L, 17024968L),
        ("GOATA001.3DC", 16, 17, 81960L, 368288L),
        ("GOLMA001.3DC", 183, 45, 2625168L, 121346688L),
        ("GOLMA002.3DC", 74, 45, 1052952L, 19995000L),
        ("GREMA001.3DC", 99, 19, 598192L, 15084560L),
        ("GRRKA001.3DC", 104, 37, 1221992L, 32360960L),
        ("HEADA001.3DC", 11, 16, 51440L, 166928L),
        ("ISZAA001.3DC", 43, 39, 525168L, 5904368L),
        ("JAGAA001.3DC", 96, 32, 975080L, 23870848L),
        ("JFFRA001.3DC", 163, 33, 1714608L, 70674128L),
        ("JOTOA001.3DC", 20, 32, 195016L, 1071760L),
        ("JOTOA002.3DC", 96, 30, 914280L, 22381248L),
        ("JOTOA003.3DC", 53, 31, 517088L, 7104248L),
        ("KANA001.3DC", 67, 19, 402864L, 6940304L),
        ("KOTAA001.3DC", 50, 22, 346136L, 4494680L),
        ("LAKEA001.3DC", 40, 30, 375336L, 3937760L),
        ("LASRA001.3DC", 8, 3, 6888L, 17088L),
        ("LHBMA001.3DC", 5, 1, 1376L, 2360L),
        ("MAKOA001.3DC", 48, 30, 452328L, 5649408L),
        ("NFARA001.3DC", 173, 23, 1270048L, 55504408L),
        ("NFARA002.3DC", 178, 23, 1306968L, 58749848L),
        ("NFARA003.3DC", 39, 23, 280592L, 2872960L),
        ("NGASA001.3DC", 100, 35, 1111176L, 28314800L),
        ("NGASA002.3DC", 8, 1, 2408L, 5888L),
        ("NIDAA001.3DC", 127, 26, 1051344L, 33873344L),
        ("OB_TEL05.3DC", 61, 1, 20640L, 317528L),
        ("OB_TEL06.3DC", 61, 1, 20640L, 317528L),
        ("OGREA001.3DC", 46, 38, 548280L, 6575048L),
        ("OGREA002.3DC", 17, 38, 194944L, 925384L),
        ("OXA001.3DC", 11, 20, 64240L, 208528L),
        ("PIGA001.3DC", 11, 15, 48240L, 156528L),
        ("PRISA001.3DC", 60, 33, 624456L, 9671760L),
        ("PRRTA001.3DC", 25, 3, 23616L, 158120L),
        ("RICHA001.3DC", 100, 35, 1111176L, 28314800L),
        ("RICHA002.3DC", 136, 34, 1472040L, 50748128L),
        ("ROBOA001.3DC", 112, 26, 926184L, 26370944L),
        ("ROBOA002.3DC", 13, 26, 100128L, 375128L),
        ("ROBOA003.3DC", 13, 26, 100128L, 375128L),
        ("SABAA001.3DC", 7, 39, 75024L, 168704L),
        ("SABAA002.3DC", 24, 40, 294952L, 1916000L),
        ("SABAA003.3DC", 74, 39, 912792L, 17331960L),
        ("SEAGA001.3DC", 18, 3, 16728L, 82968L),
        ("SEAGULL.3DC", 9, 4, 10432L, 28520L),
        ("SEALOW.3DC", 9, 1, 2752L, 7400L),
        ("SERPA001.3DC", 62, 11, 216184L, 3451144L),
        ("SKELA001.3DC", 36, 34, 381640L, 3622928L),
        ("SKELA002.3DC", 111, 34, 1199440L, 33859328L),
        ("SKELA003.3DC", 19, 30, 173232L, 908720L),
        ("SKELA004.3DC", 16, 34, 163560L, 735488L),
        ("SNAKA01.3DC", 13, 3, 11808L, 43928L),
        ("SWAPA001.3DC", 13, 67, 257568L, 965528L),
        ("TENTA001.3DC", 6, 2, 3320L, 6568L),
        ("THUGA001.3DC", 40, 38, 475176L, 4986080L),
        ("THUGA002.3DC", 54, 41, 696632L, 9746920L),
        ("THUGA003.3DC", 53, 38, 633568L, 8705848L),
        ("THUGA004.3DC", 9, 40, 102592L, 281960L),
        ("THUGA005.3DC", 207, 41, 2707664L, 141389344L),
        ("TIRBA001.3DC", 228, 27, 1966728L, 112982448L),
        ("TIRBA002.3DC", 28, 27, 233928L, 1752848L),
        ("TOBIAS.3DC", 45, 29, 409376L, 4806040L),
        ("TOBIAS_A.3DC", 150, 32, 1529336L, 58069480L),
        ("TOBYA001.3DC", 178, 40, 2269848L, 102079448L),
        ("TOMJONES.3DC", 38, 26, 308728L, 3084328L),
        ("TROLA001.3DC", 78, 28, 691768L, 13823048L),
        ("TROLA002.3DC", 4, 28, 26952L, 40400L),
        ("TROLA003.3DC", 12, 23, 81224L, 283984L),
        ("TS_RP.3DC", 34, 1, 11352L, 99800L),
        ("TUFFA001.3DC", 37, 28, 323424L, 3150584L),
        ("VANDA001.3DC", 107, 35, 1189744L, 32397424L),
        ("VANDA002.3DC", 118, 36, 1350648L, 40491368L),
        ("VANDA003.3DC", 66, 36, 750360L, 12747288L),
        ("VERMA001.3DC", 124, 31, 1223112L, 38497040L),
        ("VERMA002.3DC", 32, 31, 308264L, 2618144L),
        ("VILEGARD.3DC", 22, 26, 175224L, 1050344L),
        ("VR_DOOR.3DC", 6, 2, 3320L, 6568L),
        ("VULTA001.3DC", 3, 8, 5168L, 6448L),
        ("WOMEA001.3DC", 130, 44, 1819416L, 60006680L),
        ("XBOWA001.3DC", 46, 16, 231480L, 2773448L),
        ("YAELA001.3DC", 87, 42, 1157904L, 25748064L),
        ("ZOMBA001.3DC", 155, 35, 1728496L, 67795120L),
        ("ZOMBA002.3DC", 42, 35, 460184L, 5058424L)
    ];

    /// <summary>The rows of <see cref="Budgets" /> as theory data.</summary>
    public static TheoryData<string, int, int, long, long> RetailBudgets()
    {
        var data = new TheoryData<string, int, int, long, long>();
        foreach (var (name, frames, primitives, perTarget, oneHot) in Budgets)
        {
            data.Add(name, frames, primitives, perTarget, oneHot);
        }

        return data;
    }

    /// <summary>
    ///     The GLB rows: file name, payload SHA-256, frames, and whether the embedded fidelity carrier of the per-target
    ///     clip's GLB and of the one-hot control's GLB is the schema-2 summary (SA-K4); every row converts under both
    ///     forms. BMANA001 is summarized either way (its 2,622 per-target morph rows); DOGA001 and CV_SKUL3 (wide) keep
    ///     the schema-1 carrier either way; GREMA001 and ISZAA001 are the two files whose carrier form the per-target
    ///     clip changes, estimated within the band (see the type remarks).
    /// </summary>
    public static TheoryData<string, string, int, bool, bool> GlbRows()
    {
        return new TheoryData<string, string, int, bool, bool>
        {
            { "BMANA001.3DC", "490778361a5a5f4e52a0c06c5bc1a2a26255b8d5363b0315f457fe3dfaad9c7f", 70, true, true },
            { "DOGA001.3DC", "a8dddd86ca4005f86b6997ffea7caa29a3ed4be6ddc107ad73f906fb89dc24e6", 38, false, false },
            { "CV_SKUL3.3DC", "5e43d52ac1c479ea9cdc2f55f71f2b97337fc61b5621877ddb9d8a8d5f896f8d", 45, false, false },
            { "GREMA001.3DC", "fb2544a684f8972c34cccf6293dad0905896da253632c95e6bff58563dc15161", 99, true, false },
            { "ISZAA001.3DC", "c56955dce4db8a9042c2f270aea7a9ed35d5e6507087948a136f7d4cf557e217", 43, true, false }
        };
    }

    /// <summary>
    ///     The pins agree with each other before any file is read: 147 files, the one-hot clip over the 134,217,728-byte
    ///     budget on exactly CYRSA001, CYRSA013 and THUGA005, the per-target clip under it everywhere, at most 3,066,176
    ///     bytes (CYRSA013), every per-target figure the formula (N - 1) x (24 + 320 x primitives) of its own frames and
    ///     primitives, and every one-hot figure 4N(N + 1) + 80 x primitives x (N - 1)(N + 2).
    /// </summary>
    [Fact]
    public void RetailBudgets_TheOneHotClipExceedsTheBudgetOnThreeFiles_AndThePerTargetClipOnNone()
    {
        var rows = Budgets;
        Assert.Equal(147, rows.Length);
        Assert.Equal(147, rows.Select(static row => row.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(new[] { "CYRSA001.3DC", "CYRSA013.3DC", "THUGA005.3DC" },
            rows.Where(static row => row.OneHot > Redguard3DcModelTestSupport.BlenderAnimationBudget)
                .Select(static row => row.Name).Order(StringComparer.Ordinal).ToArray());
        Assert.DoesNotContain(rows, static row => row.PerTarget > Redguard3DcModelTestSupport.BlenderAnimationBudget);
        Assert.Equal(3_066_176L, rows.Max(static row => row.PerTarget));
        Assert.All(rows, static row =>
        {
            var (_, n, p, perTarget, oneHot) = row;
            Assert.Equal((n - 1L) * (24 + 320L * p), perTarget);
            Assert.Equal(4L * n * (n + 1) + 80L * p * (n - 1) * (n + 2), oneHot);
        });
    }

    /// <summary>
    ///     One retail file: the reader's clip is N - 1 Step curves and its document has the pinned primitive count; the
    ///     restated formula over that document gives the pinned per-target bytes, and Shared's Blender planning carries the
    ///     clip natively (<c>animation-native-curves</c>). Control: the same document with the slice-6 one-hot clip gives
    ///     the pinned one-hot bytes, and where those pass 96 MiB Shared's planning refuses the whole plan exactly when they
    ///     exceed the budget and carries the clip otherwise.
    /// </summary>
    [Theory]
    [MemberData(nameof(RetailBudgets))]
    public void BlenderBudget_EveryRetailStackIsCarriedNatively_AndTheOneHotControlFailsWhereItExceedsTheBudget(
        string name, int frames, int primitives, long perTargetBytes, long oneHotBytes)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = Path.Combine(RequireRedguard3dart(), name);
        Assert.True(File.Exists(path), $"{name} is not in the Redguard 3dart directory.");
        var document = Redguard3DcModelTestSupport.Read(File.ReadAllBytes(path), path: "3dart/" + name).Document;

        var clip = Assert.Single(document.Animations);
        Assert.Equal(frames - 1, clip.MorphTargetTracks.Count);
        Assert.Equal(primitives, document.Meshes[0].Primitives.Count);
        Assert.Equal(perTargetBytes, Redguard3DcModelTestSupport.BlenderAnimationBytes(document));
        Assert.Equal("animation-native-curves", ClipRow(document).ReasonCode);

        var oneHot = Redguard3DcModelTestSupport.WithAnimations(document,
            [Redguard3DcModelTestSupport.OneHotClip(frames, clip.Timing)]);
        Assert.Equal(oneHotBytes, Redguard3DcModelTestSupport.BlenderAnimationBytes(oneHot));
        if (oneHotBytes <= NearBudget)
        {
            return;
        }

        if (oneHotBytes > Redguard3DcModelTestSupport.BlenderAnimationBudget)
        {
            var refused = Assert.Throws<NotSupportedException>(() => XnGineModelTestSupport.BlenderRows(oneHot));
            Assert.Contains("bounded key or byte budget", refused.Message, StringComparison.Ordinal);
        }
        else
        {
            Assert.Equal("animation-native-curves", ClipRow(oneHot).ReasonCode);
        }
    }

    /// <summary>
    ///     The GLB of the per-target clip and of the one-hot control, both written by Shared's writer: both convert (since
    ///     SA-K4 no retail <c>.3DC</c> is refused by the four MiB carrier), each GLB's embedded fidelity carrier
    ///     represents the write result's complete rows (<see cref="Cut1cRedguard3DcTests.CarrierMismatches" />) and is the
    ///     schema-2 summary exactly where pinned (the schema-1 carrier elsewhere), and the per-target curves pack into the
    ///     one-hot track's weights sampler exactly (STEP, keys i/15 s for i = 0 .. N, the same weights) with the packing
    ///     row Converted at zero error. Control on the form, from the plans: the per-target clip's channels row is
    ///     Converted <c>animation.channels-lowered</c> and the one-hot control's is Exact
    ///     <c>animation.standard-channels</c> with no packing row.
    /// </summary>
    [Theory]
    [MemberData(nameof(GlbRows))]
    public async Task Glb_ThePerTargetCurvesPackToTheOneHotSampler_AndTheCarrierFormIsAsPinned(string name,
        string sha256, int frames, bool perTargetSummarized, bool oneHotSummarized)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = Path.Combine(RequireRedguard3dart(), name);
        Assert.True(File.Exists(path), $"{name} is not in the Redguard 3dart directory.");
        var bytes = File.ReadAllBytes(path);
        Assert.Equal(sha256, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var document = Redguard3DcModelTestSupport.Read(bytes, path: "3dart/" + name).Document;
        var oneHot = Redguard3DcModelTestSupport.WithAnimations(document,
            [Redguard3DcModelTestSupport.OneHotClip(frames, Assert.Single(document.Animations).Timing)]);
        var stem = Path.GetFileNameWithoutExtension(name);

        var (rows, written, refusal) = await Redguard3DcModelTestSupport.WriteGlbAsync(document, _directory, stem);
        var (controlRows, controlWritten, controlRefusal) =
            await Redguard3DcModelTestSupport.WriteGlbAsync(oneHot, _directory, stem + "-one-hot");

        AssertConverted(written, refusal, Path.Combine(_directory, stem + ".glb"), perTargetSummarized);
        AssertConverted(controlWritten, controlRefusal, Path.Combine(_directory, stem + "-one-hot.glb"), oneHotSummarized);
        var packing = Assert.Single(rows, r => r.ReasonCode == "animation.morph-targets-packed");
        Assert.Equal(ModelFidelityOutcome.Converted, packing.Outcome);
        Assert.Equal(0d, packing.Bounds!.ObservedError!.Value);
        Assert.Equal("animation.channels-lowered", Assert.Single(rows, r => r.FeatureId == "animation/channels").ReasonCode);
        Assert.DoesNotContain(controlRows, r => r.ReasonCode == "animation.morph-targets-packed");
        Assert.Equal("animation.standard-channels",
            Assert.Single(controlRows, r => r.FeatureId == "animation/channels").ReasonCode);

        var cancellationToken = TestContext.Current.CancellationToken;
        var sampler = Redguard3DcModelTestSupport.GlbWeightsSampler(
            await File.ReadAllBytesAsync(Path.Combine(_directory, stem + ".glb"), cancellationToken));
        var control = Redguard3DcModelTestSupport.GlbWeightsSampler(
            await File.ReadAllBytesAsync(Path.Combine(_directory, stem + "-one-hot.glb"), cancellationToken));
        Assert.Equal("STEP", sampler.Interpolation);
        Assert.Equal(control.Interpolation, sampler.Interpolation);
        Assert.Equal(frames + 1, sampler.Times.Length);
        Assert.Equal(control.Times, sampler.Times);
        Assert.Equal(control.Weights, sampler.Weights);
    }

    /// <summary>
    ///     A GLB write that converted, whose embedded <c>multitoolFidelity</c> carrier represents the write result's rows
    ///     and takes the pinned form: the schema-2 summary (<c>schemaVersion</c> 2, <c>mode</c> Summarized, a non-empty
    ///     <c>groups</c> list and <c>sourceRowCount</c> equal to the report's row count), or the schema-1 carrier (no
    ///     <c>schemaVersion</c>, no <c>groups</c>, one stored row per report row).
    /// </summary>
    private static void AssertConverted(ModelWriteResult? written, string? refusal, string path, bool summarized)
    {
        Assert.Null(refusal);
        Assert.Equal(ModelItemOutcome.Converted, written!.Outcome);
        var carrier = ModelRoot.Load(path).Extras!["multitoolFidelity"]!.AsObject();
        var reportRows = written.Fidelity.Rows;
        Assert.Empty(Cut1cRedguard3DcTests.CarrierMismatches(carrier, reportRows));
        if (summarized)
        {
            Assert.Equal(2, carrier["schemaVersion"]!.GetValue<int>());
            Assert.Equal("Summarized", carrier["mode"]!.GetValue<string>());
            Assert.Equal(reportRows.Count, carrier["sourceRowCount"]!.GetValue<int>());
            Assert.NotEmpty(carrier["groups"]!.AsArray());
        }
        else
        {
            Assert.Null(carrier["schemaVersion"]);
            Assert.Null(carrier["groups"]);
            Assert.Equal(reportRows.Count, carrier["rows"]!.AsArray().Count);
        }
    }

    /// <summary>The Blender plan's row for the document's one clip.</summary>
    private static ModelFidelityRow ClipRow(ModelDocument document)
    {
        return Assert.Single(XnGineModelTestSupport.BlenderRows(document),
            r => r.Target.Kind == SceneElementKind.Animation && r.FeatureId == "clip");
    }

    /// <summary>The Redguard install's 3dart directory, or a skip when this machine has none.</summary>
    private static string RequireRedguard3dart()
    {
        var root = RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Redguard"));
        var art = Path.Combine(root, "3dart");
        Assert.SkipWhen(!Directory.Exists(art), RealAssetPaths.SkipMessage("Redguard 3dart"));
        return art;
    }
}

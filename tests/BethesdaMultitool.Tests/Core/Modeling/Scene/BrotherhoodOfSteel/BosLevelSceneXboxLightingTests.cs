using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel.BosWorldTextureFixture;
using static BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneTestSupport;
using Fixture = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneXboxFixture;
using Lit = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneLightingFixture;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The Xbox's own world vertex light chain in the scene reader (rule <c>bmt.bos.level.xbox-lighting/2</c>,
///     BOS-XBOX-LIGHT) on the S5 synthetic Xbox level (<see cref="BosLevelSceneXboxFixture" />) with the S11 lighting
///     fixture's level record (A = (20, 20, 10), B = (60, 40, 30, 0x80)) and lamp (color (100, 50, 25, 8), radius 16) placed
///     4 world units above vertex 0 of the textured element (world (10, 20, 3), stored normal +Z). Every expected value is
///     computed here from the reads' arithmetic, never read back from the code under test.
/// </summary>
public sealed class BosLevelSceneXboxLightingTests
{
    /// <summary>B, which the Xbox draws where no light reaches (no A).</summary>
    private static readonly int[] XboxUnlit = [60, 40, 30, 128];

    /// <summary>
    ///     Vertex 0 of the textured element: att = 1 - (16^2) / (16^2 x 16) in quarter units = 0.9375, N.L = 1, V = (60 /
    ///     256 + 100 / 255 x 0.9375, 40 / 256 + 50 / 255 x 0.9375, 30 / 256 + 25 / 255 x 0.9375, 128 / 256 + 8 / 255 x
    ///     0.9375), the code 256 V rounded half up.
    /// </summary>
    private static readonly int[] XboxLamp = [154, 87, 54, 136];

    /// <summary>The PS2 rule's unlit color on the same record: B + A.</summary>
    private static readonly int[] Ps2Unlit = [80, 60, 40, 128];

    /// <summary>The PS2 rule's vertex 0: B + A + floor(C x 0.9375), Af 128 + floor(8 x 0.9375).</summary>
    private static readonly int[] Ps2Lamp = [173, 106, 63, 135];

    /// <summary>
    ///     ⚑ The textured element is lit at vertex 0 by the Xbox chain and keeps B on the three vertices the lamp's radius
    ///     does not reach; the mirrored element, which the query does not list the lamp for, is B throughout: no A on the
    ///     Xbox. Both read from the lighting element rows (color range and constant color).
    ///     ⛔ Controls: the PS2 rule on the same record and lamp gives (173, 106, 63, 135) at vertex 0 and (80, 60, 40, 128)
    ///     unlit; the rows' values are neither.
    /// </summary>
    [Fact]
    public void Elements_AreLitByTheXboxChainWithoutA()
    {
        var document = Read(Files(), Fixture.DataFilePath).Document;
        var rows = ElementRows(document);

        var textured = rows[Fixture.TexturedElement];
        Assert.Equal(XboxLamp, Ints(textured["maximum"]!));
        Assert.Equal(XboxUnlit, Ints(textured["minimum"]!));
        Assert.False(textured["constant"]!.GetValue<bool>());
        Assert.Equal(1, textured["lit"]!.GetValue<int>());
        int?[] slots = [0, null, null, null];
        Assert.Equal(slots, textured["slots"]!.AsArray().Select(static slot => slot?.GetValue<int>()));
        var mirrored = rows[Fixture.MirroredElement];
        Assert.True(mirrored["constant"]!.GetValue<bool>());
        Assert.Equal(XboxUnlit, Ints(mirrored["color"]!));
        Assert.Empty(mirrored["candidates"]!.AsArray());

        // ⛔ Controls: the PS2 rule's colors.
        Assert.NotEqual(Ps2Lamp, Ints(textured["maximum"]!));
        Assert.NotEqual(Ps2Unlit, Ints(mirrored["color"]!));
    }

    /// <summary>
    ///     ⚑ The lighting row names the Xbox chain's rules (xbox-lighting/2, ReverseEngineered, and its precision rule,
    ///     Assumed) and not the PS2's vertex-light rule; the unlit color is B, A is reported as unused, the census counts
    ///     the elements listing more than four lights; the diagnostic names the Xbox chain and the world alpha's PS2 rules,
    ///     and no longer says the PS2 lighting is drawn.
    ///     ⛔ Control: the PS2 lighting fixture's row names the vertex-light rule and B + A as its unlit color.
    /// </summary>
    [Fact]
    public void LightingRowAndDiagnostic_StateTheXboxChain()
    {
        var document = Read(Files(), Fixture.DataFilePath).Document;

        var row = Row(document, BosLevelSceneLightingNativeState.LightingKind);
        var rules = row["rules"]!.AsArray().Select(static rule => (rule!["id"]!.GetValue<string>(),
            rule["provenance"]!.GetValue<string>())).ToList();
        Assert.Contains((BosLevelSceneFormat.XboxLightingRuleId, "ReverseEngineered"), rules);
        Assert.Contains((BosLevelSceneFormat.XboxLightingPrecisionRuleId, "Assumed"), rules);
        Assert.DoesNotContain(rules, static rule => rule.Item1 == BosLevelSceneFormat.VertexLightRuleId);
        Assert.Equal(XboxUnlit, Ints(row["unlit"]!));
        Assert.StartsWith("A: the level record's +0xC0..+0xC2; the Xbox chain has no ambient slot",
            row["ambientNote"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(0, row["census"]!["moreThanFour"]!.GetValue<int>());
        Assert.Equal("ToNearest", row["arithmetic"]!.GetValue<string>());
        var note = Diagnostic(document, BosLevelSceneDiagnostics.Lighting);
        Assert.Contains("the Xbox's own chain (builder 0x00074DE0, world.xvu)", note, StringComparison.Ordinal);
        Assert.Contains(BosLevelSceneDiagnostics.XboxWorldAlphaNote, note, StringComparison.Ordinal);
        Assert.DoesNotContain("uses PS2 lighting", note, StringComparison.Ordinal);

        // ⛔ Control: the PS2 fixture.
        var ps2 = Row(Read(Lit.Files(), Lit.DataFilePath).Document, BosLevelSceneLightingNativeState.LightingKind);
        Assert.Contains(ps2["rules"]!.AsArray(),
            static rule => rule!["id"]!.GetValue<string>() == BosLevelSceneFormat.VertexLightRuleId);
        Assert.Equal(Ps2Unlit, Ints(ps2["unlit"]!));
        Assert.Null(ps2["census"]!["moreThanFour"]);
    }

    /// <summary>
    ///     The S5 Xbox level with the S11 lighting fixture's level record and lamp: the lamp at world (10, 20, 7), the start
    ///     beside it.
    /// </summary>
    private static Dictionary<string, byte[]> Files()
    {
        var (pack, cells) = Pack(Fixture.Chunk());
        BosLevelSceneFixture.Placement[] placements =
        [
            new(Lit.LampName, 0, 10f, 20f, 7f, []), new("Player1", 0, 12f, 22f, 3f, [])
        ];
        return new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            [Fixture.DataFilePath] = BosLevelFixture.DataFile(
                BosLevelFixture.Record(Lit.LevelRecord(Fixture.LongName, 60, 40, 30)),
                BosLevelFixture.Record(BosWorldLightFixture.LightRecord(BosNameHash.Compute(Lit.LampName),
                    (Lit.LampRed, Lit.LampGreen, Lit.LampBlue, Lit.LampAlpha), 16f))),
            [Fixture.LevelClumpPath] = BosClumpFixture.Build(256,
            [
                new BosClumpFixture.Entry(BosLevelFixture.WorldTag, Fixture.World(cells)),
                new BosClumpFixture.Entry(BosLevelFixture.PlacementTag, BosLevelSceneFixture.PlacementList(placements)),
                new BosClumpFixture.Entry(BosLevelFixture.ScriptTag, [9, 10, 11, 12]),
                new BosClumpFixture.Entry(BosLevelFixture.VoiceTag, [13, 14]),
                new BosClumpFixture.Entry(BosLevelFixture.WaterTag, Fixture.WaterTexture())
            ], "c1/" + Fixture.Code + "/" + Fixture.Code + ".clp"),
            [Fixture.TextureClumpPath] = BosClumpFixture.Build(4096,
            [
                new BosClumpFixture.Entry(BosAssetHash.Compute("testx_1a.hsh"), [1, 0, 0, 0]),
                new BosClumpFixture.Entry(BosAssetHash.Compute("testx_1a.tex"), pack)
            ], "testx_1a.vat\0ets/levels/TESTX_1a/TESTX_1a.vat")
        };
    }

    /// <summary>The lighting element rows of the first page, by element index, each as column name to value.</summary>
    private static Dictionary<int, Dictionary<string, JsonNode?>> ElementRows(ModelDocument document)
    {
        var page = Row(document, BosLevelSceneLightingNativeState.LightingElementsKind);
        var columns = page["columns"]!.AsArray().Select(static column => column!.GetValue<string>()).ToList();
        var rows = new Dictionary<int, Dictionary<string, JsonNode?>>();
        foreach (var entry in page["elements"]!.AsArray().Select(static item => item!.AsArray()))
        {
            var row = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
            for (var i = 0; i < columns.Count; i++)
            {
                row[columns[i]] = entry[i];
            }

            rows[row["index"]!.GetValue<int>()] = row;
        }

        return rows;
    }

    private static int[] Ints(JsonNode node)
    {
        return [.. node.AsArray().Select(static value => value!.GetValue<int>())];
    }
}

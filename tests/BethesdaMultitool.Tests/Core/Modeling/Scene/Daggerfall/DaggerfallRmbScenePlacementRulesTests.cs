using System.Globalization;
using System.Numerics;
using System.Text.Json;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     RE-31's placement rules for RMB exterior content (FALL.EXE 1.07, read and independently verified, 2026-10-08;
///     <c>docs/formats/daggerfall-fall-exe-rmb-content-20261008.md</c>) on synthetic blocks: every model turns by
///     Rz(C) Rx(A) Ry(-B) of its record's +0x30/+0x34/+0x38, a sub-block's yaw added to B; block-level content stands at
///     its stored y and a sub-block's 6 block units higher, over the ground plane H = 0; and each flat takes the role
///     FALL.EXE gives it in its default state (editor markers kept in the markers row, person flats drawn as the person
///     objects FALL.EXE makes of them (B5), skipped words not drawn, archives 502 to 504 and 510 drawn from the climate's
///     nature archive, sub-block flats composed like model offsets). Every expected value is worked out here from the
///     rules with exact quarter turns, never from the reader; the alternatives each rule rejects are computed the same
///     way and must differ from what the reader writes.
/// </summary>
public sealed class DaggerfallRmbScenePlacementRulesTests
{
    /// <summary>
    ///     A block-level model at (100, -10, -300) with A = B = C = 512 (a quarter turn each) is turned by
    ///     Rz(C) Rx(A) Ry(-B) = [[1, 0, 0], [0, 0, -1], [0, 1, 0]] (Q R Q in the document) and stands at engine
    ///     (100, -10, 3796), document (25,600, 2,560, 76,800). Each alternative reading differs from it by at least one lane
    ///     of 1: the reversed order Ry(-B) Rx(A) Rz(C), Ry(+B), Rz(-C), Rx(-A), Rx(A) Rz(C) Ry(-B), and Ry(-B) alone (the
    ///     rule before RE-31).
    /// </summary>
    [Fact]
    public void BlockModel_TurnsByRzRxRyNegB()
    {
        var builder = new DaggerfallTestRmbBuilder();
        builder.AddMiscModel(DaggerfallRmbSceneTestSupport.MeshId, (100, -10, -300), 512, 512, 512);
        var document = DaggerfallRmbSceneTestSupport.ReadBlock(builder.Build(), DaggerfallSceneTestSupport.Companions())
            .Document;

        var actual = DaggerfallRmbSceneTestSupport.Root(document, "misc/model:0").LocalTransform;
        var translation = (25600d, 2560d, 76800d);
        var read = Multiply(Rz(1), Multiply(Rx(1), RyNegated(1)));
        Bs6SceneTestSupport.MatrixMatches(actual, [1, 0, 0, 25600, 0, 0, -1, 2560, 0, 1, 0, 76800, 0, 0, 0, 1], 0);
        Bs6SceneTestSupport.MatrixMatches(actual, Oracle(read, translation), 0);
        double[][,] alternatives =
        [
            Multiply(RyNegated(1), Multiply(Rx(1), Rz(1))),
            Multiply(Rz(1), Multiply(Rx(1), RyNegated(-1))),
            Multiply(Rz(-1), Multiply(Rx(1), RyNegated(1))),
            Multiply(Rz(1), Multiply(Rx(-1), RyNegated(1))),
            Multiply(Rx(1), Multiply(Rz(1), RyNegated(1))),
            RyNegated(1)
        ];
        Assert.All(alternatives, alternative =>
            Assert.True(Bs6SceneTestSupport.MaxLaneDifference(actual, Oracle(alternative, translation)) >= 1));
        Assert.Equal(1, DaggerfallSceneTestSupport.Determinant(actual), 9);
    }

    /// <summary>
    ///     A sub-block model takes the same rotation with the sub-block's yaw added to its B (sub_84A7C adds it to +0x34
    ///     before the model renders): the model at the origin of a sub-block at slot (0, 0) turned 512, with A = C = 512 and
    ///     its own yaw 0, turns by Rz(512) Rx(512) Ry(-512), the same matrix as above, and stands at engine (0, -6, 4096),
    ///     document (0, 1,536, 0); turning the composed rotation by the sub-block's Ry(-512) from outside instead differs.
    /// </summary>
    [Fact]
    public void SubBlockModel_AddsTheSubBlockYawToB()
    {
        var builder = new DaggerfallTestRmbBuilder();
        builder.AddExteriorModel(builder.AddSubBlock(0, 0, 512), DaggerfallRmbSceneTestSupport.MeshId, (0, 0, 0), 0,
            512, 512);
        var document = DaggerfallRmbSceneTestSupport.ReadBlock(builder.Build(), DaggerfallSceneTestSupport.Companions())
            .Document;

        var actual = DaggerfallRmbSceneTestSupport.Root(document, "sub:0/model:0").LocalTransform;
        Bs6SceneTestSupport.MatrixMatches(actual,
            Oracle(Multiply(Rz(1), Multiply(Rx(1), RyNegated(1))), (0d, 1536d, 0d)), 0);
        var outside = Multiply(RyNegated(1), Multiply(Rz(1), Multiply(Rx(1), RyNegated(0))));
        Assert.True(Bs6SceneTestSupport.MaxLaneDifference(actual, Oracle(outside, (0d, 1536d, 0d))) >= 1);
    }

    /// <summary>
    ///     Heights over the ground plane H = 0, Y down: a block-level model at y = -10 and a block-level flat at y = -4 stand
    ///     at their stored y (document y 2,560 and 1,024); a sub-block model at y = -10 and a sub-block TEXTURE.210 flat at
    ///     y = -4 stand 6 block units higher (document y 4,096 and 2,560). A sub-block rule of 4 (FALL.EXE 1.0) would give
    ///     3,584 and 2,048.
    /// </summary>
    [Fact]
    public void Heights_BlockContentAtY_SubBlockContentSixHigher()
    {
        var builder = new DaggerfallTestRmbBuilder();
        var sub = builder.AddSubBlock(1000, 1000, 0);
        builder.AddExteriorModel(sub, DaggerfallRmbSceneTestSupport.MeshId, (0, -10, 0));
        builder.AddExteriorFlat(sub, (100, -4, 100), 210, 0);
        builder.AddMiscModel(DaggerfallRmbSceneTestSupport.MeshId, (2000, -10, -2000));
        builder.AddMiscFlat((2100, -4, -2100), 210, 0);
        var document = DaggerfallRmbSceneTestSupport.ReadBlock(builder.Build(), DaggerfallSceneTestSupport.Companions())
            .Document;

        Assert.Equal(2560f, Translation(document, "misc/model:0").Y);
        Assert.Equal(1024f, Translation(document, "misc/flat:0").Y);
        Assert.Equal(4096f, Translation(document, "sub:0/model:0").Y);
        Assert.Equal(new Vector3(281600, 2560, 230400), Translation(document, "sub:0/flat:0"));
        Assert.Contains(document.Diagnostics,
            static diagnostic => diagnostic.Code == DaggerfallRmbSceneDiagnostics.VerticalGroundPlane);
    }

    /// <summary>
    ///     The block's own flats take FALL.EXE's roles under the default climate set (231, nature TEXTURE.504): a
    ///     TEXTURE.210 #1 flat is drawn, lit, with its night light read from record 1 &amp; 0x31 = 1; a flat with faction word
    ///     7 is a person object (B5), drawn with its own TEXTURE.210 #0 and no night light (a misc flat of that word would
    ///     carry night-light record 0 &amp; 0x31 = 0); archive 502 record 0x45 is drawn as TEXTURE.504 record 5 (the record
    ///     masked to 6 bits); the texture words 0xFFFF and 0 are skipped; a TEXTURE.199 #10 flat is an editor marker kept in
    ///     the markers row. The three drawn flats place nodes (two before B12, when the person was not drawn); the census
    ///     and the reasons follow the roles.
    /// </summary>
    [Fact]
    public void BlockFlats_TakeFallExesRoles()
    {
        var builder = new DaggerfallTestRmbBuilder();
        builder.AddMiscFlat((0, -4, -100), 210, 1);
        builder.AddMiscFlat((0, -4, -200), 210, 0, 7);
        builder.AddMiscFlat((0, -4, -300), 502, 0x45);
        builder.AddMiscFlatWord((0, -4, -400), 0xFFFF);
        builder.AddMiscFlatWord((0, -4, -500), 0);
        builder.AddMiscFlat((0, -4, -600), 199, 10);
        var companions = DaggerfallSceneTestSupport.Companions();
        companions["TEXTURE.504"] = DaggerfallSceneTestSupport.Sprites(0, Enumerable.Repeat((2, 2), 6).ToArray());
        var result = DaggerfallRmbSceneTestSupport.ReadBlock(builder.Build(), companions);
        var document = result.Document;

        foreach (var index in new[] { 0, 1, 2 })
        {
            Assert.True(DaggerfallRmbSceneTestSupport.HasNode(document, "misc/flat:" + index));
        }

        foreach (var index in new[] { 3, 4, 5 })
        {
            Assert.False(DaggerfallRmbSceneTestSupport.HasNode(document, "misc/flat:" + index));
        }

        using var flats = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static row => row.Kind == DaggerfallRmbSceneNativeState.FlatsKind).PayloadJson);
        var rows = flats.RootElement.GetProperty("flats").EnumerateArray().ToList();
        Assert.Equal(["Drawn", "Person", "Drawn", "Skipped", "Skipped", "Marker"],
            rows.Select(static row => row.GetProperty("role").GetString()));
        Assert.Equal(1, rows[0].GetProperty("nightLightRecord").GetInt32());
        Assert.Equal((210, 0), (rows[1].GetProperty("drawnArchive").GetInt32(), rows[1].GetProperty("drawnRecord").GetInt32()));
        Assert.Equal(JsonValueKind.Null, rows[1].GetProperty("nightLightRecord").ValueKind);
        Assert.Equal(JsonValueKind.Null, rows[1].GetProperty("reason").ValueKind);
        Assert.Equal((504, 5, true), (rows[2].GetProperty("drawnArchive").GetInt32(),
            rows[2].GetProperty("drawnRecord").GetInt32(), rows[2].GetProperty("remapped").GetBoolean()));
        Assert.Contains(document.NativeStates, static row => row.Kind == DaggerfallSceneFlatStyle.RmbBlock.SpriteKind &&
                                                             row.PayloadJson.Contains("\"archive\":504",
                                                                 StringComparison.Ordinal));
        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("misc/flat:1").Kind);
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, result.Coverage.GetClassification("misc/flat:5").Kind);
        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("misc/flat:2").Kind);
        Assert.Contains(document.Diagnostics,
            static diagnostic => diagnostic.Code == DaggerfallRmbSceneDiagnostics.FlatsNotDrawn);
        Assert.Contains(document.Diagnostics, static diagnostic => diagnostic.Code == DaggerfallRmbSceneDiagnostics.Persons);
        Assert.Contains(document.Diagnostics, static diagnostic => diagnostic.Code == DaggerfallRmbSceneDiagnostics.Markers);
    }

    /// <summary>
    ///     FALL.EXE's person objects (B5): a block flat with a faction word becomes a kind-8 person of its own texture at the
    ///     flat's composed position, drawn like a misc flat, so the scene draws each as the flat's billboard at 256 (x, -y,
    ///     -z): TEXTURE.179 #0 (faction 419, FLATS.CFG's '?' flag), TEXTURE.179 #2 (faction 420, listed without it) and
    ///     TEXTURE.181 #2 (faction 813, not listed in this FLATS.CFG), each quad its own record; a person whose texture word is
    ///     0xFFFF (faction 421) is skipped by the kind-8 draw and stays native. The persons row lists the four with their
    ///     factions and gates (Parental, Never, Unlisted, Unlisted) and the diagnostic counts 3 drawn, 1 '?' and 2 unlisted.
    ///     Without FLATS.CFG the same three are drawn (the default state never hides a person) and every gate is Unknown.
    /// </summary>
    [Fact]
    public void PersonFlats_AreDrawnWhereTheirFlatsStand_WithFactionsAndTheFlatsCfgGate()
    {
        var builder = new DaggerfallTestRmbBuilder();
        builder.AddMiscFlat((100, -4, -200), 179, 0, 419);
        builder.AddMiscFlat((300, -4, -400), 179, 2, 420);
        builder.AddMiscFlat((500, -4, -600), 181, 2, 813);
        builder.AddMiscFlatWord((700, -4, -800), 0xFFFF, 421);
        var companions = DaggerfallSceneTestSupport.Companions();
        companions["TEXTURE.179"] = DaggerfallSceneTestSupport.Sprites(0, (2, 4), (2, 4), (3, 5));
        companions["TEXTURE.181"] = DaggerfallSceneTestSupport.Sprites(0, (2, 2), (2, 2), (4, 6));
        companions["FLATS.CFG"] = DaggerfallSceneTestSupport.FlatsConfig((179, 0, "naked dark-haired woman", "?2"),
            (179, 2, "mysterious woman", "2"));
        var result = DaggerfallRmbSceneTestSupport.ReadBlock(builder.Build(), companions);
        var document = result.Document;

        Assert.Equal(new Vector3(25600, 1024, 51200), Translation(document, "misc/flat:0"));
        Assert.Equal(new Vector3(76800, 1024, 102400), Translation(document, "misc/flat:1"));
        Assert.Equal(new Vector3(128000, 1024, 153600), Translation(document, "misc/flat:2"));
        Assert.False(DaggerfallRmbSceneTestSupport.HasNode(document, "misc/flat:3"));
        Assert.Equal(["TEXTURE.179#0", "TEXTURE.179#2", "TEXTURE.181#2"],
            Enumerable.Range(0, 3).Select(index => QuadName(document, "misc/flat:" + index.ToString(CultureInfo.InvariantCulture))));
        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("misc/flat:0").Kind);
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, result.Coverage.GetClassification("misc/flat:3").Kind);

        var persons = PersonRows(document);
        Assert.Equal([419, 420, 813, 421], persons.Select(static row => row.GetProperty("faction").GetInt32()));
        Assert.Equal(["Parental", "Never", "Unlisted", "Unlisted"],
            persons.Select(static row => row.GetProperty("flatsCfg").GetProperty("gate").GetString()));
        Assert.Equal([true, true, true, false], persons.Select(static row => row.GetProperty("drawn").GetBoolean()));
        Assert.Equal("naked dark-haired woman", persons[0].GetProperty("flatsCfg").GetProperty("caption").GetString());
        Assert.Contains("kind-8 draw skips", persons[3].GetProperty("reason").GetString(), StringComparison.Ordinal);
        Assert.Equal([25600f, 1024f, 51200f],
            persons[0].GetProperty("documentPosition").EnumerateArray().Select(static value => value.GetSingle()));
        var culture = CultureInfo.InvariantCulture;
        var message = Assert.Single(document.Diagnostics,
            static diagnostic => diagnostic.Code == DaggerfallRmbSceneDiagnostics.Persons).Message
            .Resolve(SharedStrings.Create(culture));
        Assert.StartsWith("4 block flat(s) carry a faction word", message, StringComparison.Ordinal);
        Assert.Contains("so 3 are drawn", message, StringComparison.Ordinal);
        Assert.Contains("; 1 carry FLATS.CFG's '?' flag", message, StringComparison.Ordinal);
        Assert.Contains("; 2 have a texture FLATS.CFG does not list", message, StringComparison.Ordinal);
        Assert.Contains("1 person object(s) carry one", Assert.Single(document.Diagnostics,
                static diagnostic => diagnostic.Code == DaggerfallRmbSceneDiagnostics.FlatsNotDrawn).Message
            .Resolve(SharedStrings.Create(culture)), StringComparison.Ordinal);

        companions.Remove("FLATS.CFG");
        var bare = DaggerfallRmbSceneTestSupport.ReadBlock(builder.Build(), companions).Document;
        Assert.True(DaggerfallRmbSceneTestSupport.HasNode(bare, "misc/flat:0"));
        Assert.All(PersonRows(bare),
            static row => Assert.Equal("Unknown", row.GetProperty("flatsCfg").GetProperty("gate").GetString()));
        Assert.Contains("FLATS.CFG was not read", Assert.Single(bare.Diagnostics,
                static diagnostic => diagnostic.Code == DaggerfallRmbSceneDiagnostics.Persons).Message
            .Resolve(SharedStrings.Create(culture)), StringComparison.Ordinal);
    }

    /// <summary>
    ///     A sub-block's flats compose like its model offsets, turned by the sub-block's Ry(-yaw) and moved to its slot
    ///     6 block units higher: in a sub-block at slot (2000, 1000) turned 512, a TEXTURE.199 #10 marker at (500, -4, 300)
    ///     lands at engine (1,700, -10, 3,596), document (435,200, 2,560, 128,000), and FALL.EXE also makes it an object;
    ///     a TEXTURE.199 #8 marker stored at the block-absolute (3000, 0, 3500), as the retail sub-block flats are stored,
    ///     lands where the engine's composition puts it, at engine (-1,500, -6, 6,096), outside the block, which the scene
    ///     reports and does not correct. Neither is a node; both are in the markers row.
    /// </summary>
    [Fact]
    public void SubBlockFlats_ComposeAsTheEngineDoes_EvenOutsideTheBlock()
    {
        var builder = new DaggerfallTestRmbBuilder();
        var sub = builder.AddSubBlock(2000, 1000, 512);
        builder.AddExteriorFlat(sub, (500, -4, 300), 199, 10);
        builder.AddExteriorFlat(sub, (3000, 0, 3500), 199, 8);
        var document = DaggerfallRmbSceneTestSupport.ReadBlock(builder.Build(), DaggerfallSceneTestSupport.Companions())
            .Document;

        Assert.False(DaggerfallRmbSceneTestSupport.HasNode(document, "sub:0/flat:0"));
        Assert.False(DaggerfallRmbSceneTestSupport.HasNode(document, "sub:0/flat:1"));
        using var markers = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static row => row.Kind == DaggerfallRmbSceneNativeState.MarkersKind).PayloadJson);
        var rows = markers.RootElement.GetProperty("markers").EnumerateArray().ToList();
        Assert.Equal(2, rows.Count);
        Assert.Equal([1700d, -10d, 3596d], rows[0].GetProperty("enginePosition").EnumerateArray()
            .Select(static value => value.GetDouble()));
        Assert.Equal([435200f, 2560f, 128000f], rows[0].GetProperty("documentPosition").EnumerateArray()
            .Select(static value => value.GetSingle()));
        Assert.True(rows[0].GetProperty("object").GetBoolean());
        Assert.True(rows[0].GetProperty("insideBlock").GetBoolean());
        Assert.Equal([-1500d, -6d, 6096d], rows[1].GetProperty("enginePosition").EnumerateArray()
            .Select(static value => value.GetDouble()));
        Assert.False(rows[1].GetProperty("object").GetBoolean());
        Assert.False(rows[1].GetProperty("insideBlock").GetBoolean());
        var positions = Assert.Single(document.Diagnostics,
            static diagnostic => diagnostic.Code == DaggerfallRmbSceneDiagnostics.SubBlockFlatPositions);
        Assert.Contains("1 of them outside",
            positions.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture)), StringComparison.Ordinal);
    }

    /// <summary>The climate set's tables (RE-31): the default, the ocean read as 228, winter and rain, and the token.</summary>
    [Fact]
    public void ClimateSets_FollowTheEnginesTables()
    {
        Assert.Equal((302, 504), (DaggerfallRmbClimate.Default.GroundArchive, DaggerfallRmbClimate.Default.NatureArchive));
        Assert.Equal("231-dry", DaggerfallRmbClimate.Default.Token);
        Assert.True(DaggerfallRmbClimate.Default.IsDefault);
        int[] grounds = [402, 2, 2, 102, 402, 402, 2, 302, 302, 302];
        int[] natures = [502, 503, 503, 510, 500, 502, 501, 504, 504, 508];
        for (var value = 223; value <= 232; value++)
        {
            var dry = new DaggerfallRmbClimate(value, DaggerfallRmbGroundVariant.Dry);
            Assert.Equal((grounds[value - 223], natures[value - 223]), (dry.GroundArchive, dry.NatureArchive));
        }

        var winter = new DaggerfallRmbClimate(226, DaggerfallRmbGroundVariant.Winter);
        Assert.Equal((103, 511), (winter.GroundArchive, winter.NatureArchive));
        var rain = new DaggerfallRmbClimate(231, DaggerfallRmbGroundVariant.Rain);
        Assert.Equal((304, 504), (rain.GroundArchive, rain.NatureArchive));
        Assert.True(DaggerfallRmbClimate.TryParseToken("226-winter", out var parsed));
        Assert.Equal(winter, parsed);
        Assert.False(DaggerfallRmbClimate.TryParseToken("222-dry", out _));
        Assert.False(DaggerfallRmbClimate.TryParseToken("231-snow", out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => new DaggerfallRmbClimate(233, DaggerfallRmbGroundVariant.Dry));
    }

    private static Vector3 Translation(ModelDocument document, string identity)
    {
        return DaggerfallRmbSceneTestSupport.Root(document, identity).LocalTransform.Translation;
    }

    /// <summary>The name of the quad mesh a flat's placement root holds (its sprite, <c>TEXTURE.aaa#r</c>).</summary>
    private static string QuadName(ModelDocument document, string identity)
    {
        var root = DaggerfallRmbSceneTestSupport.Root(document, identity);
        return document.Meshes[document.Nodes[Assert.Single(root.Children)].MeshIndex!.Value].Name;
    }

    /// <summary>Every entry of the document's persons rows, in row order.</summary>
    private static List<JsonElement> PersonRows(ModelDocument document)
    {
        var rows = new List<JsonElement>();
        foreach (var state in document.NativeStates.Where(static row => row.Kind == DaggerfallRmbSceneNativeState.PersonsKind))
        {
            using var json = JsonDocument.Parse(state.PayloadJson);
            rows.AddRange(json.RootElement.GetProperty("persons").EnumerateArray().Select(static row => row.Clone()));
        }

        return rows;
    }

    /// <summary>The column-vector oracle lanes of Q R Q (Q = diag(1, -1, -1)) with a translation.</summary>
    private static double[] Oracle(double[,] rotation, (double X, double Y, double Z) translation)
    {
        double[] q = [1, -1, -1];
        var lanes = new double[16];
        for (var r = 0; r < 3; r++)
        {
            for (var c = 0; c < 3; c++)
            {
                lanes[r * 4 + c] = q[r] * rotation[r, c] * q[c];
            }
        }

        lanes[3] = translation.X;
        lanes[7] = translation.Y;
        lanes[11] = translation.Z;
        lanes[15] = 1;
        return lanes;
    }

    /// <summary>The sine and cosine of a whole number of quarter turns, exactly.</summary>
    private static (double Sin, double Cos) Quarter(int quarters)
    {
        var turn = ((quarters % 4) + 4) % 4;
        return turn switch
        {
            0 => (0d, 1d),
            1 => (1d, 0d),
            2 => (0d, -1d),
            _ => (-1d, 0d)
        };
    }

    private static double[,] Rx(int quarters)
    {
        var (s, c) = Quarter(quarters);
        return new double[,] { { 1, 0, 0 }, { 0, c, -s }, { 0, s, c } };
    }

    /// <summary>The rotation about Y by the NEGATED angle, Ry(-B), in column-vector form.</summary>
    private static double[,] RyNegated(int quarters)
    {
        var (s, c) = Quarter(quarters);
        return new double[,] { { c, 0, -s }, { 0, 1, 0 }, { s, 0, c } };
    }

    private static double[,] Rz(int quarters)
    {
        var (s, c) = Quarter(quarters);
        return new double[,] { { c, -s, 0 }, { s, c, 0 }, { 0, 0, 1 } };
    }

    private static double[,] Multiply(double[,] a, double[,] b)
    {
        var product = new double[3, 3];
        for (var r = 0; r < 3; r++)
        {
            for (var c = 0; c < 3; c++)
            {
                product[r, c] = a[r, 0] * b[0, c] + a[r, 1] * b[1, c] + a[r, 2] * b[2, c];
            }
        }

        return product;
    }
}

using System.Security.Cryptography;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut-2 package K10 admission: the three Starfield keys (20.2.0.7, user 12, BS 172, 173 and 175, little-endian)
///     are scene-graph keys and their neighbors are not (BS 174, whose BSWeakReferenceNode files hold 8 bytes nif.xml
///     does not describe, and the BS 170 editor primitives among them); the BS 170+ BSStreamHeader stores the
///     ExportDataSF Unknown Data in place of Max Filepath, which the header row records as bytes; a .kf stream at the
///     keys is declined; the units infer Starfield from the key unless a game is established; the format metadata lists
///     the keys and their rules. The fixtures were walked by an independent nif.xml interpreter
///     (TestOutput/cut2-k10-starfield-nif-reader-20261013/scratch/k10_fixture_mirror.py,
///     receipts/k10-fixture-mirror.txt).
/// </summary>
public sealed class NifK10ScopeAndUnitsTests
{
    /// <summary>The phrase only the Starfield key-inference path writes.</summary>
    private const string StarfieldInferenceMarker = "Starfield inferred from the NIF key";

    /// <summary>The BS 170+ BSStreamHeader layout after the BS version.</summary>
    private static readonly string[] StarfieldStreamHeader = ["author", "unknownInt", "exportScript", "unknownData"];

    /// <summary>The BS 131 to 169 BSStreamHeader layout (Fallout 76's), the control for the BS 170 boundary.</summary>
    private static readonly string[] MaxFilepathStreamHeader = ["author", "unknownInt", "exportScript", "maxFilepath"];

    /// <summary>The Starfield BS versions, ascending.</summary>
    private static readonly uint[] StarfieldBsVersions = [172, 173, 175];

    /// <summary>The block types of <see cref="NifK10StarfieldFixtures.Scene" />, in type-table order.</summary>
    private static readonly string[] SceneTypes =
        ["NiNode", "BSGeometry", "NiIntegerExtraData", "BSLightingShaderProperty"];

    /// <summary>
    ///     Exactly BS 172, 173 and 175 are the Starfield keys. Controls: BS 174 (447 retail BSWeakReferenceNode files
    ///     nif.xml does not tile), BS 170 (the editor primitives) and 171, 176; the big-endian order, user 11 and the
    ///     previous binary version at BS 173; Fallout 76's BS 155, which its own key admits and this one does not. A
    ///     Starfield key is a user-12 key (its BSGeometry links shader and alpha properties directly) but not a
    ///     vertex-data key (it stores no BSVertexData).
    /// </summary>
    [Theory]
    [InlineData(0x14020007u, 12u, 172u, false, true, true)]
    [InlineData(0x14020007u, 12u, 173u, false, true, true)]
    [InlineData(0x14020007u, 12u, 175u, false, true, true)]
    [InlineData(0x14020007u, 12u, 174u, false, false, false)]
    [InlineData(0x14020007u, 12u, 170u, false, false, false)]
    [InlineData(0x14020007u, 12u, 171u, false, false, false)]
    [InlineData(0x14020007u, 12u, 176u, false, false, false)]
    [InlineData(0x14020007u, 12u, 173u, true, false, false)]
    [InlineData(0x14020007u, 11u, 173u, false, false, false)]
    [InlineData(0x14020006u, 12u, 173u, false, false, false)]
    [InlineData(0x14020007u, 12u, 155u, false, false, true)]
    public void OnlyTheThreeStarfieldKeysAreAdmitted(uint version, uint user, uint bs, bool bigEndian, bool starfield,
        bool admitted)
    {
        Assert.Equal(starfield, NifModelProbe.IsStarfieldKey(version, user, bs, bigEndian));
        Assert.Equal(admitted, NifModelProbe.ScopeRejection(version, user, bs, bigEndian) is null);
        Assert.Equal(admitted, NifModelProbe.IsUserTwelveKey(version, user, bs, bigEndian));
        if (starfield)
        {
            Assert.Null(NifModelProbe.GraphScopeRejection(version, user, bs, bigEndian, ["NiNode", "BSGeometry"]));
            Assert.False(NifModelProbe.IsVertexDataKey(version, user, bs, bigEndian));
            Assert.False(NifModelProbe.IsFallout76Key(version, user, bs, bigEndian));
            Assert.False(NifModelProbe.IsSkyrimKey(version, user, bs, bigEndian));
        }
        else if (!admitted)
        {
            Assert.StartsWith("other version:", NifModelProbe.ScopeRejection(version, user, bs, bigEndian),
                StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     A Starfield scene graph probes Supported and Confirmed with the plain identity at each key, and reads.
    ///     Control: the same root at BS 174 probes Unsupported with the other-version reason (whose text lists the
    ///     three admitted keys), and the read refuses it.
    /// </summary>
    [Theory]
    [InlineData(172u)]
    [InlineData(173u)]
    [InlineData(175u)]
    public void ProbeConfirmsTheStarfieldSceneGraph(uint bs)
    {
        var probe = Probe(NifK10StarfieldFixtures.RootOnly(bs));
        Assert.Equal(ModelProbeKind.Supported, probe.Kind);
        Assert.Equal(ModelProbeConfidence.Confirmed, probe.Confidence);
        Assert.Equal($"NIF 20.2.0.7, user 12, BS {bs}, little-endian", probe.Evidence!.Description);
        Assert.Null(probe.Reason);
        Assert.Single(Read(NifK10StarfieldFixtures.RootOnly(bs)).Document.Nodes);

        var neighbor = Probe(NifK10StarfieldFixtures.RootOnly(174));
        Assert.Equal(ModelProbeKind.Unsupported, neighbor.Kind);
        Assert.StartsWith("other version:", neighbor.Reason, StringComparison.Ordinal);
        Assert.Contains("BS 172, 173 and 175 (Starfield)", neighbor.Reason, StringComparison.Ordinal);
        Assert.Throws<NotSupportedException>(() => Read(NifK10StarfieldFixtures.RootOnly(174)));
    }

    /// <summary>
    ///     From BS 170 the BSStreamHeader stores the ExportDataSF Unknown Data (a length byte and that many bytes)
    ///     after Export Script and no Max Filepath, so the probe's header walk reads Author, the Unknown Int, Export
    ///     Script and the Unknown Data and lands on the block-type table, with a 7-byte Unknown Data as 101 retail
    ///     files store it (1f ce 1d 4b 49 01 00). Control: the same bytes walked with Fallout 4's BS 130 layout (four
    ///     export strings, no Unknown Int) do not find the block types.
    /// </summary>
    [Fact]
    public void HeaderWalkReadsTheUnknownData()
    {
        var bytes = WithUnknownData(NifK10StarfieldFixtures.Scene(), [0x1f, 0xce, 0x1d, 0x4b, 0x49, 0x01, 0x00]);
        var identityEnd = "Gamebryo File Format, Version 20.2.0.7".Length + 1 + 17;
        var blockCount = BitConverter.ToUInt32(bytes, identityEnd - 8);
        Assert.Equal(StarfieldStreamHeader, NifModelProbeHeader.StreamHeaderLayout(173));
        Assert.Equal(StarfieldStreamHeader, NifModelProbeHeader.StreamHeaderLayout(170));
        Assert.Equal(MaxFilepathStreamHeader, NifModelProbeHeader.StreamHeaderLayout(169));

        var header = NifModelProbeHeader.Read(bytes, identityEnd, blockCount, false, bsVersion: 173);
        Assert.Equal(NifModelProbeHeaderStatus.Complete, header.Status);
        Assert.Equal(SceneTypes, header.BlockTypeNames);

        var fallout4Walk = NifModelProbeHeader.Read(bytes, identityEnd, blockCount, false, bsVersion: 130);
        Assert.NotEqual(header.BlockTypeNames, fallout4Walk.BlockTypeNames);
    }

    /// <summary>
    ///     The native header row records the BS 170+ layout: the Unknown Data's length and bytes in hex (its bytes are
    ///     not text), and no Max Filepath. Control: a Fallout 76 file (BS 155) records Max Filepath as text and no
    ///     Unknown Data.
    /// </summary>
    [Fact]
    public void HeaderRowRecordsTheUnknownData()
    {
        var bytes = WithUnknownData(NifK10StarfieldFixtures.Scene(), [0x1f, 0xce, 0x1d, 0x4b, 0x49, 0x01, 0x00]);
        var streamHeader = HeaderRow(Read(bytes).Document)["streamHeader"]!.AsObject();
        Assert.Equal(7, streamHeader["unknownData"]!["length"]!.GetValue<int>());
        Assert.Equal("1fce1d4b490100", streamHeader["unknownData"]!["rawHex"]!.GetValue<string>());
        Assert.False(streamHeader.ContainsKey("maxFilepath"));
        Assert.Equal(0u, streamHeader["unknownInt"]!["value"]!.GetValue<uint>());

        var fallout76 = HeaderRow(Read(NifK7Fallout76Fixtures.Scene()).Document)["streamHeader"]!.AsObject();
        Assert.False(fallout76.ContainsKey("unknownData"));
        Assert.Equal("", fallout76["maxFilepath"]!["text"]!.GetValue<string>());
    }

    /// <summary>
    ///     A file of a Starfield key whose root is an NiControllerSequence is declined by the probe and the read with
    ///     the scene-graph-only reason (the Starfield archives ship no .kf: its animations are .af files). Control:
    ///     Fallout 76's decline names its own key, not Starfield's.
    /// </summary>
    [Fact]
    public void StarfieldKfStreamIsDeclined()
    {
        var probe = Probe(NifK10StarfieldFixtures.AnimationStream());
        Assert.Equal(ModelProbeKind.Unsupported, probe.Kind);
        Assert.Contains(NifModelProbe.StarfieldKfReason, probe.Reason, StringComparison.Ordinal);
        var error = Assert.Throws<NotSupportedException>(() => Read(NifK10StarfieldFixtures.AnimationStream(175)));
        Assert.Contains("BS 172, 173 and 175) are admitted as scene graphs only", error.Message, StringComparison.Ordinal);

        Assert.DoesNotContain("Starfield", Probe(NifK7Fallout76Fixtures.AnimationStream()).Reason,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     With no game established the keys infer Starfield and its profile factor (1 m per unit, itself Assumed) as
    ///     Assumed. Controls: an explicit fnv game writes its own established evidence and no inference marker, and the
    ///     Fallout 76 key infers Fallout 76, not Starfield.
    /// </summary>
    [Fact]
    public void UnitsInferStarfieldFromTheKey()
    {
        var units = Read(NifK10StarfieldFixtures.RootOnly()).Document.Units!;
        Assert.Equal(GameProfiles.For(BethesdaGame.Starfield).Units.MetersPerUnit, units.MetersPerUnit);
        Assert.Equal(1.0, units.MetersPerUnit);
        Assert.Equal(SceneValueProvenance.Assumed, units.Provenance);
        Assert.StartsWith(StarfieldInferenceMarker + " (NIF 20.2.0.7, user 12, BS 173, little-endian)", units.Evidence,
            StringComparison.Ordinal);

        var options = new Dictionary<string, string> { [BethesdaModelRegistration.GameOption] = "fnv" };
        var established = Read(NifK10StarfieldFixtures.RootOnly(), options).Document.Units!;
        Assert.Equal(SceneValueProvenance.ReverseEngineered, established.Provenance);
        Assert.DoesNotContain(StarfieldInferenceMarker, established.Evidence, StringComparison.Ordinal);

        var fallout76 = Read(NifK7Fallout76Fixtures.Scene()).Document.Units!;
        Assert.DoesNotContain(StarfieldInferenceMarker, fallout76.Evidence, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The format metadata names the three keys exactly as the probe's evidence and declares their two rules.
    ///     Control: BS 174 is not listed, and the Fallout 76 variant stays listed beside them.
    /// </summary>
    [Fact]
    public void FormatMetadataListsTheKeys()
    {
        var metadata = NifModelFormatMetadata.Description;
        foreach (var bs in NifModelProbe.StarfieldBsVersions)
        {
            Assert.Contains($"NIF 20.2.0.7, user 12, BS {bs}, little-endian", metadata.SupportedVariants);
        }

        Assert.Equal(StarfieldBsVersions, NifModelProbe.StarfieldBsVersions);
        Assert.Contains(metadata.AdmissionRules, rule => rule.Id == "scene-graph-starfield");
        Assert.Contains(metadata.AdmissionRules, rule => rule.Id == "starfield-geometry");
        Assert.DoesNotContain("NIF 20.2.0.7, user 12, BS 174, little-endian", metadata.SupportedVariants);
        Assert.Contains("NIF 20.2.0.7, user 12, BS 155, little-endian", metadata.SupportedVariants);
    }

    /// <summary>
    ///     The fixtures are the bytes the independent nif.xml walk tiled (receipts/k10-fixture-mirror.txt): the lengths
    ///     and SHA-256 values pin the C# writer to the mirror, so a drift in either is caught here before any reader
    ///     test runs.
    /// </summary>
    [Fact]
    public void FixturesAreTheMirroredBytes()
    {
        AssertFixture(NifK10StarfieldFixtures.Quad(), 180,
            "4d94b02d74a65ce4959a698dfaa15c9549cba57b98bb07d6e23cd01b8260d1bd");
        AssertFixture(NifK10StarfieldFixtures.Quad(true), 244,
            "b82a27618adbe069a8d496b8cb5f11d61c5d935bb495fda4883983e37d229f26");
        AssertFixture(NifK10StarfieldFixtures.Scene(), 532,
            "d39a4efa60ed7287aab9878eb476a8e2fb5b991607282b7f84e968fd5b5b1895");
        AssertFixture(NifK10StarfieldFixtures.Scene(shaderName: ""), 660,
            "7ba5bf922955b09819c91c4047f3a54ded5fadbce8df2497bbba8b3291a96c66");
        AssertFixture(NifK10StarfieldFixtures.InlineScene(), 667,
            "9087b0500d4d45402b16a75cc250b0d0d1321d4c687ff9ef500443f276bc3728");
        AssertFixture(NifK10StarfieldFixtures.SharedMaterialScene(), 1064,
            "5c0080a546247850a20278a7c49bfd1d17fe8f6cfcc2677c0aa8040958f5535a");
        AssertFixture(NifK10StarfieldFixtures.SkinnedScene([-1, -1]), 693,
            "c1b03b11291cba2d69ab5b51919e747fe3fac63ba3ade3f3db1be1b2620e6fcc");
        AssertFixture(NifK10StarfieldFixtures.WeakReferenceScene(), 361,
            "7871acb814b966e7fb3f6eaea3ac937e1c35721a2cfef57a21b5cdfeb7a29bc2");
        AssertFixture(NifK10StarfieldFixtures.WeakReferenceScene(175), 367,
            "6f0ce6b31e1557e1f19638fe2609b19b823000edf9b9a7a29b18e77ec89a9115");
    }

    private static void AssertFixture(byte[] bytes, int length, string sha256)
    {
        Assert.Equal(length, bytes.Length);
        Assert.Equal(sha256, Convert.ToHexStringLower(SHA256.HashData(bytes)));
    }

    /// <summary>
    ///     The file with its BS 170+ Unknown Data (after the empty Author, the four-byte Unknown Int and the empty
    ///     Export Script; the builder writes a length byte 1 and a NUL) replaced by <paramref name="data" />. The
    ///     header is read in order and the block sizes do not cover it, so the rest of the file is unchanged.
    /// </summary>
    private static byte[] WithUnknownData(byte[] bytes, byte[] data)
    {
        var offset = "Gamebryo File Format, Version 20.2.0.7".Length + 1 + 17 + 2 + 4 + 2;
        Assert.Equal((byte)1, bytes[offset]);
        return [.. bytes.AsSpan(0, offset), (byte)data.Length, .. data, .. bytes.AsSpan(offset + 2)];
    }

    private static JsonObject HeaderRow(ModelDocument document)
    {
        var row = Assert.Single(Rows(document, NifModelNativeState.HeaderKind));
        return JsonNode.Parse(row.PayloadJson)!.AsObject();
    }
}

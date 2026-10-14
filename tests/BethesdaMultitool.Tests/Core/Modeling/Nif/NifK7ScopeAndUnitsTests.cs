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
///     Cut-2 package K7 admission: the exact Fallout 76 key (20.2.0.7, user 12, BS 155, little-endian) is a scene-graph
///     key and its neighbors are not; the probe's header walk reads the BS 155 BSStreamHeader (the uint Unknown Int in
///     place of Process Script); a .kf stream at the key is declined; the units infer Fallout 76 from the key unless a
///     game is established; the format metadata lists the key and its two rules.
/// </summary>
public sealed class NifK7ScopeAndUnitsTests
{
    /// <summary>The phrase only the Fallout 76 key-inference path writes.</summary>
    private const string Fallout76InferenceMarker = "Fallout 76 inferred from the NIF key";

    /// <summary>The BS 155 BSStreamHeader layout after the BS version.</summary>
    private static readonly string[] Fallout76StreamHeader = ["author", "unknownInt", "exportScript", "maxFilepath"];

    /// <summary>The block types of <see cref="NifK7Fallout76Fixtures.Scene" />, in type-table order.</summary>
    private static readonly string[] SceneTypes =
        ["BSFadeNode", "BSTriShape", "BSLightingShaderProperty", "BSShaderTextureSet"];

    /// <summary>
    ///     Only the exact identity is admitted. Controls: the big-endian order, user 11 at BS 155, Fallout 4's BS 130 (its
    ///     own key), BS 174 (between Starfield's keys, which cut-2 package K10 admits by their own key,
    ///     NifK10ScopeAndUnitsTests), the BS 139 development stream, BS 154 and the previous binary version are each
    ///     refused by this key; the Fallout 4 key stays admitted by its own key, never by this one.
    /// </summary>
    [Theory]
    [InlineData(0x14020007u, 12u, 155u, false, true)]
    [InlineData(0x14020007u, 12u, 155u, true, false)]
    [InlineData(0x14020007u, 11u, 155u, false, false)]
    [InlineData(0x14020007u, 12u, 130u, false, false)]
    [InlineData(0x14020007u, 12u, 174u, false, false)]
    [InlineData(0x14020007u, 12u, 139u, false, false)]
    [InlineData(0x14020007u, 12u, 154u, false, false)]
    [InlineData(0x14020006u, 12u, 155u, false, false)]
    public void OnlyTheExactFallout76KeyIsAdmitted(uint version, uint user, uint bs, bool bigEndian, bool admitted)
    {
        Assert.Equal(admitted, NifModelProbe.IsFallout76Key(version, user, bs, bigEndian));
        Assert.False(NifModelProbe.IsSkyrimKey(version, user, bs, bigEndian));
        var fallout4 = NifModelProbe.IsFallout4Key(version, user, bs, bigEndian);
        Assert.Equal(admitted || fallout4, NifModelProbe.ScopeRejection(version, user, bs, bigEndian) is null);
        Assert.Equal(admitted || fallout4,
            NifModelProbe.GraphScopeRejection(version, user, bs, bigEndian, ["NiNode"]) is null);
        Assert.Equal(admitted || fallout4, NifModelProbe.IsFalloutVertexDataKey(version, user, bs, bigEndian));
        Assert.Equal(admitted || fallout4, NifModelProbe.IsUserTwelveKey(version, user, bs, bigEndian));
        Assert.Equal(admitted || fallout4, NifModelProbe.IsVertexDataKey(version, user, bs, bigEndian));
    }

    /// <summary>
    ///     A Fallout 76 scene graph probes Supported and Confirmed with the plain identity, and reads. Control: the same
    ///     root at user 11 probes Unsupported with the other-version reason, and the read refuses it.
    /// </summary>
    [Fact]
    public void ProbeConfirmsTheFallout76SceneGraph()
    {
        var probe = Probe(NifK7Fallout76Fixtures.Scene());
        Assert.Equal(ModelProbeKind.Supported, probe.Kind);
        Assert.Equal(ModelProbeConfidence.Confirmed, probe.Confidence);
        Assert.Equal("NIF 20.2.0.7, user 12, BS 155, little-endian", probe.Evidence!.Description);
        Assert.Null(probe.Reason);
        Assert.Single(Read(NifK7Fallout76Fixtures.RootOnly()).Document.Nodes);

        var neighbor = Probe(NifK7Fallout76Fixtures.RootOnly(userVersion: 11));
        Assert.Equal(ModelProbeKind.Unsupported, neighbor.Kind);
        Assert.StartsWith("other version:", neighbor.Reason, StringComparison.Ordinal);
        Assert.Throws<NotSupportedException>(() => Read(NifK7Fallout76Fixtures.RootOnly(userVersion: 11)));
    }

    /// <summary>
    ///     Above BS 130 the BSStreamHeader stores the uint Unknown Int after Author and no Process Script (nif.xml), so
    ///     the probe's header walk reads Author, four bytes, Export Script and Max Filepath and lands on the block-type
    ///     table: the walk is Complete and names the scene's types, with the Unknown Int at 2 as 251 retail files store
    ///     it. Control: the same bytes walked with the BS 130 layout (four export strings, K6's walk) do not find them.
    /// </summary>
    [Fact]
    public void HeaderWalkReadsTheUnknownInt()
    {
        var bytes = WithUnknownInt(NifK7Fallout76Fixtures.Scene(), 2);
        var identityEnd = "Gamebryo File Format, Version 20.2.0.7".Length + 1 + 17;
        var blockCount = BitConverter.ToUInt32(bytes, identityEnd - 8);
        Assert.Equal(Fallout76StreamHeader, NifModelProbeHeader.StreamHeaderLayout(155));
        Assert.Equal(3, NifModelProbeHeader.ExportStringCount(155));
        Assert.Equal(4, NifModelProbeHeader.ExportStringCount(130));

        var header = NifModelProbeHeader.Read(bytes, identityEnd, blockCount, false, bsVersion: 155);
        Assert.Equal(NifModelProbeHeaderStatus.Complete, header.Status);
        Assert.Equal(SceneTypes, header.BlockTypeNames);

        var fallout4Walk = NifModelProbeHeader.Read(bytes, identityEnd, blockCount, false, bsVersion: 130);
        Assert.NotEqual(header.BlockTypeNames, fallout4Walk.BlockTypeNames);
    }

    /// <summary>
    ///     The native header row records the BS 155 layout: the Unknown Int's value and bytes in place of Process
    ///     Script, then Export Script and Max Filepath. Control: a Fallout 4 file (BS 130) records Process Script and
    ///     no Unknown Int.
    /// </summary>
    [Fact]
    public void HeaderRowRecordsTheUnknownInt()
    {
        var streamHeader = HeaderRow(Read(WithUnknownInt(NifK7Fallout76Fixtures.Scene(), 2)).Document)["streamHeader"]!
            .AsObject();
        Assert.Equal(2u, streamHeader["unknownInt"]!["value"]!.GetValue<uint>());
        Assert.Equal("02000000", streamHeader["unknownInt"]!["rawHex"]!.GetValue<string>());
        Assert.False(streamHeader.ContainsKey("processScript"));
        Assert.Equal("", streamHeader["maxFilepath"]!["text"]!.GetValue<string>());

        var fallout4 = HeaderRow(Read(NifK6Fallout4Fixtures.Scene()).Document)["streamHeader"]!.AsObject();
        Assert.False(fallout4.ContainsKey("unknownInt"));
        Assert.True(fallout4.ContainsKey("processScript"));
    }

    /// <summary>
    ///     A file of the key whose root is an NiControllerSequence is declined by the probe and the read with the
    ///     scene-graph-only reason (the Fallout 76 archives ship no .kf: its animations are Havok .hkx files).
    /// </summary>
    [Fact]
    public void Fallout76KfStreamIsDeclined()
    {
        var probe = Probe(NifK7Fallout76Fixtures.AnimationStream());
        Assert.Equal(ModelProbeKind.Unsupported, probe.Kind);
        Assert.Contains("BS 155 is admitted as a scene graph only", probe.Reason, StringComparison.Ordinal);
        var error = Assert.Throws<NotSupportedException>(() => Read(NifK7Fallout76Fixtures.AnimationStream()));
        Assert.Contains("BS 155 is admitted as a scene graph only", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     With no game established the key infers Fallout 76 and its profile factor as Assumed. Controls: an explicit
    ///     fnv game writes its own established evidence and no inference marker, and the Fallout 4 key infers Fallout 4,
    ///     not Fallout 76.
    /// </summary>
    [Fact]
    public void UnitsInferFallout76FromTheKey()
    {
        var units = Read(NifK7Fallout76Fixtures.Scene()).Document.Units!;
        Assert.Equal(GameProfiles.For(BethesdaGame.Fallout76).Units.MetersPerUnit, units.MetersPerUnit);
        Assert.Equal(SceneValueProvenance.Assumed, units.Provenance);
        Assert.StartsWith(Fallout76InferenceMarker + " (NIF 20.2.0.7, user 12, BS 155, little-endian)", units.Evidence,
            StringComparison.Ordinal);

        var options = new Dictionary<string, string> { [BethesdaModelRegistration.GameOption] = "fnv" };
        var established = Read(NifK7Fallout76Fixtures.Scene(), options).Document.Units!;
        Assert.Equal(SceneValueProvenance.ReverseEngineered, established.Provenance);
        Assert.DoesNotContain(Fallout76InferenceMarker, established.Evidence, StringComparison.Ordinal);

        var fallout4 = Read(NifK6Fallout4Fixtures.Scene()).Document.Units!;
        Assert.DoesNotContain(Fallout76InferenceMarker, fallout4.Evidence, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The format metadata names the key exactly as the probe's evidence and declares its two rules; the Fallout 4
    ///     variant stays listed beside it. Control: BS 174 (between Starfield's keys) is not listed.
    /// </summary>
    [Fact]
    public void FormatMetadataListsTheKey()
    {
        var metadata = NifModelFormatMetadata.Description;
        Assert.Contains("NIF 20.2.0.7, user 12, BS 155, little-endian", metadata.SupportedVariants);
        Assert.Contains("NIF 20.2.0.7, user 12, BS 130, little-endian", metadata.SupportedVariants);
        Assert.Contains(metadata.AdmissionRules, rule => rule.Id == "scene-graph-fallout76");
        Assert.Contains(metadata.AdmissionRules, rule => rule.Id == "fallout76-shaders");
        Assert.DoesNotContain("NIF 20.2.0.7, user 12, BS 174, little-endian", metadata.SupportedVariants);
    }

    /// <summary>
    ///     The file with its BS 155 Unknown Int (the four bytes after the empty Author, itself a length byte 1 and a
    ///     NUL) set to <paramref name="value" />.
    /// </summary>
    private static byte[] WithUnknownInt(byte[] bytes, uint value)
    {
        var offset = "Gamebryo File Format, Version 20.2.0.7".Length + 1 + 17 + 2;
        BitConverter.TryWriteBytes(bytes.AsSpan(offset, 4), value);
        return bytes;
    }

    private static JsonObject HeaderRow(ModelDocument document)
    {
        var row = Assert.Single(Rows(document, NifModelNativeState.HeaderKind));
        return JsonNode.Parse(row.PayloadJson)!.AsObject();
    }
}

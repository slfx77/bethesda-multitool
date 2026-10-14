using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut-2 package K6 admission: the exact Fallout 4 key (20.2.0.7, user 12, BS 130, little-endian) is a scene-graph
///     key and its neighbors are not; the probe's header walk reads the fourth export string the key stores (Max
///     Filepath); a .kf stream at the key is declined; the units infer Fallout 4 from the key unless a game is
///     established; the format metadata lists the key and its two rules.
/// </summary>
public sealed class NifK6ScopeAndUnitsTests
{
    /// <summary>The phrase only the Fallout 4 key-inference path writes.</summary>
    private const string Fallout4InferenceMarker = "Fallout 4 inferred from the NIF key";

    /// <summary>
    ///     Only the exact identity is admitted. Controls: the big-endian order, user 11 at BS 130, BS 174 (between
    ///     Starfield's keys), the BS 132 development stream, BS 129 and the previous binary version are each refused
    ///     with a reason; the two Skyrim keys are admitted by their own keys, never by this one, and so (since cut-2
    ///     package K7) is Fallout 76's BS 155 (NifK7ScopeAndUnitsTests) and (since cut-2 package K10) are Starfield's
    ///     BS 172, 173 and 175 (NifK10ScopeAndUnitsTests).
    /// </summary>
    [Theory]
    [InlineData(0x14020007u, 12u, 130u, false, true)]
    [InlineData(0x14020007u, 12u, 130u, true, false)]
    [InlineData(0x14020007u, 11u, 130u, false, false)]
    [InlineData(0x14020007u, 12u, 174u, false, false)]
    [InlineData(0x14020007u, 12u, 132u, false, false)]
    [InlineData(0x14020007u, 12u, 129u, false, false)]
    [InlineData(0x14020006u, 12u, 130u, false, false)]
    public void OnlyTheExactFallout4KeyIsAdmitted(uint version, uint user, uint bs, bool bigEndian, bool admitted)
    {
        Assert.Equal(admitted, NifModelProbe.IsFallout4Key(version, user, bs, bigEndian));
        Assert.Equal(admitted, NifModelProbe.ScopeRejection(version, user, bs, bigEndian) is null);
        Assert.Equal(admitted, NifModelProbe.GraphScopeRejection(version, user, bs, bigEndian, ["NiNode"]) is null);
        Assert.False(NifModelProbe.IsSkyrimLeKey(version, user, bs, bigEndian));
        Assert.False(NifModelProbe.IsSkyrimSeKey(version, user, bs, bigEndian));
        Assert.Equal(admitted, NifModelProbe.IsUserTwelveKey(version, user, bs, bigEndian));
        Assert.Equal(admitted, NifModelProbe.IsVertexDataKey(version, user, bs, bigEndian));
    }

    /// <summary>
    ///     A Fallout 4 scene graph probes Supported and Confirmed with the plain identity, and reads. Control: the same
    ///     root at user 11 probes Unsupported with the other-version reason, and the read refuses it.
    /// </summary>
    [Fact]
    public void ProbeConfirmsTheFallout4SceneGraph()
    {
        var probe = Probe(NifK6Fallout4Fixtures.Scene());
        Assert.Equal(ModelProbeKind.Supported, probe.Kind);
        Assert.Equal(ModelProbeConfidence.Confirmed, probe.Confidence);
        Assert.Equal("NIF 20.2.0.7, user 12, BS 130, little-endian", probe.Evidence!.Description);
        Assert.Null(probe.Reason);
        Assert.Single(Read(NifK6Fallout4Fixtures.RootOnly()).Document.Nodes);

        var neighbor = Probe(NifK6Fallout4Fixtures.RootOnly(userVersion: 11));
        Assert.Equal(ModelProbeKind.Unsupported, neighbor.Kind);
        Assert.StartsWith("other version:", neighbor.Reason, StringComparison.Ordinal);
        Assert.Throws<NotSupportedException>(() => Read(NifK6Fallout4Fixtures.RootOnly(userVersion: 11)));
    }

    /// <summary>
    ///     A BS 130 header stores four BSStreamHeader export strings (nif.xml: Max Filepath from BS 103), so the
    ///     probe's header walk reads four and lands on the block-type table: the walk is Complete and names the scene's
    ///     types. Control: the same bytes walked with the three strings of every earlier key (BS 0) read Max Filepath's
    ///     length byte as part of Num Block Types and do not find the scene's types.
    /// </summary>
    [Fact]
    public void HeaderWalkReadsMaxFilepath()
    {
        var bytes = NifK6Fallout4Fixtures.Scene();
        var identityEnd = "Gamebryo File Format, Version 20.2.0.7".Length + 1 + 17;
        var blockCount = BitConverter.ToUInt32(bytes, identityEnd - 8);
        Assert.Equal(4, NifModelProbeHeader.ExportStringCount(130));
        Assert.Equal(3, NifModelProbeHeader.ExportStringCount(100));

        var header = NifModelProbeHeader.Read(bytes, identityEnd, blockCount, false, bsVersion: 130);
        Assert.Equal(NifModelProbeHeaderStatus.Complete, header.Status);
        Assert.Equal(["BSFadeNode", "BSTriShape", "BSLightingShaderProperty", "BSShaderTextureSet"],
            header.BlockTypeNames);

        var threeStrings = NifModelProbeHeader.Read(bytes, identityEnd, blockCount, false);
        Assert.NotEqual(header.BlockTypeNames, threeStrings.BlockTypeNames);
    }

    /// <summary>
    ///     The native header row records the four export strings at the key, Max Filepath included. Control: a Skyrim
    ///     SE file (BS 100) records three.
    /// </summary>
    [Fact]
    public void HeaderRowRecordsMaxFilepath()
    {
        var streamHeader = Header(Read(NifK6Fallout4Fixtures.Scene()).Document)["streamHeader"]!.AsObject();
        Assert.Equal("", streamHeader["maxFilepath"]!["text"]!.GetValue<string>());
        Assert.Equal(4, streamHeader.Count);

        var se = Header(Read(NifK5SkyrimSeFixtures.Scene()).Document)["streamHeader"]!.AsObject();
        Assert.False(se.ContainsKey("maxFilepath"));
        Assert.Equal(3, se.Count);
    }

    /// <summary>
    ///     A file of the key whose root is an NiControllerSequence is declined by the probe and the read with the
    ///     scene-graph-only reason (no Fallout 4 .kf was measured: the Fallout 4 archives ship none; its animations are
    ///     Havok .hkx files).
    /// </summary>
    [Fact]
    public void Fallout4KfStreamIsDeclined()
    {
        var probe = Probe(NifK6Fallout4Fixtures.AnimationStream());
        Assert.Equal(ModelProbeKind.Unsupported, probe.Kind);
        Assert.Contains("BS 130 is admitted as a scene graph only", probe.Reason, StringComparison.Ordinal);
        var error = Assert.Throws<NotSupportedException>(() => Read(NifK6Fallout4Fixtures.AnimationStream()));
        Assert.Contains("BS 130 is admitted as a scene graph only", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     With no game established the key infers Fallout 4 and its profile factor as Assumed (the game is inferred,
    ///     never read; the profile factor is itself Assumed). Controls: an explicit fnv game writes its own established
    ///     evidence and no inference marker, and the Skyrim SE key infers Skyrim, not Fallout 4.
    /// </summary>
    [Fact]
    public void UnitsInferFallout4FromTheKey()
    {
        var units = Read(NifK6Fallout4Fixtures.Scene()).Document.Units!;
        Assert.Equal(GameProfiles.For(BethesdaGame.Fallout4).Units.MetersPerUnit, units.MetersPerUnit);
        Assert.Equal(SceneValueProvenance.Assumed, units.Provenance);
        Assert.StartsWith(Fallout4InferenceMarker + " (NIF 20.2.0.7, user 12, BS 130, little-endian)", units.Evidence,
            StringComparison.Ordinal);

        var options = new Dictionary<string, string> { [BethesdaModelRegistration.GameOption] = "fnv" };
        var established = Read(NifK6Fallout4Fixtures.Scene(), options).Document.Units!;
        Assert.Equal(SceneValueProvenance.ReverseEngineered, established.Provenance);
        Assert.DoesNotContain(Fallout4InferenceMarker, established.Evidence, StringComparison.Ordinal);

        var skyrim = Read(NifK5SkyrimSeFixtures.Scene()).Document.Units!;
        Assert.DoesNotContain(Fallout4InferenceMarker, skyrim.Evidence, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The format metadata names the key exactly as the probe's evidence and declares its two rules; the Skyrim
    ///     variants stay listed beside it.
    /// </summary>
    [Fact]
    public void FormatMetadataListsTheKey()
    {
        var metadata = NifModelFormatMetadata.Description;
        Assert.Contains("NIF 20.2.0.7, user 12, BS 130, little-endian", metadata.SupportedVariants);
        Assert.Contains("NIF 20.2.0.7, user 12, BS 100, little-endian", metadata.SupportedVariants);
        Assert.Contains("NIF 20.2.0.7, user 12, BS 83, little-endian", metadata.SupportedVariants);
        Assert.Contains(metadata.AdmissionRules, rule => rule.Id == "scene-graph-fallout4");
        Assert.Contains(metadata.AdmissionRules, rule => rule.Id == "fallout4-shaders");
        Assert.DoesNotContain("NIF 20.2.0.7, user 12, BS 174, little-endian", metadata.SupportedVariants);
    }

    private static System.Text.Json.Nodes.JsonObject Header(ModelDocument document)
    {
        var row = Assert.Single(Rows(document, NifModelNativeState.HeaderKind));
        return System.Text.Json.Nodes.JsonNode.Parse(row.PayloadJson)!.AsObject();
    }
}

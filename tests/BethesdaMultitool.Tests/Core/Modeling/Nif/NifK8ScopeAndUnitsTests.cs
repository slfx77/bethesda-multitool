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
///     Cut-2 package K8 admission: the NetImmerse 4.0.0.2 key (Morrowind) is a scene-graph key over its 50 measured block
///     types and its neighbors are not; the probe reads block 0's inline type name; a .kf stream, a texture stored as a
///     NIF and a type outside the bound are declined, the last before its body is walked; the units infer Morrowind from
///     the key unless a game is established or the name is one Oblivion also ships at the key; the format metadata lists
///     the key and its two rules; the header row records the inline block table.
/// </summary>
public sealed class NifK8ScopeAndUnitsTests
{
    /// <summary>The phrase only the Morrowind key-inference path writes.</summary>
    private const string MorrowindInferenceMarker = "Morrowind inferred from the NIF key";

    /// <summary>The evidence a Morrowind scene graph probes with.</summary>
    private const string SceneGraphEvidence = "NIF 4.0.0.2, user 0, BS 0, little-endian, scene graph";

    /// <summary>The node names of <see cref="NifK8MorrowindFixtures.Scene" />.</summary>
    private static readonly string[] SceneNodeNames = ["Root", "Shape"];

    /// <summary>
    ///     Only the exact identity is admitted. Controls: big-endian order, a user or BS version, and the neighbors
    ///     3.3.0.13, 4.1.0.12 and 4.2.1.0 are refused by every scope check.
    /// </summary>
    [Theory]
    [InlineData(0x04000002u, 0u, 0u, false, true)]
    [InlineData(0x04000002u, 0u, 0u, true, false)]
    [InlineData(0x04000002u, 1u, 0u, false, false)]
    [InlineData(0x04000002u, 0u, 11u, false, false)]
    [InlineData(0x0303000Du, 0u, 0u, false, false)]
    [InlineData(0x0401000Cu, 0u, 0u, false, false)]
    [InlineData(0x04020100u, 0u, 0u, false, false)]
    public void OnlyTheMorrowindKeyIsAdmitted(uint version, uint user, uint bs, bool bigEndian, bool admitted)
    {
        Assert.Equal(admitted, NifModelProbe.IsMorrowindKey(version, user, bs, bigEndian));
        Assert.Equal(admitted, NifModelProbe.ScopeRejection(version, user, bs, bigEndian) is null);
        Assert.False(NifModelProbe.IsLegacySceneGraphKey(version, user, bs, bigEndian));
        Assert.False(NifModelProbe.IsUserTwelveKey(version, user, bs, bigEndian));
    }

    /// <summary>
    ///     A Morrowind scene graph probes Supported and Confirmed with the scene-graph evidence (block 0's inline type is
    ///     an NiNode), and reads. Control: a 4.2.1.0 identity probes Unsupported with the other-version reason.
    /// </summary>
    [Fact]
    public void ProbeConfirmsTheMorrowindSceneGraph()
    {
        var probe = Probe(NifK8MorrowindFixtures.Scene());
        Assert.Equal(ModelProbeKind.Supported, probe.Kind);
        Assert.Equal(ModelProbeConfidence.Confirmed, probe.Confidence);
        Assert.Equal(SceneGraphEvidence, probe.Evidence!.Description);
        Assert.Null(probe.Reason);
        Assert.Equal(SceneNodeNames, Read(NifK8MorrowindFixtures.Scene()).Document.Nodes
            .Select(static node => node.Name));

        var neighbor = Probe(IdentityPrefix("NetImmerse File Format, Version 4.2.1.0", 0x04020100, null, null, 2,
            null));
        Assert.Equal(ModelProbeKind.Unsupported, neighbor.Kind);
        Assert.StartsWith("other version:", neighbor.Reason, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A prefix that ends inside block 0's type name stays Supported and Tentative, so the read reports the file.
    ///     Control: the whole file is Confirmed.
    /// </summary>
    [Fact]
    public void ProbeOfATruncatedPrefixIsTentative()
    {
        var bytes = NifK8MorrowindFixtures.Scene();
        var prefix = Probe(bytes, 48 + 4 + 3, isComplete: false);
        Assert.Equal(ModelProbeKind.Supported, prefix.Kind);
        Assert.Equal(ModelProbeConfidence.Tentative, prefix.Confidence);
        Assert.Contains("block 0's type name", prefix.Reason, StringComparison.Ordinal);
        Assert.Equal(ModelProbeConfidence.Confirmed, Probe(bytes).Confidence);
    }

    /// <summary>
    ///     A .kf stream (an NiSequenceStreamHelper root) is declined by the probe and the read with the K8 reason.
    ///     Control: the scene graph reads.
    /// </summary>
    [Fact]
    public void KfStreamIsDeclined()
    {
        var probe = Probe(NifK8MorrowindFixtures.KfStream());
        Assert.Equal(ModelProbeKind.Unsupported, probe.Kind);
        Assert.Equal(NifModelProbe.MorrowindKfReason, probe.Reason);
        var error = Assert.Throws<NotSupportedException>(() => Read(NifK8MorrowindFixtures.KfStream()));
        Assert.Equal(NifModelProbe.MorrowindKfReason, error.Message);
        Assert.NotEmpty(Read(NifK8MorrowindFixtures.Scene()).Document.Meshes);
    }

    /// <summary>
    ///     A texture stored as a NIF (an NiPixelData block 0) is declined by the probe and the read; a type outside the
    ///     50-type bound at block 1 (NiAmbientLight, which nif.xml defines at 4.0.0.2) passes the probe, which sees only
    ///     block 0, and the read declines it naming the type before its body is walked: both bodies are bytes nif.xml
    ///     could not walk. Control: an admitted type over the same body is invalid data, not declined.
    /// </summary>
    [Fact]
    public void PixelDataAndUnboundedTypesAreDeclined()
    {
        var pixelData = NifK8MorrowindFixtures.WithUnwalkableBlock("NiPixelData", 0);
        Assert.Equal(NifModelProbe.MorrowindPixelDataReason, Probe(pixelData).Reason);
        Assert.Equal(NifModelProbe.MorrowindPixelDataReason,
            Assert.Throws<NotSupportedException>(() => Read(pixelData)).Message);

        var light = NifK8MorrowindFixtures.WithUnwalkableBlock("NiAmbientLight", 1);
        Assert.Equal(ModelProbeKind.Supported, Probe(light).Kind);
        var declined = Assert.Throws<NotSupportedException>(() => Read(light));
        Assert.StartsWith(NifModelProbe.LaterCutTwoCategory, declined.Message, StringComparison.Ordinal);
        Assert.Contains("NiAmbientLight is not among them", declined.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("NiAmbientLight", NifModelProbe.MorrowindBlockTypes);

        Assert.Throws<InvalidDataException>(() => Read(NifK8MorrowindFixtures.WithUnwalkableBlock("NiTriShape", 1)));
    }

    /// <summary>
    ///     With no game established the key infers Morrowind and its 1/70 factor as Assumed. Controls: an explicit
    ///     Morrowind game writes its own evidence and no inference marker; one of the four editor-marker names Oblivion also
    ///     ships at 4.0.0.2 stays ambiguous, with the default units.
    /// </summary>
    [Fact]
    public void UnitsInferMorrowindFromTheKey()
    {
        var units = Read(NifK8MorrowindFixtures.Scene()).Document.Units!;
        Assert.Equal(GameProfiles.For(BethesdaGame.Morrowind).Units.MetersPerUnit, units.MetersPerUnit);
        Assert.Equal(1.0 / 70, units.MetersPerUnit);
        Assert.Equal(SceneValueProvenance.Assumed, units.Provenance);
        Assert.StartsWith(MorrowindInferenceMarker + " (NIF 4.0.0.2, user 0, BS 0, little-endian)", units.Evidence,
            StringComparison.Ordinal);

        var options = new Dictionary<string, string> { [BethesdaModelRegistration.GameOption] = "Morrowind" };
        var established = Read(NifK8MorrowindFixtures.Scene(), options).Document.Units!;
        Assert.Equal(1.0 / 70, established.MetersPerUnit);
        Assert.StartsWith("Morrowind per bmt.game=Morrowind", established.Evidence, StringComparison.Ordinal);
        Assert.DoesNotContain(MorrowindInferenceMarker, established.Evidence, StringComparison.Ordinal);

        var marker = Read(NifK8MorrowindFixtures.Scene(), path: "meshes/marker_arrow.nif").Document.Units!;
        Assert.Equal(GameProfiles.For(BethesdaGame.FalloutNewVegas).Units.MetersPerUnit, marker.MetersPerUnit);
        Assert.Contains("four Oblivion editor markers", marker.Evidence, StringComparison.Ordinal);
    }

    /// <summary>The game option accepts Morrowind for NIF files. Control: a classic XnGine name is still refused.</summary>
    [Fact]
    public void GameOptionAcceptsMorrowind()
    {
        Assert.Equal(BethesdaGame.Morrowind, NifModelUnits.ParseGame("morrowind"));
        Assert.Throws<ArgumentException>(() => NifModelUnits.ParseGame("daggerfall"));
    }

    /// <summary>
    ///     The format metadata names the key exactly as the probe's evidence and declares its two rules. Control: the
    ///     4.2.1.0 neighbor is not listed.
    /// </summary>
    [Fact]
    public void FormatMetadataListsTheKey()
    {
        var metadata = NifModelFormatMetadata.Description;
        Assert.Contains(SceneGraphEvidence, metadata.SupportedVariants);
        Assert.Contains(metadata.AdmissionRules, static rule => rule.Id == "scene-graph-morrowind");
        Assert.Contains(metadata.AdmissionRules, static rule => rule.Id == "morrowind-materials");
        Assert.DoesNotContain(metadata.SupportedVariants,
            static variant => variant.StartsWith("NIF 4.2.1.0", StringComparison.Ordinal));
    }

    /// <summary>
    ///     The header row of a 4.0.0.2 file records no BSStreamHeader and the inline block table: the source rule, each
    ///     block's type-name offset and the parser comparison. Control: a Fallout 4 file records its stream header and no
    ///     inline table.
    /// </summary>
    [Fact]
    public void HeaderRowRecordsTheInlineBlockTable()
    {
        var header = HeaderRow(Read(NifK8MorrowindFixtures.Scene()).Document);
        Assert.Null(header["streamHeader"]);
        var table = header["blockTable"]!.AsObject();
        Assert.StartsWith("inline:", table["source"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(48, table["typeNameOffsets"]!.AsArray()[0]!.GetValue<int>());
        Assert.Equal("agreed", table["parserMeasure"]!.GetValue<string>());

        var fallout4 = HeaderRow(Read(NifK6Fallout4Fixtures.Scene()).Document);
        Assert.NotNull(fallout4["streamHeader"]);
        Assert.False(fallout4.ContainsKey("blockTable"));
    }

    private static JsonObject HeaderRow(ModelDocument document)
    {
        var row = Assert.Single(Rows(document, NifModelNativeState.HeaderKind));
        return JsonNode.Parse(row.PayloadJson)!.AsObject();
    }
}

using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut-2 package K4 admission: the exact Skyrim LE key (20.2.0.7, user 12, BS 83, little-endian) is a scene-graph key
///     and its neighbors are not; a .kf stream at the key is declined; the units infer Skyrim from the key unless a game is
///     established.
/// </summary>
public sealed class NifK4ScopeAndUnitsTests
{
    /// <summary>The phrase only the Skyrim key-inference path writes.</summary>
    private const string SkyrimInferenceMarker = "Skyrim inferred from the NIF key";

    /// <summary>
    ///     Only the exact identity is admitted. Controls: the big-endian order, user 11 at BS 83, BS 174 (between
    ///     Starfield's keys), BS 82 and the previous binary version are each refused with a reason (Skyrim SE's BS 100
    ///     is admitted by its own key since cut-2 package K5, NifK5ScopeAndUnitsTests, Fallout 4's BS 130 since K6,
    ///     NifK6ScopeAndUnitsTests, Fallout 76's BS 155 since K7, NifK7ScopeAndUnitsTests, and Starfield's BS 172, 173
    ///     and 175 since K10, NifK10ScopeAndUnitsTests).
    /// </summary>
    [Theory]
    [InlineData(0x14020007u, 12u, 83u, false, true)]
    [InlineData(0x14020007u, 12u, 83u, true, false)]
    [InlineData(0x14020007u, 11u, 83u, false, false)]
    [InlineData(0x14020007u, 12u, 174u, false, false)]
    [InlineData(0x14020007u, 12u, 82u, false, false)]
    [InlineData(0x14020006u, 12u, 83u, false, false)]
    public void OnlyTheExactSkyrimLeKeyIsAdmitted(uint version, uint user, uint bs, bool bigEndian, bool admitted)
    {
        Assert.Equal(admitted, NifModelProbe.IsSkyrimLeKey(version, user, bs, bigEndian));
        Assert.Equal(admitted, NifModelProbe.ScopeRejection(version, user, bs, bigEndian) is null);
        Assert.Equal(admitted, NifModelProbe.GraphScopeRejection(version, user, bs, bigEndian, ["NiNode"]) is null);
    }

    /// <summary>
    ///     A Skyrim LE scene graph probes Supported and Confirmed with the plain identity. Control: the same scene at user
    ///     13 probes Unsupported with the other-version reason.
    /// </summary>
    [Fact]
    public void ProbeConfirmsTheSkyrimSceneGraph()
    {
        var probe = Probe(NifK4SkyrimFixtures.Scene());
        Assert.Equal(ModelProbeKind.Supported, probe.Kind);
        Assert.Equal(ModelProbeConfidence.Confirmed, probe.Confidence);
        Assert.Equal("NIF 20.2.0.7, user 12, BS 83, little-endian", probe.Evidence!.Description);
        Assert.Null(probe.Reason);

        var neighbor = Probe(NifK4SkyrimFixtures.SceneAtUserVersion(13));
        Assert.Equal(ModelProbeKind.Unsupported, neighbor.Kind);
        Assert.StartsWith("other version:", neighbor.Reason, StringComparison.Ordinal);
        Assert.Throws<NotSupportedException>(() => Read(NifK4SkyrimFixtures.SceneAtUserVersion(13)));
        Assert.Single(Read(NifK4SkyrimFixtures.SceneAtUserVersion(12)).Document.Nodes);
    }

    /// <summary>
    ///     A file of the key whose root is an NiControllerSequence is declined by the probe and the read with the
    ///     scene-graph-only reason (no Skyrim LE .kf was measured). Control: the same stream at a 20.2.0.7 user-11 .kf key
    ///     probes Supported.
    /// </summary>
    [Fact]
    public void SkyrimKfStreamIsDeclined()
    {
        var probe = Probe(NifK4SkyrimFixtures.AnimationStream());
        Assert.Equal(ModelProbeKind.Unsupported, probe.Kind);
        Assert.Contains("is admitted as a scene graph only", probe.Reason, StringComparison.Ordinal);
        var error = Assert.Throws<NotSupportedException>(() => Read(NifK4SkyrimFixtures.AnimationStream()));
        Assert.Contains("is admitted as a scene graph only", error.Message, StringComparison.Ordinal);

        var builder = new NifTestFileBuilder(false, 24);
        builder.AddBlock("NiControllerSequence", w => w.U32(0));
        Assert.Equal(ModelProbeKind.Supported, Probe(builder.Build()).Kind);
    }

    /// <summary>
    ///     With no game established the key infers Skyrim and its 1/69.99125 factor as Assumed, quoting the profile's
    ///     ReverseEngineered evidence. FNV shares the factor, so the value alone cannot tell the paths apart; the evidence
    ///     can. Controls: an explicit fnv game writes its own established evidence and no inference marker, and a user-11
    ///     BS 34 file keeps the not-established evidence.
    /// </summary>
    [Fact]
    public void UnitsInferSkyrimFromTheKey()
    {
        var units = Read(NifK4SkyrimFixtures.Scene()).Document.Units!;
        Assert.Equal(1.0 / 69.99125, units.MetersPerUnit);
        Assert.Equal(SceneValueProvenance.Assumed, units.Provenance);
        Assert.StartsWith(SkyrimInferenceMarker + " (NIF 20.2.0.7, user 12, BS 83, little-endian)", units.Evidence,
            StringComparison.Ordinal);
        Assert.Contains("ReverseEngineered", units.Evidence, StringComparison.Ordinal);
        Assert.Contains("TESV.exe", units.Evidence, StringComparison.Ordinal);

        var options = new Dictionary<string, string> { [BethesdaModelRegistration.GameOption] = "fnv" };
        var established = Read(NifK4SkyrimFixtures.Scene(), options).Document.Units!;
        Assert.Equal(SceneValueProvenance.ReverseEngineered, established.Provenance);
        Assert.StartsWith("FalloutNewVegas per", established.Evidence, StringComparison.Ordinal);
        Assert.DoesNotContain(SkyrimInferenceMarker, established.Evidence, StringComparison.Ordinal);

        var fallout = NifParser.Parse(SingleTriShape(new NifTestGeometryStreams
        {
            Vertices = NifK4SkyrimFixtures.Vertices
        }, [0, 1, 2]))!;
        var notEstablished = NifModelUnits.Resolve(new Dictionary<string, string>(), fallout, DefaultPath);
        Assert.Equal(NifModelUnits.AssumedGameEvidence, notEstablished.Evidence);
    }
}

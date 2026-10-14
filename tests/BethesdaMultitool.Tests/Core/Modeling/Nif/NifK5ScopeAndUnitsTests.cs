using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut-2 package K5 admission: the exact Skyrim SE key (20.2.0.7, user 12, BS 100, little-endian) is a scene-graph key
///     and its neighbors are not; a .kf stream at the key is declined; the units infer Skyrim from the key unless a game is
///     established; the format metadata lists the key and its two rules.
/// </summary>
public sealed class NifK5ScopeAndUnitsTests
{
    /// <summary>The phrase only the Skyrim key-inference path writes.</summary>
    private const string SkyrimInferenceMarker = "Skyrim inferred from the NIF key";

    /// <summary>
    ///     Only the exact identity is admitted. Controls: the big-endian order, user 11 at BS 100, BS 174 (between
    ///     Starfield's keys), BS 99 and the previous binary version are each refused with a reason; the Skyrim LE key
    ///     stays admitted by its own test, Fallout 4's BS 130 by its own since cut-2 package K6
    ///     (NifK6ScopeAndUnitsTests), Fallout 76's BS 155 by its own since cut-2 package K7 (NifK7ScopeAndUnitsTests)
    ///     and Starfield's BS 172, 173 and 175 by their own since cut-2 package K10 (NifK10ScopeAndUnitsTests).
    /// </summary>
    [Theory]
    [InlineData(0x14020007u, 12u, 100u, false, true)]
    [InlineData(0x14020007u, 12u, 100u, true, false)]
    [InlineData(0x14020007u, 11u, 100u, false, false)]
    [InlineData(0x14020007u, 12u, 174u, false, false)]
    [InlineData(0x14020007u, 12u, 99u, false, false)]
    [InlineData(0x14020006u, 12u, 100u, false, false)]
    public void OnlyTheExactSkyrimSeKeyIsAdmitted(uint version, uint user, uint bs, bool bigEndian, bool admitted)
    {
        Assert.Equal(admitted, NifModelProbe.IsSkyrimSeKey(version, user, bs, bigEndian));
        Assert.Equal(admitted, NifModelProbe.ScopeRejection(version, user, bs, bigEndian) is null);
        Assert.Equal(admitted, NifModelProbe.GraphScopeRejection(version, user, bs, bigEndian, ["NiNode"]) is null);
        Assert.False(NifModelProbe.IsSkyrimLeKey(version, user, bs, bigEndian));
    }

    /// <summary>
    ///     A Skyrim SE scene graph probes Supported and Confirmed with the plain identity. Control: the same root at user 11
    ///     probes Unsupported with the other-version reason, and the read refuses it.
    /// </summary>
    [Fact]
    public void ProbeConfirmsTheSkyrimSeSceneGraph()
    {
        var probe = Probe(NifK5SkyrimSeFixtures.Scene());
        Assert.Equal(ModelProbeKind.Supported, probe.Kind);
        Assert.Equal(ModelProbeConfidence.Confirmed, probe.Confidence);
        Assert.Equal("NIF 20.2.0.7, user 12, BS 100, little-endian", probe.Evidence!.Description);
        Assert.Null(probe.Reason);
        Assert.Single(Read(NifK5SkyrimSeFixtures.RootOnly(100)).Document.Nodes);

        var neighbor = Probe(NifK5SkyrimSeFixtures.RootOnly(100, userVersion: 11));
        Assert.Equal(ModelProbeKind.Unsupported, neighbor.Kind);
        Assert.StartsWith("other version:", neighbor.Reason, StringComparison.Ordinal);
        Assert.Throws<NotSupportedException>(() => Read(NifK5SkyrimSeFixtures.RootOnly(100, userVersion: 11)));
    }

    /// <summary>
    ///     A file of the key whose root is an NiControllerSequence is declined by the probe and the read with the
    ///     scene-graph-only reason (no Skyrim SE .kf was measured: the SE archives ship none).
    /// </summary>
    [Fact]
    public void SkyrimSeKfStreamIsDeclined()
    {
        var probe = Probe(NifK5SkyrimSeFixtures.AnimationStream());
        Assert.Equal(ModelProbeKind.Unsupported, probe.Kind);
        Assert.Contains("BS 100 is admitted as a scene graph only", probe.Reason, StringComparison.Ordinal);
        var error = Assert.Throws<NotSupportedException>(() => Read(NifK5SkyrimSeFixtures.AnimationStream()));
        Assert.Contains("BS 100 is admitted as a scene graph only", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     With no game established the key infers Skyrim and its 1/69.99125 factor as Assumed (the game is inferred,
    ///     never read); the profile factor's evidence, read from TESV.exe and SkyrimSE.exe, is quoted. Control: an explicit
    ///     fnv game writes its own established evidence and no inference marker.
    /// </summary>
    [Fact]
    public void UnitsInferSkyrimFromTheKey()
    {
        var units = Read(NifK5SkyrimSeFixtures.Scene()).Document.Units!;
        Assert.Equal(1.0 / 69.99125, units.MetersPerUnit);
        Assert.Equal(SceneValueProvenance.Assumed, units.Provenance);
        Assert.StartsWith(SkyrimInferenceMarker + " (NIF 20.2.0.7, user 12, BS 100, little-endian)", units.Evidence,
            StringComparison.Ordinal);
        Assert.Contains("SkyrimSE.exe", units.Evidence, StringComparison.Ordinal);

        var options = new Dictionary<string, string> { [BethesdaModelRegistration.GameOption] = "fnv" };
        var established = Read(NifK5SkyrimSeFixtures.Scene(), options).Document.Units!;
        Assert.Equal(SceneValueProvenance.ReverseEngineered, established.Provenance);
        Assert.DoesNotContain(SkyrimInferenceMarker, established.Evidence, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The format metadata names the key exactly as the probe's evidence and declares its two rules; the Skyrim LE
    ///     variant stays listed beside it.
    /// </summary>
    [Fact]
    public void FormatMetadataListsTheKey()
    {
        var metadata = NifModelFormatMetadata.Description;
        Assert.Contains("NIF 20.2.0.7, user 12, BS 100, little-endian", metadata.SupportedVariants);
        Assert.Contains("NIF 20.2.0.7, user 12, BS 83, little-endian", metadata.SupportedVariants);
        Assert.Contains(metadata.AdmissionRules, rule => rule.Id == "scene-graph-skyrim-se");
        Assert.Contains(metadata.AdmissionRules, rule => rule.Id == "skyrim-se-shaders");
    }
}

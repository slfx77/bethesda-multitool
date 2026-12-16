using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>Key boundaries and game provenance controls; names may prevent inference but never prove an edition.</summary>
public sealed class NifK3ScopeAndUnitsTests
{
    /// <summary>
    ///     The phrase only the key-inference path writes: <see cref="UnitsInferFromTheExactKey" /> requires it
    ///     there and <see cref="EstablishedGameEvidenceWins" /> forbids it on explicit evidence, so one rewording
    ///     moves both controls.
    /// </summary>
    private const string KeyInferenceMarker = "inferred from the NIF key";

    /// <summary>
    ///     The phrase only the reused-name path writes: <see cref="ReusedNamesDoNotEstablishTheGame" /> requires
    ///     it there and <see cref="EstablishedGameEvidenceWins" /> forbids it on explicit evidence.
    /// </summary>
    private const string AmbiguousNameMarker = "name is ambiguous, not proof";

    /// <summary>The data-root evidence the explicit rows supply; the resolved evidence must quote it.</summary>
    private const string DataRootEvidence = "test data-root evidence";

    /// <summary>
    ///     The citation every RE-1 profile evidence ends with: explicit evidence must end with it, so nothing the
    ///     reader writes can follow the carried profile text.
    /// </summary>
    private const string Re1Citation = "(docs/world_scale_units_re1.md)";

    /// <summary>All three exact keys infer the Oblivion factor while acknowledging that game selection is assumed.</summary>
    [Theory]
    [InlineData(0x14000004u, 10u)]
    [InlineData(0x14000004u, 11u)]
    [InlineData(0x14000005u, 11u)]
    public void UnitsInferFromTheExactKey(uint version, uint user)
    {
        var units = Read(NifK3SceneFixtures.Build(version, user)).Document.Units!;
        Assert.Equal(1.0 / 69.9904, units.MetersPerUnit);
        Assert.Equal(SceneValueProvenance.Assumed, units.Provenance);
        Assert.Contains("Oblivion " + KeyInferenceMarker, units.Evidence, StringComparison.Ordinal);
        Assert.Contains("ReverseEngineered", units.Evidence, StringComparison.Ordinal);
    }

    /// <summary>The six reused names retain ambiguity even with mixed case and backslashes.</summary>
    [Theory]
    [InlineData("EATIDLE.KF")]
    [InlineData("pistolvariant01.kf")]
    [InlineData("talk_handsatside_moving.kf")]
    [InlineData("talk_handsatside_moving2.kf")]
    [InlineData("talk_handsatside_still2.kf")]
    [InlineData("collisionboxstatic.nif")]
    public void ReusedNamesDoNotEstablishTheGame(string name)
    {
        var info = NifParser.Parse(NifK3SceneFixtures.Build())!;
        var units = NifModelUnits.Resolve(new Dictionary<string, string>(), info, "meshes\\other\\" + name);
        Assert.Equal(1.0 / 69.99125, units.MetersPerUnit);
        Assert.Equal(SceneValueProvenance.Assumed, units.Provenance);
        Assert.Contains(AmbiguousNameMarker, units.Evidence, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Explicit game/data-root evidence has priority over both key inference and the ambiguous names. The
    ///     fixture's 20.0.0.4 key would otherwise infer Oblivion at 1/69.9904, the factor FO3 shares, so the factor
    ///     alone cannot tell the fo3 and Oblivion rows from the key path. The provenance and the exact text the reader
    ///     writes do: the lead names the profile's game, quotes the option and the data-root evidence, and opens the
    ///     carried profile text with the executable RE-1 read the factor from, which rejects a same-factor wrong
    ///     profile (fo3 read as Oblivion, fnv as Skyrim). The evidence ends with the RE-1 citation, so the reader
    ///     appends nothing, and neither path marker appears anywhere. The carried profile text is not searched for
    ///     "inferred": RE-1 grades each value read, inferred or computed, and FO3's ReverseEngineered evidence
    ///     correctly states "Havok units per meter 10 inferred from -98.1 = -9.81 x 10" (docs/world_scale_units_re1.md
    ///     section 6), which a whole-string check rejected.
    /// </summary>
    [Theory]
    [InlineData("fnv", 69.99125, "FalloutNewVegas", "FalloutNV.exe", "meshes/item.nif")]
    [InlineData("fo3", 69.9904, "Fallout3", "Fallout3.exe", "meshes/item.nif")]
    [InlineData("Oblivion", 69.9904, "Oblivion", "Oblivion.exe", "meshes/item.nif")]
    [InlineData("Oblivion", 69.9904, "Oblivion", "Oblivion.exe", "meshes/collisionboxstatic.nif")]
    public void EstablishedGameEvidenceWins(string game, double denominator, string profileGame, string executable,
        string path)
    {
        var options = new Dictionary<string, string>
        {
            [BethesdaModelRegistration.GameOption] = game,
            [BethesdaModelRegistration.GameEvidenceOption] = DataRootEvidence
        };
        var units = Read(NifK3SceneFixtures.Build(), options, path: path).Document.Units!;
        Assert.Equal(1.0 / denominator, units.MetersPerUnit);
        Assert.Equal(SceneValueProvenance.ReverseEngineered, units.Provenance);
        var lead = $"{profileGame} per {BethesdaModelRegistration.GameOption}={game} ({DataRootEvidence}): " +
                   $"Read from {executable} ";
        Assert.StartsWith(lead, units.Evidence, StringComparison.Ordinal);
        Assert.EndsWith(Re1Citation, units.Evidence, StringComparison.Ordinal);
        Assert.DoesNotContain(KeyInferenceMarker, units.Evidence, StringComparison.Ordinal);
        Assert.DoesNotContain(AmbiguousNameMarker, units.Evidence, StringComparison.Ordinal);
    }

    /// <summary>Neither neighboring versions nor another user, BS identity or endian order gain admission.</summary>
    [Theory]
    [InlineData(0x14000005u, 10u, 11u, false)]
    [InlineData(0x14000005u, 11u, 12u, false)]
    [InlineData(0x14000005u, 11u, 11u, true)]
    [InlineData(0x14000004u, 9u, 11u, false)]
    [InlineData(0x14000004u, 12u, 11u, false)]
    [InlineData(0x14000006u, 11u, 11u, false)]
    public void ScopeDoesNotAdmitNeighboringIdentities(uint version, uint user, uint bs, bool bigEndian)
    {
        Assert.False(NifModelProbe.IsLegacySceneGraphKey(version, user, bs, bigEndian));
        Assert.NotNull(NifModelProbe.ScopeRejection(version, user, bs, bigEndian));
    }

    /// <summary>Known types from a different key cannot leak into another key's header bound.</summary>
    [Theory]
    [InlineData(0x14000004u, 10u, "BSWindModifier")]
    [InlineData(0x14000004u, 11u, "bhkPackedNiTriStripsShape")]
    [InlineData(0x14000005u, 11u, "NiFogProperty")]
    [InlineData(0x14000005u, 11u, "NiK3Unknown")]
    public void ScopeIsKeySpecific(uint version, uint user, string type)
    {
        var reason = NifModelProbe.LegacySceneGraphBlockTypeRejection(version, user, 11, false, ["NiNode", type]);
        Assert.NotNull(reason);
        Assert.Contains($"; {type} is not among them", reason, StringComparison.Ordinal);
        Assert.Null(NifModelProbe.LegacySceneGraphBlockTypeRejection(version, user, 11, false, ["NiNode"]));
    }

    /// <summary>Scene admission at 20.0.0.5 does not silently admit an unmeasured standalone clip format.</summary>
    [Fact]
    public void Standalone2005KfRemainsOutsideTheMeasuredStreamScope()
    {
        var bytes = NifKf2004Fixtures.Build(version: 0x14000005);
        var probe = Probe(bytes);
        Assert.Equal(Slfx77.Multitool.Core.Models.Sources.ModelProbeKind.Unsupported, probe.Kind);
        Assert.Contains("no .kf stream", probe.Reason, StringComparison.Ordinal);
        Assert.Throws<NotSupportedException>(() => Read(bytes));
    }
}

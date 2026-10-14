using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifK9OblivionTenFixtures;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut-2 package K9 admission: the ten Gamebryo 10.x keys Oblivion's meshes use are scene-graph keys, each over its own
///     header-type bound, and their neighbors are not; the probe walks a header with no Block Size array (and at 10.0.1.0
///     no BSStreamHeader); a .kf stream and a type outside the key's bound are declined before any block is walked; the
///     units infer Oblivion from the key unless a game is established; the format metadata lists the ten keys and their
///     rule; the header row records the measured block table, the words before the blocks and the stream header where
///     the key has one.
/// </summary>
public sealed class NifK9ScopeAndUnitsTests
{
    /// <summary>The phrase only the Oblivion key-inference path writes.</summary>
    private const string OblivionInferenceMarker = "Oblivion inferred from the NIF key";

    /// <summary>The node names of <see cref="NifK9OblivionTenFixtures.Scene" /> with both shapes.</summary>
    private static readonly string[] SceneNodeNames = ["Root", "Shape", "Strips"];

    /// <summary>The node names of the scene without its NiTriShape.</summary>
    private static readonly string[] StripSceneNodeNames = ["Root", "Strips"];

    /// <summary>
    ///     Exactly the ten keys are admitted, as scene-graph keys. Controls: a BS version the census does not list at a
    ///     listed version (10.0.1.2 BS 2, 10.1.0.106 BS 4, 10.2.0.0 BS 10), another user version (10.2.0.0 user 11),
    ///     big-endian order, and the neighbors 10.0.1.1 and 10.1.0.105 are refused by every scope check.
    /// </summary>
    [Theory]
    [InlineData(0x0A000100u, 0u, 0u, false, true)]
    [InlineData(0x0A000102u, 0u, 1u, false, true)]
    [InlineData(0x0A000102u, 0u, 3u, false, true)]
    [InlineData(0x0A010065u, 10u, 4u, false, true)]
    [InlineData(0x0A01006Au, 10u, 5u, false, true)]
    [InlineData(0x0A020000u, 10u, 6u, false, true)]
    [InlineData(0x0A020000u, 10u, 7u, false, true)]
    [InlineData(0x0A020000u, 10u, 8u, false, true)]
    [InlineData(0x0A020000u, 10u, 9u, false, true)]
    [InlineData(0x0A020000u, 10u, 11u, false, true)]
    [InlineData(0x0A000102u, 0u, 2u, false, false)]
    [InlineData(0x0A01006Au, 10u, 4u, false, false)]
    [InlineData(0x0A020000u, 10u, 10u, false, false)]
    [InlineData(0x0A020000u, 11u, 9u, false, false)]
    [InlineData(0x0A020000u, 10u, 9u, true, false)]
    [InlineData(0x0A000101u, 0u, 0u, false, false)]
    [InlineData(0x0A010069u, 10u, 5u, false, false)]
    public void OnlyTheOblivionTenKeysAreAdmitted(uint version, uint user, uint bs, bool bigEndian, bool admitted)
    {
        Assert.Equal(admitted, NifModelProbe.IsOblivionTenKey(version, user, bs, bigEndian));
        Assert.Equal(admitted, NifModelProbe.IsLegacySceneGraphKey(version, user, bs, bigEndian));
        Assert.Equal(admitted, NifModelProbe.ScopeRejection(version, user, bs, bigEndian) is null);
        Assert.False(NifModelProbe.IsMorrowindKey(version, user, bs, bigEndian));
        Assert.Equal(admitted || bigEndian, NifModelProbe.OblivionTenKeys.Contains((version, user, bs)));
    }

    /// <summary>
    ///     A scene graph at each key probes Supported and Confirmed with the scene-graph evidence (the header walk reads
    ///     block 0's type, an NiNode) and reads its nodes. Control: the 10.1.0.105 identity probes Unsupported with the
    ///     other-version reason and the plain identity.
    /// </summary>
    [Theory]
    [InlineData("10.0.1.0", "NIF 10.0.1.0, user 0, BS 0, little-endian")]
    [InlineData("10.0.1.2 BS 1", "NIF 10.0.1.2, user 0, BS 1, little-endian")]
    [InlineData("10.0.1.2 BS 3", "NIF 10.0.1.2, user 0, BS 3, little-endian")]
    [InlineData("10.1.0.101", "NIF 10.1.0.101, user 10, BS 4, little-endian")]
    [InlineData("10.1.0.106", "NIF 10.1.0.106, user 10, BS 5, little-endian")]
    [InlineData("10.2.0.0 BS 9", "NIF 10.2.0.0, user 10, BS 9, little-endian")]
    [InlineData("10.2.0.0 BS 11", "NIF 10.2.0.0, user 10, BS 11, little-endian")]
    public void ProbeConfirmsEachKeysSceneGraph(string key, string identity)
    {
        var bytes = SceneAt(key);
        var probe = Probe(bytes);
        Assert.Equal(ModelProbeKind.Supported, probe.Kind);
        Assert.Equal(ModelProbeConfidence.Confirmed, probe.Confidence);
        Assert.Equal(identity + NifModelProbe.LegacySceneGraphSuffix, probe.Evidence!.Description);
        Assert.Null(probe.Reason);
        Assert.Equal(key is "10.1.0.101" or "10.2.0.0 BS 11" ? StripSceneNodeNames : SceneNodeNames,
            Read(bytes).Document.Nodes.Select(static node => node.Name));

        var neighbor = Probe(IdentityPrefix("Gamebryo File Format, Version 10.1.0.105", 0x0A010069, null, 10, 2, 5));
        Assert.Equal(ModelProbeKind.Unsupported, neighbor.Kind);
        Assert.StartsWith("other version:", neighbor.Reason, StringComparison.Ordinal);
        Assert.Equal("NIF 10.1.0.105, user 10, BS 5, little-endian", neighbor.Evidence!.Description);
    }

    /// <summary>
    ///     A .kf stream at a 10.x key (block 0 an NiControllerSequence) is declined by the probe and the read with the K9
    ///     reason, from block 0's type in the header, before its body (which no layout fits) is walked. Control: a scene
    ///     graph of the same key reads.
    /// </summary>
    [Fact]
    public void KfStreamIsDeclined()
    {
        var kf = KfStream(Key10200Bs9);
        var probe = Probe(kf);
        Assert.Equal(ModelProbeKind.Unsupported, probe.Kind);
        Assert.Equal(NifModelProbe.OblivionTenKfReason, probe.Reason);
        Assert.Equal(NifModelProbe.OblivionTenKfReason, Assert.Throws<NotSupportedException>(() => Read(kf)).Message);
        Assert.NotEmpty(Read(NifK9OblivionTenFixtures.Scene(Key10200Bs9)).Document.Meshes);
    }

    /// <summary>
    ///     A block type outside the key's bound is declined by the probe and the read before any block is walked: BSXFlags
    ///     is outside the 10.0.1.0 bound (17 types; every retail 10.0.1.0 file that stores one stores Havok collision).
    ///     Control: the same BSXFlags at 10.2.0.0 BS 9, whose bound holds it, reads.
    /// </summary>
    [Fact]
    public void TypeOutsideTheKeysBoundIsDeclined()
    {
        var outside = NifK9OblivionTenFixtures.Scene(Key10010, new NifK9SceneOptions { BsxFlags = true });
        var probe = Probe(outside);
        Assert.Equal(ModelProbeKind.Unsupported, probe.Kind);
        Assert.StartsWith(NifModelProbe.LaterCutTwoCategory + ": NIF 10.0.1.0 (user 0, BS 0) is read as a scene graph " +
                          "only over the 17 types", probe.Reason, StringComparison.Ordinal);
        Assert.Contains("BSXFlags is not among them", probe.Reason, StringComparison.Ordinal);
        Assert.Equal(probe.Reason, Assert.Throws<NotSupportedException>(() => Read(outside)).Message);
        Assert.DoesNotContain("BSXFlags", NifModelLegacyGraphScope.Types10010);

        var inside = Read(NifK9OblivionTenFixtures.Scene(Key10200Bs9, new NifK9SceneOptions { BsxFlags = true }));
        Assert.Contains("BSXFlags", NifModelLegacyGraphScope.Types10200Bs9);
        Assert.Equal(SceneNodeNames, inside.Document.Nodes.Select(static node => node.Name));
    }

    /// <summary>
    ///     With no game established a 10.x key infers Oblivion and its factor as Assumed, even for a name Fallout reuses at
    ///     20.0.0.4 (only that version is shared). Control: an explicit game writes its own evidence and no inference
    ///     marker.
    /// </summary>
    [Fact]
    public void UnitsInferOblivionFromTheKey()
    {
        var units = Read(NifK9OblivionTenFixtures.Scene(Key10010)).Document.Units!;
        Assert.Equal(GameProfiles.For(BethesdaGame.Oblivion).Units.MetersPerUnit, units.MetersPerUnit);
        Assert.Equal(SceneValueProvenance.Assumed, units.Provenance);
        Assert.StartsWith(OblivionInferenceMarker + " (NIF 10.0.1.0, user 0, BS 0, little-endian)", units.Evidence,
            StringComparison.Ordinal);
        var reused = Read(NifK9OblivionTenFixtures.Scene(Key101106), path: "meshes/triggers/collisionboxstatic.nif").Document.Units!;
        Assert.StartsWith(OblivionInferenceMarker + " (NIF 10.1.0.106, user 10, BS 5, little-endian)", reused.Evidence,
            StringComparison.Ordinal);

        var options = new Dictionary<string, string> { [BethesdaModelRegistration.GameOption] = "fnv" };
        var established = Read(NifK9OblivionTenFixtures.Scene(Key10010), options).Document.Units!;
        Assert.Equal(GameProfiles.For(BethesdaGame.FalloutNewVegas).Units.MetersPerUnit, established.MetersPerUnit);
        Assert.StartsWith("FalloutNewVegas per bmt.game=fnv", established.Evidence, StringComparison.Ordinal);
        Assert.DoesNotContain(OblivionInferenceMarker, established.Evidence, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The format metadata lists every key exactly as the probe's evidence and declares the K9 rule. Control: the
    ///     10.1.0.105 neighbor is not listed.
    /// </summary>
    [Fact]
    public void FormatMetadataListsTheTenKeys()
    {
        var metadata = NifModelFormatMetadata.Description;
        Assert.Equal(10, NifModelProbe.OblivionTenKeys.Count);
        foreach (var (version, user, bs) in NifModelProbe.OblivionTenKeys)
        {
            Assert.Contains(NifModelProbe.DescribeLegacySceneGraph(version, user, bs, false), metadata.SupportedVariants);
        }

        Assert.Contains(Probe(NifK9OblivionTenFixtures.Scene(Key101101, new NifK9SceneOptions { Shape = false })).Evidence!.Description,
            metadata.SupportedVariants);
        Assert.Contains(metadata.AdmissionRules, static rule => rule.Id == "scene-graph-oblivion-10x");
        Assert.DoesNotContain(metadata.SupportedVariants,
            static variant => variant.StartsWith("NIF 10.1.0.105", StringComparison.Ordinal));
    }

    /// <summary>
    ///     The header row of a 10.x file records the measured block table: the source rule, the words before the blocks
    ///     below 10.2.0.0 (how many are not 0, and which) and the parser comparison. 10.0.1.0 stores no BSStreamHeader, so
    ///     the row has none. Controls: the planted word 7 before block 1 is listed; at 10.2.0.0 there are no words.
    /// </summary>
    [Fact]
    public void HeaderRowRecordsTheMeasuredBlockTable()
    {
        var plain = HeaderRow(Read(NifK9OblivionTenFixtures.Scene(Key10010)).Document);
        Assert.Null(plain["streamHeader"]);
        var table = plain["blockTable"]!.AsObject();
        Assert.StartsWith("header type table, no Block Size array", table["source"]!.GetValue<string>(),
            StringComparison.Ordinal);
        Assert.Equal(0, table["blockSeparators"]!["nonZeroCount"]!.GetValue<int>());
        Assert.Empty(table["blockSeparators"]!["nonZero"]!.AsArray());
        Assert.False(string.IsNullOrEmpty(table["parserMeasure"]!.GetValue<string>()));

        var planted = HeaderRow(Read(NifK9OblivionTenFixtures.Scene(Key101106,
            new NifK9SceneOptions { Separators = new Dictionary<int, uint> { [1] = 7 } })).Document);
        var words = planted["blockTable"]!["blockSeparators"]!.AsObject();
        Assert.Equal(1, words["nonZeroCount"]!.GetValue<int>());
        var first = Assert.Single(words["nonZero"]!.AsArray())!.AsArray();
        Assert.Equal(1, first[0]!.GetValue<int>());
        Assert.Equal(7, first[1]!.GetValue<int>());

        var later = HeaderRow(Read(NifK9OblivionTenFixtures.Scene(Key10200Bs9)).Document);
        Assert.Null(later["blockTable"]!["blockSeparators"]);
        Assert.NotNull(later["streamHeader"]);
    }

    /// <summary>
    ///     The header row reads the BSStreamHeader after the identity the version stores: 12 bytes past the newline at
    ///     10.0.1.2 (no endian byte, no user version) and 16 at 10.1.0.106 (a user version). The author string's one byte
    ///     is patched from its terminator to 'K' (the length is unchanged, so nothing else moves), and the row reads "K"
    ///     there. Control: the unpatched author reads empty, so the patched byte is what the row read.
    /// </summary>
    [Theory]
    [InlineData("10.0.1.2 BS 1", 12)]
    [InlineData("10.1.0.106", 16)]
    public void StreamHeaderIsReadAfterTheVersionsIdentity(string key, int identity)
    {
        var bytes = SceneAt(key);
        Assert.Equal("", HeaderRow(Read(bytes).Document)["streamHeader"]!["author"]!["text"]!.GetValue<string>());

        var author = Array.IndexOf(bytes, (byte)0x0A) + 1 + identity;
        Assert.Equal(1, bytes[author]);
        Assert.Equal(0, bytes[author + 1]);
        bytes[author + 1] = (byte)'K';
        var stream = HeaderRow(Read(bytes).Document)["streamHeader"]!.AsObject();
        Assert.Equal("K", stream["author"]!["text"]!.GetValue<string>());
        Assert.Equal("", stream["exportScript"]!["text"]!.GetValue<string>());
    }

    /// <summary>The scene fixture of one key label (the 10.1.0.101 and 10.2.0.0 BS 11 bounds have no NiTriShape).</summary>
    private static byte[] SceneAt(string key)
    {
        return key switch
        {
            "10.0.1.0" => NifK9OblivionTenFixtures.Scene(Key10010),
            "10.0.1.2 BS 1" => NifK9OblivionTenFixtures.Scene(Key10012Bs1),
            "10.0.1.2 BS 3" => NifK9OblivionTenFixtures.Scene(Key10012Bs3),
            "10.1.0.101" => NifK9OblivionTenFixtures.Scene(Key101101, new NifK9SceneOptions { Shape = false }),
            "10.1.0.106" => NifK9OblivionTenFixtures.Scene(Key101106),
            "10.2.0.0 BS 9" => NifK9OblivionTenFixtures.Scene(Key10200Bs9),
            "10.2.0.0 BS 11" => NifK9OblivionTenFixtures.Scene(Key10200Bs11, new NifK9SceneOptions { Shape = false }),
            _ => throw new ArgumentOutOfRangeException(nameof(key), key, "No K9 fixture key has this label.")
        };
    }

    private static JsonObject HeaderRow(ModelDocument document)
    {
        var row = Assert.Single(Rows(document, NifModelNativeState.HeaderKind));
        return JsonNode.Parse(row.PayloadJson)!.AsObject();
    }
}

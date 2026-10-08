using System.Buffers.Binary;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Catalog;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;

/// <summary>
///     The MIF probe recognizes a map by MHDR and the parser's own structure walk, never by its extension; the RMD probe
///     needs the <c>.RMD</c> name and one form's arithmetic; and the scene registry claims each Arena file through its own
///     reader alone while no Arena probe claims another game's scene.
/// </summary>
public sealed class ArenaSceneProbeTests
{
    /// <summary>A complete map that tiles is Confirmed; an 80-byte prefix of it is Tentative.</summary>
    [Fact]
    public void MifProbe_ConfirmsACompleteMap_AndIsTentativeOnAPrefix()
    {
        var map = OneLevelMap();

        var complete = ArenaMifSceneModelProbe.Probe(Candidate(map, "maps/ANY.BIN", map.Length, true));
        var prefix = ArenaMifSceneModelProbe.Probe(Candidate(map, "maps/ANY.BIN", 80, false));

        Assert.Equal(ModelProbeKind.Supported, complete.Kind);
        Assert.Equal(ModelProbeConfidence.Confirmed, complete.Confidence);
        Assert.Equal(ModelProbeKind.Supported, prefix.Kind);
        Assert.Equal(ModelProbeConfidence.Tentative, prefix.Confidence);
    }

    /// <summary>
    ///     A complete map with a byte after its last level does not tile and is declined with the tiling reason; a map that
    ///     carries no level is declined; a header wider than the reader's bound is declined even on a prefix.
    /// </summary>
    [Fact]
    public void MifProbe_DeclinesAnUntiledMap_AMapWithoutLevels_AndAnOversizedHeader()
    {
        var map = OneLevelMap();
        var untiled = map.Concat(new byte[] { 0 }).ToArray();
        var empty = new ArenaSceneTestData.Map(4, 3).Build();
        var wide = OneLevelMap();
        BinaryPrimitives.WriteUInt16LittleEndian(wide.AsSpan(6 + 21), 300);

        var tiling = ArenaMifSceneModelProbe.Probe(Candidate(untiled, "a.mif", untiled.Length, true));
        var levels = ArenaMifSceneModelProbe.Probe(Candidate(empty, "a.mif", empty.Length, true));
        var bound = ArenaMifSceneModelProbe.Probe(Candidate(wide, "a.mif", 80, false));

        Assert.Equal(ModelProbeKind.Unsupported, tiling.Kind);
        Assert.Equal(ArenaMifSceneSource.TilingReason, tiling.Reason);
        Assert.Equal(ModelProbeKind.Unsupported, levels.Kind);
        Assert.Equal(ArenaMifSceneSource.NoLevelReason, levels.Reason);
        Assert.Equal(ModelProbeKind.Unsupported, bound.Kind);
    }

    /// <summary>Another tag, a header under 25 bytes and an empty map are not models.</summary>
    [Fact]
    public void MifProbe_RejectsAnotherTag_AShortHeader_AndAnEmptyMap()
    {
        var tag = OneLevelMap();
        tag[0] = (byte)'X';
        var shortHeader = OneLevelMap();
        BinaryPrimitives.WriteUInt16LittleEndian(shortHeader.AsSpan(4), 24);
        var zero = OneLevelMap();
        BinaryPrimitives.WriteUInt16LittleEndian(zero.AsSpan(6 + 23), 0);

        foreach (var bytes in new[] { tag, shortHeader, zero })
        {
            Assert.Equal(ModelProbeKind.NotAModel,
                ArenaMifSceneModelProbe.Probe(Candidate(bytes, "a.mif", bytes.Length, true)).Kind);
        }
    }

    /// <summary>
    ///     The RMD probe claims a raw chunk (first word 0, 24,576 bytes) and an RLE chunk (first word 12,288, packets that
    ///     decode 12,288 words, bytes after the stream allowed) under an <c>.RMD</c> name only; the raw form needs its exact
    ///     length, and a zero packet header or a stream that overruns refuses the RLE form.
    /// </summary>
    [Fact]
    public void RmdProbe_NeedsTheNameAndOneFormsArithmetic()
    {
        var raw = ArenaSceneTestData.RawRmd(5);
        var rle = ArenaSceneTestData.RleRmd(5, trailing: 2);
        var zeroPacket = ArenaSceneTestData.RleRmd(5);
        BinaryPrimitives.WriteInt16LittleEndian(zeroPacket.AsSpan(2), 0);
        var overrun = ArenaSceneTestData.RleRmd(5);
        BinaryPrimitives.WriteInt16LittleEndian(overrun.AsSpan(2), -12289);

        Assert.Equal(ModelProbeConfidence.Confirmed,
            ArenaRmdSceneModelProbe.Probe(Candidate(raw, "WILD001.RMD", raw.Length, true)).Confidence);
        Assert.Equal(ModelProbeKind.Supported,
            ArenaRmdSceneModelProbe.Probe(Candidate(rle, "wild002.rmd", rle.Length, true)).Kind);
        Assert.Equal(ModelProbeKind.NotAModel,
            ArenaRmdSceneModelProbe.Probe(Candidate(raw, "WILD001.SET", raw.Length, true)).Kind);
        Assert.Equal(ModelProbeKind.NotAModel,
            ArenaRmdSceneModelProbe.Probe(Candidate(raw[..^2], "WILD001.RMD", raw.Length - 2, true)).Kind);
        Assert.Equal(ModelProbeKind.NotAModel,
            ArenaRmdSceneModelProbe.Probe(Candidate(zeroPacket, "WILD003.RMD", zeroPacket.Length, true)).Kind);
        Assert.Equal(ModelProbeKind.NotAModel,
            ArenaRmdSceneModelProbe.Probe(Candidate(overrun, "WILD004.RMD", overrun.Length, true)).Kind);
    }

    /// <summary>
    ///     The registry holds both Arena readers once and claims a map only through the MIF reader and a named RMD only
    ///     through the RMD reader; the same RMD bytes under another name, 512 zero bytes, a Battlespire level and a
    ///     Redguard map are claimed by no Arena probe, and neither Arena file by the other games' probes. Both readers
    ///     declare the 3D-with-2D dimension.
    /// </summary>
    [Fact]
    public void Registry_ClaimsArenaFilesOnlyThroughTheArenaReaders()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var registry = BethesdaSceneRegistration.CreateReaders();
        Assert.Single(registry.Registrations, static r => r.FormatId == ArenaSceneFormat.MifFormatId);
        Assert.Single(registry.Registrations, static r => r.FormatId == ArenaSceneFormat.RmdFormatId);
        var map = OneLevelMap();
        var rmd = ArenaSceneTestData.RawRmd(5);

        var mapSelection = registry.Probe(Candidate(map, "maps/TEST.MIF", map.Length, true), cancellationToken);
        var rmdSelection = registry.Probe(Candidate(rmd, "WILD001.RMD", rmd.Length, true), cancellationToken);

        Assert.Equal(ModelSourceSelectionKind.Supported, mapSelection.Kind);
        Assert.Equal(ArenaSceneFormat.MifFormatId, Assert.Single(mapSelection.Matches).FormatId);
        Assert.IsType<ArenaMifSceneModelReader>(mapSelection.Reader);
        Assert.Equal(ModelSourceSelectionKind.Supported, rmdSelection.Kind);
        Assert.Equal(ArenaSceneFormat.RmdFormatId, Assert.Single(rmdSelection.Matches).FormatId);
        Assert.Equal(ModelSourceSelectionKind.NotAModel,
            registry.Probe(Candidate(rmd, "probe/candidate.bin", rmd.Length, true), cancellationToken).Kind);
        Assert.Equal(ModelSourceSelectionKind.NotAModel,
            registry.Probe(Candidate(new byte[512], "probe/WILD009.RMD", 512, true), cancellationToken).Kind);

        var level = new Bs6TestLevelBuilder().Build();
        var rgm = RedguardSceneTestInstall.Map();
        foreach (var reader in new IModelSourceReader[] { new ArenaMifSceneModelReader(), new ArenaRmdSceneModelReader() })
        {
            Assert.Equal(ModelProbeKind.NotAModel, reader.Probe(Candidate(level, "LEVEL.RMD", level.Length, true)).Kind);
            Assert.Equal(ModelProbeKind.NotAModel, reader.Probe(Candidate(rgm, "MAP.RMD", rgm.Length, true)).Kind);
            Assert.Equal(SceneDimension.ThreeDWithTwoD,
                SceneDimension.Describe(((IModelSourceFormatMetadataProvider)reader).FormatMetadata));
        }

        Assert.Equal(ModelProbeKind.NotAModel, new Bs6SceneModelReader().Probe(Candidate(map, "a.mif", map.Length, true)).Kind);
        Assert.Equal(ModelProbeKind.NotAModel,
            new RedguardSceneModelReader().Probe(Candidate(map, "a.mif", map.Length, true)).Kind);
    }

    private static byte[] OneLevelMap()
    {
        var map = new ArenaSceneTestData.Map(4, 3);
        map.AddLevel().SetMap1Voxel(0, 0, 0x0202);
        return map.Build();
    }

    private static ModelSourceCandidate Candidate(byte[] bytes, string path, int length, bool complete)
    {
        var entry = new AssetEntry(new AssetReference("probe", path), complete ? (long?)bytes.Length : null);
        return new ModelSourceCandidate(entry, bytes.AsSpan(0, Math.Min(length, bytes.Length)), complete);
    }
}

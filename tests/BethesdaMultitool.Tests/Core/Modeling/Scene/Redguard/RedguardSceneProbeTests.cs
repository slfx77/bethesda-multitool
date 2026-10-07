using System.Buffers.Binary;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;

/// <summary>
///     The content probe recognizes an RGM by RAHD's own arithmetic, never by its extension, and the scene registry claims
///     an RGM only through the Redguard reader and a BS6 level only through the Battlespire one.
/// </summary>
public sealed class RedguardSceneProbeTests
{
    /// <summary>A complete map that tiles is Confirmed; a 40-byte prefix of it is Tentative.</summary>
    [Fact]
    public void Probe_ConfirmsACompleteTiledMap_AndIsTentativeOnAPrefix()
    {
        var map = RedguardSceneTestInstall.Map();
        var complete = RedguardSceneModelProbe.Probe(Candidate(map, map.Length, true));
        Assert.Equal(ModelProbeKind.Supported, complete.Kind);
        Assert.Equal(ModelProbeConfidence.Confirmed, complete.Confidence);
        var prefix = RedguardSceneModelProbe.Probe(Candidate(map, 40, false));
        Assert.Equal(ModelProbeKind.Supported, prefix.Kind);
        Assert.Equal(ModelProbeConfidence.Tentative, prefix.Confidence);
    }

    /// <summary>
    ///     A RAHD count that does not tile its chunk, another first tag, and an unprintable next tag are not models; a
    ///     count-only reading (any RAHD tag accepted) would claim all three.
    /// </summary>
    [Fact]
    public void Probe_RejectsBrokenRahdArithmetic_AnotherTag_AndAnUnprintableNextTag()
    {
        var map = RedguardSceneTestInstall.Map();
        var count = map.ToArray();
        BinaryPrimitives.WriteUInt32LittleEndian(count.AsSpan(8), 1);
        Assert.Equal(ModelProbeKind.NotAModel, RedguardSceneModelProbe.Probe(Candidate(count, count.Length, true)).Kind);
        var tag = map.ToArray();
        tag[3] = (byte)'X';
        Assert.Equal(ModelProbeKind.NotAModel, RedguardSceneModelProbe.Probe(Candidate(tag, tag.Length, true)).Kind);
        var next = map.ToArray();
        next[16] = 0x01;
        Assert.Equal(ModelProbeKind.NotAModel, RedguardSceneModelProbe.Probe(Candidate(next, next.Length, true)).Kind);
    }

    /// <summary>A complete map without its END terminator is recognized but declined with the tiling reason.</summary>
    [Fact]
    public void Probe_DeclinesACompleteMapThatDoesNotTile()
    {
        var map = RedguardSceneTestInstall.Map();
        var truncated = map[..^4];
        var result = RedguardSceneModelProbe.Probe(Candidate(truncated, truncated.Length, true));
        Assert.Equal(ModelProbeKind.Unsupported, result.Kind);
        Assert.Equal(RedguardSceneModelProbe.TilingReason, result.Reason);
        Assert.True(RedguardSceneModelProbe.Tiles(map));
        Assert.False(RedguardSceneModelProbe.Tiles(map.Concat(new byte[] { 0 }).ToArray()));
    }

    /// <summary>
    ///     The registry holds the Redguard reader exactly once beside the Battlespire one, whatever other scene readers it
    ///     holds and in whatever order (S3 adds two Daggerfall readers to the same registration line), and the whole
    ///     registry claims an RGM only through the Redguard reader and a BS6 level only through the Battlespire one: each
    ///     selection is Supported with a single match, so no other registered reader also recognizes either file.
    /// </summary>
    [Fact]
    public void Registry_ClaimsAnRgmOnlyThroughTheRedguardReader()
    {
        var registry = BethesdaSceneRegistration.CreateReaders();
        Assert.Single(registry.Registrations, static registration => registration.FormatId == RedguardSceneFormat.FormatId);
        Assert.Single(registry.Registrations, static registration => registration.FormatId == Bs6SceneFormat.FormatId);
        var map = RedguardSceneTestInstall.Map();
        var level = new Bs6TestLevelBuilder().Build();
        var mapSelection = registry.Probe(Candidate(map, map.Length, true));
        Assert.Equal(ModelSourceSelectionKind.Supported, mapSelection.Kind);
        Assert.Equal(RedguardSceneFormat.FormatId, Assert.Single(mapSelection.Matches).FormatId);
        Assert.IsType<RedguardSceneModelReader>(mapSelection.Reader);
        var levelSelection = registry.Probe(Candidate(level, level.Length, true));
        Assert.Equal(ModelSourceSelectionKind.Supported, levelSelection.Kind);
        Assert.Equal(Bs6SceneFormat.FormatId, Assert.Single(levelSelection.Matches).FormatId);
        Assert.Equal(ModelProbeKind.NotAModel, new Bs6SceneModelReader().Probe(Candidate(map, map.Length, true)).Kind);
        Assert.Equal(ModelProbeKind.NotAModel, new RedguardSceneModelReader().Probe(Candidate(level, level.Length, true)).Kind);
        Assert.Equal(SceneDimension.ThreeD, SceneDimension.Describe(new RedguardSceneModelReader().FormatMetadata));
    }

    private static ModelSourceCandidate Candidate(byte[] bytes, int length, bool complete)
    {
        var entry = new AssetEntry(new AssetReference("probe", "probe/candidate.bin"),
            complete ? (long?)bytes.Length : null);
        return new ModelSourceCandidate(entry, bytes.AsSpan(0, Math.Min(length, bytes.Length)), complete);
    }
}

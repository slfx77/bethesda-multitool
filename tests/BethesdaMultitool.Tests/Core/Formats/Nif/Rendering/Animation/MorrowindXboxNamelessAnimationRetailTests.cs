using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Animation;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>, MW-XBOX-NAMELESS-ANIM) of the dynamo look 111 opened on build 69
///     (meshes\f\furn_dwrv_dynamo00.nif, no clip offered on either Xbox disc). Every expected value was read by the
///     package's own byte reader over the same files (TestOutput/matrix-plan-20261116/MW-XBOX-NAMELESS-ANIM/tools,
///     dynamo_detail.py, dynamo-detail.out.txt): on both Xbox discs the file is 177,904 bytes of 100 blocks and every
///     node name is empty; two NiBSAnimationNode blocks, 45 and 60, own an active NiKeyframeController each (frequency
///     1, 0 to 0.4667 s) whose NiKeyframeData holds 5 TBC rotation keys. The Steam copy (178,491 bytes, 102 blocks)
///     holds its two such controllers on blocks 46 and 61, named wheel and magneto (at other phases than the Xbox
///     file's, so the two first frames differ). The path resolves by hash in the nameless Xbox archives
///     (ArchiveHandle.ReadFile, console-builds.md).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class MorrowindXboxNamelessAnimationRetailTests
{
    private const string Dynamo = @"meshes\f\furn_dwrv_dynamo00.nif";

    private const string SteamDataFiles =
        @"Builds\The Elder Scrolls III - Morrowind (2026-6-15, Steam - Final)\Data Files";

    /// <summary>
    ///     Both Xbox discs: the two nameless wheels give two tracks keyed by their blocks (bones and tracks named
    ///     <c>#45</c> and <c>#60</c>) and an Embedded Idle of 0 to 0.4667 s that binds both scene nodes. Near miss: at
    ///     abb08b27b the collector returned null for this file (look 111's "No animation clip loaded").
    /// </summary>
    /// <param name="build">"2002" for the 2002-5-18 disc, "GOTY" for the Game of the Year disc.</param>
    [Theory]
    [InlineData("2002")]
    [InlineData("GOTY")]
    public void XboxDynamoTurnsItsTwoNamelessWheels(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = build == "2002"
            ? RealAssetPaths.Consoles.MorrowindXboxBuild()
            : RealAssetPaths.Consoles.MorrowindXboxGotyBuild();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Morrowind Xbox build (" + build + ")"));

        AssertWheels(Path.Combine(root, "Data Files", "Morrowind.bsa"), 177_904, (45, "#45"), (60, "#60"));
    }

    /// <summary>
    ///     The Steam copy, the named twin: the same two controllers bind the same way on blocks 46 and 61 under their
    ///     names, so the Xbox reading differs from the PC one only in the labels and the block numbering.
    /// </summary>
    [Fact]
    public void SteamDynamoTurnsTheSameWheelsUnderTheirNames()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var archive = RealAssetPaths.SampleFile(Path.Combine(SteamDataFiles, "Morrowind.bsa"));
        Assert.SkipWhen(archive is null, RealAssetPaths.SkipMessage(Path.Combine(SteamDataFiles, "Morrowind.bsa")));

        AssertWheels(archive, 178_491, (46, "wheel"), (61, "magneto"));
    }

    private static void AssertWheels(string archive, int length, (int Block, string Name) first,
        (int Block, string Name) second)
    {
        byte[] data;
        using (var handle = ArchiveReader.Open(archive))
        {
            data = Assert.IsType<byte[]>(handle.ReadFile(Dynamo));
        }

        Assert.Equal(length, data.Length);
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(data));
        var animation = Assert.IsType<NifMeshAnimation>(NifNodeKeyframeTrackCollector.Collect(data, nif, true));

        var tracked = Enumerable.Range(0, animation.Tracks.Length)
            .Where(index => animation.Tracks[index] is not null)
            .ToArray();
        var keyed = tracked
            .Select(index => (animation.Bones[index].SourceBlockIndex, animation.Tracks[index]!.NodeName))
            .Order()
            .ToArray();
        Assert.Equal(2, keyed.Length);
        Assert.Equal(first, keyed[0]);
        Assert.Equal(second, keyed[1]);
        Assert.All(tracked, index =>
        {
            var track = Assert.IsType<NifNodeTrack>(animation.Tracks[index]);
            Assert.Equal(animation.Bones[index].Name, track.NodeName);
            Assert.Equal(NifKeyInterpolation.Tbc, track.RotationInterpolation);
            Assert.Equal(5, track.RotationKeys.Length);
            Assert.True(track.HasMotion);
        });
        Assert.Equal(0f, animation.ClipStart, 4);
        Assert.Equal(0.4667f, animation.ClipStop, 4);
        Assert.True(animation.ClipLoops);

        var exported = Assert.IsType<GlbScene>(NifExportSceneBuilder.Build(data, nif, Dynamo));
        var scene = BethesdaViewerSceneGlbAdapter.FromGlbScene(exported, Dynamo, BethesdaViewerScenePurpose.RawNif);
        var clip = BethesdaViewerNifAnimationAdapter.TryCreateClip(scene, animation);
        Assert.NotNull(clip);
        Assert.Equal("Embedded Idle", clip.Name);
        var boundBlocks = clip.NodeTracks
            .Select(track => scene.Nodes[track.NodeIndex].SourceBlockIndex ?? -1)
            .Order()
            .ToArray();
        Assert.Equal(2, boundBlocks.Length);
        Assert.Equal(first.Block, boundBlocks[0]);
        Assert.Equal(second.Block, boundBlocks[1]);
    }
}

using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Actors.Dialogue;

/// <summary>Baked-local neutral and authored HDPT expression identity, without a clock or live Skyrim admission.</summary>
public sealed class SkyrimBakedSpeechBindingTests
{
    [Fact]
    public void PlannerUsesSelectedAuthoredExpressionAndBakedNpcRatherThanFilenameOrBaseTri()
    {
        var plan = ActorSpeechPartPlanner.Plan(Appearance());
        var request = Assert.Single(plan.Requests);
        Assert.Equal(ActorSpeechPartKind.Head, request.Kind);
        Assert.Equal("meshes/baked.nif", request.NifPath);
        Assert.Equal(@"meshes\authored\expression.tri", request.TriPath);
        Assert.Empty(plan.Absent); // Other original HDPT targets are unproved, not falsely declared absent.
    }

    [Theory]
    [InlineData("identity")]
    [InlineData("type")]
    [InlineData("owner")]
    [InlineData("unpaired")]
    [InlineData("missing-expression")]
    [InlineData("duplicate-expression")]
    [InlineData("missing-baked")]
    [InlineData("wrong-local-owner")]
    [InlineData("ambiguous-owner")]
    [InlineData("unavailable-owner")]
    public void PlannerRefusesUnprovedSourceIdentityInsteadOfGuessing(string scenario)
    {
        Assert.Throws<NotSupportedException>(() => ActorSpeechPartPlanner.Plan(Appearance(scenario)));
    }

    [Theory]
    [InlineData("StoredBytes")]
    [InlineData("MappedRecord")]
    public void StandaloneOwnerRetainsFileLocalIdentityWithoutInventingLoadOrder(string status)
    {
        var appearance = Appearance(status);
        var owner = Assert.Single(appearance.HeadParts).Owner;
        Assert.Null(owner.LoadOrderFormId);
        Assert.Equal(0x51623u, owner.FileLocalFormId);
        Assert.Single(ActorSpeechPartPlanner.Plan(appearance).Requests);
        Assert.Null(owner.LoadOrderFormId);
    }

    [Fact]
    public void DifferentialPoseStartsAtBakedNeutralAndKeepsUnrelatedStatisticalRecords()
    {
        var nif = NifK4SkyrimFixtures.Scene();
        var source = Source(nif, ExpressionTri());
        var rig = ActorSpeechRig.CreateBakedFace(source, TestContext.Current.CancellationToken);
        var head = Assert.Single(rig.Parts);
        Assert.Equal(ActorSpeechPartStatus.Bound, head.Status);
        Assert.Equal(2, head.GeometryBlockIndex);
        Assert.Same(FaceGenMorphNamePolicy.ExactSource, rig.Policy);
        Assert.Equal(1, head.Document!.Header.StatisticalVertexCount);
        Assert.Single(head.Document.StatisticalMorphs); // Unrelated raw K is retained, not rejected or rewritten.
        var neutral = rig.EvaluateForSource(new float[33], 7, TestContext.Current.CancellationToken);
        Assert.Equal(new Vector3(0, 0, 0), neutral.GetPose(ActorSpeechPartKind.Head).Span[0]);
        var frame = rig.EvaluateForSource(SpeechRigFixture.Sample(("Aah", .5f)), 7,
            TestContext.Current.CancellationToken);
        // Baked(0,0,0) + .5 * .25 * packed(2,-4,6), never TRI base(1,2,3).
        Assert.Equal(new Vector3(.25f, -.5f, .75f), frame.GetPose(ActorSpeechPartKind.Head).Span[0]);
        Assert.Equal(new Vector3(2, 0, 0), frame.GetPose(ActorSpeechPartKind.Head).Span[1]);
        var binding = ActorSpeechGeometryBinding.Create(rig, 7, ActorSpeechPartKind.Head,
            source.NifArray, source.NifLocator, 1, [new(0, 0, 0), new(2, 0, 0), new(0, 3, 0), new(0, 0, 0)],
            [3, 1, 2], [0, 1, 2, 0], TestContext.Current.CancellationToken);
        Assert.Equal(new Vector3(.25f, -.5f, .75f), binding.GetPose(frame, TestContext.Current.CancellationToken)[3]);
        Assert.Equal(new Vector3(0, 0, 0), binding.GetPose(neutral, TestContext.Current.CancellationToken)[3]);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        var error = Assert.Throws<OperationCanceledException>(() => ActorSpeechRig.CreateBakedFace(source, canceled.Token));
        Assert.Equal(canceled.Token, error.CancellationToken);
    }

    [Fact]
    public void StatisticalSpeechChannelIsReportedUnappliedWithoutBlockingDifferentialChannels()
    {
        var rig = ActorSpeechRig.CreateBakedFace(Source(NifK4SkyrimFixtures.Scene(), ExpressionTri(speechStatistical: true)),
            TestContext.Current.CancellationToken);
        var head = Assert.Single(rig.Parts);
        var blink = Assert.Single(head.Channels, row => row.ChannelName == "BlinkLeft");
        Assert.Equal(ActorSpeechChannelStatus.StatisticalDomainUnsupported, blink.Status);
        Assert.Null(blink.Morph);
        Assert.Equal(new TriMorphReference(TriMorphKind.Statistical, 0), Assert.Single(blink.Candidates));
        var frame = rig.EvaluateForSource(SpeechRigFixture.Sample(("Aah", .5f), ("BlinkLeft", 1)), 3,
            TestContext.Current.CancellationToken);
        Assert.Contains(16, frame.UnappliedChannels);
        Assert.Equal(new Vector3(.25f, -.5f, .75f), frame.GetPose(ActorSpeechPartKind.Head).Span[0]);
        Assert.Equal(ActorSpeechPartStatus.Bound, head.Status);
        var conflict = ActorSpeechRig.CreateBakedFace(Source(NifK4SkyrimFixtures.Scene(), ExpressionTri(conflictingStatistical: true)),
            TestContext.Current.CancellationToken);
        var aah = Assert.Single(conflict.Parts[0].Channels, row => row.ChannelName == "Aah");
        Assert.Equal(ActorSpeechChannelStatus.Ambiguous, aah.Status);
        Assert.Equal(2, aah.Candidates.Count); // Never fall back to differential after a same-name statistical match.
        Assert.Empty(conflict.GetCarriers(0));
    }

    [Theory]
    [InlineData("winding")]
    [InlineData("vertex-domain")]
    [InlineData("profile")]
    public void WrongTopologyOrNifProfileCannotBindByNameOrCount(string scenario)
    {
        var nif = scenario == "profile" ? SpeechRigFixture.HeadNif() : NifK4SkyrimFixtures.Scene();
        var tri = scenario == "profile" ? SpeechRigFixture.HeadTri()
            : ExpressionTri(reverseWinding: scenario == "winding", extraVertex: scenario == "vertex-domain");
        var rig = ActorSpeechRig.CreateBakedFace(Source(nif, tri), TestContext.Current.CancellationToken);
        Assert.NotEqual(ActorSpeechPartStatus.Bound, Assert.Single(rig.Parts).Status);
    }

    [Fact]
    public void SpecialEditionHeadMorphCannotEnterTheOriginalLeBakedProfile()
    {
        var rig = ActorSpeechRig.CreateBakedFace(Source(NifK5SkyrimSeFixtures.Scene(),
            ExpressionTri(differentialChannel: "HeadPitch")), TestContext.Current.CancellationToken);
        var head = Assert.Single(rig.Parts);
        Assert.Equal(ActorSpeechPartStatus.Unreadable, head.Status);
        Assert.Contains("original Skyrim LE NIF profile", head.Reason, StringComparison.Ordinal);
        Assert.Empty(rig.GetCarrierParts(30));
        Assert.Empty(rig.Evaluate(SpeechRigFixture.Sample(("HeadPitch", 1f)),
            TestContext.Current.CancellationToken).PosedParts);
    }

    [Fact]
    public void BakedSourceCannotReceiveASecondFacegenShape()
    {
        var source = new ActorSpeechPartSource(ActorSpeechPartKind.Head, NifK4SkyrimFixtures.Scene(), "original::baked.nif",
            ExpressionTri(), "original::expression.tri", shape: new ActorSpeechShape([new(1, 0, 0), new(1, 0, 0), new(1, 0, 0)],
                "deliberately invalid second bake"));
        Assert.Throws<ArgumentException>(() => ActorSpeechRig.CreateBakedFace(source, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ActualFullCompositionBindsOnlyBakedHeadAndRetainsBodyEquipmentAndNeutral()
    {
        using var files = new SkyrimActorCompositionTests.ActorFiles();
        files.Write("baked.nif", NifK4SkyrimFixtures.SkinnedScene(130)); // Original Skyrim own-part alias, not a Fallout gore cap.
        using var meshes = MeshArchiveSet.Open(AssetSourcePlan.FromPaths([files.Directory]));
        using var textures = new NifTextureResolver();
        var caches = new NpcCompositionCaches();
        var appearance = Appearance();
        var plan = NpcCompositionPlanner.CreatePlan(appearance, meshes, textures, caches,
            new NpcCompositionOptions { IncludeWeapon = false });
        var export = NpcCompositionExportAdapter.BuildNpc(plan, meshes, textures, caches);
        Assert.NotNull(export);
        var source = Source(NifK4SkyrimFixtures.SkinnedScene(130), ExpressionTri());
        var rig = ActorSpeechRig.CreateBakedFace(source, TestContext.Current.CancellationToken);
        var scene = BethesdaViewerSceneGlbAdapter.FromGlbScene(export, "selected original Skyrim source binding",
            BethesdaViewerScenePurpose.NpcAppearance, game: BethesdaGame.Skyrim);
        var prepared = ActorSpeechScenePreparation.Create(scene, rig, 11,
            [new("meshes/baked.nif", source, @"meshes\authored\expression.tri")], new ActorSpeechSceneCapture(), [],
            TestContext.Current.CancellationToken);
        Assert.Equal(3, prepared.Scene.MeshParts.Count);
        Assert.Equal("meshes/body.nif", prepared.Scene.MeshParts[0].Submesh.SourceNifPath);
        Assert.Equal("meshes/clothing.nif", prepared.Scene.MeshParts[1].Submesh.SourceNifPath);
        Assert.Equal(2, Assert.Single(prepared.Bindings).Key);
        var neutral = rig.EvaluateForSource(new float[33], 11, TestContext.Current.CancellationToken);
        var frame = rig.EvaluateForSource(SpeechRigFixture.Sample(("Aah", .5f)), 11, TestContext.Current.CancellationToken);
        var binding = prepared.Bindings[2];
        Assert.Equal(new Vector3(0, 0, 0), binding.GetPose(neutral, TestContext.Current.CancellationToken)[0]);
        Assert.Equal(new Vector3(.25f, -.5f, .75f), binding.GetPose(frame, TestContext.Current.CancellationToken)[0]);
        Assert.Null(plan.Head.HeadPreSkinMorphDeltas);
        Assert.Empty(caches.EgmFiles);
        Assert.Empty(caches.EgtFiles);
        Assert.True(prepared.Scene.MeshParts.Count > prepared.Bindings.Count);
    }

    private static ActorSpeechPartSource Source(byte[] nif, byte[] tri) => new(ActorSpeechPartKind.Head,
        nif, "original::baked.nif", tri, "original::authored-expression.tri");

    private static NpcAppearance Appearance(string? scenario = null) => new()
    {
        Game = BethesdaGame.Skyrim, NpcFormId = 0x800, SkeletonNifPath = "meshes/skeleton.nif",
        FaceGenNifPath = scenario == "missing-baked" ? null : "meshes/baked.nif",
        BaseHeadNifPath = "meshes/base-decoy.nif", BaseHeadTriPath = "meshes/wrong-derived-name.tri",
        BaseHeadPartFormId = scenario == "identity" ? null : 0x51623,
        FaceGenSymmetricCoeffs = [1000], FaceGenTextureCoeffs = [1000],
        HeadParts = [new NpcHeadPartSource(0x51623,
            new AssetRecordOwner(scenario switch
                {
                    "StoredBytes" or "MappedRecord" => scenario,
                    "wrong-local-owner" => "MappedRecord",
                    "ambiguous-owner" => "AmbiguousStoredOccurrence",
                    "unavailable-owner" => "Unavailable",
                    _ => "Selected"
                }, "HDPT", scenario == "wrong-local-owner" ? 0x99u : 0x51623u,
                scenario is "StoredBytes" or "MappedRecord" or "wrong-local-owner" ? null
                    : scenario == "owner" ? 0x99u : 0x51623u,
                "Original.esm", "original-master", 456, 0),
            new HdptScanEntry
            {
                PartType = scenario == "type" ? SkyrimHeadPartType.Hair : SkyrimHeadPartType.Face,
                HasMalformedMorphReferences = scenario == "unpaired",
                Morphs = scenario switch
                {
                    "missing-expression" => [new(0, "race.tri")],
                    "duplicate-expression" => [new(1, "first.tri"), new(1, "second.tri")],
                    _ => [new(2, "chargen.tri"), new(1, @"authored\expression.tri"), new(0, "race.tri")]
                }
            }, "meshes/base-decoy.nif")],
        SkinParts = [new EquippedItem
        {
            BipedFlags = 8, MeshPath = "meshes/body.nif",
            SkyrimArmature = new OriginalSkyrimArmature(1, 2, 8, 8, 0, 1, "meshes/body.nif", null, true, false, null)
        }],
        EquippedItems = [new EquippedItem
        {
            BipedFlags = 4, MeshPath = "meshes/clothing.nif",
            SkyrimArmature = new OriginalSkyrimArmature(3, 4, 4, 4, 1, 1, "meshes/clothing.nif", null, false, false, null)
        }]
    };

    /// <summary>Literal FRTRI003 wire data: V differs from baked neutral; Aah uses packed differential deltas.
    /// K is deliberately retained, with an irrelevant or speech-mapped statistical record.</summary>
    internal static byte[] ExpressionTri(bool speechStatistical = false, bool reverseWinding = false, bool extraVertex = false,
        bool conflictingStatistical = false, float scale = .25f, string differentialChannel = "Aah",
        string? statisticalChannel = null)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        writer.Write("FRTRI003"u8);
        int[] counts = [extraVertex ? 4 : 3, 1, 0, 0, 0, 0];
        foreach (var value in counts) { writer.Write(value); }
        writer.Write(0u);
        writer.Write(1); writer.Write(1); writer.Write(1); writer.Write(new byte[16]);
        Vector3[] vertices = [new(1, 2, 3), new(3, 2, 3), new(1, 5, 3)];
        foreach (var value in vertices) { writer.Write(value.X); writer.Write(value.Y); writer.Write(value.Z); }
        if (extraVertex) { writer.Write(9f); writer.Write(9f); writer.Write(9f); }
        writer.Write(5f); writer.Write(6f); writer.Write(7f); // K, not a baked actor-shaped target.
        writer.Write(0); writer.Write(reverseWinding ? 2 : 1); writer.Write(reverseWinding ? 1 : 2);
        Label(differentialChannel); writer.Write(scale);
        short[] delta = [2, -4, 6, 0, 0, 0, 0, 0, 0];
        foreach (var value in delta) { writer.Write(value); }
        if (extraVertex) { writer.Write((short)0); writer.Write((short)0); writer.Write((short)0); }
        Label(statisticalChannel ?? (conflictingStatistical ? differentialChannel : speechStatistical ? "BlinkLeft" : "NotASpeechChannel"));
        writer.Write(1); writer.Write(0);
        writer.Flush();
        return stream.ToArray();

        void Label(string text)
        {
            var bytes = Encoding.ASCII.GetBytes(text);
            writer.Write(bytes.Length + 1); writer.Write(bytes); writer.Write((byte)0);
        }
    }
}

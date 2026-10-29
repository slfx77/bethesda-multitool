using System.Numerics;
using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Actors.Dialogue;

public sealed class ActorSpeechHeadTargetTests
{
    private const uint NpcId = 0x1234;
    private const long Generation = 19;

    /// <summary>AddHead reverses slot order in both engines; serialized order and display labels cannot pick a lower slot.</summary>
    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas, false)]
    [InlineData(BethesdaGame.FalloutNewVegas, true)]
    [InlineData(BethesdaGame.Fallout3, false)]
    [InlineData(BethesdaGame.Fallout3, true)]
    public void EngineSlotOrderAndBothFlagsSelectAuthoredIkNameInsteadOfDisplayNames(BethesdaGame game, bool reverse)
    {
        BodyPartDataPart[] parts =
        [
            new("First serialized", "DamageHigh", "hIgH", 0x22, 8),
            new("Head flag is not headtracking", "DamageHead", "Decoy", 0x12, 14),
            new("No IK data", "DamageNoIk", "Decoy", 0x20, 13),
            new("Lower qualifying slot", "DamageLow", "Head-Low", 0x22, 2)
        ];
        if (reverse)
        {
            Array.Reverse(parts);
        }
        var input = Create(Body(parts), game);
        input.Scene.AddNode("High", 0, Matrix4x4.Identity, Matrix4x4.Identity,
            BethesdaViewerNodeRole.Skeleton, "Other", 90);
        AddSkeleton(input.Scene, "Head-Low", 31);
        var expected = AddSkeleton(input.Scene, "High", 32);

        var target = Resolve(input);

        Assert.Equal(expected, target.NodeIndex);
        Assert.Equal(32, target.SourceBlockIndex);
        Assert.Equal(8, target.PartType);
        Assert.Equal("hIgH", target.NodeName);
        Assert.Equal(0x1Du, target.Source.LoadOrderFormId);
        Assert.Equal(NpcId, target.NpcFormId);
        Assert.Equal(Generation, target.SourceGeneration);
    }

    /// <summary>The highest qualifying slot wins before node validation; a usable lower slot cannot repair that winner.</summary>
    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas, "empty")]
    [InlineData(BethesdaGame.FalloutNewVegas, "missing")]
    [InlineData(BethesdaGame.FalloutNewVegas, "duplicate")]
    [InlineData(BethesdaGame.FalloutNewVegas, "display-only")]
    [InlineData(BethesdaGame.FalloutNewVegas, "attachment")]
    [InlineData(BethesdaGame.FalloutNewVegas, "no-block")]
    [InlineData(BethesdaGame.Fallout3, "empty")]
    [InlineData(BethesdaGame.Fallout3, "missing")]
    [InlineData(BethesdaGame.Fallout3, "duplicate")]
    [InlineData(BethesdaGame.Fallout3, "display-only")]
    [InlineData(BethesdaGame.Fallout3, "attachment")]
    [InlineData(BethesdaGame.Fallout3, "no-block")]
    public void UnusableHighestSlotRefusesInsteadOfFallingBack(BethesdaGame game, string failure)
    {
        var input = Create(Body([Part("Lower"), Part(failure == "empty" ? "" : "High") with { PartType = 8 }]), game);
        AddSkeleton(input.Scene, "Lower", 31);
        if (failure is not ("empty" or "missing"))
        {
            input.Scene.AddNode("High", 0, Matrix4x4.Identity, Matrix4x4.Identity,
                failure == "attachment" ? BethesdaViewerNodeRole.Attachment : BethesdaViewerNodeRole.Skeleton,
                failure == "display-only" ? "Other" : "High", failure == "no-block" ? null : 32);
            if (failure == "duplicate")
            {
                AddSkeleton(input.Scene, "HIGH", 33);
            }
        }
        Assert.Throws<InvalidDataException>(() => Resolve(input));
    }

    [Fact]
    public void SelectedPhysicalOverrideSuppliesOwnedTargetWithoutEarlierFieldFallback()
    {
        var first = Records(Body([Part("Earlier")]));
        var last = Records(Body([Part("Later")]) with { Offset = 200 });
        last.Npcs.Clear();
        var paths = new[] { Path.GetFullPath("head-master.esm"), Path.GetFullPath("head-override.esp") };
        var order = PluginLoadOrder.Create(paths, false, path => path == paths[0] ? [] : ["head-master.esm"]);
        var versions = new[]
        {
            Version(paths[0], NpcId, "NPC_", 80), Version(paths[0], 0x1D, "BPTD", 100),
            Version(paths[1], 0x1D, "BPTD", 200)
        };
        var selected = LoadOrderSelectionView.FromSources(order, LoadOrderRecordIndex.Create(order, versions),
            [(order.Entries[0], first), (order.Entries[1], last)]);
        var scene = Scene();
        AddSkeleton(scene, "Earlier", 10);
        var expected = AddSkeleton(scene, "Later", 20);
        var identity = ActorSourceIdentity.FromSelectedView(selected);

        var target = ActorSpeechHeadTarget.ResolveNewVegasPc14(selected.Records, identity, NpcId, Generation,
            scene, ActorSpeechHeadContext.NonPlayerPreview, TestContext.Current.CancellationToken);

        Assert.Equal(paths[1], target.Source.FilePath);
        Assert.Equal(200, target.Source.Offset);
        Assert.Equal(expected, target.NodeIndex);
        selected.Records.BodyPartData.Clear();
        Assert.Equal("Later", target.NodeName);
        Assert.Equal(20, target.SourceBlockIndex);
    }

    [Theory]
    [InlineData("deleted")]
    [InlineData("ambiguous")]
    [InlineData("wrong-type")]
    [InlineData("clamped")]
    [InlineData("missing")]
    public void InvalidPhysicalWinnerCannotAuthorizeTypedFallback(string failure)
    {
        var input = Create(Body([Part("Head")]));
        var path = Path.GetFullPath("head-master.esm");
        var order = PluginLoadOrder.Create([path], false, _ => []);
        var versions = new List<LoadOrderRecordVersion> { Version(path, NpcId, "NPC_", 80) };
        if (failure != "missing")
        {
            var body = Version(path, 0x1D, failure == "wrong-type" ? "STAT" : "BPTD", 100) with
            {
                Flags = failure == "deleted" ? 0x20u : 0,
                WasClamped = failure == "clamped"
            };
            versions.Add(body);
            if (failure == "ambiguous") { versions.Add(body with { Offset = 101 }); }
        }
        var selected = LoadOrderSelectionView.FromSources(order, LoadOrderRecordIndex.Create(order, versions),
            [(order.Entries[0], input.Records)]);
        AddSkeleton(input.Scene, "Head", 31);

        Assert.Throws<InvalidDataException>(() => ActorSpeechHeadTarget.ResolveNewVegasPc14(input.Records,
            ActorSourceIdentity.FromSelectedView(selected), NpcId, Generation, input.Scene,
            ActorSpeechHeadContext.NonPlayerPreview, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("incomplete")]
    [InlineData("duplicate-slot")]
    [InlineData("invalid-slot")]
    [InlineData("empty-name")]
    [InlineData("no-headtracking")]
    [InlineData("offset")]
    [InlineData("big-endian")]
    public void UnusableSelectedBodyPartsDoNotChooseAnotherTarget(string failure)
    {
        var body = Body([Part("Head")]);
        body = failure switch
        {
            "incomplete" => body with { HasCompleteOrderedParts = false },
            "duplicate-slot" => body with { OrderedParts = [Part("Head"), Part("Other")] },
            "invalid-slot" => body with { OrderedParts = [Part("Head") with { PartType = -1 }] },
            "empty-name" => body with { OrderedParts = [Part("")] },
            "no-headtracking" => body with { OrderedParts = [Part("Head") with { Flags = 0x12 }] },
            "big-endian" => body with { IsBigEndian = true },
            _ => body
        };
        var input = Create(body);
        if (failure == "offset") { input.Records.BodyPartData[0] = body with { Offset = 101 }; }
        AddSkeleton(input.Scene, "Head", 31);

        Assert.Throws<InvalidDataException>(() => Resolve(input));
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("duplicate")]
    [InlineData("display-only")]
    [InlineData("attachment")]
    [InlineData("no-block")]
    public void DestinationRequiresOneOriginalSkeletonLookupName(string failure)
    {
        var input = Create(Body([Part("Head")]));
        if (failure != "missing")
        {
            input.Scene.AddNode("Head", 0, Matrix4x4.Identity, Matrix4x4.Identity,
                failure == "attachment" ? BethesdaViewerNodeRole.Attachment : BethesdaViewerNodeRole.Skeleton,
                failure == "display-only" ? "Other" : "Head", failure == "no-block" ? null : 31);
            if (failure == "duplicate") { AddSkeleton(input.Scene, "HEAD", 32); }
        }
        Assert.Throws<InvalidDataException>(() => Resolve(input));
    }

    [Theory]
    [InlineData(ActorSpeechHeadContext.Unspecified)]
    [InlineData(ActorSpeechHeadContext.RuntimePlayer)]
    internal void UnprovedPlayerAndImplicitPreviewContextsRefuse(ActorSpeechHeadContext context)
    {
        var input = Create(Body([Part("Head")]));
        AddSkeleton(input.Scene, "Head", 31);
        Assert.Throws<NotSupportedException>(() => ActorSpeechHeadTarget.ResolveNewVegasPc14(input.Records,
            input.Identity, NpcId, Generation, input.Scene, context, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Fallout3)]
    public void ForeignGamePartialCaptureAndMissingMasterCannotBorrowTheProfile(BethesdaGame game)
    {
        var input = Create(Body([Part("Head")]), game);
        AddSkeleton(input.Scene, "Head", 31);
        var other = game == BethesdaGame.Fallout3 ? BethesdaGame.FalloutNewVegas : BethesdaGame.Fallout3;
        Assert.Throws<NotSupportedException>(() => Resolve(input with { Records = input.Records with { Game = other } }));
        Assert.Throws<NotSupportedException>(() => Resolve(input with { Identity = input.Identity with { IsPartialCapture = true } }));
        Assert.Throws<NotSupportedException>(() => Resolve(input with { Identity = input.Identity with { Masters = [new("missing.esm", false)] } }));
        Assert.Throws<InvalidDataException>(() => Resolve(input with { Identity = new ActorSourceIdentity() }));
    }

    [Fact]
    public void SceneGenerationAndCancellationRemainBindingBoundaries()
    {
        var input = Create(Body([Part("Head")]));
        AddSkeleton(input.Scene, "Head", 31);
        var target = Resolve(input);
        target.ValidateSource(input.Scene, Generation, TestContext.Current.CancellationToken);
        Assert.Throws<InvalidOperationException>(() => target.ValidateSource(input.Scene, Generation + 1));
        Assert.Throws<InvalidOperationException>(() => target.ValidateSource(Scene(), Generation));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        var error = Assert.Throws<OperationCanceledException>(() => ActorSpeechHeadTarget.ResolveNewVegasPc14(
            input.Records, input.Identity, NpcId, Generation, input.Scene, ActorSpeechHeadContext.NonPlayerPreview, canceled.Token));
        Assert.Equal(canceled.Token, error.CancellationToken);
        Assert.Throws<OperationCanceledException>(() => target.ValidateSource(input.Scene, Generation, canceled.Token));
    }

    private static ActorSpeechHeadTarget Resolve(Input input) => input.Scene.Game == BethesdaGame.Fallout3
        ? ActorSpeechHeadTarget.ResolveFallout3Pc1704(input.Records, input.Identity, NpcId, Generation, input.Scene,
            ActorSpeechHeadContext.NonPlayerPreview, TestContext.Current.CancellationToken)
        : ActorSpeechHeadTarget.ResolveNewVegasPc14(input.Records, input.Identity, NpcId, Generation, input.Scene,
            ActorSpeechHeadContext.NonPlayerPreview, TestContext.Current.CancellationToken);

    private static Input Create(BodyPartDataRecord body, BethesdaGame game = BethesdaGame.FalloutNewVegas)
    {
        var records = Records(body) with { Game = game };
        var path = Path.GetFullPath("head-master.esm");
        var order = PluginLoadOrder.Create([path], false, _ => []);
        var index = LoadOrderRecordIndex.Create(order,
            [Version(path, NpcId, "NPC_", 80), Version(path, 0x1D, "BPTD", 100)]);
        var selected = LoadOrderSelectionView.FromSources(order, index, [(order.Entries[0], records)]);
        return new(selected.Records, ActorSourceIdentity.FromSelectedView(selected), Scene(game));
    }

    private static RecordCollection Records(BodyPartDataRecord body) => new()
    {
        Game = BethesdaGame.FalloutNewVegas,
        Npcs = [new NpcRecord { FormId = NpcId, Offset = 80 }],
        BodyPartData = [body]
    };

    private static BodyPartDataRecord Body(IReadOnlyList<BodyPartDataPart> parts) => new()
    {
        FormId = 0x1D, Offset = 100, OrderedParts = parts, HasCompleteOrderedParts = true
    };

    private static BodyPartDataPart Part(string name) => new("Part", "Different damage node", name, 0x22, 1);
    private static BethesdaViewerScene Scene(BethesdaGame game = BethesdaGame.FalloutNewVegas) => new("Fixture",
        BethesdaViewerScenePurpose.NpcAppearance, new BethesdaViewerBounds(Vector3.Zero, Vector3.One), game);
    private static int AddSkeleton(BethesdaViewerScene scene, string lookup, int block) => scene.AddNode(
        "Display " + block, 0, Matrix4x4.Identity, Matrix4x4.Identity, BethesdaViewerNodeRole.Skeleton, lookup, block);
    private static LoadOrderRecordVersion Version(string path, uint id, string signature, long offset) =>
        new(Path.GetFileName(path), path, id, id, signature, null, 0, offset);
    private sealed record Input(RecordCollection Records, ActorSourceIdentity Identity, BethesdaViewerScene Scene);
}

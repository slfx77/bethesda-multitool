using System.Numerics;
using System.Collections;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Actors.Dialogue;

/// <summary>Exact authored carrier identity and complete-response admission, without a native device or inferred actor.</summary>
public sealed class SkyrimAuthoredSpeechCarrierTests
{
    [Fact]
    public void TwoGenericKindCarriersKeepTheirOwnPoseAndRejectKindOrStaleFrameSelection()
    {
        var (rig, sources) = Rig();
        Assert.Equal(3, rig.GetCarrierParts(0).Count);
        Assert.Equal(2, rig.Parts.Count(part => part.Kind == ActorSpeechPartKind.AuthoredHeadPart));
        Assert.Same(sources[0].NifArray, sources[1].NifArray); // One owned baked source, not repeated whole-file copies.
        var frame = rig.EvaluateForSource(SpeechRigFixture.Sample(("Aah", .5f)), 19,
            TestContext.Current.CancellationToken);
        var left = Binding(rig, rig.Parts[1], sources[1]);
        var right = Binding(rig, rig.Parts[2], sources[2]);
        Assert.Equal(new Vector3(10.5f, 19, 31.5f), left.GetPose(frame)[0]);
        Assert.Equal(new Vector3(40.75f, 48.5f, 62.25f), right.GetPose(frame)[0]);
        Assert.Throws<InvalidOperationException>(() => frame.GetPose(ActorSpeechPartKind.AuthoredHeadPart));
        Assert.False(frame.TryGetPose(ActorSpeechPartKind.AuthoredHeadPart, out _));
        Assert.Throws<InvalidOperationException>(() => left.GetPose(rig.EvaluateForSource(new float[33], 18,
            TestContext.Current.CancellationToken)));
        Assert.Throws<InvalidOperationException>(() => left.GetPose(rig.Evaluate(new float[33],
            TestContext.Current.CancellationToken)));
        Assert.Equal(new Vector3(10, 20, 30), left.GetPose(rig.EvaluateForSource(new float[33], 19,
            TestContext.Current.CancellationToken))[0]);
        Assert.Equal(new Vector3(40.75f, 48.5f, 62.25f), right.GetPose(frame)[0]); // Earlier owned frame is unchanged.
    }

    [Theory]
    [InlineData("case")]
    [InlineData("missing")]
    [InlineData("non-ascii")]
    [InlineData("owner")]
    [InlineData("duplicate-name")]
    [InlineData("wrong-data")]
    [InlineData("orphan")]
    public void ExactNameOwnerAndShapeDataCannotBeReplacedBySimilarTopology(string scenario)
    {
        var names = scenario == "duplicate-name" ? new[] { "HeadExact", "CarrierLeft", "CarrierLeft" }
            : new[] { "HeadExact", "CarrierLeft", "CarrierRight" };
        var nif = BakedNif(names, detachLeft: scenario == "orphan");
        var part = HeadPart(2, scenario switch
        {
            "case" => "carrierleft", "missing" => "Absent", "non-ascii" => "CarriérLeft", _ => "CarrierLeft"
        });
        if (scenario == "owner") part = part with { Owner = part.Owner with { LoadOrderFormId = 99 } };
        var request = Request(part);
        if (scenario == "wrong-data")
        {
            var source = ActorSpeechPartSource.CreateAuthoredBaked(ActorSpeechPartKind.AuthoredHeadPart, nif,
                "original::baked.nif", SkyrimBakedSpeechBindingTests.ExpressionTri(), "original::expression.tri",
                part, 3, 2); // Shape3 owns data4, despite every data block having the same oriented index list.
            Assert.Throws<NotSupportedException>(() => ActorSpeechRig.CreateBakedParts([source],
                TestContext.Current.CancellationToken));
        }
        else
        {
            Assert.Throws<NotSupportedException>(() => ActorSpeechPartPlanner.ResolveBakedCarrier(request, nif,
                TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public void OnlyAnAbsentRaceDefaultStaysInactiveAndItsDeclaredActiveFailureIsNotHidden()
    {
        var nif = BakedNif();
        var inactive = HeadPart(9, "DefaultNotOnThisActor") with { IsRaceDefaultOnly = true };
        Assert.Null(ActorSpeechPartPlanner.ResolveBakedCarrier(Request(inactive), nif,
            TestContext.Current.CancellationToken));
        Assert.Throws<NotSupportedException>(() => ActorSpeechPartPlanner.ResolveBakedCarrier(
            Request(inactive with { IsRaceDefaultOnly = false }), nif, TestContext.Current.CancellationToken));
        var activeDefault = HeadPart(2, "CarrierLeft") with { IsRaceDefaultOnly = true };
        Assert.Equal((3, 4), ActorSpeechPartPlanner.ResolveBakedCarrier(Request(activeDefault), nif,
            TestContext.Current.CancellationToken));
        Assert.Throws<NotSupportedException>(() => ActorSpeechPartPlanner.ResolveBakedCarrier(
            Request(activeDefault) with { TriPath = null }, nif, TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(1)] // Missing BigAah, although Aah is supported.
    [InlineData(16)] // Selected statistical BlinkLeft is not a proved shaped statistical domain.
    public void AdmissionExaminesLateRowsAndRefusesEveryNonzeroUnsupportedTrack(int track)
    {
        var (rig, sources) = Rig(statistical: true);
        var prepared = Preparation(rig, sources);
        var samples = new float[3 * 33];
        samples[0] = .5f;
        var supported = Timeline(samples);
        prepared.ValidateOriginalSkyrimTimeline(supported, TestContext.Current.CancellationToken);
        samples[2 * 33 + track] = .25f; // First two rows remain supported; checking only the first row would pass.
        var failure = Assert.Throws<NotSupportedException>(() => prepared.ValidateOriginalSkyrimTimeline(
            Timeline(samples), TestContext.Current.CancellationToken));
        Assert.Contains("row 2", failure.Message, StringComparison.Ordinal);
        Assert.Contains(LipTimeline.Tracks[track].Name, failure.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(31)]
    [InlineData(32)]
    public void AbsentHeadMorphsAdmitLateRowsWithoutChangingTheFacialPose(int track)
    {
        var (rig, sources) = Rig();
        var prepared = Preparation(rig, sources);
        var samples = new float[3 * 33];
        samples[2 * 33] = .5f;
        samples[2 * 33 + track] = -.375f;
        prepared.ValidateOriginalSkyrimTimeline(Timeline(samples), TestContext.Current.CancellationToken);
        Assert.All(rig.Parts, part => Assert.Equal(ActorSpeechChannelStatus.Missing, part.Channels[track].Status));
        var face = SpeechRigFixture.Sample(("Aah", .5f));
        var baseline = rig.EvaluateForSource(face, 19, TestContext.Current.CancellationToken);
        face[track] = -.75f; // The copied queue target uses the shipped 2.0 default even when no morph carries it.
        var actual = rig.EvaluateForSource(face, 19, TestContext.Current.CancellationToken);
        foreach (var part in rig.Parts)
            Assert.Equal(baseline.GetPose(part).ToArray(), actual.GetPose(part).ToArray());
        Assert.Equal(-.75f, actual.HeadTransformWeights.Span[track - 30]);
        Assert.Empty(actual.UnappliedChannels);
    }

    [Theory]
    [InlineData(30, "HeadPitch")]
    [InlineData(31, "HeadRoll")]
    [InlineData(32, "HeadYaw")]
    public void ExactModdedHeadMorphUsesOneScaledTargetOnItsOwnCarrier(int track, string name)
    {
        var (rig, sources) = Rig(headChannel: name);
        var prepared = Preparation(rig, sources);
        var raw = new float[33]; raw[track] = .25f;
        var timeline = Timeline(raw);
        prepared.ValidateOriginalSkyrimTimeline(timeline, TestContext.Current.CancellationToken);
        Assert.Same(rig.Parts[0], Assert.Single(rig.GetCarrierParts(track)));
        var schedule = LipSpeechSchedule.CreateOriginalSkyrim(timeline, 0f, TestContext.Current.CancellationToken);
        var weights = Enumerable.Range(0, 33).Select(channel => schedule.GetKeyframeTarget(1, channel)).ToArray();
        var frame = rig.EvaluateForSource(weights, 19, TestContext.Current.CancellationToken);
        // Baked(0,0,0) + raw .25 * engine 2.0 * TRI .25 * packed(2,-4,6).
        Assert.Equal(new Vector3(.25f, -.5f, .75f), prepared.Bindings[0].GetPose(frame)[0]);
        Assert.Equal(new Vector3(10, 20, 30), prepared.Bindings[1].GetPose(frame)[0]);
        Assert.Equal(new Vector3(40, 50, 60), prepared.Bindings[2].GetPose(frame)[0]);
        Assert.Equal(.25f, timeline.GetValue(0, track));
        Assert.Equal(.5f, frame.HeadTransformWeights.Span[track - 30]);
        Assert.Null(prepared.HeadTarget); // Named vertex morphs do not invent a head-bone target.
    }

    [Theory]
    [InlineData("ambiguous")]
    [InlineData("statistical")]
    [InlineData("unattached")]
    public void UnsupportedOrUnattachedModdedHeadMorphStillRefusesPlayback(string failure)
    {
        var (rig, sources) = failure == "statistical"
            ? Rig(statisticalChannel: "HeadPitch")
            : Rig(conflicting: failure == "ambiguous", headChannel: "HeadPitch", headCarrier: failure == "unattached" ? 2 : 0);
        var prepared = Preparation(rig, sources, omitRight: failure == "unattached");
        var samples = new float[3 * 33]; samples[2 * 33 + 30] = .25f;
        Assert.Throws<NotSupportedException>(() => prepared.ValidateOriginalSkyrimTimeline(Timeline(samples),
            TestContext.Current.CancellationToken));
        if (failure != "unattached")
            Assert.Equal(failure == "ambiguous" ? ActorSpeechChannelStatus.Ambiguous
                : ActorSpeechChannelStatus.StatisticalDomainUnsupported, rig.Parts[0].Channels[30].Status);
    }

    [Fact]
    public void AnotherGameCannotAdmitOriginalLeHeadPolicyThroughABakedRig()
    {
        var (rig, sources) = Rig();
        var prepared = Preparation(rig, sources, game: BethesdaGame.FalloutNewVegas);
        var samples = new float[33]; samples[30] = .25f;
        Assert.Throws<NotSupportedException>(() => prepared.ValidateOriginalSkyrimTimeline(Timeline(samples),
            TestContext.Current.CancellationToken));
    }

    [Fact]
    public void EveryMappedCarrierMustHaveAnAttachedDestinationEvenWhenAnotherPartCarriesTheSameChannel()
    {
        var (rig, sources) = Rig();
        var prepared = Preparation(rig, sources, omitRight: true);
        var samples = new float[33]; samples[0] = 1;
        Assert.Throws<NotSupportedException>(() => prepared.ValidateOriginalSkyrimTimeline(Timeline(samples),
            TestContext.Current.CancellationToken));
        Assert.Contains(0, prepared.UnsupportedFacialChannels);
        Assert.Equal(2, prepared.Bindings.Count); // Head and left remain; right is not aliased to left's generic kind.
    }

    [Fact]
    public void AnAmbiguousStatisticalCarrierCannotHideBehindAnotherMappedCarrier()
    {
        var (rig, sources) = Rig(conflicting: true);
        Assert.Equal(2, rig.GetCarrierParts(0).Count); // The two other carriers still map Aah.
        var prepared = Preparation(rig, sources);
        var samples = new float[33]; samples[0] = .5f;
        Assert.Throws<NotSupportedException>(() => prepared.ValidateOriginalSkyrimTimeline(Timeline(samples),
            TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("voice")]
    [InlineData("plugin")]
    [InlineData("info")]
    [InlineData("response")]
    [InlineData("speaker")]
    public void AResolvedVoiceBucketCannotReplaceTheSelectedInfoResponseAndSpeaker(string scenario)
    {
        var candidate = new DialogueAudioCandidate("Skyrim.esm", "FemaleEvenToned", 0x1234, 1,
            new GameFileEntry("sound/voice/skyrim.esm/FemaleEvenToned/topic_00001234_1.fuz", 20, "original-voices.bsa"), []);
        var response = new DialogueAudioIdentity("Skyrim.esm", 0x1234, 1);
        ActorSpeechScenePreparation.ValidateOriginalSkyrimVoice(candidate, response, 0xA2C8E, 0xA2C8E, "FemaleEvenToned");
        var wrong = scenario switch
        {
            "voice" => candidate with { VoiceType = "MaleCommonerAccented" },
            "plugin" => candidate with { Plugin = "Other.esp" },
            "info" => candidate with { OriginalInfoFormId = 0x1235 },
            "response" => candidate with { ResponseNumber = 2 },
            _ => candidate
        };
        Assert.Throws<NotSupportedException>(() => ActorSpeechScenePreparation.ValidateOriginalSkyrimVoice(wrong,
            response, scenario == "speaker" ? 0x99u : 0xA2C8Eu, 0xA2C8E, "FemaleEvenToned"));
    }

    [Fact]
    public void SourceCountAggregateBytesAndCancellationAreAdmittedBeforeCarrierAllocation()
    {
        var (_, sources) = Rig();
        var tooMany = new OversizedSources();
        Assert.Throws<NotSupportedException>(() => ActorSpeechRig.CreateBakedParts(tooMany,
            TestContext.Current.CancellationToken));
        Assert.Equal(134217728L, ActorSpeechRig.ChargeAuthoredBytes(134217727, 1));
        Assert.Throws<NotSupportedException>(() => ActorSpeechRig.ChargeAuthoredBytes(134217728, 1));
        Assert.Throws<NotSupportedException>(() => ActorSpeechRig.ChargeAuthoredBytes(long.MaxValue, 1));
        var canceled = new CancellationToken(true);
        var error = Assert.Throws<OperationCanceledException>(() => ActorSpeechRig.CreateBakedParts(tooMany, canceled));
        Assert.Equal(canceled, error.CancellationToken); // Cancellation wins before even the count refusal.
        var prepared = Preparation(ActorSpeechRig.CreateBakedParts(sources), sources);
        Assert.Throws<OperationCanceledException>(() => prepared.ValidateOriginalSkyrimTimeline(Timeline(new float[33]), canceled));
    }

    [Fact]
    public void RawNpcVoiceAndNonAsciiEdidStayObservableAfterFormIdRebasing()
    {
        byte[] voice = [0xDD, 0x3A, 0x01, 0x01];
        var npc = EsmTestRecordBuilder.BuildRecordWithSubrecordsLE("NPC_", 0x01000800, ("VTCK", voice));
        var hdpt = EsmTestRecordBuilder.BuildRecordWithSubrecordsLE("HDPT", 0x01000900,
            ("EDID", new byte[] { (byte)'N', 0xE9, 0 }));
        var bytes = npc.Concat(hdpt).ToArray();
        DetectedMainRecord[] records =
        [
            new("NPC_", (uint)(npc.Length - 24), 0, 0x01000800, 0, false) { HeaderSize = 24 },
            new("HDPT", (uint)(hdpt.Length - 24), 0, 0x01000900, npc.Length, false) { HeaderSize = 24 }
        ];
        var index = NpcAppearanceIndexBuilder.Build(new ByteArrayMemoryAccessor(bytes), bytes.LongLength, records,
            false, BethesdaGame.Skyrim, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(0x01013ADDu, index.Npcs[0x01000800].VoiceTypeFormId);
        Assert.True(index.HeadParts[0x01000900].HasNonAsciiEditorId);
        var selected = new NpcAppearanceIndex { Game = BethesdaGame.Skyrim };
        NpcAppearanceSelection.Append(selected, index, id => id + 0x02000000);
        Assert.Equal(0x03013ADDu, selected.Npcs[0x03000800].VoiceTypeFormId);
        Assert.True(selected.HeadParts[0x03000900].HasNonAsciiEditorId); // ASCII '?' decoding cannot legitimize a different child.
    }

    [Fact]
    public void SelectedVoiceUsesTheActualWinningNpcVtckAndVtypRatherThanTheVoiceDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "bmt-authored-voice-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "Skyrim.esm");
            // TES4 HEDR 1.7, two records; original little-endian 24-byte framing.
            byte[] hedr = [0x9A, 0x99, 0xD9, 0x3F, 2, 0, 0, 0, 0, 9, 0, 0];
            var header = EsmTestRecordBuilder.BuildRecordWithSubrecordsLE("TES4", 0, ("HEDR", hedr));
            var npc = EsmTestRecordBuilder.BuildRecordWithSubrecordsLE("NPC_", 0x800,
                ("VTCK", new byte[] { 1, 8, 0, 0 }));
            var voice = EsmTestRecordBuilder.BuildRecordWithSubrecordsLE("VTYP", 0x801,
                ("EDID", EsmTestRecordBuilder.NullTermString("FemaleVoiceExact")));
            var bytes = header.Concat(npc).Concat(voice).ToArray();
            File.WriteAllBytes(path, bytes);
            var order = PluginLoadOrder.Create([path], false, _ => []);
            var scan = EsmDescriptorScanner.Scan(bytes).ScanResult;
            var records = new RecordCollection { Game = BethesdaGame.Skyrim,
                FormIdToEditorId = new() { [0x801] = "FemaleVoiceExact" } };
            var selection = LoadOrderSelectionView.FromParsedSources(order, [(order.Entries[0], records, scan)]);
            var resolver = NpcAppearanceResolver.Build(order, selection.Index, TestContext.Current.CancellationToken);
            Assert.Equal("FemaleVoiceExact", resolver.GetOriginalSkyrimSpeechVoice(0x800, selection));
            Assert.Throws<NotSupportedException>(() => resolver.GetOriginalSkyrimSpeechVoice(0x999, selection));
            selection.Records.FormIdToEditorId.Remove(0x801);
            Assert.Throws<NotSupportedException>(() => resolver.GetOriginalSkyrimSpeechVoice(0x800, selection));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private sealed class OversizedSources : IReadOnlyList<ActorSpeechPartSource>
    {
        public int Count => 65;
        public ActorSpeechPartSource this[int index] => throw new InvalidOperationException("Count must be refused before reading a source.");
        public IEnumerator<ActorSpeechPartSource> GetEnumerator() => throw new InvalidOperationException("No oversized source traversal.");
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private static (ActorSpeechRig Rig, ActorSpeechPartSource[] Sources) Rig(bool statistical = false, bool conflicting = false,
        string? headChannel = null, int headCarrier = 0, string? statisticalChannel = null)
    {
        var nif = BakedNif();
        var names = new[] { "HeadExact", "CarrierLeft", "CarrierRight" };
        var sources = names.Select((name, index) => ActorSpeechPartSource.CreateAuthoredBaked(
            index == 0 ? ActorSpeechPartKind.Head : ActorSpeechPartKind.AuthoredHeadPart, nif, "original::baked.nif",
            SkyrimBakedSpeechBindingTests.ExpressionTri(speechStatistical: statistical, conflictingStatistical: conflicting && index == 0,
                scale: (index + 1) * .25f, differentialChannel: index == headCarrier ? headChannel ?? "Aah" : "Aah",
                statisticalChannel: index == 0 ? statisticalChannel : null),
            $"original::expression-{index}.tri", HeadPart((uint)(index + 1), name), 1 + index * 2, 2 + index * 2)).ToArray();
        return (ActorSpeechRig.CreateBakedParts(sources, TestContext.Current.CancellationToken), sources);
    }

    private static ActorSpeechGeometryBinding Binding(ActorSpeechRig rig, ActorSpeechPart part, ActorSpeechPartSource source) =>
        ActorSpeechGeometryBinding.Create(rig, 19, part, source.NifArray, source.NifLocator, source.ShapeBlockIndex!.Value,
            part.RestPose.Span, [0, 1, 2], [0, 1, 2], TestContext.Current.CancellationToken);

    private static ActorSpeechScenePreparation Preparation(ActorSpeechRig rig, ActorSpeechPartSource[] sources, bool omitRight = false,
        BethesdaGame game = BethesdaGame.Skyrim)
    {
        var scene = new BethesdaViewerScene("literal authored carriers", BethesdaViewerScenePurpose.NpcAppearance,
            game: game);
        for (var index = 0; index < (omitRight ? 2 : 3); index++)
        {
            var part = rig.Parts[index];
            scene.MeshParts.Add(new BethesdaViewerMeshPart
            {
                Name = "display label is not identity", NodeIndex = 0,
                Submesh = new RenderableSubmesh
                {
                    Positions = part.RestPose.ToArray().SelectMany(value => new[] { value.X, value.Y, value.Z }).ToArray(),
                    Triangles = [0, 1, 2], SourceNifPath = "meshes/baked.nif", SourceBlockIndex = 1 + index * 2
                },
                Skin = new BethesdaViewerSkinBinding
                {
                    JointNodeIndices = [0], InverseBindMatrices = [Matrix4x4.Identity],
                    PerVertexInfluences = [[(0, 1f)], [(0, 1f)], [(0, 1f)]]
                }
            });
        }
        return ActorSpeechScenePreparation.Create(scene, rig, 19, sources.Select(source =>
            new ActorSpeechSceneSource("meshes/baked.nif", source)).ToArray(), new ActorSpeechSceneCapture(), [],
            TestContext.Current.CancellationToken);
    }

    private static LipTimeline Timeline(float[] samples) => new((uint)(28 + samples.Length * 4), samples.Length * 4,
        samples.Length / 33, -3, (float[])samples.Clone(), flags: 0x0D);

    private static NpcHeadPartSource HeadPart(uint id, string name) => new(id,
        new AssetRecordOwner("Selected", "HDPT", id, id, "Skyrim.esm", "original-master", 456 + id, 0),
        new HdptScanEntry { EditorId = name, PartType = id == 1 ? SkyrimHeadPartType.Face : SkyrimHeadPartType.Misc,
            Morphs = [new(1, $"expression-{id - 1}.tri")] }, "meshes/base-decoy.nif");

    private static ActorSpeechPartRequest Request(NpcHeadPartSource source) =>
        new(ActorSpeechPartKind.AuthoredHeadPart, "meshes/baked.nif", "meshes/expression.tri") { HeadPart = source };

    /// <summary>Literal original-LE NiNode/three NiTriShape+NiTriShapeData pairs. All index lists agree, but names,
    /// data owners and baked neutral coordinates distinguish the carriers; no production NIF writer is used.</summary>
    private static byte[] BakedNif(string[]? names = null, bool detachLeft = false)
    {
        names ??= ["HeadExact", "CarrierLeft", "CarrierRight"];
        var builder = new NifTestFileBuilder(false, 83, 12);
        var root = builder.AddString("Root");
        var labels = names.Select(builder.AddString).ToArray();
        builder.AddBlock("NiNode", writer =>
        {
            NifTestBlockLayouts.ObjectNet(writer, root);
            Av(writer);
            NifTestBlockLayouts.NodeTail(writer, detachLeft ? [1, 5] : [1, 3, 5]);
        });
        Vector3[] neutral = [Vector3.Zero, new(10, 20, 30), new(40, 50, 60)];
        for (var index = 0; index < 3; index++)
        {
            var selected = index;
            builder.AddBlock("NiTriShape", writer =>
            {
                NifTestBlockLayouts.ObjectNet(writer, labels[selected]);
                Av(writer);
                writer.Ref(2 + selected * 2).Ref(-1).U32(0).I32(-1).Bool(false).Ref(-1).Ref(-1);
            });
            builder.AddBlock("NiTriShapeData", writer =>
            {
                var v = neutral[selected];
                writer.I32(0).U16(3).U8(0).U8(0).Bool(true)
                    .F32s(v.X, v.Y, v.Z, v.X + 2, v.Y, v.Z, v.X, v.Y + 3, v.Z);
                writer.U16(0).U32(0).Bool(false).F32s(v.X, v.Y, v.Z, 4).Bool(false).U16(0x4000).Ref(-1);
                NifTestBlockLayouts.TriShapeDataTail(writer, [0, 1, 2]);
            });
        }
        return builder.Build();

        static void Av(NifTestBlockWriter writer) => writer.U32(0x0E).F32s(0, 0, 0)
            .F32s(NifTestBlockLayouts.Identity).F32(1).Ref(-1);
    }
}

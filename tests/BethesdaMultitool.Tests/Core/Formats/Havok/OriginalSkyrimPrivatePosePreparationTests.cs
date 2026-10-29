// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Havok;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Independent time and ownership oracles for a private character's frozen startup pose.</summary>
public sealed class OriginalSkyrimPrivatePosePreparationTests
{
    private const string RigPath = "meshes/weapons/test/rig.hkx";
    private const string GraphPath = "meshes/weapons/test/graph.hkx";
    private const string ClipPath = "meshes/weapons/test/draw.hkx";

    /// <summary>A literal linear translation distinguishes normalized crop-relative sampling from time zero or uncropped time.</summary>
    [Theory]
    [InlineData(0, 0, 0, 0)]
    [InlineData(1, 1, 0, 10)]
    [InlineData(1, 1, .25f, 15)]
    [InlineData(1, 1, 1, 30)]
    [InlineData(3, 2, .75f, 30)]
    [InlineData(4, 0, 1, 40)]
    public void SamplesFrozenFractionAndPreservesDifferentBindingName(float start, float end, float fraction, float expectedX)
    {
        var sources = Sources(Clip() with
        {
            CropStartAmountLocalTime = start, CropEndAmountLocalTime = end, UserControlledTimeFraction = fraction
        });
        var result = Prepare(Project(), sources);
        Assert.Equal(expectedX, Assert.Single(result.Transforms).Translation.X, .0001f);
        Assert.Equal("exp_Bow_MidBone", Assert.Single(result.BaseAnimation.AnimationBindings).OriginalSkeletonName);
        Assert.Equal("Bow_MidBone", Assert.Single(result.Skeleton.Skeletons).Name);
        Assert.Same(sources[RigPath], result.Skeleton);
        Assert.Same(sources[ClipPath], result.BaseAnimation);
        Assert.Empty(result.Floats);
        Assert.Null(result.PreparedPlayback);
        Assert.Contains("Private character inputs are frozen", result.PlaybackUnavailableReason, StringComparison.Ordinal);
    }

    /// <summary>Private mode one retains the existing crop-start sample and does not use its irrelevant fraction.</summary>
    [Fact]
    public void PrivateLoopingClipKeepsExistingInitialTime()
    {
        var result = Prepare(Project(), Sources(Clip() with
        {
            Mode = 1, CropStartAmountLocalTime = 1, CropEndAmountLocalTime = 1, UserControlledTimeFraction = .75f
        }));
        Assert.Equal(10f, Assert.Single(result.Transforms).Translation.X, .0001f);
        Assert.Null(result.PreparedPlayback);
    }

    /// <summary>No actor variables are required, and the private graph's stored selector input remains authoritative.</summary>
    [Fact]
    public void PreservesAuthoredPrivateVariablesWithoutActorOverrides()
    {
        var sources = Sources(Clip());
        var graph = sources[GraphPath];
        sources[GraphPath] = graph with
        {
            Objects = [.. graph.Objects, Object(100, "hkbManualSelectorGenerator")],
            BehaviorGraphs = [graph.BehaviorGraphs[0] with { RootGenerator = A(100) }],
            BehaviorGraphData = [graph.BehaviorGraphData[0] with { VariableInfos = [new(0, 0, 3)] }],
            BehaviorGraphStrings = [graph.BehaviorGraphStrings[0] with { VariableNames = ["privateChoice"] }],
            VariableValueSets = [new(A(40), [1], [], [])],
            ManualSelectors = [new(A(100), A(500), "private selection", [A(999), A(300)], 0)],
            VariableBindingSets = [new(A(500), [new("selectedGeneratorIndex", 0, -1, 0)], -1)]
        };
        Assert.Equal(0f, Assert.Single(Prepare(Project(), sources).Transforms).Translation.X);
    }

    /// <summary>Activation does not silently clamp authored fractions, and this bounded profile refuses invalid inputs.</summary>
    [Theory]
    [InlineData(-.1f)]
    [InlineData(1.1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void RejectsUnqualifiedFractions(float fraction) => Assert.Throws<NotSupportedException>(() =>
        Prepare(Project(), Sources(Clip() with { UserControlledTimeFraction = fraction })));

    /// <summary>Finite source bounds are checked before sampling the fixed time.</summary>
    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, -1)]
    [InlineData(5, 0)]
    [InlineData(0, 5)]
    [InlineData(float.NaN, 0)]
    [InlineData(0, float.PositiveInfinity)]
    public void RejectsInvalidCropBounds(float start, float end) => Assert.Throws<NotSupportedException>(() =>
        Prepare(Project(), Sources(Clip() with { CropStartAmountLocalTime = start, CropEndAmountLocalTime = end })));

    /// <summary>Name-independent private binding requires all of its explicit source and track guards.</summary>
    [Theory]
    [InlineData("mapper")]
    [InlineData("null-mapper")]
    [InlineData("mapped-tracks")]
    [InlineData("float-map")]
    [InlineData("float-tracks")]
    [InlineData("additive")]
    [InlineData("partial")]
    [InlineData("motion")]
    public void RejectsUnqualifiedPrivateLayouts(string change)
    {
        var project = Project();
        var sources = Sources(Clip());
        var source = sources[ClipPath];
        var binding = source.AnimationBindings[0];
        var animation = source.SplineAnimations[0];
        if (change is "mapper" or "null-mapper")
            project = project with { CharacterFile = project.CharacterFile with
            {
                CharacterStrings = [project.CharacterFile.CharacterStrings[0] with
                    { RetargetingSkeletonMapperFilenames = [change == "mapper" ? "mapper.hkx" : null] }]
            } };
        else
            sources[ClipPath] = source with
            {
                AnimationBindings = [change switch
                {
                    "mapped-tracks" => binding with { TransformTrackToBoneIndices = [0] },
                    "float-map" => binding with { FloatTrackToFloatSlotIndices = [0] },
                    "additive" => binding with { BlendHint = 1 },
                    _ => binding
                }],
                SplineAnimations = [change switch
                {
                    "float-tracks" => animation with { FloatTrackCount = 1 },
                    "partial" => animation with { TransformTrackCount = 2 },
                    "motion" => animation with { ExtractedMotion = A(900) },
                    _ => animation
                }]
            };
        Assert.Throws<NotSupportedException>(() => Prepare(project, sources));
    }

    /// <summary>The project-owned rig must identify one skeleton rather than choosing by name, prefix or source order.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RejectsMissingOrAmbiguousPrivateRig(bool duplicate)
    {
        var sources = Sources(Clip());
        var rig = sources[RigPath];
        sources[RigPath] = rig with { Skeletons = duplicate ? [rig.Skeletons[0], rig.Skeletons[0] with { Address = A(20) }] : [] };
        Assert.Throws<InvalidDataException>(() => Prepare(Project(), sources));
    }

    /// <summary>The actor entry point still requires its exact binding name and does not acquire private mode-two admission.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PreservesActorOnlyAdmission(bool modeTwo)
    {
        var sources = Sources(Clip() with { Mode = modeTwo ? (byte)2 : (byte)1 });
        var graph = sources[GraphPath];
        sources[GraphPath] = graph with
        {
            BehaviorGraphData = [graph.BehaviorGraphData[0] with
                { VariableInfos = [.. Enumerable.Range(0, 9).Select(index => new Havok2010VariableInfo(0, 0, (sbyte)(index == 8 ? 4 : 3)))] }],
            BehaviorGraphStrings = [graph.BehaviorGraphStrings[0] with { VariableNames =
                ["i1stPerson", "currentDefaultState", "iDrunkVariable", "iSyncIdleLocomotion", "iIsInSneak",
                    "iSyncTurnState", "iRightHandType", "iLeftHandType", "weapAdj"] }],
            VariableValueSets = [new(A(40), [0, 0, 0, 0, 0, 0, 0, 0, 0], [], [])]
        };
        void Actor() => OriginalSkyrimInitialPosePreparation.Prepare(Project(), path => sources[path], 0, 0, 0,
            TestContext.Current.CancellationToken);
        if (modeTwo) Assert.Throws<NotSupportedException>(Actor);
        else Assert.Throws<InvalidDataException>(Actor);
    }

    /// <summary>Each owned source contributes to the resulting identity, including the project and selected private character.</summary>
    [Theory]
    [InlineData("project")]
    [InlineData("character")]
    [InlineData(RigPath)]
    [InlineData(GraphPath)]
    [InlineData(ClipPath)]
    public void DigestIncludesEveryConsumedSource(string changed)
    {
        var project = Project();
        var sources = Sources(Clip());
        var original = Prepare(project, sources).SourceDigest;
        if (changed == "project") project = project with { ProjectFile = Changed(project.ProjectFile) };
        else if (changed == "character") project = project with { CharacterFile = Changed(project.CharacterFile) };
        else sources[changed] = Changed(sources[changed]);
        Assert.NotEqual(original, Prepare(project, sources).SourceDigest);
    }

    /// <summary>Reader failure and preexisting cancellation propagate instead of producing a fallback pose.</summary>
    [Fact]
    public void PreservesReadFailureAndCancellation()
    {
        var failure = new IOException("selected source unavailable");
        Assert.Same(failure, Assert.Throws<IOException>(() => OriginalSkyrimInitialPosePreparation.PreparePrivate(
            Project(), _ => throw failure, TestContext.Current.CancellationToken)));
        Assert.Throws<OperationCanceledException>(() => OriginalSkyrimInitialPosePreparation.PreparePrivate(
            Project(), _ => throw new InvalidOperationException("Canceled preparation must not read"), new CancellationToken(true)));
    }

    /// <summary>An independently relocated array proves the new typed mapper inventory reads offset0x44, including null entries.</summary>
    [Fact]
    public void ReaderRetainsAuthoredMapperFilenames()
    {
        var fixture = Havok2010ProjectFixture.Character(names: ["mapper.hkx", null]);
        var original = Havok2010ProjectFixture.StringObject + 0x20;
        var mapper = Havok2010ProjectFixture.StringObject + 0x44;
        fixture.Bytes.AsSpan(fixture.DataStart + original, 12).CopyTo(fixture.Bytes.AsSpan(fixture.DataStart + mapper, 12));
        fixture.Bytes.AsSpan(fixture.DataStart + original, 12).Clear();
        Havok2010ProjectFixture.Put(fixture.Bytes, fixture.PointerFixups[original], (uint)mapper);
        var strings = Assert.Single(Havok2010PackfileReader.Read(fixture.Bytes).CharacterStrings);
        Assert.Empty(strings.AnimationNames);
        Assert.Equal(new string?[] { "mapper.hkx", null }, strings.RetargetingSkeletonMapperFilenames);
    }

    private static OriginalSkyrimInitialPose Prepare(Havok2010CharacterProject project,
        Dictionary<string, Havok2010Packfile> sources) =>
        OriginalSkyrimInitialPosePreparation.PreparePrivate(project, path => sources[path], TestContext.Current.CancellationToken);

    private static Havok2010CharacterProject Project()
    {
        var character = Pack(2) with
        {
            Objects = [Object(10, "hkbCharacterData")],
            NamedVariants = [new("character", "hkbCharacterData", A(10))],
            Characters = [new(A(10), A(20)) { CharacterPropertyValues = A(30) }],
            CharacterStrings = [new(A(20), ["draw.hkx"], [], "private", "rig.hkx", null, "graph.hkx")],
            VariableValueSets = [new(A(30), [], [], [])]
        };
        return new("meshes/weapons/test/project.hkx", "meshes/weapons/test/character.hkx", RigPath, GraphPath,
            Pack(1), character, [new(0, "draw.hkx", ClipPath)], []);
    }

    private static Dictionary<string, Havok2010Packfile> Sources(Havok2010ClipGenerator clip) => new(StringComparer.OrdinalIgnoreCase)
    {
        [RigPath] = Pack(3) with { Skeletons = [new(A(10), "Bow_MidBone", [-1], [new("Bow_MidBone", false)],
            [new(Vector3.Zero, 0, Quaternion.Identity, Vector3.One, 0)], [], [], [])] },
        [GraphPath] = Pack(4) with
        {
            Objects = [Object(10, "hkbBehaviorGraph"), Object(300, "hkbClipGenerator")],
            NamedVariants = [new("graph", "hkbBehaviorGraph", A(10))],
            BehaviorGraphs = [new(A(10), null, "graph", 0, A(300), A(20))],
            BehaviorGraphData = [new(A(20), [], A(40), A(30))],
            BehaviorGraphStrings = [new(A(30), [], [], [], [])],
            VariableValueSets = [new(A(40), [], [], [])],
            ClipGenerators = [clip]
        },
        [ClipPath] = Animation()
    };

    /// <summary>Literal degree-one translation controls define X=10t over four seconds independently of production serialization.</summary>
    private static Havok2010Packfile Animation()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(new byte[] { 0x45, 0x10, 0, 0 });
        writer.Write((ushort)1); writer.Write((byte)1); writer.Write(new byte[] { 0, 0, 2, 2 });
        while (stream.Position % 4 != 0) writer.Write((byte)0);
        writer.Write(0f); writer.Write(40f);
        writer.Write((ushort)0); writer.Write(ushort.MaxValue);
        while (stream.Position % 4 != 0) writer.Write((byte)0);
        var bytes = stream.ToArray().ToImmutableArray();
        var animation = new Havok2010SplineAnimation(A(100), 5, 4, 1, 0, null, [], 3, 1, 3, 4,
            4, .25f, 2, [0], [], [], [], bytes, 0);
        return Pack(5) with { SourceBytes = bytes, SplineAnimations = [animation],
            AnimationBindings = [new(A(200), "exp_Bow_MidBone", A(100), [], [], 0)] };
    }

    private static Havok2010ClipGenerator Clip() => new(A(300), null, "draw", "draw.hkx", null, 0, 0, 0, 1, 0, 0, -1, 2, 0);
    private static Havok2010Packfile Changed(Havok2010Packfile file) => file with { SourceBytes = file.SourceBytes.Add(99) };
    private static Havok2010Object Object(int offset, string name) => new(A(offset), name, 0);
    private static Havok2010Address A(int offset) => new(2, offset);
    private static Havok2010Packfile Pack(byte identity) => new([identity], [], [], [], default, [], [], [], [], []);
}

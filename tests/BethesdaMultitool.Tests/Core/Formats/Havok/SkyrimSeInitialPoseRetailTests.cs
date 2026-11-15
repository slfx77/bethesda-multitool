// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Havok;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Checks exact SSE actor sources, initial poses and owned preview across the qualified frozen idle request.</summary>
/// <remarks>Reads installed originals, never inspection copies. This does not claim actual game movement or event-response parity.</remarks>
[Trait("Category", BucketBTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class SkyrimSeInitialPoseRetailTests
{
    private const string Directory = "meshes/actors/character/";
    private const string ProjectPath = Directory + "defaultfemale.hkx";
    private const string CharacterPath = Directory + "characters female/defaultfemale.hkx";
    private const string RigPath = Directory + "character assets female/skeleton_female.hkx";
    private const string RootPath = Directory + "behaviors/0_master.hkx";
    private const string IdlePath = Directory + "animations/female/mt_idle.hkx";
    private const string MaleProjectPath = Directory + "defaultmale.hkx";
    private const string MaleCharacterPath = Directory + "characters/defaultmale.hkx";
    private const string MaleRigPath = Directory + "character assets/skeleton.hkx";
    private const string MaleIdlePath = Directory + "animations/male/mt_idle.hkx";
    private const string MaleOffsetPath = Directory + "animations/male/weaponadjustment.hkx";
    private const string SkinnyPath = Directory + "animations/mt_idle_skinny.hkx";
    private const string MuscularPath = Directory + "animations/mt_idlemuscularoffset.hkx";
    private static readonly short[] SkinnyBones = [27, 44, 28, 29, 38, 30, 45, 31, 32, 39];
    private static readonly short[] MuscularBones = [44, 28, 29, 38, 45, 31, 32, 39];
    private static readonly int[] _continuationCheckpoints = [16, 228, 229, 286, 287, 292, 293, 320];

    /// <summary>Requires explicit opt-in before resolving or opening original game archives.</summary>
    public SkyrimSeInitialPoseRetailTests() => BucketBTestGuard.SkipUnlessEnabled();

    /// <summary>Retains the authored shield and weapon layers, then advances owned sources across the qualified frozen idle request.</summary>
    /// <param name="male">The authored animation project, independently of the actor geometry sex.</param>
    /// <param name="adjustment">The complete admitted weapon-adjustment interval, including an interior point.</param>
    [Theory]
    [InlineData(false, 0f)]
    [InlineData(false, .25f)]
    [InlineData(false, 1f)]
    [InlineData(true, 0f)]
    [InlineData(true, .25f)]
    [InlineData(true, 1f)]
    public void OriginalSwordShieldProducesAnOwnedFrozenPreview(bool male, float adjustment)
    {
        var token = TestContext.Current.CancellationToken;
        var expected = male ? ExpectedMaleSources(adjustment) : ExpectedSources();
        var selectedProject = male ? MaleProjectPath : ProjectPath;
        var selectedRig = male ? MaleRigPath : RigPath;
        var selectedIdle = male ? MaleIdlePath : IdlePath;
        var selectedOffset = male ? MaleOffsetPath : Directory + "animations/female/weaponadjustment.hkx";
        var files = new Dictionary<string, Havok2010Packfile>(StringComparer.OrdinalIgnoreCase);
        var buffers = new List<byte[]>();
        OriginalSkyrimInitialPose pose;
        using (var meshes = OpenOriginalArchive())
        {
            var project = Havok2010CharacterProjectResolver.Resolve(meshes.Selection, selectedProject, token);
            files.Add(project.ProjectPath, project.ProjectFile);
            files.Add(project.CharacterPath, project.CharacterFile);
            AssertSource(project.ProjectPath, project.ProjectFile, expected);
            AssertSource(project.CharacterPath, project.CharacterFile, expected);
            Assert.Equal(selectedRig, project.RigPath, ignoreCase: true);
            Assert.Equal(RootPath, project.BehaviorPath, ignoreCase: true);
            Assert.Equal(selectedIdle, project.ResolveAnimationPath(@"Animations\male\MT_Idle.HKX"), ignoreCase: true);
            Assert.Equal(selectedOffset,
                project.ResolveAnimationPath(@"Animations\male\weaponAdjustment.hkx"), ignoreCase: true);
            Havok2010Packfile Read(string path)
            {
                var selected = meshes.Selection.Read(path, 64 * 1024 * 1024, token);
                Assert.Equal(AssetSelectionStatus.Selected, selected.Receipt.Status);
                var bytes = Assert.IsType<byte[]>(selected.Value);
                Assert.EndsWith("Skyrim - Animations.bsa", selected.Receipt.Selected!.SourcePath,
                    StringComparison.OrdinalIgnoreCase);
                buffers.Add(bytes);
                var file = Havok2010PackfileReader.Read(bytes, token);
                AssertSource(path, file, expected);
                Assert.True(files.TryAdd(path, file), $"Source was acquired more than once: {path}");
                return file;
            }

            pose = OriginalSkyrimInitialPosePreparation.Prepare(project, Read, adjustment, 1, 10, token);
            Assert.Equal(expected.Keys.Order(StringComparer.OrdinalIgnoreCase),
                files.Keys.Order(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
            AssertShieldMask(project, files[RootPath]);
            AssertOriginalClip(files[selectedIdle], 99, 4, 275, male ? 24816 : 24096,
                male ? "a8144195d3d4f01059fcc601ebd18ce257900f7019e9c2e50a6df92c1f0ce298"
                    : "04ec0ca6efe8c6e3bed2561db11a387ca37beabaa50991556e94a083111d2fac");
            AssertOriginalClip(files[Directory + "animations/shd_blockidle.hkx"], 99, 4, 270, 16304,
                "3063785c35bcc18b52b0f9c99760df07d051b49122689d7ba202246e839e19a7");
            var offset = files[selectedOffset];
            AssertOriginalClip(offset, 7, 0, 101, 544,
                male ? "2ce32762d4dba81b0eff5bcadff5211653b13c8805692f5adac975d70da8282e"
                    : "e4c2ffb95ab613aaec0f75ebc2647ef3e2b005fb8b011868f8ba5e2c487104b5");
            Assert.Equal(new short[] { 60, 61, 62, 63, 64, 65, 66 },
                Assert.Single(offset.AnimationBindings).TransformTrackToBoneIndices);
            if (male)
            {
                AssertMaleBodyMorph(project, files, pose, adjustment);
            }
            else
            {
                var other = OriginalSkyrimInitialPosePreparation.Prepare(project, path => files[path],
                    adjustment == 0 ? 1 : 0, 1, 10, token);
                Assert.True(pose.Transforms.Skip(60).Take(7).Zip(other.Transforms.Skip(60).Take(7))
                    .Any(pair => pair.First != pair.Second), "The authored weapon-adjustment input must affect its mapped bones.");
                Assert.Equal(pose.Transforms.Take(60), other.Transforms.Take(60));
                Assert.Equal(pose.Transforms.Skip(67), other.Transforms.Skip(67));
            }
            var idleGraph = files[Directory + "behaviors/idlebehavior.hkx"];
            var activity = Assert.Single(idleGraph.Objects, value => value.Address == new Havok2010Address(2, 3312));
            Assert.Equal("BSIsActiveModifier", activity.ClassName);
            Assert.Equal(0xb0fde45au, activity.Signature);
            var binding = Assert.Single(idleGraph.PointerFixups,
                value => value.Source == new Havok2010Address(2, 3328));
            var output = Assert.Single(Assert.Single(idleGraph.VariableBindingSets,
                value => value.Address == binding.Target).Bindings);
            Assert.Equal("bIsActive0", output.MemberPath);
            Assert.Equal(1, output.VariableIndex);
            Assert.Equal((sbyte)-1, output.BitIndex);
        }

        foreach (var buffer in buffers) { Array.Clear(buffer); }
        Assert.True(pose.UsesSkyrimSpecialEditionSources);
        Assert.Same(files[selectedRig], pose.Skeleton);
        Assert.Same(files[selectedIdle], pose.BaseAnimation);
        AssertSource(selectedRig, pose.Skeleton, expected);
        AssertSource(selectedIdle, pose.BaseAnimation, expected);
        var skeleton = Assert.Single(pose.Skeleton.Skeletons, value => value.Name == "NPC Root [Root]");
        Assert.Equal(99, skeleton.Bones.Length);
        Assert.Equal(99, pose.Transforms.Length);
        Assert.Equal(4, pose.Floats.Length);
        Assert.All(pose.Transforms, AssertFinite);
        Assert.All(pose.Floats, value => Assert.True(float.IsFinite(value)));
        Assert.True(pose.Transforms.Zip(skeleton.ReferencePose).Any(pair =>
            pair.First.Translation != new Vector4(pair.Second.Translation, pair.Second.TranslationW) ||
            pair.First.Rotation != pair.Second.Rotation ||
            pair.First.Scale != new Vector4(pair.Second.Scale, pair.Second.ScaleW)),
            "The authored initial generator pose must not silently fall back to the rig reference pose.");
        Assert.Contains(pose.SelectionTrace, value => value.EndsWith(":2:6560:BSOffsetAnimationGenerator", StringComparison.Ordinal));
        Assert.Contains(pose.SelectionTrace, value => value.EndsWith(":2:30224:BSBoneSwitchGenerator", StringComparison.Ordinal));
        Assert.Contains(pose.SelectionTrace, value => value.EndsWith(":2:4000:hkbClipGenerator", StringComparison.Ordinal));
        Assert.Contains("BSIsActiveModifier", pose.ExcludedModifiers);
        Assert.Contains("BSLookAtModifier", pose.ExcludedModifiers);
        Assert.Contains("hkbFootIkControlsModifier", pose.ExcludedModifiers);
        AssertOwnedFrozenPlayback(pose, token);
    }

    /// <summary>Uses the original unshielded male branch and retains frozen-input owned playback after source retirement.</summary>
    /// <param name="adjustment">Qualified weapon adjustment, including Addvar's independently derived value.</param>
    [Theory]
    [InlineData(0f)]
    [InlineData(.375f)]
    [InlineData(1f)]
    public void OriginalMaleDaggerWithoutShieldProducesAnOwnedFrozenPreview(float adjustment)
    {
        var token = TestContext.Current.CancellationToken;
        var expected = ExpectedMaleSources(adjustment);
        expected.Remove(Directory + "animations/shd_blockidle.hkx");
        var files = new Dictionary<string, Havok2010Packfile>(StringComparer.OrdinalIgnoreCase);
        var buffers = new List<byte[]>();
        OriginalSkyrimInitialPose pose;
        using (var meshes = OpenOriginalArchive())
        {
            var project = Havok2010CharacterProjectResolver.Resolve(meshes.Selection, MaleProjectPath, token);
            files.Add(project.ProjectPath, project.ProjectFile);
            files.Add(project.CharacterPath, project.CharacterFile);
            AssertSource(project.ProjectPath, project.ProjectFile, expected);
            AssertSource(project.CharacterPath, project.CharacterFile, expected);
            Assert.Equal(MaleRigPath, project.RigPath, ignoreCase: true);
            Assert.Equal(RootPath, project.BehaviorPath, ignoreCase: true);
            Havok2010Packfile Read(string path)
            {
                var selected = meshes.Selection.Read(path, 64 * 1024 * 1024, token);
                Assert.Equal(AssetSelectionStatus.Selected, selected.Receipt.Status);
                var bytes = Assert.IsType<byte[]>(selected.Value);
                Assert.EndsWith("Skyrim - Animations.bsa", selected.Receipt.Selected!.SourcePath,
                    StringComparison.OrdinalIgnoreCase);
                buffers.Add(bytes);
                var file = Havok2010PackfileReader.Read(bytes, token);
                AssertSource(path, file, expected);
                Assert.True(files.TryAdd(path, file), $"Source was acquired more than once: {path}");
                return file;
            }

            pose = OriginalSkyrimInitialPosePreparation.Prepare(project, Read, adjustment, 2, 0, token);
            Assert.Equal(expected.Keys.Order(StringComparer.OrdinalIgnoreCase),
                files.Keys.Order(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
            var graph = files[RootPath];
            var right = Assert.Single(graph.ManualSelectors, value => value.Address == new Havok2010Address(2, 5616));
            var left = Assert.Single(graph.ManualSelectors, value => value.Address == new Havok2010Address(2, 5968));
            Assert.Equal(new Havok2010Address(2, 5968), right.Generators[2]);
            Assert.Equal(new Havok2010Address(2, 6304), left.Generators[0]);
            var state = Assert.Single(graph.StateMachineStates, value => value.Address == new Havok2010Address(2, 29216));
            Assert.Equal(0, state.StateId);
            Assert.Equal("MT_H2H_State", state.Name);
            Assert.Equal(new Havok2010Address(2, 29408), state.Generator);
            Assert.Contains(pose.SelectionTrace, value => value.EndsWith(":2:29408:hkbBehaviorReferenceGenerator", StringComparison.Ordinal));
            Assert.DoesNotContain(pose.SelectionTrace, value => value.EndsWith(":2:30224:BSBoneSwitchGenerator", StringComparison.Ordinal));
            Assert.DoesNotContain(pose.SelectionTrace, value => value.EndsWith(":2:30560:hkbClipGenerator", StringComparison.Ordinal));
            Assert.Contains(pose.SelectionTrace, value => value.EndsWith(":2:6560:BSOffsetAnimationGenerator", StringComparison.Ordinal));
            Assert.Contains(pose.SelectionTrace, value => value.EndsWith(":2:4000:hkbClipGenerator", StringComparison.Ordinal));
            AssertMaleBodyMorph(project, files, pose, adjustment);
            AssertOriginalClip(files[MaleIdlePath], 99, 4, 275, 24816,
                "a8144195d3d4f01059fcc601ebd18ce257900f7019e9c2e50a6df92c1f0ce298");
            AssertOriginalClip(files[MaleOffsetPath], 7, 0, 101, 544,
                "2ce32762d4dba81b0eff5bcadff5211653b13c8805692f5adac975d70da8282e");
            var changedProject = project with { ProjectFile = ChangeIdentity(project.ProjectFile) };
            Assert.Throws<NotSupportedException>(() => OriginalSkyrimInitialPosePreparation.Prepare(
                changedProject, _ => throw new InvalidOperationException("Changed source must fail before acquisition."),
                adjustment, 2, 0, token));
        }

        foreach (var buffer in buffers)
        {
            Array.Clear(buffer);
        }
        Assert.True(pose.UsesSkyrimSpecialEditionSources);
        Assert.Same(files[MaleRigPath], pose.Skeleton);
        Assert.Same(files[MaleIdlePath], pose.BaseAnimation);
        AssertSource(MaleRigPath, pose.Skeleton, expected);
        AssertSource(MaleIdlePath, pose.BaseAnimation, expected);
        var skeleton = Assert.Single(pose.Skeleton.Skeletons, value => value.Name == "NPC Root [Root]");
        Assert.Equal(99, skeleton.Bones.Length);
        Assert.Equal(99, pose.Transforms.Length);
        Assert.Equal(4, pose.Floats.Length);
        Assert.All(pose.Transforms, AssertFinite);
        Assert.All(pose.Floats, value => Assert.True(float.IsFinite(value)));
        Assert.Contains(pose.Transforms.Zip(skeleton.ReferencePose), pair =>
            pair.First.Translation != new Vector4(pair.Second.Translation, pair.Second.TranslationW) ||
            pair.First.Rotation != pair.Second.Rotation ||
            pair.First.Scale != new Vector4(pair.Second.Scale, pair.Second.ScaleW));
        AssertOwnedFrozenPlayback(pose, token);
    }

    /// <summary>Advances retained original leaves across the frozen idle request and their independent wrap points.</summary>
    /// <param name="pose">The exact-source prepared actor after caller buffers were cleared.</param>
    /// <param name="token">Cancels the opt-in source integration check.</param>
    private static void AssertOwnedFrozenPlayback(OriginalSkyrimInitialPose pose, CancellationToken token)
    {
        Assert.True(pose.PreparedPlayback is not null, pose.PlaybackUnavailableReason);
        var definition = Assert.IsType<OriginalSkyrimPoseDefinition>(pose.PreparedPlayback);
        Assert.Equal(float.PositiveInfinity, definition.EndExclusive);
        Assert.Equal(9.133333206176758f, definition.PresentationDuration);
        Assert.Contains(definition.SelectionTrace, value => value.StartsWith("PickNewIdle: source-qualified", StringComparison.Ordinal));
        Assert.All(definition.Clips, clip =>
        {
            Assert.Equal(SkyrimClipClockProfile.SkyrimSpecialEdition, clip.ClockProfile);
            Assert.Equal(float.PositiveInfinity, clip.FirstEventTime);
        });
        // Original shield/body receipts pin distinct running leaf intervals. The fixed
        // weapon-adjustment sampler is an offset node, not a playback clock.
        Assert.Contains(definition.Clips, clip => clip.Duration == 9.133333206176758f &&
            clip.CropStart == 0 && clip.CropEnd == 0);
        Assert.Contains(definition.Clips, clip =>
            (clip.Duration == 8.966666221618652f && clip.CropStart == 0 && clip.CropEnd == 0) ||
            (clip.Duration == 0.3333333432674408f && clip.CropEnd == 0 &&
                (clip.CropStart == 0.15199999511241913f || clip.CropStart == 0.20000000298023224f)));
        var playback = definition.CreatePlayback(token);
        var independent = definition.CreatePlayback(token);
        Assert.Equal(pose.Transforms.ToArray(), playback.CurrentSample.Transforms.ToArray());
        Assert.Equal(pose.Floats.ToArray(), playback.CurrentSample.Floats.ToArray());
        var independentInitial = independent.CurrentSample;

        // The retained source intervals differ. Cross PickNewIdle, the shield period where selected,
        // and the base idle period using actual ordered updates, not a second clock implementation.
        foreach (var checkpoint in _continuationCheckpoints)
        {
            while (playback.Revision < checkpoint)
            {
                playback.Advance(.03125f, token);
            }
            Assert.Equal(checkpoint * .03125, playback.ElapsedSeconds);
            Assert.Equal(checkpoint, playback.Revision);
            Assert.Equal(99, playback.CurrentSample.Transforms.Length);
            Assert.Equal(4, playback.CurrentSample.Floats.Length);
            Assert.All(playback.CurrentSample.Transforms, AssertFinite);
            Assert.All(playback.CurrentSample.Floats, value => Assert.True(float.IsFinite(value)));
        }
        Assert.Equal(10d, playback.ElapsedSeconds);
        // Nonnegative crops cannot lengthen a leaf period. Prove this history exceeds every
        // actual retained source duration, including the body-adjustment and selected shield leaves.
        Assert.All(definition.Clips, clip => Assert.True(playback.ElapsedSeconds > clip.Duration));
        Assert.Contains(pose.Transforms.Zip(playback.CurrentSample.Transforms), pair => pair.First != pair.Second);
        var afterWraps = playback.CurrentSample;

        Assert.Same(independentInitial, independent.CurrentSample);
        Assert.Equal(0, independent.ElapsedSeconds);
        Assert.Equal(0, independent.Revision);
        independent.Advance(.5f, token);
        Assert.Equal(.5, independent.ElapsedSeconds);
        Assert.Equal(1, independent.Revision);
        Assert.All(independent.CurrentSample.Transforms, AssertFinite);
        Assert.Same(afterWraps, playback.CurrentSample);
        Assert.Equal(10d, playback.ElapsedSeconds);
        Assert.Equal(320, playback.Revision);
    }

    /// <summary>The exact female project does not inherit the separately qualified male dagger context.</summary>
    [Fact]
    public void OriginalFemaleDaggerContextRemainsUnsupported()
    {
        var token = TestContext.Current.CancellationToken;
        using var meshes = OpenOriginalArchive();
        var project = Havok2010CharacterProjectResolver.Resolve(meshes.Selection, ProjectPath, token);
        Assert.Throws<NotSupportedException>(() => OriginalSkyrimInitialPosePreparation.Prepare(
            project, _ => throw new InvalidOperationException("Unsupported context must fail before acquisition."),
            .375f, 2, 0, token));
    }

    /// <summary>A changed character, selected graph or leaf payload fails identity admission before its decoded values are consumed.</summary>
    /// <param name="selectedProject">The original female or male authored project.</param>
    /// <param name="changedPath">Exact selected source whose retained original bytes are deliberately altered.</param>
    [Theory]
    [InlineData(ProjectPath, CharacterPath)]
    [InlineData(ProjectPath, RootPath)]
    [InlineData(ProjectPath, IdlePath)]
    [InlineData(MaleProjectPath, MaleProjectPath)]
    [InlineData(MaleProjectPath, MaleCharacterPath)]
    [InlineData(MaleProjectPath, SkinnyPath)]
    public void ChangedSelectedSourceCannotInheritQualification(string selectedProject, string changedPath)
    {
        var token = TestContext.Current.CancellationToken;
        using var meshes = OpenOriginalArchive();
        var project = Havok2010CharacterProjectResolver.Resolve(meshes.Selection, selectedProject, token);
        var changedSeen = false;
        if (changedPath == selectedProject)
        {
            project = project with { ProjectFile = ChangeIdentity(project.ProjectFile) };
            changedSeen = true;
        }
        else if (string.Equals(changedPath, project.CharacterPath, StringComparison.OrdinalIgnoreCase))
        {
            project = project with { CharacterFile = ChangeIdentity(project.CharacterFile) };
            changedSeen = true;
        }
        Havok2010Packfile Read(string path)
        {
            Assert.False(changedSeen, "Traversal continued after encountering a changed source.");
            var file = Havok2010CharacterProjectResolver.Read(meshes.Selection, path, token).File;
            if (string.Equals(path, changedPath, StringComparison.OrdinalIgnoreCase))
            {
                changedSeen = true;
                return ChangeIdentity(file);
            }
            return file;
        }
        var error = Assert.Throws<NotSupportedException>(() =>
            OriginalSkyrimInitialPosePreparation.Prepare(project, Read, .25f, 1, 10, token));
        Assert.True(changedSeen);
        Assert.Contains("exact authored sources", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Source admission does not bypass the evaluator's active-generator type refusal.</summary>
    [Fact]
    public void QualifiedSourcesStillRejectAnUnsupportedActiveGenerator()
    {
        var token = TestContext.Current.CancellationToken;
        using var meshes = OpenOriginalArchive();
        var project = Havok2010CharacterProjectResolver.Resolve(meshes.Selection, ProjectPath, token);
        var changed = false;
        Havok2010Packfile Read(string path)
        {
            var file = Havok2010CharacterProjectResolver.Read(meshes.Selection, path, token).File;
            if (!string.Equals(path, RootPath, StringComparison.OrdinalIgnoreCase)) { return file; }
            var root = Assert.Single(file.BehaviorGraphs).RootGenerator;
            changed = true;
            // Deliberately alter the typed test seam while preserving the admitted source identity.
            // A decoder or future caller cannot use that identity to bypass active-type checking.
            return file with
            {
                Objects = [.. file.Objects.Select(value => value.Address == root
                    ? value with { ClassName = "UnsupportedSseStartupGenerator" } : value)]
            };
        }
        var error = Assert.Throws<NotSupportedException>(() =>
            OriginalSkyrimInitialPosePreparation.Prepare(project, Read, .25f, 1, 10, token));
        Assert.True(changed);
        Assert.Contains("UnsupportedSseStartupGenerator", error.Message, StringComparison.Ordinal);
    }

    /// <summary>Distinguishes the active male expression branches and their exact sparse additive tracks.</summary>
    private static void AssertMaleBodyMorph(Havok2010CharacterProject project,
        Dictionary<string, Havok2010Packfile> files, OriginalSkyrimInitialPose pose, float adjustment)
    {
        var character = Assert.Single(project.CharacterFile.Characters);
        var names = Assert.Single(project.CharacterFile.CharacterStrings, item => item.Address == character.StringData);
        var values = Assert.Single(project.CharacterFile.VariableValueSets,
            item => item.Address == character.CharacterPropertyValues);
        Assert.Equal(1u, values.WordVariableValues[names.CharacterPropertyNames.IndexOf("IsMale")]);
        Assert.Equal(0u, values.WordVariableValues[names.CharacterPropertyNames.IndexOf("IsFemale")]);
        Assert.Equal(adjustment < .5f, files.ContainsKey(SkinnyPath));
        Assert.Equal(adjustment > 0f, files.ContainsKey(MuscularPath));
        if (files.TryGetValue(SkinnyPath, out var skinny))
        {
            AssertOriginalClip(skinny, 10, 0, 11, 1328,
                "c4168e762054333c93a6b6d850c6dd4cb13f995d9a3f7d1d5be7d5133a5c1072");
            var binding = Assert.Single(skinny.AnimationBindings);
            Assert.Equal((sbyte)1, binding.BlendHint);
            Assert.Equal(SkinnyBones, binding.TransformTrackToBoneIndices);
            Assert.Empty(binding.FloatTrackToFloatSlotIndices);
            Assert.Contains(pose.SelectionTrace, value =>
                value.EndsWith(":2:205840:hkbClipGenerator", StringComparison.Ordinal));
        }
        if (files.TryGetValue(MuscularPath, out var muscular))
        {
            AssertOriginalClip(muscular, 8, 0, 11, 1088,
                "df539f0b5608b72985527981b7e965b34acdbb52aa73723a46332a3779c4e72f");
            var binding = Assert.Single(muscular.AnimationBindings);
            Assert.Equal((sbyte)1, binding.BlendHint);
            Assert.Equal(MuscularBones, binding.TransformTrackToBoneIndices);
            Assert.Empty(binding.FloatTrackToFloatSlotIndices);
            Assert.Contains(pose.SelectionTrace, value =>
                value.EndsWith(":2:204848:hkbClipGenerator", StringComparison.Ordinal));
        }
    }

    /// <summary>The selected male character keeps the shared graphs and resolves its own rig and active clips.</summary>
    private static Dictionary<string, string> ExpectedMaleSources(float adjustment)
    {
        var expected = ExpectedSources();
        expected.Remove(ProjectPath);
        expected.Remove(CharacterPath);
        expected.Remove(RigPath);
        expected.Remove(IdlePath);
        expected.Remove(Directory + "animations/female/weaponadjustment.hkx");
        expected.Add(MaleProjectPath, "936a9e67975acb99847beee3ee915bb23a58b7e27215449615587c3064499e74");
        expected.Add(MaleCharacterPath, "7be396b8d1658949800b4bc3ce963d999ff3b9ec9997a04c1a387f774c9e6395");
        expected.Add(MaleRigPath, "2a0bfeb030b9f1ff0c31d0d28de470ea74ddbafb199edb78f1735589f0b97d21");
        expected.Add(MaleIdlePath, "18acc5a60644a5a9d3b10c6bfa1d35ce891c7687869084893ab1cc602433c18c");
        expected.Add(MaleOffsetPath, "9509c5290f03272605a4ed85efdacc973a7f1bddf5dcccae36bad82a45ce6f8f");
        if (adjustment < .5f)
        {
            expected.Add(SkinnyPath, "a64638910384f92b11b1266fb39a32bdc3b1ed307ab2c838c80c587c40bb59f4");
        }
        if (adjustment > 0f)
        {
            expected.Add(MuscularPath, "a0a8cd8a7a67d2eb3eb527bc173ae376df79f876e6af1c3e4df489e73c24c727");
        }
        return expected;
    }

    /// <summary>Changes retained identity only so the test isolates admission from parser or graph errors.</summary>
    private static Havok2010Packfile ChangeIdentity(Havok2010Packfile file)
    {
        var bytes = file.SourceBytes.ToArray();
        bytes[^1] ^= 1;
        return file with { SourceBytes = bytes.ToImmutableArray() };
    }

    /// <summary>Checks the decoded compressed stream and dimensions against independent original byte witnesses.</summary>
    private static void AssertOriginalClip(Havok2010Packfile file, int transforms, int floats, int frames,
        int compressedLength, string compressedHash)
    {
        var animation = Assert.Single(file.SplineAnimations);
        Assert.Equal(5, animation.AnimationType);
        Assert.Equal(transforms, animation.TransformTrackCount);
        Assert.Equal(floats, animation.FloatTrackCount);
        Assert.Equal(frames, animation.FrameCount);
        Assert.Equal(compressedLength, animation.Data.Length);
        Assert.Equal(compressedHash, Convert.ToHexStringLower(SHA256.HashData(animation.Data.AsSpan())));
        Assert.Null(animation.ExtractedMotion);
        Assert.Equal("NPC Root [Root]", Assert.Single(file.AnimationBindings).OriginalSkeletonName);
    }

    /// <summary>Reads the independently witnessed character property selected by the original shield branch.</summary>
    private static void AssertShieldMask(Havok2010CharacterProject project, Havok2010Packfile graph)
    {
        var child = Assert.Single(graph.BoneSwitchChildren, value => value.Address == new Havok2010Address(2, 30384));
        var binding = Assert.Single(Assert.Single(graph.VariableBindingSets,
            value => value.Address == child.VariableBindingSet).Bindings);
        Assert.Equal("spBoneWeight", binding.MemberPath);
        Assert.Equal((sbyte)1, binding.BindingType);
        var propertyName = Assert.Single(graph.BehaviorGraphStrings).CharacterPropertyNames[binding.VariableIndex];
        Assert.Equal("ShieldAndLeftFingers", propertyName);
        var character = Assert.Single(project.CharacterFile.Characters);
        var names = Assert.Single(project.CharacterFile.CharacterStrings, value => value.Address == character.StringData);
        var index = names.CharacterPropertyNames.IndexOf(propertyName);
        Assert.True(index >= 0);
        var values = Assert.Single(project.CharacterFile.VariableValueSets,
            value => value.Address == character.CharacterPropertyValues);
        var address = values.VariantVariableValues[checked((int)values.WordVariableValues[index])];
        var mask = Assert.Single(project.CharacterFile.BoneWeightArrays, value => value.Address == address);
        Assert.Equal(99, mask.Weights.Length);
        Assert.Contains(0f, mask.Weights);
        Assert.Contains(1f, mask.Weights);
        Assert.All(mask.Weights, value => Assert.True(value is 0f or 1f));
    }

    /// <summary>Resolves the installed source through the existing real-asset helper and archive selection implementation.</summary>
    private static MeshArchiveSet OpenOriginalArchive()
    {
        var archive = RealAssetPaths.SteamGameFile("Skyrim Special Edition", Path.Combine("Data", "Skyrim - Animations.bsa"));
        Assert.SkipWhen(archive is null, RealAssetPaths.SkipMessage("Skyrim Special Edition animation archive"));
        return MeshArchiveSet.Open(archive!, []);
    }

    /// <summary>Checks a source against independently recorded original payload identities.</summary>
    private static void AssertSource(string path, Havok2010Packfile file, Dictionary<string, string> expected)
    {
        Assert.True(expected.TryGetValue(path, out var hash), $"Unexpected selected source: {path}");
        Assert.Equal(hash, Convert.ToHexStringLower(SHA256.HashData(file.SourceBytes.AsSpan())));
    }

    /// <summary>Requires all raw pose lanes to survive source retirement as finite values.</summary>
    private static void AssertFinite(Havok2010SplineTransform transform)
    {
        foreach (var value in new[] { transform.Translation, transform.Scale,
            new Vector4(transform.Rotation.X, transform.Rotation.Y, transform.Rotation.Z, transform.Rotation.W) })
        {
            Assert.True(float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z) && float.IsFinite(value.W));
        }
        Assert.True(transform.Rotation.LengthSquared() > 0);
    }

    /// <summary>Exact original archive payload witnesses; filenames alone never establish identity.</summary>
    private static Dictionary<string, string> ExpectedSources() => new(StringComparer.OrdinalIgnoreCase)
    {
        [ProjectPath] = "e495f7e237b5ff52e61bc7eaa7d85f3afe91f4f4afd25489a67bc14e87a7c440",
        [CharacterPath] = "3ba218a8ae19c0be196fc9fd58433428682a7c5d80b5b33b287a8c0a089ab2dd",
        [RootPath] = "26f797b40b2f40242191876458e6c62dd76534ca827e85cc2bea35d3b47208d5",
        [Directory + "behaviors/mt_behavior.hkx"] = "80537910f737cfee24e162765f4b279ea72b12dcbcf9eca10b8ca5dc63832472",
        [Directory + "behaviors/idlebehavior.hkx"] = "e431ca25c7f781494a24baa11b5177e1d9a32c1754324e0f6e2896a27c98d3a9",
        [RigPath] = "9713ac3645553376e605dcb07aa95aefb64963ce3cebce953540acdaa08c3437",
        [IdlePath] = "2a6884e58c6db44c42c710c88476abd88b0fb5847fc2e8e20ac6f0457432e935",
        [Directory + "animations/shd_blockidle.hkx"] = "193ee7b83de47ef36ad8bb04c8a6df5c8b663f8d0c7d82850fa4df569e36d666",
        [Directory + "animations/female/weaponadjustment.hkx"] = "fe9e4fb4cf53a3119e77a8cc0f03a5e375796c1155c39680cce1b574ed5944a6"
    };
}

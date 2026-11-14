// SPDX-License-Identifier: 0BSD
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Havok;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Pins original SSE structural fields to independent bounded fixup/offset witnesses, never pose evaluation.</summary>
[Trait("Category", BucketBTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Havok2010X64BehaviorRetailTests
{
    /// <summary>Requires explicit opt-in before opening the installed original archive.</summary>
    public Havok2010X64BehaviorRetailTests() => BucketBTestGuard.SkipUnlessEnabled();

    /// <summary>Follows the original project's character string and checks the authored startup inputs without evaluating them.</summary>
    [Fact]
    public void OriginalFemaleProjectRetainsItsAuthoredCharacterAndProperties()
    {
        using var archive = OpenArchive();
        var project = Read(archive, "meshes/actors/character/defaultfemale.hkx",
            "e495f7e237b5ff52e61bc7eaa7d85f3afe91f4f4afd25489a67bc14e87a7c440");
        var owner = Assert.Single(project.Projects);
        var strings = Assert.Single(project.ProjectStrings, value => value.Address == owner.StringData);
        Assert.Equal(@"Characters Female\DefaultFemale.hkx", Assert.Single(strings.CharacterFilenames));
        Assert.True(string.IsNullOrEmpty(strings.CharacterPath));
        var member = "meshes/actors/character/" + strings.CharacterFilenames[0]!.Replace('\\', '/');
        var file = Read(archive, member, "3ba218a8ae19c0be196fc9fd58433428682a7c5d80b5b33b287a8c0a089ab2dd");
        var character = Assert.Single(file.Characters);
        Assert.Equal(new Havok2010Address(2, 13808), character.StringData);
        var names = Assert.Single(file.CharacterStrings, value => value.Address == character.StringData);
        Assert.Equal("DefaultFemale", names.Name);
        Assert.Equal(@"Character Assets Female\skeleton_female.hkx", names.RigName);
        Assert.Equal(@"Behaviors\0_Master.hkx", names.BehaviorFilename);
        Assert.Equal(1656, names.AnimationNames.Length);
        Assert.Equal(@"Animations\1HM_1stP_Run.hkx", names.AnimationNames[0]);
        Assert.Empty(names.AnimationFilenames);
        Assert.Equal(39, names.CharacterPropertyNames.Length);
        Assert.Equal("IsFemale", names.CharacterPropertyNames[0]);
        Assert.Equal(39, character.CharacterPropertyInfos.Length);
        Assert.Equal(new Havok2010VariableInfo(0, 0, 0), character.CharacterPropertyInfos[0]);
        var values = Assert.Single(file.VariableValueSets, value => value.Address == character.CharacterPropertyValues);
        Assert.Equal(39, values.WordVariableValues.Length);
        Assert.Equal(1u, values.WordVariableValues[0]);
        Assert.Contains(file.Objects, value => value.ClassName == "hkbFootIkDriverInfo");
        Assert.Contains(file.Objects, value => value.ClassName == "hkbMirroredSkeletonInfo");
    }

    /// <summary>Three exact original graphs retain root identities, variable inventories and differing clip timing/trigger records.</summary>
    /// <param name="member">Original archive member whose independently measured fields are pinned below.</param>
    [Theory]
    [InlineData("0_master.hkx")]
    [InlineData("mt_behavior.hkx")]
    [InlineData("idlebehavior.hkx")]
    public void OriginalGraphsPreserveStructuralFieldsWithoutEvaluatingStartup(string member)
    {
        var expected = member switch
        {
            "0_master.hkx" => new Witness("26f797b40b2f40242191876458e6c62dd76534ca827e85cc2bea35d3b47208d5",
                "0_Master.hkb", 230, "Speed", 0, 4, "MT_Jump", @"Animations\MT_Jump.hkx", 1f, 0, 1),
            "mt_behavior.hkx" => new Witness("80537910f737cfee24e162765f4b279ea72b12dcbcf9eca10b8ca5dc63832472",
                "MT_Behavior.hkb", 67, "blendDefault", 1045220557, 4, "MT_TurnRight60Fast",
                @"Animations\MT_TurnRight60.hkx", 2f, 1, 2),
            "idlebehavior.hkx" => new Witness("e431ca25c7f781494a24baa11b5177e1d9a32c1754324e0f6e2896a27c98d3a9",
                "IdleBehavior.hkb", 7, "bHeadTrackSpine", 1, 0, "DialogueAngryBase00",
                @"Animations\DialogueAngryBase.hkx", 1f, 1, 1),
            _ => throw new InvalidOperationException("Unknown original witness.")
        };
        using var archive = OpenArchive();
        var file = Read(archive, "meshes/actors/character/behaviors/" + member, expected.Hash);
        var graph = Assert.Single(file.BehaviorGraphs);
        Assert.Equal(expected.Graph, graph.Name);
        Assert.Equal("hkbStateMachine", Assert.Single(file.Objects, value => value.Address == graph.RootGenerator).ClassName);
        var data = Assert.Single(file.BehaviorGraphData, value => value.Address == graph.Data);
        var strings = Assert.Single(file.BehaviorGraphStrings, value => value.Address == data.StringData);
        var words = Assert.Single(file.VariableValueSets, value => value.Address == data.VariableInitialValues);
        Assert.Equal(expected.Count, data.VariableInfos.Length);
        Assert.Equal(expected.Count, strings.VariableNames.Length);
        Assert.Equal(expected.Count, words.WordVariableValues.Length);
        Assert.Equal(new Havok2010VariableInfo(0, 0, expected.Type), data.VariableInfos[0]);
        Assert.Equal(expected.FirstVariable, strings.VariableNames[0]);
        Assert.Equal(expected.Word, words.WordVariableValues[0]);
        var clip = Assert.Single(file.ClipGenerators, value => value.Name == expected.Clip);
        Assert.Equal(expected.Animation, clip.AnimationName);
        Assert.Equal(0f, clip.CropStartAmountLocalTime);
        Assert.Equal(0f, clip.CropEndAmountLocalTime);
        Assert.Equal(0f, clip.StartTime);
        Assert.Equal(expected.Speed, clip.PlaybackSpeed);
        Assert.Equal(0f, clip.EnforcedDuration);
        Assert.Equal(0f, clip.UserControlledTimeFraction);
        Assert.Equal((short)-1, clip.AnimationBindingIndex);
        Assert.Equal(expected.Mode, clip.Mode);
        Assert.Equal((byte)0, clip.Flags);
        Assert.Equal(expected.Triggers, Assert.Single(file.ClipTriggerArrays, value => value.Address == clip.Triggers).Triggers.Length);
        Assert.Contains(file.Objects, value => value.ClassName == "hkbStateMachineTransitionInfoArray");
    }

    private static BsaExtractor OpenArchive()
    {
        TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
        var path = RealAssetPaths.SteamGameFile("Skyrim Special Edition", Path.Combine("Data", "Skyrim - Animations.bsa"));
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("Installed Skyrim Special Edition animations archive"));
        return new BsaExtractor(path!);
    }

    private static Havok2010Packfile Read(BsaExtractor archive, string member, string expectedHash)
    {
        var token = TestContext.Current.CancellationToken;
        token.ThrowIfCancellationRequested();
        var entry = archive.Archive.FindFile(member);
        Assert.NotNull(entry);
        var bytes = archive.ExtractFile(entry);
        token.ThrowIfCancellationRequested();
        Assert.Equal(expectedHash, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        Assert.Equal((byte)8, bytes[16]);
        return Havok2010PackfileReader.Read(bytes, token);
    }

    private sealed record Witness(string Hash, string Graph, int Count, string FirstVariable, uint Word, sbyte Type,
        string Clip, string Animation, float Speed, byte Mode, int Triggers);
}

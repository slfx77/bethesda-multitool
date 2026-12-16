using System.Numerics;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Formats.SaveGame.Plugin;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

/// <summary>
///     An invented player's actor values, skills and perks, between bytes nobody reads, as the games' writers order
///     them (see <see cref="PluginPlayerValues" />).
/// </summary>
public sealed class PluginPlayerValuesTests
{
    private const uint PlayerActor = 0x400014;
    private const float Experience = 1;
    private const float NextLevelExperience = 2;

    [Fact]
    public void Skyrim_GivesValuesByNumber()
    {
        var values = PluginPlayerValues.Read(SkyrimPlayer(), isSkyrim: true, Experience, NextLevelExperience)
            .ActorValues.ToDictionary(value => value.Name!);

        Assert.Equal(new PluginActorValue("Health", null, 150, new Vector3(0, 50, -20)), values["Health"]);
        Assert.Equal(new PluginActorValue("VoicePoints", null, null, new Vector3(0, 0, -3)), values["VoicePoints"]);
        Assert.Equal(new PluginActorValue("OneHanded", null, 41, new Vector3(0, 10, 0)), values["OneHanded"]);

        // Number 133 is stored negative; 39 has a change and no base.
        Assert.Equal(new PluginActorValue("DragonSouls", null, 2, Vector3.Zero), values["DragonSouls"]);
        Assert.Equal(new PluginActorValue("DamageResist", null, null, new Vector3(5, 0, 0)), values["DamageResist"]);
        Assert.Equal(7, values.Count);
    }

    [Fact]
    public void Skyrim_GivesTheSkillsAndThePerks()
    {
        var values = PluginPlayerValues.Read(SkyrimPlayer(), isSkyrim: true, Experience, NextLevelExperience);

        Assert.Equal(18, values.Skills.Count);
        Assert.Equal(new PluginSkill(40, 12.5f, 300, 0), values.Skills[0]);
        Assert.Equal(new PluginSkill(57, 12.5f, 300, 1), values.Skills[17]);

        // The record 0 in the list is no perk.
        Assert.Equal([new(new SaveRefId(0x4BABE4), 1), new(new SaveRefId(3), 2), new(new SaveRefId(0x4BABE8), 1)],
            values.Perks);
    }

    [Fact]
    public void Fallout4_GivesValuesByRecord()
    {
        var data = Groups(new SaveWriter().Bytes(9, 9, 9), new Vector3(10, 0, -49), new Vector3(0, 30, 0), default,
                new Vector3(0, 0, 163.5f))
            .Counted(3).Record(0x4002D4).Single(110).Record(0x4002C2).Single(6).Record(5).Single(1)
            .Counted(1).Record(0x4002C2).Singles(-1, 0, 0)
            .UInt32(0).Bytes(9, 9)
            .Counted(2).Record(0x41D245).Byte(1).Record(0x41D246).Byte(5)
            .Counted(2).Record(0x41D246).Record(0x41D245).Bytes(0, 0, 0, 0)
            .ToArray();

        var values = PluginPlayerValues.Read(data, isSkyrim: false, Experience, NextLevelExperience);

        Assert.Equal([
            new PluginActorValue("Health", new SaveRefId(0x4002D4), 110, new Vector3(10, 0, -49)),
            new PluginActorValue("ActionPoints", new SaveRefId(0x4002D5), null, new Vector3(0, 30, 0)),
            new PluginActorValue("UnusedStamina", new SaveRefId(0x4002D6), null, Vector3.Zero),
            new PluginActorValue("Rads", new SaveRefId(0x4002E1), null, new Vector3(0, 0, 163.5f)),
            new PluginActorValue("Strength", new SaveRefId(0x4002C2), 6, new Vector3(-1, 0, 0)),
            new PluginActorValue(null, new SaveRefId(5), 1, Vector3.Zero)
        ], values.ActorValues);
        Assert.Empty(values.Skills);
        Assert.Equal([new(new SaveRefId(0x41D245), 1), new(new SaveRefId(0x41D246), 5)], values.Perks);
    }

    [Fact]
    public void AListFollowedByOtherRecords_IsNoListOfPerks()
    {
        var data = Groups(new SaveWriter(), default, default, default, default).Counted(0).Counted(0).UInt32(0)
            .Counted(2).Record(0x41D245).Byte(1).Record(0x41D246).Byte(1)
            .Counted(2).Record(0x41D246).Record(0x41D247).Bytes(0, 0, 0, 0)
            .ToArray();

        Assert.Empty(PluginPlayerValues.Read(data, isSkyrim: false, Experience, NextLevelExperience).Perks);
    }

    [Fact]
    public void DataWithoutTheMarks_GivesNothing()
    {
        var values = PluginPlayerValues.Read(new byte[300], isSkyrim: true, Experience, NextLevelExperience);

        Assert.Empty(values.ActorValues);
        Assert.Empty(values.Skills);
        Assert.Empty(values.Perks);
    }

    [Fact]
    public void Reports_ListValuesSkillsAndPerks()
    {
        using var file = new PluginSaveContentsTests.TempFile(PluginSaveContentsTests.Save("TESV_SAVEGAME", 9,
            [(PlayerActor, 0, 1, SkyrimPlayer(), true)]));
        var contents = PluginSaveContents.Read(PluginSaveFile.TryRead(file.Path)!)!;

        var reports = PluginSaveReport.Generate(contents, new PluginSaveNames(contents));

        Assert.Contains("Health,,,150,0,50,-20", reports["actor_values.csv"], StringComparison.Ordinal);
        Assert.Contains("DamageResist,,,,5,0,0", reports["actor_values.csv"], StringComparison.Ordinal);

        // The level is the actor value; the progress was last counted at level 40.
        Assert.Contains("One-Handed,41,40,12.5,300,0", reports["skills.csv"], StringComparison.Ordinal);
        Assert.Contains("Two-Handed,,41,12.5,300,0", reports["skills.csv"], StringComparison.Ordinal);
        Assert.Contains("0x000BABE4,Skyrim.esm,,1", reports["perks.csv"], StringComparison.Ordinal);
    }

    private static byte[] SkyrimPlayer()
    {
        var writer = Groups(new SaveWriter().Bytes(9, 9, 9, 9, 9, 9, 9, 9, 9, 9, 9), new Vector3(0, 50, -20), default,
                default, new Vector3(0, 0, -3))
            .Counted(3).Int32(24).Single(150).Int32(6).Single(41).Int32(133 - 256).Single(2)
            .Counted(2).Int32(6).Singles(0, 10, 0).Int32(39).Singles(5, 0, 0)
            .UInt32(1).Record(0x400001)
            .Bytes(9, 9, 9, 9, 9)
            .Singles(Experience, NextLevelExperience).UInt32(18);
        for (var skill = 0; skill < 18; skill++)
        {
            writer.Singles(40 + skill, 12.5f, 300).UInt32(skill == 17 ? 1u : 0);
        }

        return writer.Bytes(9, 9, 9, 9, 9)
            .Counted(4).Record(0x4BABE4).Byte(1).Record(3).Byte(2).Record(0).Byte(1).Record(0x4BABE8).Byte(1)
            .Counted(2).Record(0x4BABE8).Record(0x4BABE4)
            .Counted(0).Bytes(9, 9, 9)
            .ToArray();
    }

    private static SaveWriter Groups(SaveWriter writer, params Vector3[] changes)
    {
        foreach (var change in changes)
        {
            writer.UInt32(3).Singles(change.X, change.Y, change.Z);
        }

        return writer;
    }
}

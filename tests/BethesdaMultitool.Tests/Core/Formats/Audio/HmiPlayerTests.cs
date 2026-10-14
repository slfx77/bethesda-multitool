using BethesdaMultitool.Core.Formats.Audio;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Audio;

/// <summary>
///     The rules <see cref="HmiPlayer" /> and <see cref="HmiTrack.DeviceMatches" /> take from FALL.EXE 1.07, each
///     pinned with the near miss it rules out: the volume arithmetic (0xA7B76, 0xA797E), the device check
///     (<c>sub_b23c1</c>) and the device types the player models. Expected values from the engine-faithful Python
///     oracle (TestOutput/daggerfall-hmi-engine-faithful-20261013/scripts/hmi_engine.py).
/// </summary>
public sealed class HmiPlayerTests
{
    [Theory]
    [InlineData(127, 127, 127)]
    [InlineData(100, 127, 100)]
    [InlineData(127, 100, 100)]
    [InlineData(100, 100, 78)] // 78.74: rounding would give 79
    [InlineData(64, 64, 32)] // 32.25
    [InlineData(1, 1, 0)]
    [InlineData(0, 127, 0)]
    public void ScaleVolume_TruncatesAfterEachStep(int value, int masterVolume, int expected)
    {
        Assert.Equal(expected, HmiPlayer.ScaleVolume(value, masterVolume));
    }

    [Theory]
    [InlineData(100, 90, 70)] // 70.87: rounding would give 71
    [InlineData(127, 127, 127)]
    [InlineData(127, 50, 50)]
    [InlineData(100, 0, 0)] // a fresh driver's drum volume
    [InlineData(1, 64, 0)] // 0.5: rounding half up would give 1
    public void ScaleVelocity_Truncates(int velocity, int scaledVolume, int expected)
    {
        Assert.Equal(expected, HmiPlayer.ScaleVelocity(velocity, scaledVolume));
    }

    [Fact]
    public void ScaleVolume_AtTheDefaultVolumes_LeavesEveryValueItsOwn()
    {
        // At master 127 the engine's three steps are exact: every CC 7 goes out as written, which is why only the
        // drums' velocities change on retail data.
        Assert.All(Enumerable.Range(0, 128), static v => Assert.Equal(v, HmiPlayer.ScaleVolume(v, HmiPlayer.DefaultMasterVolume)));
        Assert.Equal((127, 127, 127), (HmiPlayer.DefaultMasterVolume, HmiPlayer.SongVolume, HmiPlayer.ChannelVolume));
    }

    [Theory]
    [InlineData(0xA000, 0xA000, true)]
    [InlineData(0xA000, 0xA001, true)] // MPU-401: an exact match would drop every General MIDI track
    [InlineData(0xA000, 0xA008, true)] // AWE32
    [InlineData(0xA000, 0xA002, false)]
    [InlineData(0xA000, 0xA009, false)]
    [InlineData(0xA001, 0xA000, false)] // one way: a listed A001 is only itself
    [InlineData(0xA002, 0xA002, true)]
    [InlineData(0xA002, 0xA009, true)] // OPL3
    [InlineData(0xA002, 0xA001, false)]
    [InlineData(0xA009, 0xA002, false)]
    [InlineData(0xA00A, 0xA00A, true)]
    [InlineData(0xA00A, 0xA000, false)]
    [InlineData(0xA004, 0xA004, true)]
    public void DeviceMatches_IsTheEnginesOneWayClassRule(int listed, int device, bool expected)
    {
        Assert.Equal(expected, HmiTrack.DeviceMatches((ushort)listed, (ushort)device));
    }

    [Fact]
    public void IsModelledDevice_CoversTheTypesWithTheStandardChannelTable()
    {
        Assert.Equal(
            [0xA000, 0xA001, 0xA002, 0xA003, 0xA006, 0xA007, 0xA008, 0xA009, 0xA00A],
            Enumerable.Range(0x9FF0, 0x30).Where(static d => HmiPlayer.IsModelledDevice((ushort)d)));
    }
}

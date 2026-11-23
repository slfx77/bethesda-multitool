using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

public sealed class OblivionWeaponClipStateTests
{
    [Theory]
    [InlineData(@"meshes\characters\_male\idle.kf", "Idle", false)]
    [InlineData(@"C:\Games\Oblivion\Data\Meshes\Characters\_male\ONEHANDIDLE.KF", "Idle", true)]
    [InlineData("meshes/characters/_male/sneaktwohandforward.kf", "Forward", true)]
    [InlineData("SWIMBOWIDLE.KF", "Idle", true)]
    [InlineData("sneakstaffattackright.kf", "AttackRight", true)]
    [InlineData("onehandskill4attackforwardpower.kf", "AttackForwardPower", true)]
    [InlineData("twohandrecoil_02.kf", "Recoil", true)]
    [InlineData("sneakhandtohandidle.kf", "Idle", false)]
    [InlineData("onehand/idle.kf", "Idle", false)]
    [InlineData("onehandidle.hkx", "Idle", false)]
    [InlineData("onehandcustomdance.kf", "CustomDance", false)]
    [InlineData("onehandattackleft.kf", "Idle", false)]
    public void StateUsesWeaponFamilyAndBoundGroup(string path, string sequence, bool drawn)
    {
        var state = OblivionWeaponClipState.FromSource(path, Clip(sequence));
        Assert.Equal(drawn, state.IsDrawnAt(0f));
        Assert.Equal(drawn, state.IsDrawnAt(1f));
    }

    [Fact]
    public void EquipSwitchesAtThePhysicalMarkerAndSupportsRewinding()
    {
        var clip = Clip("Equip", new(0.1f, "Enum: Equip"), new(0.5f, "Attach"));
        var state = OblivionWeaponClipState.FromSource("bowequip.kf", clip);

        Assert.False(state.IsDrawnAt(0.499f));
        Assert.True(state.IsDrawnAt(0.5f));
        Assert.True(state.IsDrawnAt(0.7f));
        Assert.False(state.IsDrawnAt(0f));
    }

    [Fact]
    public void UnequipRemainsDrawnBetweenTheEnumAndDetachKeys()
    {
        var clip = Clip("Unequip", new(0.2f, "Enum: Unequip"), new(0.4667f, "Detach"));
        var state = OblivionWeaponClipState.FromSource("onehandunequip.kf", clip);

        Assert.True(state.IsDrawnAt(0.4f));
        Assert.False(state.IsDrawnAt(0.4667f));
        Assert.True(state.IsDrawnAt(0f));
    }

    [Theory]
    [InlineData("Equip", "sneakstaffequip.kf", false)]
    [InlineData("Unequip", "sneakstaffunequip.kf", true)]
    public void MissingPhysicalKeyKeepsTheInitialState(string sequence, string path, bool startsDrawn)
    {
        var clip = Clip(sequence, new BethesdaViewerTextKey(0.25f, "Enum: " + sequence));
        var state = OblivionWeaponClipState.FromSource(path, clip);
        Assert.Equal(startsDrawn, state.IsDrawnAt(1f));
    }

    private static BethesdaViewerAnimationClip Clip(string name, params BethesdaViewerTextKey[] keys) =>
        new(name, 0f, 1f, false, [], [], keys);
}

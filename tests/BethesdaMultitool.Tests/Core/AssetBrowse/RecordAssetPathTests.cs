using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

public sealed class RecordAssetPathTests
{
    [Theory]
    [InlineData("Model", "clutter/casino/Slot_Machine03.NIF", @"meshes\clutter\casino\Slot_Machine03.NIF")]
    [InlineData("Diffuse", "weapons/2handmelee/PoolCue.dds", @"textures\weapons\2handmelee\PoolCue.dds")]
    [InlineData("Icon", "weapons/PoolCue.dds", @"textures\interface\icons\weapons\PoolCue.dds")]
    [InlineData("Sound File", @"fx\slot.wav", @"sound\fx\slot.wav")]
    [InlineData("Music", "ambient/menu.mp3", @"music\ambient\menu.mp3")]
    [InlineData("Animation", @"actors\idle.hkx", @"meshes\actors\idle.hkx")]
    public void RelativeFieldKeepsItsSubdirectories(string label, string authored, string qualified)
    {
        var path = Assert.IsType<RecordAssetPath>(RecordAssetPath.FromField(label, authored, BethesdaGame.FalloutNewVegas));
        Assert.Equal(authored.Replace('/', '\\'), path.Candidates[0]);
        Assert.Contains(qualified, path.Candidates);
        Assert.DoesNotContain(qualified.Split('\\')[^1], path.Candidates);
    }

    [Theory]
    [InlineData(@"Data\meshes\clutter\cue.nif", @"meshes\clutter\cue.nif")]
    [InlineData(@"Data Files\textures\a.dds", @"textures\a.dds")]
    [InlineData(@"sound\fx\lever.wav", @"sound\fx\lever.wav")]
    public void FullyQualifiedPathsUseOnlyThatLocation(string path, string expected) =>
        Assert.Equal(expected, Assert.Single(RecordAssetPath.FromField("Asset", path, BethesdaGame.FalloutNewVegas)!.Candidates));

    [Theory]
    [InlineData("../../guest.wav")]
    [InlineData(@"C:\outside\cue.dds")]
    [InlineData(@"\\other\guest.wav")]
    [InlineData("1.25")]
    [InlineData("A paragraph\nending in cue.dds")]
    public void OtherFieldsAndExternalPathsArePlainText(string text) =>
        Assert.Null(RecordAssetPath.FromField("Value", text, BethesdaGame.FalloutNewVegas));
}

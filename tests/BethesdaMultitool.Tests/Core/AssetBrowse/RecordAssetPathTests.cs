using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

public sealed class RecordAssetPathTests
{
    [Theory]
    [InlineData("Model", "CEnemyBehaviourLoot.PrisonGuard/0001.clump")]
    [InlineData("Template Model", "CEnemyBehaviourLoot.PrisonGuard/0001.rws")]
    public void PspModelLinksCarryTheExactMemberAndResource(string field, string address)
    {
        var link = Assert.IsType<RecordAssetPath>(RecordAssetPath.FromField(field, address, BethesdaGame.OblivionPsp));
        Assert.Equal(AssetNodeKind.Model, link.Kind);
        Assert.True(link.IsModelAddress);
        Assert.Equal(address, Assert.Single(link.Candidates));
        Assert.False(RecordAssetPath.FromField(field, address, BethesdaGame.Oblivion)?.IsModelAddress ?? false);
    }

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
    [InlineData(@"Data Files\textures\a.dds", @"textures\a.dds|textures\a.ddx")]
    [InlineData(@"sound\fx\lever.wav", @"sound\fx\lever.wav|sound\fx\lever.ogg|sound\fx\lever.xwm|sound\fx\lever.xma|sound\fx\lever.mp3")]
    public void FullyQualifiedPathsUseOnlyThatLocation(string path, string expected) =>
        Assert.Equal(expected.Split('|'), RecordAssetPath.FromField("Asset", path, BethesdaGame.FalloutNewVegas)!.Candidates);

    /// <summary>
    ///     A picture's paths are also tried in the other DDS/DDX spelling, after every stored spelling (the Xbox 360 builds
    ///     of Fallout 3 and New Vegas hold a record's .dds as .ddx); a model is not. Fails a lookup that tries only the
    ///     stored extension, or tries the other spelling before the stored one.
    /// </summary>
    [Fact]
    public void PicturesAreAlsoTriedInTheOtherDdsSpelling()
    {
        Assert.Equal(
            [@"weapons\PoolCue.dds", @"textures\weapons\PoolCue.dds", @"weapons\PoolCue.ddx", @"textures\weapons\PoolCue.ddx"],
            RecordAssetPath.FromField("Diffuse", "weapons/PoolCue.dds", BethesdaGame.FalloutNewVegas)!.Candidates);
        Assert.Equal([@"textures\a.ddx", @"textures\a.dds"],
            RecordAssetPath.FromField("Diffuse", @"textures\a.ddx", BethesdaGame.FalloutNewVegas)!.Candidates);
        Assert.Equal([@"meshes\clutter\cue.nif"],
            RecordAssetPath.FromField("Model", @"meshes\clutter\cue.nif", BethesdaGame.FalloutNewVegas)!.Candidates);
    }

    /// <summary>
    ///     A sound's paths are also tried in the other audio spellings, after every stored spelling: New Vegas X360 Final's
    ///     master names the PC's .wav and .mp3 files and its archive holds them as .xma. Fails a lookup that tries only
    ///     the stored extension, or another spelling before a stored one.
    /// </summary>
    [Fact]
    public void SoundsAreAlsoTriedInTheOtherAudioSpellings()
    {
        Assert.Equal(
            [@"fx\slot.wav", @"sound\fx\slot.wav", @"fx\slot.ogg", @"fx\slot.xwm", @"fx\slot.xma", @"fx\slot.mp3",
                @"sound\fx\slot.ogg", @"sound\fx\slot.xwm", @"sound\fx\slot.xma", @"sound\fx\slot.mp3"],
            RecordAssetPath.FromField("Sound File", @"fx\slot.wav", BethesdaGame.FalloutNewVegas)!.Candidates);
        Assert.Equal(@"music\ambient\menu.xma",
            RecordAssetPath.FromField("Music", "ambient/menu.mp3", BethesdaGame.FalloutNewVegas)!.Candidates[^1]);
    }

    /// <summary>
    ///     A music record's file lies under Data\Music\ whatever its field is called: New Vegas labels a MUSC's file and a
    ///     SOUN's both "File Name", and the July 2010 Xbox 360 prototype holds this one as
    ///     Music\scr\mus_SCR_GoodspringsStinger.xma. The same field on any other record stays under Data\Sound\. Fails a
    ///     lookup that picks a song's folder by its label alone.
    /// </summary>
    [Fact]
    public void MusicRecordsReadTheirFilesUnderMusic()
    {
        const string stored = @"scr\mus_scr_goodspringsstinger.mp3";
        Assert.Equal(
            [stored, @"music\scr\mus_scr_goodspringsstinger.mp3", @"scr\mus_scr_goodspringsstinger.wav",
                @"scr\mus_scr_goodspringsstinger.ogg", @"scr\mus_scr_goodspringsstinger.xwm",
                @"scr\mus_scr_goodspringsstinger.xma", @"music\scr\mus_scr_goodspringsstinger.wav",
                @"music\scr\mus_scr_goodspringsstinger.ogg", @"music\scr\mus_scr_goodspringsstinger.xwm",
                @"music\scr\mus_scr_goodspringsstinger.xma"],
            RecordAssetPath.FromField("File Name", stored, BethesdaGame.FalloutNewVegas, musicRecord: true)!.Candidates);
        Assert.Equal(@"sound\scr\mus_scr_goodspringsstinger.mp3",
            RecordAssetPath.FromField("File Name", stored, BethesdaGame.FalloutNewVegas)!.Candidates[1]);
    }

    [Theory]
    [InlineData("../../guest.wav")]
    [InlineData(@"C:\outside\cue.dds")]
    [InlineData(@"\\other\guest.wav")]
    [InlineData("1.25")]
    [InlineData("A paragraph\nending in cue.dds")]
    public void OtherFieldsAndExternalPathsArePlainText(string text) =>
        Assert.Null(RecordAssetPath.FromField("Value", text, BethesdaGame.FalloutNewVegas));
}

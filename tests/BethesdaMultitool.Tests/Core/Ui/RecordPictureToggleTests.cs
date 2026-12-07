using System.Globalization;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Ui;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     The name of the chevron beside a texture's path in the record panel (RecordPictureToggle): what a press does,
///     and for which file.
/// </summary>
public sealed class RecordPictureToggleTests
{
    private static readonly IStringCatalog English = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

    /// <summary>
    ///     A hidden picture's chevron shows it and a shown picture's hides it, and each name ends with the texture's
    ///     path, so two chevrons of one record (Diffuse Texture, Normal Texture) are told apart.
    ///     Near miss: the two keys swapped name a press by the state it leaves; a name without the path gives a texture
    ///     set's chevrons one name. A key the catalog lacks comes back as the key itself and fails here.
    /// </summary>
    [Fact]
    public void The_name_says_what_a_press_does_and_for_which_file()
    {
        const string path = @"Armor\1950StyleCasual02\OutfitFOld.dds";

        Assert.Equal(RecordPictureToggle.ShowNameKey, RecordPictureToggle.NameKey(shown: false));
        Assert.Equal(RecordPictureToggle.HideNameKey, RecordPictureToggle.NameKey(shown: true));
        Assert.Equal(@"Show picture of Armor\1950StyleCasual02\OutfitFOld.dds",
            English.Format(RecordPictureToggle.NameKey(shown: false), path));
        Assert.Equal(@"Hide picture of Armor\1950StyleCasual02\OutfitFOld.dds",
            English.Format(RecordPictureToggle.NameKey(shown: true), path));
    }
}

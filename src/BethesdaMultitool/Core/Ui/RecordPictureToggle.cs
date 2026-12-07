namespace BethesdaMultitool.Core.Ui;

/// <summary>
///     The words of the chevron beside a texture's path in the record panel (RecordAssetLinks): the picture is not
///     drawn, and its file not read, until the chevron is pressed; pressing it again hides the picture. The button's
///     name says which of the two a press does and for which file: "Show picture of {path}", "Hide picture of {path}".
/// </summary>
internal static class RecordPictureToggle
{
    /// <summary>The catalog key of the button's name while the picture is hidden: "Show picture of {0}".</summary>
    internal const string ShowNameKey = "Records_ShowPicture";

    /// <summary>The catalog key of the button's name while the picture is shown: "Hide picture of {0}".</summary>
    internal const string HideNameKey = "Records_HidePicture";

    /// <summary>The catalog key that names the button for a picture that is <paramref name="shown" /> or not.</summary>
    internal static string NameKey(bool shown) => shown ? HideNameKey : ShowNameKey;
}

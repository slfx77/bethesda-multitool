namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>One copy action an asset's context menu offers.</summary>
/// <param name="LabelKey">The application resource key of the menu item's text.</param>
/// <param name="Text">The exact text the action places on the clipboard.</param>
internal readonly record struct AssetCopyCommand(string LabelKey, string Text);

// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Documents;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>The text a model tile carries beside its picture (its tooltip and accessibility help text).</summary>
internal static class AssetModelTileDiagnostic
{
    internal const string StatedBackdropKey = "AssetGallery_ModelStatedBackdrop";
    internal const string StatedBackdropWithWarningKey = "AssetGallery_ModelStatedBackdropWithWarning";
    internal const string RenderFailedKey = "AssetGallery_ModelRenderFailed";

    /// <summary>Null, the incomplete-geometry warning, the backdrop label, or both.</summary>
    /// <param name="statedBackdrop">Whether the tile was drawn opaque over the stated backdrop.</param>
    /// <param name="incompleteWarning">The preparation's incomplete-geometry warning, or null.</param>
    internal static DocumentText? For(bool statedBackdrop, string? incompleteWarning) =>
        (statedBackdrop, incompleteWarning) switch
        {
            (false, null) => null,
            (false, { } warning) => DocumentText.Raw(warning),
            (true, null) => DocumentText.Resource(StatedBackdropKey),
            (true, { } warning) => DocumentText.Resource(StatedBackdropWithWarningKey, warning)
        };

    /// <summary>
    ///     The failure marker's text for a model whose preparation or capture failed: the reader's reason, every local path
    ///     in it named inside the opened source (<see cref="SourcePathDisplay" />, look 111's D6), never by its drive path.
    ///     The caller logs the reason whole.
    /// </summary>
    /// <param name="reason">The reader's failure message.</param>
    /// <param name="sourceRoot">The opened source's full path, or null.</param>
    /// <returns>The tile's text.</returns>
    internal static DocumentText RenderFailed(string reason, string? sourceRoot)
    {
        ArgumentNullException.ThrowIfNull(reason);
        return DocumentText.Resource(RenderFailedKey, SourcePathDisplay.Shorten(reason, sourceRoot));
    }
}

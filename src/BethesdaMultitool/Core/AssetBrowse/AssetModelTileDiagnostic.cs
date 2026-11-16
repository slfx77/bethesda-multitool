// SPDX-License-Identifier: 0BSD
using Slfx77.Multitool.Core.Documents;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>The text a model tile carries beside its picture (its tooltip and accessibility help text).</summary>
internal static class AssetModelTileDiagnostic
{
    internal const string StatedBackdropKey = "AssetGallery_ModelStatedBackdrop";
    internal const string StatedBackdropWithWarningKey = "AssetGallery_ModelStatedBackdropWithWarning";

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
}

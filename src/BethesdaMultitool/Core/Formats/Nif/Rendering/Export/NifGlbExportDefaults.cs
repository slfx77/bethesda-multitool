namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Export;

/// <summary>
///     The single table of per-call-site GLB writer defaults. Flipping a call site to the normalized writer is a
///     change to this table and nothing else.
/// </summary>
/// <remarks>
///     Every call site is <see cref="NifGlbWriterPreference.Native" /> until an owner ruling admits it.
///     <see cref="NifGlbExportCallSite.ViewerCompatibilityPreview" /> is additionally pinned: neither an explicit
///     option nor the environment can move it off the native writer.
/// </remarks>
internal static class NifGlbExportDefaults
{
    /// <summary>The flip table. Every defined call site has exactly one row.</summary>
    private static readonly Dictionary<NifGlbExportCallSite, NifGlbWriterPreference> Table = new()
    {
        [NifGlbExportCallSite.CliExportNif] = NifGlbWriterPreference.Native,
        [NifGlbExportCallSite.GuiNifViewerExport] = NifGlbWriterPreference.Native,
        [NifGlbExportCallSite.CliExportSpt] = NifGlbWriterPreference.Native,
        [NifGlbExportCallSite.ViewerCompatibilityPreview] = NifGlbWriterPreference.Native
    };

    /// <summary>The writer preference a call site uses when neither an option nor the environment chooses one.</summary>
    /// <param name="callSite">The production entry point.</param>
    /// <returns>The call site's default preference.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The call site is not defined.</exception>
    public static NifGlbWriterPreference For(NifGlbExportCallSite callSite)
    {
        return Table.TryGetValue(callSite, out var preference)
            ? preference
            : throw new ArgumentOutOfRangeException(nameof(callSite), callSite, "Unknown GLB export call site.");
    }

    /// <summary>Whether a call site always uses the native writer regardless of any option or environment value.</summary>
    /// <param name="callSite">The production entry point.</param>
    /// <returns>True for the WebView compatibility preview.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The call site is not defined.</exception>
    public static bool IsPinnedNative(NifGlbExportCallSite callSite)
    {
        if (!Table.ContainsKey(callSite))
        {
            throw new ArgumentOutOfRangeException(nameof(callSite), callSite, "Unknown GLB export call site.");
        }

        return callSite == NifGlbExportCallSite.ViewerCompatibilityPreview;
    }
}

namespace BethesdaMultitool.Core.Formats.Papyrus;

/// <summary>
///     What the Papyrus view shows (<see cref="PapyrusScriptViewer" />): the outcome and its stated line, and the texts
///     when the script parsed.
/// </summary>
/// <param name="Outcome">How the request ended.</param>
/// <param name="Message">
///     The stated line: "Scripts\X.pex from Skyrim - Misc.bsa" when opened, else what went wrong, from the catalog.
/// </param>
/// <param name="VirtualPath">The Data-relative path read or looked for; null when no path applies.</param>
/// <param name="FunctionName">The function asked for (a fragment's), or null for the whole script.</param>
/// <param name="FunctionSource">
///     That function alone, decompiled; null when none was asked for or the script lacks it.
/// </param>
/// <param name="FullSource">The whole script, decompiled; null when the script was not read or not parsed.</param>
/// <param name="Listing">The VM listing; null exactly when <paramref name="FullSource" /> is.</param>
internal sealed record PapyrusScriptView(
    PapyrusScriptOutcome Outcome,
    string Message,
    string? VirtualPath,
    string? FunctionName,
    string? FunctionSource,
    string? FullSource,
    string? Listing);

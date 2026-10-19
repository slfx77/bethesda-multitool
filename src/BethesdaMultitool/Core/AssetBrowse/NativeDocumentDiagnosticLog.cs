using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Diagnostics;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Writes what the Assets preview no longer shows (the owner's "notes are unnecessary", 2026-10-18): a presented
///     document's diagnostics, and the legacy 3D viewer's scene notes, as ONE log entry each, in English whatever the display
///     language. The Diagnostics page names the log file.
/// </summary>
/// <remarks>
///     <para>
///         A document's entry is a header, <c>[Assets] NAME (SOURCE): COUNTS</c> with Shared's own count texts
///         (<c>SceneDiagnostics.ErrorCount</c>, <c>.WarningCount</c>, <c>.InformationCount</c>, joined by
///         <c>SceneDiagnostics.Join</c>), then one indented line per diagnostic in reader order,
///         <c>SEVERITY CODE: MESSAGE</c>; a message's own line breaks become spaces, so each diagnostic stays one line. Every
///         diagnostic is written (a document holds at most <see cref="ModelDocument.MaximumDiagnostics" />). The entry is
///         Warn when any diagnostic is a warning or an error, else Info.
///     </para>
///     <para>
///         One instance remembers the last adoption it wrote: an adoption whose source identity, name, scene and ordered
///         diagnostics equal the previous one's writes nothing (Shadowkey's frame and skin changes adopt the same slot
///         again), and a document without diagnostics writes nothing. Use on one thread (the pane's dispatcher).
///     </para>
/// </remarks>
internal sealed class NativeDocumentDiagnosticLog
{
    /// <summary>Separates the fields of a dedupe key; no resolved text carries it.</summary>
    private const char KeySeparator = (char)0x1F;

    /// <summary>The log's language: English, whatever the window displays.</summary>
    private static readonly Lazy<IStringCatalog> LogCatalog =
        new(static () => SharedStrings.Create(CultureInfo.GetCultureInfo("en-US")));

    private string? _lastKey;

    /// <summary>
    ///     The entry for an adoption, unless it would repeat the previous adoption's or the document has no diagnostics;
    ///     either way this adoption becomes the previous one.
    /// </summary>
    /// <param name="document">The adopted document.</param>
    /// <param name="sceneIndex">The adopted scene.</param>
    /// <param name="text">The entry to write as one log call, or null.</param>
    /// <param name="level">The entry's level.</param>
    /// <returns>Whether there is an entry to write.</returns>
    /// <exception cref="ArgumentNullException">The document is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The scene index is outside the document.</exception>
    internal bool TryTake(ModelDocument document, int sceneIndex, [NotNullWhen(true)] out string? text, out LogLevel level)
    {
        var rendered = Render(document, sceneIndex);
        text = null;
        level = LogLevel.Info;
        if (rendered is not { } entry)
        {
            _lastKey = null;
            return false;
        }

        if (string.Equals(entry.Key, _lastKey, StringComparison.Ordinal))
        {
            return false;
        }

        _lastKey = entry.Key;
        text = entry.Text;
        level = entry.Level;
        return true;
    }

    /// <summary>Forgets the previous adoption, so the next one is written even when it repeats it (a source was closed).</summary>
    internal void Forget()
    {
        _lastKey = null;
    }

    /// <summary>The one log entry for a document's diagnostics, or null when it has none.</summary>
    /// <param name="document">The document.</param>
    /// <param name="sceneIndex">The presented scene.</param>
    /// <returns>The header line and one indented line per diagnostic.</returns>
    /// <exception cref="ArgumentNullException">The document is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The scene index is outside the document.</exception>
    internal static string? Format(ModelDocument document, int sceneIndex)
    {
        return Render(document, sceneIndex)?.Text;
    }

    /// <summary>The level of a document's entry: Warn when any diagnostic is a warning or an error, else Info.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The level.</returns>
    /// <exception cref="ArgumentNullException">The document is null.</exception>
    internal static LogLevel LevelOf(ModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return document.Diagnostics.Any(static diagnostic => diagnostic.Severity != SceneDiagnosticSeverity.Information)
            ? LogLevel.Warn
            : LogLevel.Info;
    }

    /// <summary>
    ///     The value two adoptions share exactly when one would repeat the other's entry: the source identity, the name,
    ///     the scene and every diagnostic's severity, code and English message in order; null without diagnostics.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="sceneIndex">The presented scene.</param>
    /// <returns>The key, or null.</returns>
    /// <exception cref="ArgumentNullException">The document is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The scene index is outside the document.</exception>
    internal static string? DedupeKey(ModelDocument document, int sceneIndex)
    {
        return Render(document, sceneIndex)?.Key;
    }

    /// <summary>
    ///     The legacy 3D viewer's scene notes (a mesh, an actor, a Daggerfall block) as one Info entry,
    ///     <c>[Assets] NAME: N notes</c> (<c>1 note</c> for one) and one indented line per note; null when there are none.
    /// </summary>
    /// <param name="name">The previewed file's name.</param>
    /// <param name="notes">The scene's notes, in their order.</param>
    /// <returns>The entry, or null.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal static string? FormatSceneNotes(string name, IReadOnlyList<string> notes)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(notes);
        if (notes.Count == 0)
        {
            return null;
        }

        var noun = notes.Count == 1 ? "note" : "notes";
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"[Assets] {name}: {notes.Count} {noun}");
        foreach (var note in notes)
        {
            text.Append(Environment.NewLine).Append("  ").Append(OneLine(note));
        }

        return text.ToString();
    }

    /// <summary>Renders a document's entry once: its text, level and dedupe key; null without diagnostics.</summary>
    /// <param name="document">The document.</param>
    /// <param name="sceneIndex">The presented scene.</param>
    /// <returns>The rendered entry, or null.</returns>
    private static RenderedEntry? Render(ModelDocument document, int sceneIndex)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentOutOfRangeException.ThrowIfNegative(sceneIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(sceneIndex, document.Scenes.Count);
        var diagnostics = document.Diagnostics;
        if (diagnostics.Count == 0)
        {
            return null;
        }

        var catalog = LogCatalog.Value;
        var information = 0;
        var warnings = 0;
        var errors = 0;
        var lines = new StringBuilder();
        var key = new StringBuilder();
        key.Append(document.SourceIdentity).Append(KeySeparator).Append(document.Name).Append(KeySeparator)
            .Append(sceneIndex.ToString(CultureInfo.InvariantCulture));
        foreach (var diagnostic in diagnostics)
        {
            switch (diagnostic.Severity)
            {
                case SceneDiagnosticSeverity.Information:
                    information++;
                    break;
                case SceneDiagnosticSeverity.Warning:
                    warnings++;
                    break;
                default:
                    errors++;
                    break;
            }

            var line = catalog.GetString("SceneDiagnostics.Severity." + diagnostic.Severity) + " " + diagnostic.Code +
                       ": " + OneLine(diagnostic.Message.Resolve(catalog));
            lines.Append(Environment.NewLine).Append("  ").Append(line);
            key.Append(KeySeparator).Append(line);
        }

        var source = document.SourceIdentity ?? catalog.GetString("SceneDiagnostics.Unknown");
        var text = "[Assets] " + document.Name + " (" + source + "): " + Counts(catalog, information, warnings, errors) +
                   lines.ToString();
        return new RenderedEntry(text, warnings + errors > 0 ? LogLevel.Warn : LogLevel.Info, key.ToString());
    }

    /// <summary>Joins the nonzero counts as Shared's diagnostic summary does: errors, then warnings, then information.</summary>
    /// <param name="catalog">The English catalog.</param>
    /// <param name="information">The information count.</param>
    /// <param name="warnings">The warning count.</param>
    /// <param name="errors">The error count.</param>
    /// <returns>The counts text.</returns>
    private static string Counts(IStringCatalog catalog, int information, int warnings, int errors)
    {
        var parts = new List<string>(3);
        if (errors > 0)
        {
            parts.Add(catalog.Format("SceneDiagnostics.ErrorCount", errors));
        }

        if (warnings > 0)
        {
            parts.Add(catalog.Format("SceneDiagnostics.WarningCount", warnings));
        }

        if (information > 0)
        {
            parts.Add(catalog.Format("SceneDiagnostics.InformationCount", information));
        }

        var summary = parts[0];
        for (var index = 1; index < parts.Count; index++)
        {
            summary = catalog.Format("SceneDiagnostics.Join", summary, parts[index]);
        }

        return summary;
    }

    /// <summary>Keeps one note or message on one log line: its line breaks become spaces.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text on one line.</returns>
    private static string OneLine(string text)
    {
        return text.Replace("\r\n", " ", StringComparison.Ordinal).Replace('\r', ' ').Replace('\n', ' ');
    }

    /// <summary>One rendered document entry.</summary>
    /// <param name="Text">The header and the diagnostic lines.</param>
    /// <param name="Level">The entry's level.</param>
    /// <param name="Key">The dedupe key.</param>
    private sealed record RenderedEntry(string Text, LogLevel Level, string Key);
}

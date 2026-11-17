using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Export.Scripts;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionMobile;

/// <summary>What one listing export wrote.</summary>
/// <param name="OutputDirectory">The full path of the directory written into.</param>
/// <param name="Files">The full path of every file written, in the order of the records.</param>
internal sealed record OblivionMobileListingExportSummary(string OutputDirectory, IReadOnlyList<string> Files);

/// <summary>
///     Writes Oblivion mobile script listings as files for <c>export scripts</c>: each OMSC record's <c>Listing</c>
///     field (<see cref="OblivionMobileScriptListing" />, the script in BethesdaMultitool's own notation) goes to
///     <c>&lt;EditorID&gt;&lt;extension&gt;</c>, UTF-8 without a BOM, the text unchanged (lines end in LF, as the field's
///     do). No manifest is written: each listing's header names the script, the build and the text tables.
///     <para>
///         Every target is planned before anything is written. The writer refuses, and then writes nothing and creates
///         no directory: a record whose EditorID is not usable as a file name (empty, a character other than a letter,
///         a digit, <c>_</c> or <c>-</c>, or a Windows device name such as CON); two records whose file names are equal
///         ignoring case (the default file systems of Windows and macOS do not tell them apart); a record without a
///         string <c>Listing</c> field; and, as <see cref="ScriptExportConflictException" />, a target that is a
///         directory, or a file that exists while <c>overwrite</c> is off. An I/O failure during the writes can leave
///         the files written before it.
///     </para>
/// </summary>
internal static class OblivionMobileScriptListingWriter
{
    /// <summary>The record field that holds a script's listing.</summary>
    public const string ListingField = "Listing";

    /// <summary>The extension when the caller gives none.</summary>
    public const string DefaultExtension = ".txt";

    private static readonly UTF8Encoding Utf8WithoutBom = new(false);

    private static readonly string[] DeviceNames = ["CON", "PRN", "AUX", "NUL"];

    /// <summary>Writes one file per record; see the class remarks for the refusals.</summary>
    /// <param name="scripts">The OMSC records to write, in order.</param>
    /// <param name="outputDirectory">The directory; created when missing.</param>
    /// <param name="extension">The extension, with or without its dot (<see cref="ScriptExportFileNamer.NormalizeExtension" />).</param>
    /// <param name="overwrite">Whether an existing file may be replaced.</param>
    /// <returns>What was written.</returns>
    public static OblivionMobileListingExportSummary Write(
        IReadOnlyList<GenericEsmRecord> scripts, string outputDirectory, string extension, bool overwrite)
    {
        ArgumentNullException.ThrowIfNull(scripts);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        ArgumentNullException.ThrowIfNull(extension);

        var normalized = ScriptExportFileNamer.NormalizeExtension(extension);
        var directory = Path.GetFullPath(outputDirectory);
        var planned = new List<(string Path, string Text)>(scripts.Count);
        var owners = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var script in scripts)
        {
            ArgumentNullException.ThrowIfNull(script);
            var stem = StemOf(script);
            var fileName = stem + normalized;
            if (owners.TryGetValue(fileName, out var other))
            {
                throw new InvalidOperationException(
                    $"The script records '{other}' and '{stem}' would both be written to {fileName} (file names are "
                    + "compared ignoring case); nothing was written.");
            }

            owners[fileName] = stem;
            if (!script.Fields.TryGetValue(ListingField, out var value) || value is not string listing)
            {
                throw new InvalidOperationException(
                    $"The script record '{stem}' has no {ListingField} field; nothing was written.");
            }

            planned.Add((Path.Combine(directory, fileName), listing));
        }

        var conflicts = new List<string>();
        foreach (var (path, _) in planned)
        {
            if (Directory.Exists(path) || (!overwrite && File.Exists(path)))
            {
                conflicts.Add(path);
            }
        }

        if (conflicts.Count > 0)
        {
            throw new ScriptExportConflictException(conflicts);
        }

        Directory.CreateDirectory(directory);
        var files = new List<string>(planned.Count);
        foreach (var (path, text) in planned)
        {
            File.WriteAllText(path, text, Utf8WithoutBom);
            files.Add(path);
        }

        return new OblivionMobileListingExportSummary(directory, files);
    }

    /// <summary>The record's EditorID when it can name a file on every host; otherwise it throws.</summary>
    private static string StemOf(GenericEsmRecord script)
    {
        var stem = script.EditorId;
        if (string.IsNullOrEmpty(stem)
            || !stem.All(static c => char.IsLetterOrDigit(c) || c is '_' or '-')
            || IsDeviceName(stem))
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"The script record 0x{script.FormId:X8} has no EditorID usable as a file name ('{stem}'); nothing was written."));
        }

        return stem;
    }

    private static bool IsDeviceName(string stem)
    {
        if (DeviceNames.Contains(stem, StringComparer.OrdinalIgnoreCase))
        {
            return true;
        }

        return stem.Length == 4
               && char.IsAsciiDigit(stem[3])
               && (stem.StartsWith("COM", StringComparison.OrdinalIgnoreCase)
                   || stem.StartsWith("LPT", StringComparison.OrdinalIgnoreCase));
    }
}

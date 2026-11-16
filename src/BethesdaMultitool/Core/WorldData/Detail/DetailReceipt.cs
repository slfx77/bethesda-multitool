using System.Globalization;

namespace BethesdaMultitool.Core.WorldData.Detail;

/// <summary>
///     The detail receipt (design PERF-SECTION 6, PERF-PRESETS 4): the resolved Performance values a capture drew with,
///     as ordered fields. One function writes them for both hosts: <c>render world</c> and <c>render world-terrain</c>
///     print <see cref="Line" />, and the 3D view's window capture copies <see cref="Fields" /> into its capture-state
///     record. The field names, their order and the value words are a format other tools compare, so they are pinned
///     literally by <c>DetailReceiptTests</c>; a later step appends its row's field after the last one and never renames
///     or reorders one.
///     <para>
///         Fields: <c>detail.mode</c> (<c>saved</c>, <c>faithful</c>, <c>performance</c>, <c>quality</c>: the
///         command line's <c>--detail</c> words), <c>detail.preset</c> (<c>faithful</c>, <c>performance</c>,
///         <c>quality</c>), <c>detail.changedRows</c> (the applying rows changed from the preset, by row name in row
///         order), then one field per row: <c>detail.mergedModels</c> with its <c>value</c>, its <c>source</c>
///         (<c>preset</c> or <c>changed</c>; a later step (Trees) may add <c>DetailSource.Environment</c> and its word
///         <c>environment</c>), <c>applies</c> and <c>gameRead</c>; then what the host drew with
///         (design PERF-SECTION 6, step P2):
///         <c>detail.renderDistanceUnits</c> (the 3D view's draw distance in game units), <c>memory.decodedCacheBytes</c>
///         (the reference mesh cache's decoded-mesh budget) and <c>memory.uploadRingBytes</c> (the upload ring's bytes
///         per frame), each null where the host has no such value or does not record it (the command line records none
///         of the three in P2). <c>detail.showImposters</c> (PERF-SECTION 6) is withdrawn with the Small clutter fade
///         row (PERF-PRESETS2 4.4).
///     </para>
///     <para>
///         Then the View rows (design PERF-P3B 4.2), each a row as above: <c>detail.drawDistance</c>,
///         <c>detail.lodDistance</c> and <c>detail.cellLods</c>. The value of the two distance fields is the chosen
///         value's word as a string (<c>best</c>, <c>low</c>, <c>game</c>, <c>never</c>, or the cells as
///         <see cref="DetailValueWords.Cells" /> writes them: <c>40</c>, <c>39.06</c>), never game units (the drawn
///         distance is <c>detail.renderDistanceUnits</c>) and never a <see cref="DetailValue" />; Cell LODs' value is a
///         boolean. A row that does not apply (an unnamed or orthographic view, a game outside Morrowind to
///         Starfield, and Cell LODs in every game today) prints Faithful's value with <c>applies=false</c>.
///     </para>
///     <para>
///         Then Ground detail (FO76-CLIPMAP-DRAW r2 7.2), a row as the distance rows: <c>detail.groundDetail</c>,
///         its value <c>game</c> or the cells (<c>8</c> to <c>64</c>). It applies to Fallout 76 under a perspective
///         view only, so the command line's orthographic captures print <c>game</c> with <c>applies=false</c>.
///     </para>
/// </summary>
internal static class DetailReceipt
{
    /// <summary>The mode field: which settings the values were resolved from.</summary>
    internal const string ModeField = "detail.mode";

    /// <summary>The preset field: the preset the rows follow.</summary>
    internal const string PresetField = "detail.preset";

    /// <summary>The changed rows field: the applying rows whose value is changed from the preset.</summary>
    internal const string ChangedRowsField = "detail.changedRows";

    /// <summary>The Merged models row (Fallout 4).</summary>
    internal const string MergedModelsField = "detail.mergedModels";

    /// <summary>The draw distance field: the 3D view's draw distance in game units.</summary>
    internal const string RenderDistanceUnitsField = "detail.renderDistanceUnits";

    /// <summary>The decoded-mesh cache field: the reference mesh cache's decoded-mesh budget in bytes.</summary>
    internal const string DecodedCacheBytesField = "memory.decodedCacheBytes";

    /// <summary>The upload ring field: the upload ring's bytes per frame.</summary>
    internal const string UploadRingBytesField = "memory.uploadRingBytes";

    /// <summary>The Draw distance row (design PERF-P3B 4.2): its value is the chosen word, not units.</summary>
    internal const string DrawDistanceField = "detail.drawDistance";

    /// <summary>The LOD distance row: its value is the chosen word, not units.</summary>
    internal const string LodDistanceField = "detail.lodDistance";

    /// <summary>The Cell LODs row.</summary>
    internal const string CellLodsField = "detail.cellLods";

    /// <summary>
    ///     The Ground detail row (Fallout 76; FO76-CLIPMAP-DRAW r2 7.2): its value is the chosen word, <c>game</c> or
    ///     the cells (<c>64</c>), never texels.
    /// </summary>
    internal const string GroundDetailField = "detail.groundDetail";

    /// <summary>The field names in the order <see cref="Fields" /> writes them.</summary>
    internal static IReadOnlyList<string> FieldNames { get; } =
    [
        ModeField, PresetField, ChangedRowsField, MergedModelsField, RenderDistanceUnitsField, DecodedCacheBytesField,
        UploadRingBytesField, DrawDistanceField, LodDistanceField, CellLodsField, GroundDetailField
    ];

    /// <summary>
    ///     The receipt's fields in order. Values: a string for the mode and the preset, a string array for the changed
    ///     rows, per row a dictionary with <c>value</c>, <c>source</c>, <c>applies</c> and <c>gameRead</c> in that
    ///     order, then the host's three values as given (null where it has none), then the three View rows and Ground
    ///     detail as dictionaries of the same four keys, whose distance and Ground detail values are strings
    ///     (<see cref="DetailValueWords.Text" />). Every value is a type the window's trace writer takes (string, bool,
    ///     a number, a string array, a dictionary of those). The window capture serializes them as they are.
    /// </summary>
    /// <param name="resolved">The values the capture drew with.</param>
    /// <param name="renderDistanceUnits">The draw distance in game units; null where the host has none (the command line).</param>
    /// <param name="decodedCacheBytes">The decoded-mesh cache budget in bytes; null where not recorded.</param>
    /// <param name="uploadRingBytes">The upload ring's bytes per frame; null where not recorded.</param>
    /// <returns>One entry per field name of <see cref="FieldNames" />, in that order.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A mode, preset or source this receipt has no word for.</exception>
    internal static IReadOnlyList<KeyValuePair<string, object?>> Fields(
        ResolvedViewerDetail resolved, float? renderDistanceUnits, long? decodedCacheBytes, long? uploadRingBytes)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        return
        [
            new KeyValuePair<string, object?>(ModeField, ModeName(resolved.Mode)),
            new KeyValuePair<string, object?>(PresetField, PresetName(resolved.Preset)),
            new KeyValuePair<string, object?>(ChangedRowsField, ViewerDetailPresets.ChangedRows(resolved).ToArray()),
            new KeyValuePair<string, object?>(MergedModelsField, Row(resolved.MergedModels)),
            new KeyValuePair<string, object?>(RenderDistanceUnitsField, renderDistanceUnits),
            new KeyValuePair<string, object?>(DecodedCacheBytesField, decodedCacheBytes),
            new KeyValuePair<string, object?>(UploadRingBytesField, uploadRingBytes),
            new KeyValuePair<string, object?>(DrawDistanceField, ValueRow(resolved.DrawDistance)),
            new KeyValuePair<string, object?>(LodDistanceField, ValueRow(resolved.LodDistance)),
            new KeyValuePair<string, object?>(CellLodsField, Row(resolved.CellLods)),
            new KeyValuePair<string, object?>(GroundDetailField, ValueRow(resolved.GroundDetail))
        ];
    }

    /// <summary>
    ///     The receipt as one line, for the command line: <c>name=value</c> per field in order, joined by <c>"; "</c>; a
    ///     list as <c>[a, b]</c> (<c>[]</c> when empty), a row as <c>{value=..., source=..., applies=..., gameRead=...}</c>,
    ///     booleans as <c>true</c> and <c>false</c>, numbers in the invariant culture, an absent value as <c>null</c>.
    ///     Machine words only, so the line is not localized.
    /// </summary>
    /// <param name="resolved">The values the capture drew with.</param>
    /// <param name="renderDistanceUnits">As <see cref="Fields" />.</param>
    /// <param name="decodedCacheBytes">As <see cref="Fields" />.</param>
    /// <param name="uploadRingBytes">As <see cref="Fields" />.</param>
    /// <returns>The line.</returns>
    internal static string Line(
        ResolvedViewerDetail resolved, float? renderDistanceUnits, long? decodedCacheBytes, long? uploadRingBytes)
    {
        return string.Join("; ", Fields(resolved, renderDistanceUnits, decodedCacheBytes, uploadRingBytes)
            .Select(static field => field.Key + "=" + Text(field.Value)));
    }

    /// <summary>
    ///     The mode's word, the <c>--detail</c> value that selects it: <see cref="DetailMode.Defaults" /> is
    ///     <c>faithful</c> (it is Faithful with no row changed).
    /// </summary>
    /// <param name="mode">The mode.</param>
    /// <returns><c>saved</c>, <c>faithful</c>, <c>performance</c> or <c>quality</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode" /> is not a member of <see cref="DetailMode" />.</exception>
    internal static string ModeName(DetailMode mode)
    {
        return mode switch
        {
            DetailMode.Saved => "saved",
            DetailMode.Defaults => "faithful",
            DetailMode.Performance => "performance",
            DetailMode.Quality => "quality",
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown detail mode.")
        };
    }

    /// <summary>The preset's word.</summary>
    /// <param name="preset">The preset.</param>
    /// <returns><c>faithful</c>, <c>performance</c> or <c>quality</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="preset" /> is not a member of <see cref="DetailPreset" />.</exception>
    internal static string PresetName(DetailPreset preset)
    {
        return preset switch
        {
            DetailPreset.Faithful => "faithful",
            DetailPreset.Performance => "performance",
            DetailPreset.Quality => "quality",
            _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, "Unknown detail preset.")
        };
    }

    /// <summary>
    ///     A row's source word: <see cref="DetailSource.Default" /> (the active preset's value, or Faithful's where the
    ///     row does not apply) is <c>preset</c>; <see cref="DetailSource.Saved" /> (a row changed from the preset) is
    ///     <c>changed</c>. A later step (Trees) may add <c>DetailSource.Environment</c> as <c>environment</c>.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns><c>preset</c> or <c>changed</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="source" /> is not a member of <see cref="DetailSource" />.</exception>
    internal static string SourceName(DetailSource source)
    {
        return source switch
        {
            DetailSource.Default => "preset",
            DetailSource.Saved => "changed",
            _ => throw new ArgumentOutOfRangeException(nameof(source), source, "Unknown detail source.")
        };
    }

    /// <summary>One row's value, source, whether it applies and whether the game's value is read, in that order.</summary>
    private static Dictionary<string, object?> Row<T>(ResolvedDetailValue<T> row)
    {
        return new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["value"] = row.Value,
            ["source"] = SourceName(row.Source),
            ["applies"] = row.Applies,
            ["gameRead"] = row.GameRead
        };
    }

    /// <summary>
    ///     A distance row as <see cref="Row{T}" /> writes it, with its value as the chosen word, a string
    ///     (<see cref="DetailValueWords.Text" />): a <see cref="DetailValue" /> is never a field value, since the
    ///     window's trace writer throws on a type it does not list (design PERF-P3B X5).
    /// </summary>
    private static Dictionary<string, object?> ValueRow(ResolvedDetailValue<DetailValue> row)
    {
        return new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["value"] = DetailValueWords.Text(row.Value),
            ["source"] = SourceName(row.Source),
            ["applies"] = row.Applies,
            ["gameRead"] = row.GameRead
        };
    }

    /// <summary>A field value as <see cref="Line" /> writes it.</summary>
    private static string Text(object? value)
    {
        return value switch
        {
            null => "null",
            string text => text,
            bool flag => flag ? "true" : "false",
            string[] names => "[" + string.Join(", ", names) + "]",
            Dictionary<string, object?> row =>
                "{" + string.Join(", ", row.Select(static entry => entry.Key + "=" + Text(entry.Value))) + "}",
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? string.Empty
        };
    }
}

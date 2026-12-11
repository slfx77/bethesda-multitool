using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Worlds.MapExport;
using Slfx77.Multitool.Core.Models.Export;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>What an export from Explore &gt; Maps wrote, or why it wrote nothing.</summary>
/// <param name="Written">The files written, in the order the export reports them; empty when nothing was written.</param>
/// <param name="Refusal">The export's own words when it wrote nothing (or not all), else null.</param>
internal sealed record TravelsExportOutcome(IReadOnlyList<string> Written, string? Refusal)
{
    /// <summary>Whether every file the export means to write was written.</summary>
    public bool Succeeded => Refusal is null && Written.Count > 0;
}

/// <summary>
///     The exports Explore &gt; Maps offers for a Stormhold or Dawnstar map (the owner's ruling of November 24, 2026:
///     "Yes, add GUI export"), each the command line's own route with the same inputs, so the app and the CLI write the
///     same files: the map's 3D model as GLB or as a Blender package (<c>scene convert &lt;install&gt; -e
///     travels/dungeon/N --include markers</c>, <see cref="BethesdaSceneWorkflow.ConvertAsync" />), its floor plan
///     (<c>classic map export --world-entry travels/dungeon/N</c>, <see cref="MobileWorldMapExport.Export" />) and
///     the view area of the game's screen at a place (<c>classic screen export</c>, <see cref="TravelsScreenExport.Export" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>Choices.</b> The model export takes the source's default layers with the object cards included, as the 3D
///         view shows them by default; it replaces an existing file, because the save dialog has already asked. The floor
///         plan is the default texture document at the bounded default scale; the game's screen draws its objects.
///         Nothing here opens a window or reads the screen.
///     </para>
///     <para>
///         <b>Errors.</b> A refusal the command line prints as an error line (a file error, an access refusal, unreadable
///         or unsupported data, a refused entry, or the Blender writer's preflight) is returned as
///         <see cref="TravelsExportOutcome.Refusal" />; cancellation is thrown. Call off the UI thread.
///     </para>
/// </remarks>
internal static class TravelsExportActions
{
    /// <summary>The model writer of a GLB file.</summary>
    public const string GlbFormat = "glb";

    /// <summary>The model writer of a Blender package.</summary>
    public const string BlenderFormat = "blend";

    /// <summary>Whether Explore &gt; Maps offers these exports for an entry: a Stormhold or Dawnstar map, or the layout.</summary>
    /// <param name="game">The source's game.</param>
    /// <param name="entryId">The entry's identity.</param>
    /// <returns>True for Stormhold's or Dawnstar's layout and maps.</returns>
    public static bool IsOfferedFor(BethesdaGame game, string? entryId)
    {
        return game is BethesdaGame.Stormhold or BethesdaGame.Dawnstar && entryId is not null &&
               (entryId == TravelsWorldIds.Layout || OffersModel(entryId));
    }

    /// <summary>Whether an entry has a model and a game screen to export: a map, not the layout.</summary>
    /// <param name="entryId">The entry's identity.</param>
    /// <returns>True for <c>travels/dungeon/N</c>.</returns>
    public static bool OffersModel(string? entryId)
    {
        return entryId is not null && entryId.StartsWith(TravelsWorldIds.MapPrefix, StringComparison.Ordinal);
    }

    /// <summary>The file name a save dialog suggests for an entry's model: its identity with each slash an underscore.</summary>
    /// <param name="entryId">The entry's identity.</param>
    /// <param name="format">The writer, the file's extension.</param>
    /// <returns>The name, such as <c>travels_dungeon_2.glb</c>.</returns>
    public static string SuggestedName(string entryId, string format)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entryId);
        return entryId.Replace('/', '_') + "." + format;
    }

    /// <summary>
    ///     Writes a map's 3D model, the cards included, to one file: converted into a staging folder (a container entry's
    ///     output is a folder) and moved to <paramref name="outputPath" />, replacing a file there.
    /// </summary>
    /// <param name="input">The install: the JAR, or the folder it was unpacked into.</param>
    /// <param name="entryId">The map, <c>travels/dungeon/N</c>.</param>
    /// <param name="outputPath">The file to write (its extension follows the format).</param>
    /// <param name="format"><see cref="GlbFormat" /> or <see cref="BlenderFormat" />.</param>
    /// <param name="memory">The memory admission gate; null uses the process observer's, as the command line does.</param>
    /// <param name="cancellationToken">Cancels reading and writing.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="ArgumentException">A blank input, entry or output, or another format.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public static async Task<TravelsExportOutcome> ModelAsync(string input, string entryId, string outputPath,
        string format, ModelMemoryGate? memory = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(input);
        ArgumentException.ThrowIfNullOrWhiteSpace(entryId);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        if (format is not (GlbFormat or BlenderFormat))
        {
            throw new ArgumentException("A map exports as " + GlbFormat + " or " + BlenderFormat + ".",
                nameof(format));
        }

        if (!SceneLayerOptions.TryCreate(SceneLayerOptions.DefaultLayers, [SceneLayerKinds.Markers], out var layers,
                out var layerError))
        {
            return new TravelsExportOutcome([], layerError);
        }

        var writer = format == BlenderFormat ? BethesdaModelWorkflow.CreateBlenderWriterOptions(null, null, null) : null;
        var options = new ModelConvertOptions(format, 1, true, layers, writer);
        var target = Path.GetFullPath(outputPath);
        // A container entry's output is a FOLDER (scene convert writes <folder>/<install>/travels/dungeon/N.<format>), so
        // the model is converted into a staging folder of its own and moved to the file the save dialog named.
        var staging = Directory.CreateTempSubdirectory("bmt-travels-export-");
        try
        {
            if (await BethesdaModelWorkflow.PreflightWriterAsync(options, null, cancellationToken).ConfigureAwait(false)
                is { } refusal)
            {
                return new TravelsExportOutcome([], refusal);
            }

            var result = await BethesdaSceneWorkflow.ConvertAsync(input, entryId, false, staging.FullName, options,
                null, null, memory, cancellationToken).ConfigureAwait(false);
            var converted = result.Items
                .Where(static item => item.Outcome == ModelItemOutcome.Converted && item.Item.OutputPath is not null)
                .Select(static item => item.Item.OutputPath!)
                .ToArray();
            if (result.ExitCode != 0 || converted.Length != 1)
            {
                using var text = new StringWriter();
                ModelConvertTextFormatter.Write(text, result, cancellationToken);
                return new TravelsExportOutcome([], text.ToString().Trim());
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(converted[0], target, true);
            return new TravelsExportOutcome([target], null);
        }
        catch (Exception failure) when (IsRefusal(failure))
        {
            return new TravelsExportOutcome([], failure.Message);
        }
        finally
        {
            try
            {
                staging.Delete(true);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                // A staging folder left behind under the temporary folder is harmless; the model was moved or refused.
            }
        }
    }

    /// <summary>Writes a map's floor plan into a folder, as <c>classic map export</c> names it.</summary>
    /// <param name="input">The install.</param>
    /// <param name="entryId">The map, <c>travels/dungeon/N</c>, or the layout <c>travels/dungeons</c>.</param>
    /// <param name="outputDir">The folder.</param>
    /// <param name="cancellationToken">Cancels loading, drawing and each file's publication.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public static TravelsExportOutcome FloorPlan(string input, string entryId, string outputDir,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var layers = MobileWorldMapExport.Export(input, entryId, null, MobileWorldMapExport.Textures, null, outputDir,
                cancellationToken);
            return new TravelsExportOutcome(layers.Select(static layer => layer.Path).ToArray(), null);
        }
        catch (Exception failure) when (IsRefusal(failure))
        {
            return new TravelsExportOutcome([], failure.Message);
        }
    }

    /// <summary>Writes the view area of the game's screen at a place, and its report, into a folder (new files only).</summary>
    /// <param name="input">The install.</param>
    /// <param name="place">The map, cell and facing (1 to 4: north, east, south, west).</param>
    /// <param name="outputDir">The folder.</param>
    /// <param name="cancellationToken">Cancels the generation and each file's publication.</param>
    /// <returns>The outcome: the picture, then the report.</returns>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public static TravelsExportOutcome Screen(string input, TravelsScreenPlace place, string outputDir,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var result = TravelsScreenExport.Export(input, TravelsWorldIds.Map(place.MapId),
                place.X.ToString(System.Globalization.CultureInfo.InvariantCulture) + "," +
                place.Y.ToString(System.Globalization.CultureInfo.InvariantCulture),
                FacingLetter(place.Facing), outputDir, true, cancellationToken);
            return new TravelsExportOutcome([result.PicturePath, result.ReportPath], null);
        }
        catch (Exception failure) when (IsRefusal(failure))
        {
            return new TravelsExportOutcome([], failure.Message);
        }
    }

    /// <summary>Whether an exception is a refusal the command line prints as an error line, never a defect.</summary>
    private static bool IsRefusal(Exception failure)
    {
        return failure is IOException or UnauthorizedAccessException or InvalidDataException
            or InvalidOperationException or NotSupportedException or SceneUsageException
            || failure is ArgumentException and not ArgumentNullException;
    }

    /// <summary>The command line's letter of a facing, 1 to 4.</summary>
    private static string FacingLetter(int facing)
    {
        return facing switch
        {
            1 => "n",
            2 => "e",
            3 => "s",
            4 => "w",
            _ => throw new ArgumentOutOfRangeException(nameof(facing), facing, "A facing is 1 to 4.")
        };
    }
}

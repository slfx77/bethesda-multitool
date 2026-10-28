// SPDX-License-Identifier: 0BSD
using System.CommandLine;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool.CLI.Commands.Analysis;

/// <summary>A bounded CPU preview of the same effective terrain and water used by the 2D map.</summary>
internal static class WorldPreviewCommand
{
    /// <summary>Limits one preview to at most 1056 by 1056 pixels before terrain decoding.</summary>
    internal const int MaximumCellsPerSide = 32;

    /// <summary>Creates a windowless preview command; authored heightmap export remains independent.</summary>
    internal static Command Create()
    {
        var command = new Command("preview", CliText.Get("Cli_WorldPreview_Help"));
        var input = new Argument<string>("input") { Description = CliText.Get("Cli_WorldCommand_CreateHeightmapCommand_inputArg_Help") };
        var output = new Option<string>("-o", "--output") { Required = true, Description = CliText.Get("Cli_WorldPreview_Output") };
        var world = new Option<string>("-w", "--worldspace") { Required = true, Description = CliText.Get("Cli_WorldPreview_World") };
        var x = new Option<int>("--x") { Required = true, Description = CliText.Get("Cli_WorldPreview_X") };
        var y = new Option<int>("--y") { Required = true, Description = CliText.Get("Cli_WorldPreview_Y") };
        var size = new Option<int>("--size") { DefaultValueFactory = _ => 8, Description = CliText.Get("Cli_WorldPreview_Size") };
        var colorful = new Option<bool>("--colorful") { Description = CliText.Get("Cli_WorldPreview_Colorful") };
        var noWater = new Option<bool>("--no-water") { Description = CliText.Get("Cli_WorldPreview_NoWater") };
        var loadOrder = LoadOrderOptions.CreateOption();
        var allowMissing = LoadOrderOptions.CreateAllowMissingMastersOption();
        command.Arguments.Add(input);
        foreach (var option in new Option[] { output, world, x, y, size, colorful, noWater, loadOrder, allowMissing })
        {
            command.Options.Add(option);
        }
        command.SetAction((parsed, token) => RunAsync(parsed.GetValue(input)!, parsed.GetValue(output)!,
            parsed.GetValue(world)!, parsed.GetValue(x), parsed.GetValue(y), parsed.GetValue(size),
            parsed.GetValue(colorful), !parsed.GetValue(noWater), parsed.GetValue(loadOrder),
            parsed.GetValue(allowMissing), token));
        return command;
    }

    /// <summary>Retains selected source ownership through rendering and cancellable PNG publication.</summary>
    private static async Task<int> RunAsync(string input, string output, string selector, int x, int y, int size,
        bool colorful, bool showWater, string[]? loadOrder, bool allowMissing, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            ValidateRegion(x, y, size);
            ValidateDestination(output);
            var selected = await SelectedViewCli.LoadAsync(input, loadOrder, allowMissing, token);
            // Retain lazy BTD/source ownership until rendering and PNG publication have both finished.
            using var loaded = selected is null ? await CliSemanticLoader.TryLoadAsync(input, "Loading world data...",
                new SemanticFileLoadOptions { FileType = AnalysisFileType.EsmFile }, token) : null;
            token.ThrowIfCancellationRequested();
            var records = selected?.Records ?? loaded?.Records;
            if (records is null) { return 1; }
            var exactSelector = selected is null ? selector : $"0x{selected.Index.ResolveTarget(selector, selected.Order):X8}";
            var world = SelectWorld(records, exactSelector);
            var palette = colorful ? HeightmapColorScheme.Colorful : HeightmapColorScheme.DefaultForGame(records.Game, input);
            var preview = Render(records, world, x, y, size, palette, showWater, token);
            await SaveAsync(preview, output, token);
            Console.WriteLine($"World: 0x{world.FormId:X8} {world.EditorId ?? world.FullName}; game: {records.Game}");
            foreach (var source in selected?.Order.Entries.Select(entry => entry.Path) ?? [Path.GetFullPath(input)])
            {
                Console.WriteLine("Source: " + source);
            }
            Console.WriteLine($"Requested cells: X {x}..{(long)x + size - 1}, Y {y}..{(long)y + size - 1}.");
            Console.WriteLine($"Rendered cells: X {preview.MinX}..{(long)preview.MinX + preview.Width / 33 - 1}, " +
                $"Y {(long)preview.MaxY - preview.Height / 33 + 1}..{preview.MaxY}; north is up; {preview.Width} x {preview.Height} pixels.");
            Console.WriteLine($"Visible terrain cells: {preview.CellCount}; engine-default planes: {preview.DefaultPlaneCount}; " +
                $"authored/runtime/BTD heights: {preview.CellCount - preview.DefaultPlaneCount}.");
            Console.WriteLine($"Palette: {palette.Name}; water overlay: {showWater}; visible terrain alpha: 255; " +
                "absent terrain alpha: 0; a hidden quadrant shows only the water the engine keeps over it.");
            Console.WriteLine("2D elevation preview normalized within this region; no textures, objects, 3D materials or runtime state are captured.");
            Console.WriteLine("PNG: " + Path.GetFullPath(output));
            return 0;
        }
        catch (OperationCanceledException) { return 130; }
        catch (Exception failure) when (failure is not OutOfMemoryException and not StackOverflowException)
        {
            Console.Error.WriteLine("world preview: " + failure.Message);
            return 1;
        }
    }

    /// <summary>Resolves one exact FormID or EditorID, never a substring or a default world.</summary>
    internal static WorldspaceRecord SelectWorld(RecordCollection records, string selector)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(selector);
        var id = CliHelpers.ParseFormId(selector);
        var matches = records.Worldspaces.Where(world => id.HasValue ? world.FormId == id.Value :
            string.Equals(world.EditorId, selector, StringComparison.OrdinalIgnoreCase)).Take(2).ToArray();
        return matches.Length switch
        {
            1 => matches[0],
            0 => throw new ArgumentException($"No world matches the exact selector '{selector}'."),
            _ => throw new ArgumentException($"The world selector '{selector}' is ambiguous; use an exact unique FormID.")
        };
    }

    /// <summary>Bounds cell arithmetic before any terrain decoder or pixel allocation is reached.</summary>
    internal static void ValidateRegion(int x, int y, int size)
    {
        if (size is < 1 or > MaximumCellsPerSide || (long)x + size - 1 > int.MaxValue || (long)y + size - 1 > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(size), "The preview must cover 1–32 cells per side within signed grid coordinates.");
        }
    }

    /// <summary>Selects one exact square and optional one-cell texture context without decoding heights.</summary>
    /// <param name="world">The already selected world; interior and unpositioned cells are excluded.</param>
    /// <param name="x">Requested minimum cell X.</param>
    /// <param name="y">Requested minimum cell Y.</param>
    /// <param name="size">Requested cells per side, independently of context padding.</param>
    /// <param name="token">Cancellation while selecting metadata.</param>
    /// <param name="padding">Zero for the CPU preview, or one for native neighbor-texture context.</param>
    /// <returns>Borrowed cell records keyed by unique selected grid coordinates.</returns>
    /// <exception cref="InvalidDataException">Two selected cells occupy the same grid position.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The request or padded coordinates exceed their bounds.</exception>
    internal static Dictionary<(int X, int Y), CellRecord> SelectRegion(WorldspaceRecord world, int x, int y,
        int size, CancellationToken token, int padding = 0)
    {
        token.ThrowIfCancellationRequested();
        ValidateRegion(x, y, size);
        if (padding is < 0 or > 1 || (long)x - padding < int.MinValue || (long)y - padding < int.MinValue ||
            (long)x + size - 1 + padding > int.MaxValue || (long)y + size - 1 + padding > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(padding), "The selected cell context exceeds signed grid coordinates.");
        }
        var region = new Dictionary<(int X, int Y), CellRecord>();
        foreach (var cell in world.Cells)
        {
            token.ThrowIfCancellationRequested();
            if (cell.IsInterior || cell.GridX is not { } cx || cell.GridY is not { } cy ||
                cx < (long)x - padding || cy < (long)y - padding ||
                (long)cx >= (long)x + size + padding || (long)cy >= (long)y + size + padding) { continue; }
            if (!region.TryAdd((cx, cy), cell))
            {
                throw new InvalidDataException($"Ambiguous selected cells at ({cx}, {cy}); no preview was written.");
            }
        }
        return region;
    }

    /// <summary>
    ///     Renders only the selected square. Missing coverage has no terrain or water alpha; a hidden quadrant, and a
    ///     cell the engine hides whole, shows only the water the engine keeps over it (EngineCellWater): the untinted
    ///     water color at the mask's coverage, none with the water off.
    /// </summary>
    internal static Preview Render(RecordCollection records, WorldspaceRecord world, int x, int y, int size,
        HeightmapColorScheme palette, bool showWater, CancellationToken token)
    {
        var region = SelectRegion(world, x, y, size, token);
        var visible = HeightmapRenderer.GetTerrainCells(region.Values, cancellationToken: token);
        token.ThrowIfCancellationRequested();
        var water = WorldWaterCatalog.Create(records.Worldspaces, records.Game);
        var defaultWater = water.Get(world.FormId).Height;
        // With the water drawn, a cell hidden whole whose water the engine keeps widens the image; with it off, such a
        // cell shows nothing, so a square of only hidden cells still refuses rather than writing a transparent image.
        var data = HeightmapRenderer.ComputeHeightmapData(region.Values.ToList(), defaultWater, waterCatalog: water,
                       includeHiddenLandWater: showWater, cancellationToken: token) ??
                   throw new InvalidOperationException("The selected region has no visible terrain.");
        token.ThrowIfCancellationRequested();
        var rgba = HeightmapRenderer.ApplyTintAndWater(data.Grayscale, data.WaterMask, data.Width, data.Height, palette, showWater);
        var coverage = visible.ToDictionary(item => (item.Cell.GridX!.Value, item.Cell.GridY!.Value), item => item.Terrain.HiddenQuadrants);
        HashSet<(int, int)> waterOnly = showWater
            ? HeightmapRenderer.GetHiddenLandWaterCells(region.Values, defaultWater, waterCatalog: water,
                    cancellationToken: token)
                .Select(item => (item.Cell.GridX.GetValueOrDefault(), item.Cell.GridY.GetValueOrDefault()))
                .ToHashSet()
            : [];
        for (var py = 0; py < data.Height; py++)
        {
            token.ThrowIfCancellationRequested();
            for (var px = 0; px < data.Width; px++)
            {
                var grid = (data.MinCellX + px / 33, data.MaxCellY - py / 33);
                var drawnTerrain = coverage.TryGetValue(grid, out var hidden);
                if (drawnTerrain && !LandQuadrants.IsPixelHidden(hidden, px % 33, py % 33, 33))
                {
                    continue;
                }

                // A hidden quadrant or a cell hidden whole: only the water the engine keeps over it. A gap keeps its
                // blurred bleed hidden.
                var pixel = (py * data.Width + px) * 4;
                var waterAlpha = showWater && (drawnTerrain || waterOnly.Contains(grid))
                    ? data.WaterMask[py * data.Width + px]
                    : (byte)0;
                if (waterAlpha > 0)
                {
                    rgba[pixel] = HeightmapRenderer.WaterR;
                    rgba[pixel + 1] = HeightmapRenderer.WaterG;
                    rgba[pixel + 2] = HeightmapRenderer.WaterB;
                }

                rgba[pixel + 3] = waterAlpha;
            }
        }
        return new(rgba, data.Width, data.Height, data.MinCellX, data.MaxCellY, visible.Count,
            visible.Count(item => item.Cell.Heightmap?.IsEngineDefault == true));
    }

    /// <summary>Publishes only a complete PNG and leaves existing destinations untouched.</summary>
    internal static Task SaveAsync(Preview preview, string output, CancellationToken token) =>
        SaveRgbaAsync(preview.Pixels, preview.Width, preview.Height, output, token);

    /// <summary>Atomically publishes validated RGBA pixels without overwriting an existing destination.</summary>
    /// <param name="pixels">Complete row-major RGBA bytes, borrowed until the returned task completes.</param>
    /// <param name="width">Positive pixel width.</param>
    /// <param name="height">Positive pixel height.</param>
    /// <param name="output">New PNG destination.</param>
    /// <param name="token">Cancellation before publication; temporary files are removed on failure.</param>
    /// <returns>Completion only after the complete temporary PNG has moved to its final destination.</returns>
    internal static async Task SaveRgbaAsync(byte[] pixels, int width, int height, string output, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(pixels);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        if (pixels.Length != checked(width * height * 4))
        {
            throw new ArgumentException("RGBA pixels must contain exactly width times height times four bytes.", nameof(pixels));
        }
        ValidateDestination(output);
        var path = Path.GetFullPath(output);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                PngWriter.WriteRgba(pixels, width, height, stream);
                await stream.FlushAsync(token);
            }
            token.ThrowIfCancellationRequested();
            File.Move(temporary, path, overwrite: false);
        }
        finally
        {
            if (File.Exists(temporary)) { File.Delete(temporary); }
        }
    }

    /// <summary>Refuses non-PNG or existing destinations before loading a source or creating a temporary file.</summary>
    internal static void ValidateDestination(string output)
    {
        if (!string.Equals(Path.GetExtension(output), ".png", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The preview output must be a new .png file.");
        }
        if (File.Exists(output) || Directory.Exists(output)) { throw new IOException("Output already exists: " + output); }
    }

    /// <summary>Bounded map pixels and the effective cell coverage from which they were derived.</summary>
    internal sealed record Preview(byte[] Pixels, int Width, int Height, int MinX, int MaxY, int CellCount, int DefaultPlaneCount);
}

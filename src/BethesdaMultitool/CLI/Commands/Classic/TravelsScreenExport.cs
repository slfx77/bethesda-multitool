using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Worlds.Travels;
using Slfx77.Multitool.Core.Operations;

namespace BethesdaMultitool.CLI.Commands.Classic;

/// <summary>What <c>classic screen export</c> wrote.</summary>
/// <param name="PicturePath">The PNG of the view area.</param>
/// <param name="ReportPath">The report beside it.</param>
/// <param name="Report">The report's lines, as written.</param>
internal sealed record TravelsScreenExportResult(string PicturePath, string ReportPath, ImmutableArray<string> Report);

/// <summary>
///     <c>classic screen export</c> for Stormhold and Dawnstar: the view area of the game's screen, 176 x 156 pixels, for
///     one map, cell and facing, written as a PNG with a report beside it.
/// </summary>
/// <remarks>
///     <para>
///         <b>Input.</b> The game's JAR or the folder it was unpacked into, as the classic locator detects them. The
///         map tables are read as the world adapter reads them (<see cref="TravelsWorldInstall" />), every map's interior
///         is generated (<see cref="TravelsWorldInteriors" />), the view pictures are read from the same install
///         (<see cref="TravelsPictureStore" />), and the frame is drawn by <see cref="TravelsViewCompositor" /> over the
///         engine's cell read of the whole world (<see cref="TravelsCellSampler" />), bound to the viewer's map. The
///         objects of every map are placed by the game's object step (<see cref="TravelsWorldObjects" />) and drawn
///         over the walls by <see cref="TravelsViewObjectPass" /> unless --no-objects is given. The player's cell is
///         always read from the object grid; the cells the view reads carry the object bits unless --no-objects is
///         given.
///     </para>
///     <para>
///         <b>Refusals first.</b> The entry, the cell and the facing are parsed, the install detected, every map
///         generated, the player's cell checked and the pictures read before any output is opened; each refusal is an
///         <see cref="InvalidOperationException" />, an <see cref="InvalidDataException" /> or an
///         <see cref="IOException" />, which the command prints as an error with exit code 1. A map the generator
///         refuses refuses the whole world, because the game's own load stops at such a map. The player's cell must be
///         one the game lets a step end on: not rock, a person or a monster (a warp cell is accepted, as no
///         specification gives a rule for it).
///     </para>
///     <para>
///         <b>New files only.</b> Both outputs are checked before either is written and an existing one refuses the
///         export, as the Oblivion mobile export does. (<c>classic map export</c> of a Travels entry overwrites its PNG;
///         this command does not.) Each file is published complete or not at all; a failure or a cancellation between
///         the two leaves the PNG without its report.
///     </para>
/// </remarks>
internal static class TravelsScreenExport
{
    /// <summary>The output directory when <c>-o</c> is not given.</summary>
    public const string DefaultOutput = "TestOutput/classic-screens";

    /// <summary>Writes the view area of one map, cell and facing and its report (see the type remarks).</summary>
    /// <param name="input">The game's JAR, or the folder it was unpacked into.</param>
    /// <param name="entryId">The map, <c>travels/dungeon/N</c> exactly as the world catalog lists it.</param>
    /// <param name="cell">The player's cell as <c>x,y</c>.</param>
    /// <param name="facing">The facing: n, e, s or w.</param>
    /// <param name="outputDir">The output directory.</param>
    /// <param name="drawObjects">Whether the monsters, chests and people in view are drawn (not with --no-objects).</param>
    /// <param name="cancellationToken">Checked between the steps and handed to the generation and each publication.</param>
    /// <returns>The two paths and the report's lines.</returns>
    /// <exception cref="ArgumentException">The input or the output directory is blank.</exception>
    /// <exception cref="ArgumentNullException">The entry, the cell or the facing is null.</exception>
    /// <exception cref="InvalidOperationException">The entry, cell, facing or install is refused.</exception>
    /// <exception cref="InvalidDataException">A picture or the world's graph is not the game's.</exception>
    /// <exception cref="IOException">An output exists.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public static TravelsScreenExportResult Export(string input, string entryId, string cell, string facing,
        string outputDir, bool drawObjects, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(input);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDir);
        ArgumentNullException.ThrowIfNull(entryId);
        ArgumentNullException.ThrowIfNull(cell);
        ArgumentNullException.ThrowIfNull(facing);
        cancellationToken.ThrowIfCancellationRequested();
        var mapId = ParseMapId(entryId);
        var (x, y) = ParseCell(cell);
        var facingNumber = ParseFacing(facing);

        var full = Path.GetFullPath(input);
        var profile = Directory.Exists(full)
            ? ClassicGameLocator.DetectFromDirectory(full)
            : ClassicGameLocator.DetectFromArchive(full);
        if (profile is null || profile.Game is not (BethesdaGame.Stormhold or BethesdaGame.Dawnstar))
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"A Stormhold or Dawnstar screen reads the game's JAR or the folder it was unpacked into; {input} is " +
                $"neither."));
        }

        var world = TravelsWorldGame.For(profile.Game);
        var data = TravelsWorldInstall.Read(world, full);
        if (data.Refusal is { } refusal)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"The {world.Title} install offers no maps: {refusal.TrimEnd('.')}."));
        }

        var graph = data.Graph!;
        cancellationToken.ThrowIfCancellationRequested();

        var interiors = TravelsWorldInteriors.Build(world, graph, cancellationToken);
        foreach (var map in interiors.Maps)
        {
            if (!map.IsGenerated)
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                    $"Map {map.MapId}'s interior was refused by the generator ({map.Provenance.Refusal}); the game's " +
                    $"own load stops at such a map, so it never shows a screen."));
            }
        }

        var objects = TravelsWorldObjects.Build(world, graph, interiors, data.ObjectTables, cancellationToken);
        List<TravelsInteriorGrid> grids = [.. interiors.Maps.Select(static map => map.Grid!)];
        if (drawObjects)
        {
            grids = [.. interiors.Maps.Select(map => objects.Map(map.MapId).Grid ?? map.Grid!)];
        }

        var grid = objects.Map(mapId).Grid ?? interiors.Map(mapId).Grid!;
        if (x >= grid.Size || y >= grid.Size)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"Cell ({x}, {y}) is outside map {mapId}, which is {grid.Size} x {grid.Size} cells (x and y from 0 to " +
                $"{grid.Size - 1})."));
        }

        if (Blocking(grid[x, y]) is { } what)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"The player cannot stand on cell ({x}, {y}) of map {mapId}: it holds {what}, and the game refuses a " +
                $"step onto rock, a monster or a person."));
        }

        var view = TravelsViewGame.For(profile.Game);
        var pictures = TravelsPictureStore.Read(view, full);
        cancellationToken.ThrowIfCancellationRequested();

        var sampler = new TravelsCellSampler(profile.Game, graph, grids);
        Func<int, int, TravelsCellBits> sample = (cellX, cellY) => sampler.Sample(mapId, cellX, cellY);
        var frame = TravelsViewCompositor.Compose(pictures, sample, mapId, x, y, facingNumber);
        var rgba = frame.Rgba;
        ImmutableArray<string> report;
        if (drawObjects)
        {
            var plan = TravelsViewObjectPass.Plan(view, objects.Map(mapId), sample, mapId, x, y, facingNumber);
            var objectPictures = TravelsObjectPictures.Read(view, full, plan.PictureNames);
            cancellationToken.ThrowIfCancellationRequested();
            rgba = TravelsViewObjectPass.Draw(frame, plan, objectPictures).Rgba;
            report = TravelsViewReport.Lines(frame, plan);
        }
        else
        {
            report = TravelsViewReport.LinesWithoutObjects(frame);
        }

        var safe = string.Concat(entryId.Select(static c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.'
            ? c
            : '_'));
        var stem = safe + string.Create(CultureInfo.InvariantCulture,
            $"_{x}_{y}_{FacingLetter(facingNumber)}_screen");
        var png = Path.Combine(outputDir, stem + ".png");
        var txt = Path.Combine(outputDir, stem + ".txt");
        foreach (var path in new[] { png, txt })
        {
            if (File.Exists(path))
            {
                throw new IOException("The output exists and is never overwritten: " + path);
            }
        }

        var pictureBytes = TruecolorPngEncoder.Encode(TravelsViewTable.Width, TravelsViewTable.Height,
            rgba.Span, true);
        var text = new StringBuilder();
        foreach (var line in report)
        {
            text.Append(line).Append('\n');
        }

        var reportBytes = new UTF8Encoding(false).GetBytes(text.ToString());
        Directory.CreateDirectory(outputDir);
        Publish(png, pictureBytes, cancellationToken);
        Publish(txt, reportBytes, cancellationToken);
        return new TravelsScreenExportResult(png, txt, report);
    }

    /// <summary>
    ///     The map id of an entry: <c>travels/dungeon/N</c> exactly as the world catalog lists it, N from 1 to 37 with no
    ///     leading zero or sign.
    /// </summary>
    /// <param name="entryId">The entry.</param>
    /// <returns>The 1-based map id.</returns>
    /// <exception cref="ArgumentNullException">The entry is null.</exception>
    /// <exception cref="InvalidOperationException">The layout's entry, or no map's entry.</exception>
    internal static int ParseMapId(string entryId)
    {
        ArgumentNullException.ThrowIfNull(entryId);
        if (string.Equals(entryId, TravelsWorldIds.Layout, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("travels/dungeons is the layout of every map; classic screen export " +
                                                "draws one map's view: give travels/dungeon/N.");
        }

        if (entryId.StartsWith(TravelsWorldIds.MapPrefix, StringComparison.Ordinal)
            && int.TryParse(entryId.AsSpan(TravelsWorldIds.MapPrefix.Length), NumberStyles.None,
                CultureInfo.InvariantCulture, out var id)
            && id >= 1
            && id <= TravelsGeometryTable.RowCount
            && string.Equals(TravelsWorldIds.Map(id), entryId, StringComparison.Ordinal))
        {
            return id;
        }

        throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
            $"--world-entry takes travels/dungeon/N exactly as the world catalog lists it, N from 1 (the town) to " +
            $"{TravelsGeometryTable.RowCount}; {entryId} is not one."));
    }

    /// <summary>The player's cell: two whole numbers, x and y, separated by one comma.</summary>
    /// <param name="text">The text, such as <c>9,9</c>.</param>
    /// <returns>The cell.</returns>
    /// <exception cref="ArgumentNullException">The text is null.</exception>
    /// <exception cref="InvalidOperationException">The text is not two whole numbers x,y.</exception>
    internal static (int X, int Y) ParseCell(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var parts = text.Split(',');
        if (parts.Length == 2
            && int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var x)
            && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var y))
        {
            return (x, y);
        }

        throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
            $"--cell takes the player's cell as two whole numbers x,y, such as 9,9; {text} is not that."));
    }

    /// <summary>The facing: n 1, e 2, s 3, w 4, matched exactly.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The facing, 1 to 4.</returns>
    /// <exception cref="ArgumentNullException">The text is null.</exception>
    /// <exception cref="InvalidOperationException">Another text.</exception>
    internal static int ParseFacing(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text switch
        {
            "n" => 1,
            "e" => 2,
            "s" => 3,
            "w" => 4,
            _ => throw new InvalidOperationException("--facing takes n, e, s or w.")
        };
    }

    /// <summary>The letter of a facing in the output's name.</summary>
    /// <param name="facing">The facing, 1 to 4.</param>
    /// <returns>n, e, s or w.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The facing is not 1 to 4.</exception>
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

    /// <summary>
    ///     What the player's cell holds that the game refuses a step onto, in the order rock, a person, a monster, or
    ///     null when a step may end there.
    /// </summary>
    /// <param name="value">The cell's value.</param>
    /// <returns>The words for the refusal, or null.</returns>
    private static string? Blocking(TravelsCellBits value)
    {
        if ((value & TravelsCellBits.Rock) != 0)
        {
            return "rock";
        }

        if ((value & TravelsCellBits.Person) != 0)
        {
            return "a person";
        }

        if ((value & TravelsCellBits.Monster) != 0)
        {
            return "a monster";
        }

        return null;
    }

    /// <summary>Publishes one complete file, never over an existing one.</summary>
    /// <param name="path">The destination.</param>
    /// <param name="bytes">The file's bytes.</param>
    /// <param name="cancellationToken">Checked before and handed to the publication.</param>
    /// <exception cref="IOException">The destination exists or cannot be written.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    private static void Publish(string path, byte[] bytes, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        StagedStreamExport.WriteGeneratedAsync(path, async (stream, token) =>
        {
            token.ThrowIfCancellationRequested();
            await stream.WriteAsync(bytes, token).ConfigureAwait(false);
        }, overwrite: false, cancellationToken: cancellationToken).GetAwaiter().GetResult();
    }
}

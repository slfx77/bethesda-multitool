using System.CommandLine;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;
using Slfx77.Multitool.Core.Operations;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Commands.Classic;

/// <summary>
///     <c>classic actors</c>: the actors of Daggerfall, Fallout, Fallout 2, Stormhold, Dawnstar and Oblivion mobile with their pictures, as the Actors
///     tab lists them. One child, <c>export</c>, writes them as files.
/// </summary>
/// <remarks>
///     <para>
///         <b>What it writes.</b> For each actor (or the one <c>-e</c> names by its EditorID): one PNG per drawn frame,
///         <c>&lt;EditorID&gt;_&lt;key&gt;.png</c> (Stormhold and Dawnstar <c>near</c>, <c>mid</c>, <c>far</c>;
///         Oblivion mobile <c>facing1</c> to <c>facing4</c>; Fallout <c>portrait</c>; Daggerfall <c>r0f0</c>); <c>&lt;EditorID&gt;.txt</c> with the actor's name, the
///         caption and one stat a line; and <c>actors.txt</c>, one line per exported actor with its picture status.
///         Texts are UTF-8 without a byte order mark, LF line ends. The pictures come from
///         <see cref="ClassicActorPictureSource.Draw" />, the drawing the Actors tab shows.
///     </para>
///     <para>
///         <b>New files only.</b> The install is read and every picture drawn first; then every output path is checked
///         and an existing one refuses the export before anything is written. Each file is published complete or not at
///         all. The pictures are read from the install the analyzer resolved (its root), never from the raw input.
///     </para>
///     <para>
///         <b>Errors.</b> A refusal (an <see cref="IOException" />, <see cref="InvalidDataException" />,
///         <see cref="InvalidOperationException" /> or <see cref="NotSupportedException" />) prints <c>Error:</c> and its
///         text and returns exit code 1, as <c>classic screen export</c> does. Every help text is a
///         <c>Cli_ClassicActorsCommand_*</c> resource entry.
///     </para>
/// </remarks>
internal static class ClassicActorsCommand
{
    /// <summary>The index file's name.</summary>
    public const string IndexName = "actors.txt";

    /// <summary>The <c>actors</c> command with its one child, <c>export</c>.</summary>
    /// <returns>The command.</returns>
    public static Command Create()
    {
        var command = new Command("actors", CliText.Get("Cli_ClassicActorsCommand_Create_command_Help"));
        command.Subcommands.Add(CreateExportCommand());
        return command;
    }

    private static ClassicActorPictureSet DescribeActorWithoutPicture(ClassicActor actor)
    {
        if (actor.RedguardModel is { } model)
        {
            var detail = model.UnavailableReason ?? $"{model.Mesh}, rest frame {model.Frame}";
            return new ClassicActorPictureSet([], detail, "3D actor: " + detail);
        }

        if (actor.OblivionPspModel is { } character)
        {
            var detail = character.Body is { } body
                ? body + (character.BodySet is { } set ? " (body part of set " + set + ")" : " (own model)") +
                  (character.Head is { } head ? ", head " + head : string.Empty)
                : character.UnavailableReason ?? "no body";
            return new ClassicActorPictureSet([], detail, "3D character: " + detail);
        }

        return new ClassicActorPictureSet([], "No picture is linked to this actor.", "not drawn: no picture is linked");
    }

    /// <summary>The <c>export</c> command: every actor's pictures, its text and the index.</summary>
    /// <returns>The command.</returns>
    private static Command CreateExportCommand()
    {
        var command = new Command("export",
            CliText.Get("Cli_ClassicActorsCommand_CreateExportCommand_command_Help"));
        var inputArg = new Argument<string>("input")
        {
            Description = CliText.Get("Cli_ClassicActorsCommand_CreateExportCommand_inputArg_Help")
        };
        var outputOption = new Option<string>("--output", "-o")
        {
            Description = CliText.Get("Cli_ClassicActorsCommand_CreateExportCommand_outputOption_Help"),
            Required = true
        };
        var entryOption = new Option<string?>("--entry", "-e")
        {
            Description = CliText.Get("Cli_ClassicActorsCommand_CreateExportCommand_entryOption_Help")
        };
        command.Arguments.Add(inputArg);
        command.Options.Add(outputOption);
        command.Options.Add(entryOption);
        command.SetAction(async (parseResult, cancellationToken) => await GuardedAsync(async () =>
        {
            var written = await ExportAsync(
                parseResult.GetValue(inputArg)!,
                parseResult.GetValue(outputOption)!,
                parseResult.GetValue(entryOption),
                cancellationToken).ConfigureAwait(false);
            Print(written);
        }).ConfigureAwait(false));
        return command;
    }

    /// <summary>Writes the actors' pictures, texts and index (see the type remarks).</summary>
    /// <param name="input">The game's JAR, or the folder it was unpacked into.</param>
    /// <param name="outputDir">The output directory, created when missing.</param>
    /// <param name="entry">The EditorID of the one actor to export, or null for all.</param>
    /// <param name="cancellationToken">Handed to the load, the drawing and each publication.</param>
    /// <returns>What was written.</returns>
    /// <exception cref="ArgumentException">The input or the output directory is blank.</exception>
    /// <exception cref="InvalidOperationException">The input is no install, the game has no actor table, or no actor matches.</exception>
    /// <exception cref="IOException">An output exists.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    internal static async Task<ClassicActorsExportResult> ExportAsync(string input, string outputDir, string? entry,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(input);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDir);
        using var result = await ClassicGameAnalyzer.LoadAsync(input, cancellationToken).ConfigureAwait(false);
        var list = ClassicActorLists.For(result.Records.Game, result.Records.GenericRecords)
                   ?? throw new InvalidOperationException("This game has no actor table.");
        var actors = list.Actors;
        if (entry is not null)
        {
            actors = list.Actors.Where(actor => string.Equals(actor.EditorId, entry, StringComparison.Ordinal)).ToList();
            if (actors.Count == 0)
            {
                throw new InvalidOperationException("No actor has the EditorID " + entry + ".");
            }
        }
        else if (actors.Count == 0)
        {
            throw new InvalidOperationException("No actors were synthesized for this install.");
        }

        var files = new List<(string Path, byte[] Bytes)>();
        using var fallout = result.Records.Game is BethesdaGame.Fallout1 or BethesdaGame.Fallout2
            ? new FalloutCritterPictures(result.Records.Game, result.FilePath) : null;
        var index = new List<string>(actors.Count);
        for (var position = 0; position < actors.Count; position++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var actor = actors[position];
            var stem = actor.EditorId.Length > 0
                ? actor.EditorId
                : string.Create(CultureInfo.InvariantCulture, $"ACTOR_{position + 1:D3}");
            var set = actor.Picture is { } picture
                ? ClassicActorPictureSource.Draw(result.FilePath, picture, cancellationToken, fallout)
                : DescribeActorWithoutPicture(actor);
            foreach (var frame in set.Frames)
            {
                if (frame.Rgba is { } rgba)
                {
                    files.Add((Path.Combine(outputDir, stem + "_" + frame.Key + ".png"),
                        TruecolorPngEncoder.Encode(frame.Width, frame.Height, rgba, true)));
                }
            }

            files.Add((Path.Combine(outputDir, stem + ".txt"), Text(ActorLines(actor, set))));
            index.Add(stem + ": " + set.Status);
        }

        files.Add((Path.Combine(outputDir, IndexName), Text(index)));
        var planned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (path, _) in files)
        {
            if (!planned.Add(path))
            {
                throw new InvalidOperationException(
                    "Two actors would write the same file: " + path + "; export them one at a time with -e.");
            }

            if (File.Exists(path))
            {
                throw new IOException("The output exists and is never overwritten: " + path);
            }
        }

        Directory.CreateDirectory(outputDir);
        foreach (var (path, bytes) in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await StagedStreamExport.WriteGeneratedAsync(path, async (stream, token) =>
            {
                token.ThrowIfCancellationRequested();
                await stream.WriteAsync(bytes, token).ConfigureAwait(false);
            }, overwrite: false, cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        return new ClassicActorsExportResult(outputDir, files.Count, index);
    }

    /// <summary>An actor's text: its name, the caption, then one stat a line, a column no code reads marked so.</summary>
    /// <param name="actor">The actor.</param>
    /// <param name="set">Its pictures.</param>
    /// <returns>The lines.</returns>
    internal static List<string> ActorLines(ClassicActor actor, ClassicActorPictureSet set)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(set);
        var lines = new List<string>(actor.Stats.Count + 2) { actor.Name, set.Caption };
        foreach (var stat in actor.Stats)
        {
            var label = stat.IsNamed ? stat.Name : stat.Name + " (not read by the game)";
            lines.Add(label + ": " + stat.Value);
        }

        return lines;
    }

    /// <summary>Lines as UTF-8 without a byte order mark, each ended by LF.</summary>
    private static byte[] Text(IEnumerable<string> lines)
    {
        var text = new StringBuilder();
        foreach (var line in lines)
        {
            text.Append(line).Append('\n');
        }

        return new UTF8Encoding(false).GetBytes(text.ToString());
    }

    /// <summary>Runs an action and turns a refusal into an error line and exit code 1.</summary>
    /// <param name="action">The action.</param>
    /// <returns>0, or 1 after a refusal.</returns>
    private static async Task<int> GuardedAsync(Func<Task> action)
    {
        try
        {
            await action().ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException
                                       or NotSupportedException)
        {
            AnsiConsole.MarkupLine("[red]Error:[/] {0}", Markup.Escape(ex.Message));
            return 1;
        }

        return 0;
    }

    /// <summary>Prints the folder, the file count and every index line.</summary>
    /// <param name="result">What the export wrote.</param>
    private static void Print(ClassicActorsExportResult result)
    {
        AnsiConsole.MarkupLine("[green]Wrote the actors' pictures[/]");
        AnsiConsole.MarkupLine("  {0}  [grey]{1} files for {2} actors[/]", Markup.Escape(result.OutputDirectory),
            result.FileCount, result.Index.Count);
        foreach (var line in result.Index)
        {
            AnsiConsole.MarkupLine("  {0}", Markup.Escape(line));
        }
    }
}

/// <summary>What <c>classic actors export</c> wrote.</summary>
/// <param name="OutputDirectory">The output directory.</param>
/// <param name="FileCount">The files written, the index included.</param>
/// <param name="Index">The index's lines, as written.</param>
internal sealed record ClassicActorsExportResult(string OutputDirectory, int FileCount, IReadOnlyList<string> Index);

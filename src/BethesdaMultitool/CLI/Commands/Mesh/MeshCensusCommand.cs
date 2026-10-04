using System.CommandLine;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Census;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Operations;

namespace BethesdaMultitool.CLI.Commands.Mesh;

/// <summary>
///     <c>mesh census</c> (cut 2, the mesh census plan): reads every model of the inputs through every registered reader,
///     one at a time under the Shared memory gate, and reports per file its reader, verdict, version key, block types and
///     tags, per key the aggregates and a greedy-plus-pruning cover, and the vocabulary the readers do not expose.
/// </summary>
/// <remarks>
///     <para>
///         Inputs: loose files, directories (every file below them) and archives (the workflow's rule: <c>.bsa</c>,
///         <c>.ba2</c>, and since cut-1c slice 8 an XnGine <c>.bs6</c> or a Redguard <c>.rob</c> recognized by content),
///         which take <c>--all</c> or, as the only archive input, <c>--entry</c> (repeatable). The read context options
///         are the sibling commands' (<c>--game</c>, <c>--platform</c>, <c>--skeleton</c>, <c>--data-root</c>).
///     </para>
///     <para>
///         Output: the bounded text summary on standard output, or with <c>--json</c> the
///         <c>multitool.mesh-census/1</c> document instead. <c>--output</c> publishes the document as a staged file
///         (published only when the census completes; an existing file is replaced only with <c>--overwrite</c>), and
///         standard output then carries the text summary, or nothing with <c>--json</c>.
///     </para>
///     <para>
///         Exit codes: 0 when every item reached a census row; 1 when an item failed, was not attempted or was ambiguous,
///         an explicitly named item is not a model, an <c>--entry</c> names nothing, the census stopped early, or an input
///         or output could not be used; 2 for a usage error; 130 on cancellation, with nothing published.
///     </para>
/// </remarks>
internal static class MeshCensusCommand
{
    /// <summary>Creates <c>mesh census</c>.</summary>
    /// <returns>The command.</returns>
    public static Command Create()
    {
        var input = new Argument<string[]>("input")
        {
            Description = "Model files, directories of models, or archives (" + BethesdaModelWorkflow.ArchiveKinds +
                          ") with --all or --entry",
            Arity = ArgumentArity.OneOrMore
        };
        var entry = new Option<string[]?>("--entry", "-e")
        {
            Description = "An entry path to census inside the one archive input; repeat for more",
            Arity = ArgumentArity.OneOrMore,
            AllowMultipleArgumentsPerToken = false
        };
        var all = new Option<bool>("--all") { Description = "Census every entry of every archive input" };
        var json = new Option<bool>("--json")
        {
            Description = "Write the multitool.mesh-census/1 JSON document instead of the text summary"
        };
        var output = new Option<string?>("--output", "-o")
        {
            Description = "Publish the JSON document to this file (staged, published only when the census completes)"
        };
        var overwrite = new Option<bool>("--overwrite") { Description = "Replace an existing --output file" };
        var game = MeshCommand.CreateGameOption();
        var platform = MeshCommand.CreatePlatformOption();
        var skeleton = MeshCommand.CreateSkeletonOption();
        var dataRoot = MeshCommand.CreateDataRootOption();
        var command = new Command("census",
            "Census every model of the inputs through every registered reader: keys, block types, tags and a cover");
        command.Arguments.Add(input);
        command.Options.Add(entry);
        command.Options.Add(all);
        command.Options.Add(json);
        command.Options.Add(output);
        command.Options.Add(overwrite);
        command.Options.Add(game);
        command.Options.Add(platform);
        command.Options.Add(skeleton);
        command.Options.Add(dataRoot);
        command.SetAction((parse, token) => ExecuteAsync(parse.GetValue(input) ?? [],
            new MeshCensusOptions(parse.GetValue(game), parse.GetValue(platform), parse.GetValue(skeleton),
                parse.GetValue(dataRoot) ?? [], parse.GetValue(all), parse.GetValue(entry) ?? []),
            parse.GetValue(json), parse.GetValue(output), parse.GetValue(overwrite), Console.Out,
            Console.OpenStandardOutput(), Console.Error, token));
        return command;
    }

    /// <summary>Runs the census and writes the summary, the JSON document or the published file.</summary>
    /// <param name="inputs">The command-line inputs.</param>
    /// <param name="options">The read context and archive selection.</param>
    /// <param name="json">Whether standard output carries the JSON document instead of the text summary.</param>
    /// <param name="outputPath">The JSON file to publish, or null.</param>
    /// <param name="overwrite">Whether an existing <paramref name="outputPath" /> may be replaced.</param>
    /// <param name="textOutput">The text summary's destination.</param>
    /// <param name="jsonOutput">The JSON document's destination when <paramref name="json" /> is set without a file.</param>
    /// <param name="error">The destination of a failure message.</param>
    /// <param name="cancellationToken">Cancels the census and the publication.</param>
    /// <param name="memory">The memory admission gate; null uses the process observer's gate.</param>
    /// <returns>The census exit code, 1 or 2 with a message for a failure outside the census, or 130.</returns>
    internal static async Task<int> ExecuteAsync(IReadOnlyList<string> inputs, MeshCensusOptions options, bool json,
        string? outputPath, bool overwrite, TextWriter textOutput, Stream jsonOutput, TextWriter error,
        CancellationToken cancellationToken, ModelMemoryGate? memory = null)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(textOutput);
        ArgumentNullException.ThrowIfNull(jsonOutput);
        ArgumentNullException.ThrowIfNull(error);
        try
        {
            var planned = MeshCensusWorkflow.Plan(inputs, options);
            var destination = outputPath is null ? null : CheckDestination(outputPath, planned, overwrite);
            var document = await MeshCensusWorkflow.RunAsync(inputs, options, memory, cancellationToken)
                .ConfigureAwait(false);
            if (destination is not null)
            {
                await StagedStreamExport.WriteGeneratedAsync(destination,
                    (stream, token) => MeshCensusJsonWriter.WriteAsync(stream, document, token), overwrite,
                    cancellationToken: cancellationToken).ConfigureAwait(false);
                if (!json)
                {
                    MeshCensusTextWriter.Write(textOutput, document);
                }
            }
            else if (json)
            {
                await MeshCensusJsonWriter.WriteAsync(jsonOutput, document, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                MeshCensusTextWriter.Write(textOutput, document);
            }

            return document.ExitCode;
        }
        catch (MeshCensusUsageException failure)
        {
            await error.WriteLineAsync(failure.Message).ConfigureAwait(false);
            return MeshCommand.UsageExitCode;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return 130;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException
                                            or NotSupportedException or InvalidDataException)
        {
            await error.WriteLineAsync(failure.Message).ConfigureAwait(false);
            return 1;
        }
    }

    /// <summary>
    ///     The checked destination of <c>--output</c> (the <c>mesh dump --output</c> rules): never a census input, never a
    ///     directory, never an existing file without <paramref name="overwrite" />; checked before any item is read.
    /// </summary>
    private static string CheckDestination(string outputPath,
        IReadOnlyList<(string Path, MeshCensusInputKind Kind)> inputs, bool overwrite)
    {
        var destination = ModelPathPolicy.NormalizeAbsolute(outputPath);
        if (inputs.Any(input => ModelPathPolicy.Comparer.Equals(destination,
                ModelPathPolicy.NormalizeAbsolute(input.Path))))
        {
            throw new IOException($"The census destination '{destination}' is a census input.");
        }

        if (Directory.Exists(destination))
        {
            throw new IOException($"The census destination '{destination}' is a directory.");
        }

        if (!overwrite && File.Exists(destination))
        {
            throw new IOException(
                $"The census file '{destination}' already exists; pass --overwrite to replace it.");
        }

        return destination;
    }
}

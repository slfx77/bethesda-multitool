using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Export.Scripts;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Operations;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Commands.Export;

internal static partial class ExportScriptsCommand
{
    /// <summary>Copies authored Simkin files in install-relative paths, using the SSIM record identities for selection.</summary>
    private static async Task<int> ExportShadowkeyAsync(string input, bool archive, Request request,
        ValidatedRequest validated, IAnsiConsole output, IAnsiConsole error, CancellationToken token)
    {
        if (request.BuildLabel is not null || validated.Decompiled == ScriptDecompiledPolicy.All)
        {
            WriteError(error, "Shadowkey exports the original script bytes. Omit --build-label and --decompiled all.");
            return 1;
        }

        try
        {
            var destination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(request.OutputDirectory));
            input = Path.TrimEndingDirectorySeparator(input);
            var inputPrefix = input + Path.DirectorySeparatorChar;
            if (!archive && (destination.Equals(input, StringComparison.OrdinalIgnoreCase) ||
                             destination.StartsWith(inputPrefix, StringComparison.OrdinalIgnoreCase)))
            {
                WriteError(error, "Choose an output directory outside the Shadowkey install so exported files cannot become new source scripts.");
                return 1;
            }

            using IGameFileSystem files = archive ? new ArchiveFileSystem(input) : new LooseFileSystem(input);
            var inventory = ShadowkeyScriptInventory.List(files, string.Empty, token);
            var (selected, unmatched) = SelectByIdAndFilter(inventory, static file => ShadowkeyScriptRecords.FormIdOf(file.Key),
                static file => ShadowkeyScriptRecords.EditorIdOf(file.Key), validated.Selectors, request.Filter);
            if (ReportSelectionMisses(error, unmatched, selected.Count, request.Filter, validated.Selectors.Count != 0, input))
            {
                return 1;
            }

            var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var conflicts = new List<string>();
            var planned = new List<(ShadowkeyScriptFile File, string Relative)>(selected.Count);
            foreach (var file in selected)
            {
                token.ThrowIfCancellationRequested();
                if (file.Size > ShadowkeyScriptInventory.MaximumScriptBytes)
                {
                    throw new InvalidDataException($"Script exceeds the source reader's size limit: {file.RelativePath}");
                }

                var relative = file.RelativePath.Replace('\\', '/');
                if (validated.Extension is not null)
                {
                    relative = Path.ChangeExtension(relative, validated.Extension);
                }

                var target = AssetExportService.ResolveDestination(destination, relative);
                if (!targets.Add(target))
                {
                    throw new InvalidDataException($"Two source scripts would export to {relative}.");
                }

                if (archive && target.Equals(input, StringComparison.OrdinalIgnoreCase) ||
                    !archive && target.StartsWith(inputPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    throw new IOException("An export cannot replace its source files.");
                }

                if (Directory.Exists(target))
                {
                    throw new IOException($"A directory occupies the output file path: {target}");
                }

                if (!request.Overwrite && File.Exists(target))
                {
                    conflicts.Add(target);
                }

                planned.Add((file, relative));
            }

            if (conflicts.Count > 0)
            {
                WriteConflict(error, new ScriptExportConflictException(conflicts));
                return 1;
            }

            foreach (var (file, relative) in planned)
            {
                token.ThrowIfCancellationRequested();
                var read = files.TryReadAllBytesBounded(file.VirtualPath, ShadowkeyScriptInventory.MaximumScriptBytes)
                           ?? throw new IOException($"Cannot read complete script: {file.RelativePath}");
                var target = AssetExportService.ResolveDestination(destination, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                await StagedStreamExport.WriteGeneratedAsync(target, (stream, ct) => stream.WriteAsync(read.Data, ct).AsTask(),
                    StagedStreamPublicationPolicy.Move, request.Overwrite,
                    validateBeforePublish: () => _ = AssetExportService.ResolveDestination(destination, relative),
                    cancellationToken: token).ConfigureAwait(false);
            }

            output.MarkupLine($"Exported {planned.Count.ToString(CultureInfo.InvariantCulture)} Shadowkey source scripts to {Markup.Escape(destination)}.");
            return 0;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return 130;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException
                                              or ArgumentException or InvalidOperationException)
        {
            WriteError(error, $"Shadowkey script export failed: {exception.Message}");
            return 1;
        }
    }
}

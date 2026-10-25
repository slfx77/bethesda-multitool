using System.Collections.ObjectModel;
using System.CommandLine;
using System.Globalization;
using System.Text.Json;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.Formats.FaceGen.Egm;

namespace BethesdaMultitool.CLI.Commands.FaceGen;

/// <summary>
///     Inspects one bounded original EGM basis file without assigning an actor, evaluating coefficients or binding TRI/NIF
///     shapes. The machine-readable document keeps the byte order, every header field and, with <c>--data</c>, every packed
///     component, so the accepted source bytes can be rebuilt from it exactly.
/// </summary>
internal static class EgmCommand
{
    /// <summary>The <c>schema</c> of the machine-readable inspection document.</summary>
    internal const string JsonSchema = "bethesda-multitool/egm-inspection";

    /// <summary>The document's <c>schemaVersion</c>. Bump only for a breaking change; additions keep it.</summary>
    internal const int JsonSchemaVersion = 1;

    /// <summary>Packed components written between cancellation checks and writer flushes.</summary>
    private const int FlushInterval = 1024;

    /// <summary>Creates the <c>egm</c> command and its <c>inspect</c> subcommand; complete data implies JSON.</summary>
    /// <returns>A new command tree owned by the caller.</returns>
    internal static Command Create()
    {
        var root = new Command("egm", CliText.Get("Cli_EgmCommand_Create_root_Help"));
        var inspect = new Command("inspect", CliText.Get("Cli_EgmCommand_Create_inspect_Help"));
        var input = new Argument<string>("input") { Description = CliText.Get("Cli_EgmCommand_Create_input_Help") };
        var json = new Option<bool>("--json") { Description = CliText.Get("Cli_EgmCommand_Create_json_Help") };
        var data = new Option<bool>("--data") { Description = CliText.Get("Cli_EgmCommand_Create_data_Help") };
        inspect.Arguments.Add(input);
        inspect.Options.Add(json);
        inspect.Options.Add(data);
        inspect.SetAction(async (result, token) =>
        {
            using var output = Console.OpenStandardOutput();
            return await InspectAsync(result.GetValue(input)!, result.GetValue(json), result.GetValue(data), output,
                Console.Out, Console.Error, token).ConfigureAwait(false);
        });
        root.Subcommands.Add(inspect);
        return root;
    }

    /// <summary>
    ///     Reads and validates the complete source before writing anything, so an unreadable or rejected file writes only
    ///     its diagnostic and leaves both outputs empty.
    /// </summary>
    /// <param name="path">The explicit EGM file path.</param>
    /// <param name="json">Write the machine-readable metadata document instead of the text summary.</param>
    /// <param name="includeData">Also write every packed component; implies <paramref name="json" />.</param>
    /// <param name="output">Receives the JSON document; the caller owns it and it stays open.</param>
    /// <param name="textOutput">Receives the text summary; the caller owns it and it stays open.</param>
    /// <param name="error">Receives the failure diagnostic; the caller owns it and it stays open.</param>
    /// <param name="token">Cancellation, which propagates instead of being reported as an input failure.</param>
    /// <returns>Zero after a complete inspection; one when the file cannot be read or is not an accepted EGM.</returns>
    /// <exception cref="ArgumentNullException">A path, stream or writer argument is null.</exception>
    /// <exception cref="OperationCanceledException">Cancellation is requested before or during the inspection.</exception>
    internal static async Task<int> InspectAsync(string path, bool json, bool includeData, Stream output,
        TextWriter textOutput, TextWriter error, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(textOutput);
        ArgumentNullException.ThrowIfNull(error);
        try
        {
            var document = await EgmReader.ReadFileAsync(path, token).ConfigureAwait(false);
            if (json || includeData)
            {
                WriteJson(output, document, includeData, token);
            }
            else
            {
                var layout = document.IsBigEndian ? "FREGM002 (big-endian)" : "FREGM002";
                await textOutput.WriteLineAsync(FormattableString.Invariant(
                    $"{layout}: {document.VertexCount} vertices, {document.SymmetricModes.Count} symmetric modes, {document.AsymmetricModes.Count} asymmetric modes")).ConfigureAwait(false);
                await textOutput.WriteLineAsync(FormattableString.Invariant(
                    $"Geometry basis key: {document.BasisKey}; SHA-256: {document.SourceHash}; encoded bytes: {document.EncodedSize}")).ConfigureAwait(false);
                await textOutput.WriteLineAsync(
                    "Original source basis; actor coefficient correspondence and TRI/NIF shape binding are not established.").ConfigureAwait(false);
            }

            return 0;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or NotSupportedException or
                                              UnauthorizedAccessException or ArgumentException)
        {
            await error.WriteLineAsync("EGM inspection failed: " + exception.Message).ConfigureAwait(false);
            return 1;
        }
    }

    /// <summary>
    ///     Streams a versioned, reflection-free description of the source: its byte order, every header field, family and mode
    ///     order, exact float32 scale bits and, when <paramref name="includeData" /> is set, every packed component in source
    ///     order.
    /// </summary>
    /// <param name="output">Receives UTF-8 JSON; it stays open.</param>
    /// <param name="document">The accepted source document.</param>
    /// <param name="includeData">Write each mode's packed XYZ components.</param>
    /// <param name="token">Cancellation, checked before writing, per mode and every 1024 packed components.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output" /> or <paramref name="document" /> is null.</exception>
    /// <exception cref="OperationCanceledException">Cancellation is requested; nothing is written when it precedes the call.</exception>
    internal static void WriteJson(Stream output, EgmDocument document, bool includeData, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(document);
        token.ThrowIfCancellationRequested();
        using var writer = new Utf8JsonWriter(output, new JsonWriterOptions { Indented = true });
        writer.WriteStartObject();
        writer.WriteString("schema", JsonSchema);
        writer.WriteNumber("schemaVersion", JsonSchemaVersion);
        writer.WriteString("toolVersion", CliConsoles.ToolVersion);
        writer.WriteString("format", "FREGM002");
        writer.WriteString("byteOrder", document.IsBigEndian ? "big-endian" : "little-endian");
        writer.WriteString("sha256", document.SourceHash);
        writer.WriteNumber("encodedBytes", document.EncodedSize);
        writer.WriteString("valueSpace", "original source basis; actor coefficient and geometry correspondence unverified");
        writer.WriteBoolean("includesPackedData", includeData);
        writer.WriteStartObject("header");
        writer.WriteNumber("vertices", document.VertexCount);
        writer.WriteNumber("symmetricModes", document.SymmetricModes.Count);
        writer.WriteNumber("asymmetricModes", document.AsymmetricModes.Count);
        writer.WriteNumber("basisKey", document.BasisKey);
        writer.WriteBase64String("reservedBytes", document.Reserved.Span);
        writer.WriteEndObject();
        WriteModes(writer, "symmetricModes", document.SymmetricModes, includeData, token);
        WriteModes(writer, "asymmetricModes", document.AsymmetricModes, includeData, token);
        token.ThrowIfCancellationRequested();
        writer.WriteEndObject();
        writer.Flush();
    }

    /// <summary>Writes one family in source order with bounded buffering and cancellation checks.</summary>
    /// <param name="writer">The open document writer.</param>
    /// <param name="family">The family's property name.</param>
    /// <param name="modes">The family's modes in source order.</param>
    /// <param name="includeData">Write each mode's packed XYZ components.</param>
    /// <param name="token">Cancellation, checked per mode and every 1024 packed components.</param>
    private static void WriteModes(Utf8JsonWriter writer, string family, ReadOnlyCollection<EgmBasisMode> modes,
        bool includeData, CancellationToken token)
    {
        writer.WriteStartArray(family);
        for (var index = 0; index < modes.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            var mode = modes[index];
            writer.WriteStartObject();
            writer.WriteNumber("index", index);
            writer.WriteNumber("scale", mode.Scale);
            writer.WriteString("scaleBitsHex",
                BitConverter.SingleToUInt32Bits(mode.Scale).ToString("X8", CultureInfo.InvariantCulture));
            writer.WriteNumber("packedComponentCount", mode.PackedDeltas.Length);
            if (includeData)
            {
                writer.WriteStartArray("packedDeltasXYZ");
                var values = mode.PackedDeltas.Span;
                for (var offset = 0; offset < values.Length; offset++)
                {
                    if (offset % FlushInterval == 0)
                    {
                        token.ThrowIfCancellationRequested();
                        writer.Flush();
                    }

                    writer.WriteNumberValue(values[offset]);
                }

                writer.WriteEndArray();
            }

            writer.WriteEndObject();
            writer.Flush();
        }

        writer.WriteEndArray();
    }
}

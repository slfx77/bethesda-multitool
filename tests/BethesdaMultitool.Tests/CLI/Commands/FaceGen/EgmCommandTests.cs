using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using BethesdaMultitool.CLI.Commands.FaceGen;
using BethesdaMultitool.Core.Formats.FaceGen.Egm;
using BethesdaMultitool.Tests.Core.Formats.FaceGen.Egm;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.FaceGen;

/// <summary>
///     <c>egm inspect</c> in process: the JSON document against the original encoded bytes (rebuilt independently by
///     <see cref="EgmInspectionRebuilder" />), the text summary, the failure and cancellation contract, and the command's
///     place in the process's real command tree. <see cref="EgmCommandExeSmokeTests" /> runs the shipped exe.
/// </summary>
public sealed class EgmCommandTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-egm-command-").FullName;

    /// <summary>Removes the temporary directory.</summary>
    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, true);
        }
        catch (IOException)
        {
            // A leftover temporary directory is harmless; the test result stands.
        }
    }

    /// <summary>
    ///     Complete JSON rebuilds the exact source, including an unknown basis key, nonzero reserved bytes and a negative-zero
    ///     scale, also under a culture whose decimal separator is a comma. Rejects a dropped or reordered header field, a
    ///     scale kept only as decimal text (the sign of zero is lost) and culture-formatted numbers.
    /// </summary>
    /// <param name="culture">The current culture while the document is written.</param>
    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public void CompleteJsonReconstructsOriginalUnknownBasisAndSignedScaleBits(string culture)
    {
        var bytes = EgmFixture.Create(uint.MaxValue);
        bytes[24] = 0xA5;
        bytes[63] = 0x7F;
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(64), 0x80000000);
        var originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            using var output = new MemoryStream();
            EgmCommand.WriteJson(output, EgmReader.Read(bytes, TestContext.Current.CancellationToken), includeData: true,
                TestContext.Current.CancellationToken);
            Assert.True(output.CanWrite);
            using var json = JsonDocument.Parse(output.ToArray());
            var root = json.RootElement;
            Assert.Equal("bethesda-multitool/egm-inspection", root.GetProperty("schema").GetString());
            Assert.Equal(1, root.GetProperty("schemaVersion").GetInt32());
            Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("toolVersion").GetString()));
            Assert.Equal("FREGM002", root.GetProperty("format").GetString());
            Assert.Equal("little-endian", root.GetProperty("byteOrder").GetString());
            Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)), root.GetProperty("sha256").GetString());
            Assert.Equal(bytes.Length, root.GetProperty("encodedBytes").GetInt32());
            Assert.True(root.GetProperty("includesPackedData").GetBoolean());
            Assert.Equal("80000000", root.GetProperty("symmetricModes")[0].GetProperty("scaleBitsHex").GetString());
            Assert.Equal(0.25f, root.GetProperty("symmetricModes")[1].GetProperty("scale").GetSingle());
            Assert.Equal(bytes, EgmInspectionRebuilder.Rebuild(root));
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }

    /// <summary>
    ///     Metadata keeps family order, scales, component counts and header identity but no packed arrays, and invents no
    ///     actor or game field. Rejects a metadata document that leaks the payload or merges the two families.
    /// </summary>
    [Fact]
    public void MetadataRetainsFamilyScaleAndHeaderIdentityWithoutPackedArrays()
    {
        using var output = new MemoryStream();
        EgmCommand.WriteJson(output, EgmReader.Read(EgmFixture.Create(7), TestContext.Current.CancellationToken),
            includeData: false, TestContext.Current.CancellationToken);
        using var json = JsonDocument.Parse(output.ToArray());
        var root = json.RootElement;
        Assert.False(root.GetProperty("includesPackedData").GetBoolean());
        Assert.Equal(7u, root.GetProperty("header").GetProperty("basisKey").GetUInt32());
        Assert.Equal(5, root.GetProperty("header").GetProperty("vertices").GetInt32());
        Assert.Equal(2, root.GetProperty("symmetricModes").GetArrayLength());
        Assert.Equal(1, root.GetProperty("asymmetricModes").GetArrayLength());
        Assert.Equal(0.25f, root.GetProperty("symmetricModes")[1].GetProperty("scale").GetSingle());
        Assert.Equal(2f, root.GetProperty("asymmetricModes")[0].GetProperty("scale").GetSingle());
        Assert.Equal(15, root.GetProperty("asymmetricModes")[0].GetProperty("packedComponentCount").GetInt32());
        Assert.False(root.GetProperty("symmetricModes")[0].TryGetProperty("packedDeltasXYZ", out _));
        Assert.False(root.TryGetProperty("actor", out _));
        Assert.False(root.TryGetProperty("game", out _));
    }

    /// <summary>
    ///     Swapping two packed values of the same mode keeps every count but changes the document, which still rebuilds the
    ///     changed source exactly: the first vertex's X and Y, and the last vertex's X and Y (a statistical-suffix vertex for
    ///     the TRI fixture's three base vertices). Rejects an axis-planar or sorted walk and a prefix-only payload.
    /// </summary>
    /// <param name="first">The byte offset of one packed value.</param>
    /// <param name="second">The byte offset of the other.</param>
    [Theory]
    [InlineData(68, 70)]
    [InlineData(92, 94)]
    public void FullDataDistinguishesSameCountPackedMutations(int first, int second)
    {
        var original = EgmFixture.Create();
        var changed = (byte[])original.Clone();
        var value = BinaryPrimitives.ReadInt16LittleEndian(changed.AsSpan(first));
        BinaryPrimitives.WriteInt16LittleEndian(changed.AsSpan(first), BinaryPrimitives.ReadInt16LittleEndian(changed.AsSpan(second)));
        BinaryPrimitives.WriteInt16LittleEndian(changed.AsSpan(second), value);
        Assert.NotEqual(original, changed);
        using var output = new MemoryStream();
        EgmCommand.WriteJson(output, EgmReader.Read(changed, TestContext.Current.CancellationToken), includeData: true,
            TestContext.Current.CancellationToken);
        using var json = JsonDocument.Parse(output.ToArray());
        Assert.Equal(changed, EgmInspectionRebuilder.Rebuild(json.RootElement));
        Assert.NotEqual(Convert.ToHexString(SHA256.HashData(original)), json.RootElement.GetProperty("sha256").GetString());
    }

    /// <summary>A request cancelled before writing writes nothing. Rejects a writer that emits a partial document first.</summary>
    [Fact]
    public void CancellationBeforeWritingLeavesOutputEmpty()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        using var output = new MemoryStream();
        var document = EgmReader.Read(EgmFixture.Create(), TestContext.Current.CancellationToken);
        Assert.Throws<OperationCanceledException>(() => EgmCommand.WriteJson(output, document, includeData: true,
            cancellation.Token));
        Assert.Equal(0, output.Length);
    }

    /// <summary>
    ///     The process's real command tree registers <c>egm inspect</c> exactly once, the host selects the CLI for it without
    ///     <c>--no-gui</c>, and <c>--json</c> or <c>--data</c> alone (but not <c>--data=false</c>) marks stdout as one JSON
    ///     document. Rejects a command missing from the root names or the registration, and a host that does not treat
    ///     <c>inspect --data</c> as a JSON request (it would print the banner and parse-error help to stdout).
    /// </summary>
    /// <param name="option">The output switch.</param>
    /// <param name="expectedJson">Whether stdout carries a JSON document.</param>
    [Theory]
    [InlineData("--json", true)]
    [InlineData("--data", true)]
    [InlineData("--data=false", false)]
    public void RealCliRoutesEgmAndRecognizesMachineOutput(string option, bool expectedJson)
    {
        string[] args = ["egm", "inspect", "a.egm", option];
        Assert.True(Program.ShouldRunCli(args));
        Assert.True(Program.ShouldRunCli(["--plain", .. args]));
        var root = Program.CreateCliCommand();
        var egm = Assert.Single(root.Subcommands, static command => command.Name == "egm");
        var inspect = Assert.Single(egm.Subcommands, static command => command.Name == "inspect");
        var parsed = root.Parse(args);
        Assert.Empty(parsed.Errors);
        Assert.Same(inspect, parsed.CommandResult.Command);
        Assert.Equal(expectedJson, Program.RequestsJsonOutput(args));
    }

    /// <summary>A missing input or an unknown option is a parse error in the real tree, before any file is opened.</summary>
    /// <param name="option">The extra token, or empty for a missing input.</param>
    [Theory]
    [InlineData("")]
    [InlineData("--not-an-option")]
    public void RealCliRejectsMissingInputOrUnknownOption(string option)
    {
        var args = option.Length == 0 ? new[] { "egm", "inspect" } : new[] { "egm", "inspect", "a.egm", option };
        Assert.NotEmpty(Program.CreateCliCommand().Parse(args).Errors);
    }

    /// <summary>
    ///     <c>--data</c> alone selects JSON, writes nothing to the text writers and leaves every caller stream open. Rejects
    ///     an action that needs <c>--json</c> as well, or that disposes the stream it was handed.
    /// </summary>
    /// <returns>A task that completes when the inspection has been checked.</returns>
    [Fact]
    public async Task DataOptionAloneUsesJsonAndLeavesCallerStreamsOpen()
    {
        var path = Path.Combine(_directory, "source.egm");
        var bytes = EgmFixture.Create();
        await File.WriteAllBytesAsync(path, bytes, TestContext.Current.CancellationToken);
        await using var output = new MemoryStream();
        await using var text = new StringWriter(CultureInfo.InvariantCulture);
        await using var error = new StringWriter(CultureInfo.InvariantCulture);
        Assert.Equal(0, await EgmCommand.InspectAsync(path, false, true, output, text, error,
            TestContext.Current.CancellationToken));
        Assert.Equal(string.Empty, text.ToString());
        Assert.Equal(string.Empty, error.ToString());
        Assert.True(output.CanWrite);
        using var json = JsonDocument.Parse(output.ToArray());
        Assert.Equal(bytes, EgmInspectionRebuilder.Rebuild(json.RootElement));
    }

    /// <summary>
    ///     Without a JSON switch the three-line summary goes to the text writer and nothing reaches the binary stream.
    ///     Rejects a summary written as JSON, to the wrong writer, or without the counts and the source identity.
    /// </summary>
    /// <returns>A task that completes when the summary has been checked.</returns>
    [Fact]
    public async Task TextSummaryReportsSourceIdentityWithoutJson()
    {
        var path = Path.Combine(_directory, "summary.egm");
        var bytes = EgmFixture.Create();
        await File.WriteAllBytesAsync(path, bytes, TestContext.Current.CancellationToken);
        await using var output = new MemoryStream();
        await using var text = new StringWriter(CultureInfo.InvariantCulture);
        await using var error = new StringWriter(CultureInfo.InvariantCulture);
        Assert.Equal(0, await EgmCommand.InspectAsync(path, false, false, output, text, error,
            TestContext.Current.CancellationToken));
        Assert.Equal(0, output.Length);
        Assert.Equal(string.Empty, error.ToString());
        var lines = text.ToString().Split(text.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, lines.Length);
        Assert.Equal("FREGM002: 5 vertices, 2 symmetric modes, 1 asymmetric modes", lines[0]);
        Assert.Equal("Geometry basis key: 2001060901; SHA-256: " + Convert.ToHexString(SHA256.HashData(bytes)) +
                     "; encoded bytes: 166", lines[1]);
        Assert.Contains("not established", lines[2], StringComparison.Ordinal);
    }

    /// <summary>
    ///     A big-endian source's complete JSON names its byte order and rebuilds the big-endian bytes exactly. Rejects a
    ///     document without the byte order, which would rebuild the source as its little-endian twin.
    /// </summary>
    [Fact]
    public void CompleteJsonNamesTheByteOrderAndRebuildsABigEndianSource()
    {
        var bytes = EgmFixture.CreateBigEndian();
        using var output = new MemoryStream();
        EgmCommand.WriteJson(output, EgmReader.Read(bytes, TestContext.Current.CancellationToken), includeData: true,
            TestContext.Current.CancellationToken);
        using var json = JsonDocument.Parse(output.ToArray());
        Assert.Equal("big-endian", json.RootElement.GetProperty("byteOrder").GetString());
        Assert.Equal(5, json.RootElement.GetProperty("header").GetProperty("vertices").GetInt32());
        Assert.Equal(2001060901u, json.RootElement.GetProperty("header").GetProperty("basisKey").GetUInt32());
        Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)), json.RootElement.GetProperty("sha256").GetString());
        Assert.Equal(bytes, EgmInspectionRebuilder.Rebuild(json.RootElement));
    }

    /// <summary>
    ///     The text summary names a big-endian source's byte order and keeps the little-endian summary's counts. Rejects a
    ///     summary that hides the order of a console file.
    /// </summary>
    /// <returns>A task that completes when the summary has been checked.</returns>
    [Fact]
    public async Task TextSummaryNamesABigEndianSource()
    {
        var path = Path.Combine(_directory, "big-endian.egm");
        var bytes = EgmFixture.CreateBigEndian();
        await File.WriteAllBytesAsync(path, bytes, TestContext.Current.CancellationToken);
        await using var output = new MemoryStream();
        await using var text = new StringWriter(CultureInfo.InvariantCulture);
        await using var error = new StringWriter(CultureInfo.InvariantCulture);
        Assert.Equal(0, await EgmCommand.InspectAsync(path, false, false, output, text, error,
            TestContext.Current.CancellationToken));
        Assert.Equal(0, output.Length);
        Assert.Equal(string.Empty, error.ToString());
        var lines = text.ToString().Split(text.NewLine, StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, lines.Length);
        Assert.Equal("FREGM002 (big-endian): 5 vertices, 2 symmetric modes, 1 asymmetric modes", lines[0]);
        Assert.Equal("Geometry basis key: 2001060901; SHA-256: " + Convert.ToHexString(SHA256.HashData(bytes)) +
                     "; encoded bytes: 166", lines[1]);
    }

    /// <summary>
    ///     A file that cannot be read or is not an accepted EGM returns 1 with one diagnostic and writes nothing else: a
    ///     truncated document (InvalidDataException), an unsupported revision (NotSupportedException) and a missing file
    ///     (FileNotFoundException, an IOException). Rejects a narrower failure filter, which would let the second or third
    ///     escape as an unhandled exception, and any write before validation.
    /// </summary>
    /// <param name="kind">Which failure to provoke.</param>
    /// <returns>A task that completes when the failure has been checked.</returns>
    [Theory]
    [InlineData("truncated")]
    [InlineData("revision")]
    [InlineData("missing")]
    public async Task UnreadableOrRejectedInputReturnsOneBeforeAnyOutput(string kind)
    {
        var path = Path.Combine(_directory, kind + ".egm");
        var bytes = EgmFixture.Create();
        if (kind == "truncated")
        {
            await File.WriteAllBytesAsync(path, bytes[..^1], TestContext.Current.CancellationToken);
        }
        else if (kind == "revision")
        {
            bytes[7] = (byte)'3';
            await File.WriteAllBytesAsync(path, bytes, TestContext.Current.CancellationToken);
        }

        await using var output = new MemoryStream();
        await using var text = new StringWriter(CultureInfo.InvariantCulture);
        await using var error = new StringWriter(CultureInfo.InvariantCulture);
        Assert.Equal(1, await EgmCommand.InspectAsync(path, true, true, output, text, error,
            TestContext.Current.CancellationToken));
        Assert.Equal(0, output.Length);
        Assert.Equal(string.Empty, text.ToString());
        Assert.StartsWith("EGM inspection failed: ", error.ToString(), StringComparison.Ordinal);
    }

    /// <summary>
    ///     Cancellation propagates instead of becoming an ordinary input failure: no diagnostic, no output. Rejects a
    ///     failure filter that also swallows <see cref="OperationCanceledException" />.
    /// </summary>
    /// <returns>A task that completes when the cancellation has been checked.</returns>
    [Fact]
    public async Task CancelledReadDoesNotBecomeOrdinaryInputFailure()
    {
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await using var output = new MemoryStream();
        await using var text = new StringWriter(CultureInfo.InvariantCulture);
        await using var error = new StringWriter(CultureInfo.InvariantCulture);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => EgmCommand.InspectAsync(
            Path.Combine(_directory, "not-opened.egm"), true, true, output, text, error, cancellation.Token));
        Assert.Equal(0, output.Length);
        Assert.Equal(string.Empty, text.ToString());
        Assert.Equal(string.Empty, error.ToString());
    }
}

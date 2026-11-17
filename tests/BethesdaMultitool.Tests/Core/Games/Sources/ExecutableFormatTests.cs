using BethesdaMultitool.Core.Games.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Games.Sources;

/// <summary>
///     A program is recognized by its first bytes only. The near misses: a four-byte compare for MZ (the DOS heads
///     <c>MZt\0</c> and a two-byte <c>MZ</c> would then disagree), and XEX accepted without its <c>2</c>.
/// </summary>
public sealed class ExecutableFormatTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-executable-format-").FullName;

    /// <summary>Each magic names its format; anything else is None.</summary>
    /// <param name="head">The file's first bytes.</param>
    /// <param name="expected">The format they name.</param>
    [Theory]
    [InlineData(new byte[] { 0x4D, 0x5A, 0x90, 0x00 }, ExecutableFormat.Mz)]
    [InlineData(new byte[] { 0x4D, 0x5A, 0x74, 0x00 }, ExecutableFormat.Mz)]
    [InlineData(new byte[] { 0x4D, 0x5A }, ExecutableFormat.Mz)]
    [InlineData(new byte[] { 0x58, 0x42, 0x45, 0x48 }, ExecutableFormat.Xbe)]
    [InlineData(new byte[] { 0x58, 0x45, 0x58, 0x32 }, ExecutableFormat.Xex)]
    [InlineData(new byte[] { 0x53, 0x43, 0x45, 0x00 }, ExecutableFormat.Ps3Self)]
    [InlineData(new byte[] { 0x7F, 0x45, 0x4C, 0x46 }, ExecutableFormat.Elf)]
    [InlineData(new byte[] { 0x79, 0x00, 0x00, 0x10 }, ExecutableFormat.SymbianApp)]
    [InlineData(new byte[] { 0x58, 0x45, 0x58, 0x31 }, ExecutableFormat.None)]
    [InlineData(new byte[] { 0x53, 0x43, 0x45, 0x01 }, ExecutableFormat.None)]
    [InlineData(new byte[] { 0x54, 0x45, 0x53, 0x34 }, ExecutableFormat.None)]
    [InlineData(new byte[] { 0x58, 0x45, 0x58 }, ExecutableFormat.None)]
    [InlineData(new byte[] { 0x4D }, ExecutableFormat.None)]
    [InlineData(new byte[0], ExecutableFormat.None)]
    internal void Classify_NamesTheFormatOfTheFirstBytes(byte[] head, ExecutableFormat expected)
    {
        Assert.Equal(expected, ExecutableFormats.Classify(head));
    }

    /// <summary>The file route reads the same bytes: a two-byte MZ file is a program, an empty one not.</summary>
    [Fact]
    public void Detect_ReadsTheFileHead()
    {
        var twoBytes = Path.Combine(_root, "short.exe");
        File.WriteAllBytes(twoBytes, "MZ"u8.ToArray());
        var xex = Path.Combine(_root, "default.xex");
        File.WriteAllBytes(xex, "XEX2 and more"u8.ToArray());
        var empty = Path.Combine(_root, "empty.exe");
        File.WriteAllBytes(empty, []);
        var text = Path.Combine(_root, "FalloutNV.exe");
        File.WriteAllText(text, "hello");

        Assert.Equal(ExecutableFormat.Mz, ExecutableFormats.Detect(twoBytes));
        Assert.Equal(ExecutableFormat.Xex, ExecutableFormats.Detect(xex));
        Assert.Equal(ExecutableFormat.None, ExecutableFormats.Detect(empty));
        Assert.Equal(ExecutableFormat.None, ExecutableFormats.Detect(text));
        Assert.Equal(ExecutableFormat.None, ExecutableFormats.Detect(Path.Combine(_root, "missing.exe")));
        Assert.Equal(ExecutableFormat.None, ExecutableFormats.Detect(_root));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}

using System.Text;
using BethesdaMultitool.Core.Formats.Travels.JavaClass;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.JavaClass;

/// <summary>
///     The strict decoder of a class file's modified UTF-8: every expected text and failure offset is worked out from the
///     encoding's published rules (DAWN-NAMES design 3.5 and 7.4), never from the decoder.
/// </summary>
public sealed class JavaModifiedUtf8Tests
{
    /// <summary>
    ///     Groups that decode: ASCII, a two-byte and a three-byte character, U+0000 as <c>C0 80</c>, a supplementary
    ///     character as its two surrogate groups, and nothing.
    /// </summary>
    /// <param name="hex">The constant's bytes.</param>
    /// <param name="expected">The text.</param>
    [Theory]
    [InlineData("49 63 65 20 43 6F 75 6E 63 69 6C 20 33", "Ice Council 3")]
    [InlineData("C3 A9", "\u00e9")]
    [InlineData("E2 80 99", "\u2019")]
    [InlineData("C0 80", "\0")]
    [InlineData("ED A0 BD ED B8 80", "\ud83d\ude00")]
    [InlineData("", "")]
    public void TryDecode_DecodesModifiedUtf8(string hex, string expected)
    {
        Assert.True(JavaModifiedUtf8.TryDecode(JavaClassBytes.Hex(hex), out var text, out var failureOffset));
        Assert.Equal(expected, text);
        Assert.Equal(-1, failureOffset);
    }

    /// <summary>
    ///     Groups that are refused, with the offset of the group's first byte: a raw 0x00, a stray continuation byte, a
    ///     four-byte form, a group cut by the end, a bad continuation byte, two overlong forms, a lone high and a lone low
    ///     surrogate, and a high surrogate followed by a letter (reported at the high surrogate).
    /// </summary>
    /// <param name="hex">The constant's bytes.</param>
    /// <param name="expectedOffset">Where the refused group starts.</param>
    [Theory]
    [InlineData("00", 0)]
    [InlineData("41 80", 1)]
    [InlineData("F0 9F 98 80", 0)]
    [InlineData("C3", 0)]
    [InlineData("C3 41", 0)]
    [InlineData("C1 81", 0)]
    [InlineData("E0 81 81", 0)]
    [InlineData("ED A0 BD", 0)]
    [InlineData("ED B8 80", 0)]
    [InlineData("41 ED A0 BD 42", 1)]
    public void TryDecode_RefusesWhatIsNotModifiedUtf8(string hex, int expectedOffset)
    {
        Assert.False(JavaModifiedUtf8.TryDecode(JavaClassBytes.Hex(hex), out var text, out var failureOffset));
        Assert.Null(text);
        Assert.Equal(expectedOffset, failureOffset);
    }

    /// <summary>
    ///     Control: .NET's standard UTF-8 decoder does not give U+0000 for <c>C0 80</c>, so a decoder that delegated to it
    ///     would fail <see cref="TryDecode_DecodesModifiedUtf8" />.
    /// </summary>
    [Fact]
    public void StandardUtf8_DoesNotDecodeTheModifiedNull()
    {
        Assert.NotEqual("\0", Encoding.UTF8.GetString(JavaClassBytes.Hex("C0 80")));
    }
}

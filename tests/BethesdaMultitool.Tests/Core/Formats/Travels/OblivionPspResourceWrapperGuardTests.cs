using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     The length guard of <see cref="OblivionPspResourceWrapper.TryParse" />: a body shorter than its header length word
///     and its 8-byte tail (under 12 bytes) is refused with its length, never read. Before the guard, a body of 4 to 7
///     bytes passed the tail check (its length less 8 is negative, and the unsigned cast made it huge) and the header
///     slice past the body threw <see cref="ArgumentOutOfRangeException" />.
/// </summary>
public sealed class OblivionPspResourceWrapperGuardTests
{
    /// <summary>
    ///     Bodies of 4, 5, 6, 7 and 11 bytes whose header length word is 5, 6, 7, 8 and 11: each refused with the guard's
    ///     sentence, none throws. Fails on the old guard: the first four throw, and the last is refused with another text.
    /// </summary>
    /// <param name="length">The body's length.</param>
    /// <param name="declared">The header length word.</param>
    [Theory]
    [InlineData(4, 5u)]
    [InlineData(5, 6u)]
    [InlineData(6, 7u)]
    [InlineData(7, 8u)]
    [InlineData(11, 11u)]
    public void TryParse_ShortBodies_AreRefusedWithoutThrowing(int length, uint declared)
    {
        var body = new byte[length];
        BinaryPrimitives.WriteUInt32LittleEndian(body, declared);

        var wrapper = OblivionPspResourceWrapper.TryParse(body, 0, out var error);

        Assert.Null(wrapper);
        Assert.Equal(
            $"The {length}-byte resource body is shorter than its header length word and its 8-byte tail.", error);
    }

    /// <summary>
    ///     A 12-byte body with header length 4 passes the guard and is refused by the name check, as before. Catches a
    ///     guard that is too broad.
    /// </summary>
    [Fact]
    public void TryParse_TwelveByteBody_ReachesTheNameCheck()
    {
        var body = new byte[12];
        BinaryPrimitives.WriteUInt32LittleEndian(body, 4);

        Assert.Null(OblivionPspResourceWrapper.TryParse(body, 0, out var error));
        Assert.StartsWith("The resource name at +4", error, StringComparison.Ordinal);
    }

    /// <summary>
    ///     An entry that opens with a 0x0716 chunk of a 6-byte body (header length word 7) is refused by the strict entry
    ///     reader with the chunk's index and the guard's reason. Fails on the old guard with an exception.
    /// </summary>
    [Fact]
    public void EntryContent_WithASixByteResourceChunk_IsRefusedWithItsReason()
    {
        var body = new byte[6];
        BinaryPrimitives.WriteUInt32LittleEndian(body, 7);
        var entry = Chunk(OblivionPspResourceReader.NamedResourceChunk, body, EntryLibrary);

        Assert.Null(OblivionPspEntryContent.TryRead(entry, out var error));
        Assert.StartsWith("Resource chunk 0: The 6-byte resource body", error, StringComparison.Ordinal);
    }
}

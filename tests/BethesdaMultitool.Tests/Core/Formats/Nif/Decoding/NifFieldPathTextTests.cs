using BethesdaMultitool.Core.Formats.Nif.Decoding;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Decoding;

/// <summary>The text of a field path, and that a path asked for again is the same string.</summary>
public sealed class NifFieldPathTextTests
{
    [Fact]
    public void PathsJoinWithDotsAndNumberRepeatedFields()
    {
        var parent = NifFieldPathText.Append(string.Empty, "Skin Transform", 0);
        Assert.Equal("Skin Transform", parent);
        var rotation = NifFieldPathText.Append(parent, "Rotation", 0);
        Assert.Equal("Skin Transform.Rotation.m11", NifFieldPathText.Append(rotation, "m11", 0));
        Assert.Equal("Flags#1", NifFieldPathText.Append(string.Empty, "Flags", 1));
        Assert.Same(rotation, NifFieldPathText.Append(parent, "Rotation", 0));
    }
}

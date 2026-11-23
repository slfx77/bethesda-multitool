using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

public sealed class BlendedMaterialPass12Tests
{
    [Fact]
    public void InterleavedPlacementsReuseOnlyTheirOwnSubmeshAndEmittanceWithinOnePass()
    {
        var pass = new BlendedMaterialPass12();
        var submesh = new object();
        var other = new object();
        ref var first = ref pass.GetSlot(7, 3, submesh, 30, out var reused);
        Assert.False(reused);
        first.AuxiliaryIndex = 21;
        pass.GetSlot(11, 2, other, 30, out reused).AuxiliaryIndex = 22;
        Assert.False(reused);

        ref var repeated = ref pass.GetSlot(7, 3, submesh, 30, out reused);
        Assert.True(reused);
        Assert.Equal(21u, repeated.AuxiliaryIndex);
        pass.GetSlot(7, 3, submesh, 31, out reused).AuxiliaryIndex = 23;
        Assert.False(reused);
        pass.GetSlot(7, 3, other, 31, out reused).AuxiliaryIndex = 24;
        Assert.False(reused);
        Assert.Equal(24u, pass.GetSlot(7, 3, other, 31, out reused).AuxiliaryIndex);
        Assert.True(reused);

        pass.Clear();
        pass.GetSlot(7, 3, other, 31, out reused).AuxiliaryIndex = 25;
        Assert.False(reused);
    }
}

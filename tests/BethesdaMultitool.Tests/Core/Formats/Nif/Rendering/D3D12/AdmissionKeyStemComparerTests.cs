using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>Admission-key stems for changed identities (FO76-REFS-MOTION C.10, W.4).</summary>
public sealed class AdmissionKeyStemComparerTests
{
    private static readonly string DigestOne = new('1', AdmissionKeyStemComparer.DigestLength);
    private static readonly string DigestTwo = new('2', AdmissionKeyStemComparer.DigestLength);

    /// <summary>Keys that differ only in the stat digest are equal and hash equal, case ignored.</summary>
    [Fact]
    public void KeysDifferingOnlyInTheDigestShareAStem()
    {
        var first = @"meshes\a.nif" + AssetCacheIdentity.Marker + DigestOne + "#blue";
        var second = @"MESHES\A.NIF" + AssetCacheIdentity.Marker + DigestTwo + "#blue";
        var comparer = AdmissionKeyStemComparer.Instance;

        Assert.True(comparer.Equals(first, second));
        Assert.Equal(comparer.GetHashCode(first), comparer.GetHashCode(second));
    }

    /// <summary>
    ///     A different path or a different suffix is a different stem. A comparer that drops everything after the
    ///     marker would merge the plain and "#flames-off" variants.
    /// </summary>
    [Fact]
    public void PathAndSuffixStayPartOfTheStem()
    {
        var plain = @"meshes\a.nif" + AssetCacheIdentity.Marker + DigestOne;
        var flamesOff = plain + "#flames-off";
        var otherPath = @"meshes\b.nif" + AssetCacheIdentity.Marker + DigestOne;
        var comparer = AdmissionKeyStemComparer.Instance;

        Assert.False(comparer.Equals(plain, flamesOff));
        Assert.False(comparer.Equals(plain, otherPath));
    }

    /// <summary>A key without the marker (a generated mesh) compares whole.</summary>
    [Fact]
    public void KeyWithoutTheMarkerComparesWhole()
    {
        var comparer = AdmissionKeyStemComparer.Instance;

        Assert.True(comparer.Equals("generated:spline:7", "GENERATED:SPLINE:7"));
        Assert.False(comparer.Equals("generated:spline:7", "generated:spline:8"));
        Assert.False(comparer.Equals(@"meshes\a.nif" + AssetCacheIdentity.Marker + "short", @"meshes\a.nif"));
    }
}

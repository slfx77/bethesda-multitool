using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

public sealed class StarfieldMaterialNormalPolicyTests
{
    [Fact]
    public void Resolve_DerivesRoleQualifiedNormalForMatWithUsableBasis()
    {
        GpuMeshUploader.GpuVertex[] vertices =
        [
            Vertex(Vector3.UnitX, Vector3.UnitY)
        ];

        var result = StarfieldMaterialNormalPolicy.Resolve(
            @"Data/Materials/Test/Thing.MAT",
            null,
            false,
            vertices);

        Assert.Equal(
            @"materials\test\thing.mat" + MaterialTexturePathResolver.StarfieldNormalMapSuffix,
            result.TexturePath);
        Assert.True(result.HasBump);
        Assert.True(result.IsDerived);
    }

    [Fact]
    public void Resolve_PreservesExistingNormalAndBumpState()
    {
        GpuMeshUploader.GpuVertex[] vertices =
        [
            Vertex(Vector3.UnitX, Vector3.UnitY)
        ];

        var result = StarfieldMaterialNormalPolicy.Resolve(
            @"materials\test\thing.mat",
            @"textures\test\authored_n.dds",
            false,
            vertices);

        Assert.Equal(@"textures\test\authored_n.dds", result.TexturePath);
        Assert.False(result.HasBump);
        Assert.False(result.IsDerived);
    }

    /// <summary>
    ///     SF-FAMILY-GATE test 1: the asset routes hand the policy the .mat's own slot-1 request (built by
    ///     NifBrowserService.AddStarfieldNormalMapRequests) with bump on. It is the normal the world route derives, so the
    ///     policy returns the derived binding in its canonical lower-case form. Near miss: today's policy keeps the
    ///     upper-case path authored, (path, true, false), and fails on IsDerived and the path.
    /// </summary>
    [Fact]
    public void Resolve_TreatsTheMaterialsOwnRequestAsDerived()
    {
        GpuMeshUploader.GpuVertex[] vertices =
        [
            Vertex(Vector3.UnitX, Vector3.UnitY)
        ];

        var result = StarfieldMaterialNormalPolicy.Resolve(
            @"Data/Materials/Test/Thing.MAT",
            @"MATERIALS\TEST\THING.MAT|SFMAT-NORMAL",
            true,
            vertices);

        Assert.Equal(@"materials\test\thing.mat|sfmat-normal", result.TexturePath);
        Assert.True(result.HasBump);
        Assert.True(result.IsDerived);
    }

    /// <summary>
    ///     SF-FAMILY-GATE test 2: another material's slot-1 request is not this material's own, so it stays authored.
    ///     Near miss: a rule that matches only the <c>|sfmat-normal</c> suffix marks it derived and fails here.
    /// </summary>
    [Fact]
    public void Resolve_KeepsAnotherMaterialsRequestAuthored()
    {
        GpuMeshUploader.GpuVertex[] vertices =
        [
            Vertex(Vector3.UnitX, Vector3.UnitY)
        ];

        var result = StarfieldMaterialNormalPolicy.Resolve(
            @"Data/Materials/Test/Thing.MAT",
            @"materials\test\other.mat|sfmat-normal",
            true,
            vertices);

        Assert.Equal(@"materials\test\other.mat|sfmat-normal", result.TexturePath);
        Assert.True(result.HasBump);
        Assert.False(result.IsDerived);
    }

    /// <summary>
    ///     SF-FAMILY-GATE test 3: without a usable tangent basis the asset route's own request resolves exactly as the
    ///     world route's empty path does, to no normal and no bump. Near miss: today's policy keeps the request with bump
    ///     on, (request, true, false), so the two routes disagree.
    /// </summary>
    [Fact]
    public void Resolve_OwnRequestWithoutATangentBasisMatchesTheWorldRoute()
    {
        GpuMeshUploader.GpuVertex[] zero = [Vertex(Vector3.Zero, Vector3.Zero)];

        var asset = StarfieldMaterialNormalPolicy.Resolve(
            @"Data/Materials/Test/Thing.MAT",
            @"materials\test\thing.mat|sfmat-normal",
            true,
            zero);
        var world = StarfieldMaterialNormalPolicy.Resolve(
            @"Data/Materials/Test/Thing.MAT",
            null,
            false,
            zero);

        Assert.Null(asset.TexturePath);
        Assert.False(asset.HasBump);
        Assert.False(asset.IsDerived);
        Assert.Equal(world, asset);
    }

    /// <summary>
    ///     SF-FAMILY-GATE: the own-request test runs before the authored branch, so it must stay quiet for every
    ///     normal map whose diffuse is not a Starfield .mat (every other game's submeshes) and for a missing diffuse.
    ///     Near miss: a check without the .mat and empty-diffuse guards calls BuildStarfieldNormalMapRequest on a
    ///     .dds diffuse (it throws ArgumentException) or on a null diffuse (it throws), so every other game's normal
    ///     map would throw in the viewer's mesh cache.
    /// </summary>
    [Fact]
    public void Resolve_KeepsNormalsAuthoredWhenTheDiffuseIsNotAMaterial()
    {
        GpuMeshUploader.GpuVertex[] vertices =
        [
            Vertex(Vector3.UnitX, Vector3.UnitY)
        ];

        var textureNormal = StarfieldMaterialNormalPolicy.Resolve(
            @"textures\test\thing_d.dds",
            @"textures\test\thing_n.dds",
            true,
            vertices);
        var requestBesideTexture = StarfieldMaterialNormalPolicy.Resolve(
            @"textures\test\thing_d.dds",
            @"materials\test\thing.mat|sfmat-normal",
            true,
            vertices);
        var requestWithoutDiffuse = StarfieldMaterialNormalPolicy.Resolve(
            null,
            @"materials\test\thing.mat|sfmat-normal",
            true,
            vertices);

        Assert.Equal(@"textures\test\thing_n.dds", textureNormal.TexturePath);
        Assert.True(textureNormal.HasBump);
        Assert.False(textureNormal.IsDerived);
        Assert.Equal(@"materials\test\thing.mat|sfmat-normal", requestBesideTexture.TexturePath);
        Assert.True(requestBesideTexture.HasBump);
        Assert.False(requestBesideTexture.IsDerived);
        Assert.Equal(@"materials\test\thing.mat|sfmat-normal", requestWithoutDiffuse.TexturePath);
        Assert.True(requestWithoutDiffuse.HasBump);
        Assert.False(requestWithoutDiffuse.IsDerived);
    }

    [Theory]
    [InlineData(@"textures\test\thing_d.dds")]
    [InlineData(null)]
    public void Resolve_DoesNotDeriveForNonMaterialDiffuse(string? diffusePath)
    {
        GpuMeshUploader.GpuVertex[] vertices =
        [
            Vertex(Vector3.UnitX, Vector3.UnitY)
        ];

        var result = StarfieldMaterialNormalPolicy.Resolve(diffusePath, null, false, vertices);

        Assert.Null(result.TexturePath);
        Assert.False(result.HasBump);
        Assert.False(result.IsDerived);
    }

    [Fact]
    public void Resolve_RejectsZeroOrOneSidedTangentBases()
    {
        GpuMeshUploader.GpuVertex[] zero = [Vertex(Vector3.Zero, Vector3.Zero)];
        GpuMeshUploader.GpuVertex[] tangentOnly = [Vertex(Vector3.UnitX, Vector3.Zero)];

        var zeroResult = StarfieldMaterialNormalPolicy.Resolve(
            @"materials\test\thing.mat", null, false, zero);
        var tangentOnlyResult = StarfieldMaterialNormalPolicy.Resolve(
            @"materials\test\thing.mat", null, false, tangentOnly);

        Assert.False(zeroResult.IsDerived);
        Assert.False(tangentOnlyResult.IsDerived);
    }

    [Fact]
    public void Resolve_RejectsNonFiniteTangentBases()
    {
        GpuMeshUploader.GpuVertex[] vertices =
        [
            Vertex(new Vector3(float.NaN, 0f, 0f), Vector3.UnitY),
            Vertex(Vector3.UnitX, new Vector3(float.PositiveInfinity, 0f, 0f))
        ];

        var result = StarfieldMaterialNormalPolicy.Resolve(
            @"materials\test\thing.mat", null, false, vertices);

        Assert.Null(result.TexturePath);
        Assert.False(result.HasBump);
        Assert.False(result.IsDerived);
    }

    [Fact]
    public void Resolve_PreservesPreexistingBumpStateWhenNoPathCanBeDerived()
    {
        var result = StarfieldMaterialNormalPolicy.Resolve(
            @"materials\test\thing.mat",
            null,
            true,
            ReadOnlySpan<GpuMeshUploader.GpuVertex>.Empty);

        Assert.Null(result.TexturePath);
        Assert.True(result.HasBump);
        Assert.False(result.IsDerived);
    }

    private static GpuMeshUploader.GpuVertex Vertex(Vector3 tangent, Vector3 bitangent)
    {
        return new GpuMeshUploader.GpuVertex
        {
            Tangent = tangent,
            Bitangent = bitangent
        };
    }
}
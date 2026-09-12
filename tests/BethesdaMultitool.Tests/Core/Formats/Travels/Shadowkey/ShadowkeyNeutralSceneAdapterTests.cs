using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Shadowkey;

/// <summary>Pins the Shadowkey neutral snapshot against the three things this format does differently.</summary>
/// <remarks>
///     The NIF adapter crosses a Z-up basis, reads normalised UVs and takes materials per face. Shadowkey does
///     none of those: its second component is already up, its UVs are 8.8 fixed point in texels that wrap, and
///     its extra textures are alternative whole-mesh skins. Each of those is asserted here, because reusing the
///     NIF path's assumptions would silently corrupt correct data rather than fail.
/// </remarks>
public sealed class ShadowkeyNeutralSceneAdapterTests
{
    /// <summary>
    ///     Builds a one-frame, one-face record through the real parser, so the fixture exercises the same layout
    ///     walk the retail pack does rather than a hand-built object the parser would never produce.
    /// </summary>
    private static ShadowkeyMesh Mesh(
        int frames = 1,
        int sequences = 0,
        int skins = 1,
        ushort textureSize = 4,
        short upExtent = 100)
    {
        const int vertexCount = 3;
        const int uvCount = 3;
        const int faceCount = 1;
        var bytes = new List<byte>();

        void U16(int value)
        {
            bytes.Add((byte)(value & 0xFF));
            bytes.Add((byte)((value >> 8) & 0xFF));
        }

        // Header: tag, frames, vertices, uvs, faces, 3*vertices, trailer.
        U16(ShadowkeyMesh.FormatTag);
        U16(frames);
        U16(vertexCount);
        U16(uvCount);
        U16(faceCount);
        U16(3 * vertexCount);
        U16(ShadowkeyMesh.HeaderTrailer);

        // Frame-major positions. The SECOND component is up, which is the whole point of the basis case.
        for (var frame = 0; frame < frames; frame++)
        {
            U16(0); U16(0); U16(0);
            U16(100); U16(0); U16(0);
            U16((ushort)0); U16((ushort)upExtent); U16(0);
        }

        // UVs: 8.8 fixed point in texels. 256 is exactly one texel; 2048 is eight texels, which is beyond a
        // four-texel skin and must survive as a wrap rather than being clamped.
        U16(0); U16(0);
        U16(256); U16(0);
        U16(2048); U16(512);

        // One face: three vertex indices then three UV indices.
        U16(0); U16(1); U16(2);
        U16(0); U16(1); U16(2);

        // Textures: count, width, height, then skins of width*height 0x0RGB texels.
        U16(skins);
        U16(textureSize);
        U16(textureSize);
        for (var skin = 0; skin < skins; skin++)
        {
            for (var texel = 0; texel < textureSize * textureSize; texel++)
            {
                U16(0x0123);
            }
        }

        U16(sequences);
        for (var sequence = 0; sequence < sequences; sequence++)
        {
            U16(0); U16(frames); U16(5);
        }

        return ShadowkeyMesh.Parse(bytes.ToArray(), "fixture");
    }

    private static SceneDocument Adapt(ShadowkeyMesh mesh, int frame = 0, int skin = 0)
    {
        Assert.True(ShadowkeyNeutralSceneAdapter.TryAdapt(mesh, frame, skin, out var document, out var reason,
            TestContext.Current.CancellationToken), reason);
        Assert.Null(reason);
        return document;
    }

    private static string? Decline(ShadowkeyMesh mesh, int frame = 0, int skin = 0)
    {
        Assert.False(ShadowkeyNeutralSceneAdapter.TryAdapt(mesh, frame, skin, out var document, out var reason,
            TestContext.Current.CancellationToken));
        Assert.Null(document);
        return reason;
    }

    [Fact]
    public void TheUpAxisIsCarriedUnchanged_BecauseShadowkeyIsAlreadyYUp()
    {
        // The third vertex is 100 units up, stored in the SECOND component. glTF is also Y-up, so it must
        // still be in Y afterwards. An adapter that reused the NIF path's Z-up rotation would move it into Z
        // and quietly lay every Shadowkey model on its side.
        var positions = Adapt(Mesh(upExtent: 100)).Meshes[0].Primitives[0].Vertices;
        var raised = positions.First(vertex =>
            vertex.Position.LengthSquared() > 0f && MathF.Abs(vertex.Position.X) < 1e-4f);

        Assert.Equal(100f, raised.Position.Y, 3);
        Assert.Equal(0f, raised.Position.Z, 3);
    }

    [Fact]
    public void TexelUvsAreNormalisedByTheSkinSize()
    {
        // 256 in 8.8 fixed point is exactly one texel. On a four-texel skin that is 0.25 normalised.
        var uvs = Adapt(Mesh(textureSize: 4)).Meshes[0].Primitives[0].Vertices;

        Assert.Equal(0f, uvs[0].TexCoord.X, 4);
        Assert.Equal(0.25f, uvs[1].TexCoord.X, 4);
    }

    [Fact]
    public void UvsBeyondTheSkinSurviveAsWrapRatherThanBeingClamped()
    {
        // 2048 in 8.8 is eight texels, which is twice a four-texel skin. The game wraps, so 2.0 must reach
        // the document intact; clamping it to 1.0 would move that corner onto the wrong part of the skin.
        var uvs = Adapt(Mesh(textureSize: 4)).Meshes[0].Primitives[0].Vertices;

        Assert.Equal(2f, uvs[2].TexCoord.X, 4);
        Assert.True(uvs[2].TexCoord.X > 1f, "A wrapped coordinate must not be clamped into range.");
    }

    [Fact]
    public void TheSamplerWraps_BecauseTheCoordinatesDo()
    {
        var sampler = Assert.Single(Adapt(Mesh()).Samplers);

        Assert.Equal(SceneTextureWrap.Repeat, sampler.WrapU);
        Assert.Equal(SceneTextureWrap.Repeat, sampler.WrapV);
    }

    [Fact]
    public void NormalsAreExactPerFaceAndNeverZero()
    {
        foreach (var vertex in Adapt(Mesh()).Meshes[0].Primitives[0].Vertices)
        {
            Assert.Equal(1f, vertex.Normal.Length(), 4);
        }
    }

    [Fact]
    public void TheDocumentSatisfiesTheSharedValidator()
    {
        SceneValidation.Validate(Adapt(Mesh()), TestContext.Current.CancellationToken);
    }

    [Fact]
    public void TheSelectedSkinBecomesTheMaterialImage()
    {
        var document = Adapt(Mesh(skins: 3), skin: 2);

        Assert.Single(document.Images);
        Assert.Equal("fixture.skin2", document.Images[0].Name);
        Assert.NotNull(document.Materials[0].Texture);
    }

    [Fact]
    public void KeyframeAnimationDeclinesRatherThanInventingAFrameRate()
    {
        var reason = Decline(Mesh(frames: 4, sequences: 1));

        Assert.NotNull(reason);
        Assert.Contains("unrecorded units", reason);
    }

    [Fact]
    public void AFrameOutsideTheRecordDeclines()
    {
        Assert.Equal("A frame outside the record's range retains its native handling.", Decline(Mesh(), frame: 9));
    }

    [Fact]
    public void ASkinOutsideTheSetDeclines()
    {
        Assert.Equal("A skin outside the record's set retains its native handling.", Decline(Mesh(), skin: 9));
    }

    [Trait("Category", BucketBTestGuard.Category)]
    [Fact]
    public void RealShadowkeyRecords_AdaptOrDeclineWithAKnownReason()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.ShadowkeyRoot();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Shadowkey (system/apps/6R51)"));

        var pack = ShadowkeyModelPack.Parse(
            File.ReadAllBytes(Path.Combine(root!, "models.idx")),
            File.ReadAllBytes(Path.Combine(root!, "models.huge")),
            File.ReadAllText(Path.Combine(root!, "models.txt")),
            "models.huge");

        string[] known =
        [
            "An empty Shadowkey mesh retains its native handling.",
            "A Shadowkey mesh with no skin retains its native handling.",
            "A skin with no dimensions cannot normalise its texel coordinates.",
            "Keyframe animation retains its native handling: the pack's sequence rates are in " +
            "unrecorded units, so a clip cannot be timed without inventing a frame duration."
        ];

        var carried = 0;
        var declined = 0;
        var reasons = new SortedDictionary<string, int>(StringComparer.Ordinal);

        for (var index = 0; index < pack.Count; index++)
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
            var record = pack.GetMesh(index);
            if (record is null) continue;
            if (ShadowkeyNeutralSceneAdapter.TryAdapt(record, 0, 0, out var document, out var reason,
                    TestContext.Current.CancellationToken))
            {
                Assert.NotNull(document);
                carried++;
            }
            else
            {
                Assert.Null(document);
                Assert.False(string.IsNullOrWhiteSpace(reason));
                Assert.Contains(reason!, known);
                reasons[reason!] = reasons.GetValueOrDefault(reason!) + 1;
                declined++;
            }
        }

        Assert.True(carried + declined > 0, "No Shadowkey record reached the adapter.");
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"records {carried + declined}, carried {carried}, declined {declined}");
        foreach (var entry in reasons)
        {
            TestContext.Current.TestOutputHelper?.WriteLine($"  {entry.Value}x {entry.Key}");
        }
    }
}

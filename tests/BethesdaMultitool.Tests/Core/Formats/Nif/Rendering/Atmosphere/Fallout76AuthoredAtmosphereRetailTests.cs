using System.Numerics;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Nif;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Atmosphere;

/// <summary>
///     Installed-retail guard for the authored FO76 atmosphere promoted to the default sky path.
///     The policy test proves selection; this fixture proves the shipped asset actually decodes into
///     the typed, vertex-weighted geometry consumed by <c>SkyGeometryRenderer12</c>.
/// </summary>
[Trait("Category", BucketBTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Fallout76AuthoredAtmosphereRetailTests
{
    [Fact]
    public void RetailAtmosphereNif_RecoversTypedVertexWeightedSkyGeometry()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var dataDirectory = Environment.GetEnvironmentVariable("FALLOUT76_DATA_DIR") ??
                            RealAssetPaths.SteamGameDirectory("Fallout76", "Data");
        Assert.SkipUnless(dataDirectory is not null,
            RealAssetPaths.SkipMessage("Fallout 76 Data folder"));

        var archivePath = Path.Combine(dataDirectory, "SeventySix - Meshes.ba2");
        Assert.SkipUnless(File.Exists(archivePath),
            RealAssetPaths.SkipMessage("SeventySix - Meshes.ba2"));

        using var archive = ArchiveReader.Open(archivePath);
        var data = Assert.IsType<byte[]>(archive.ReadFile(@"meshes\sky\Atmosphere.nif"));
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(data));
        var model = Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(
            data,
            nif,
            skipSkinning: true,
            treatRootsAsIdentity: true));

        var skyLayers = model.Submeshes
            .Where(static submesh => submesh.SkyType == SkyObjectType.Sky)
            .ToArray();
        Assert.NotEmpty(skyLayers);
        Assert.All(skyLayers, static layer =>
        {
            Assert.NotEmpty(layer.Positions);
            Assert.NotEmpty(layer.Triangles);
            var colors = Assert.IsType<byte[]>(layer.VertexColors);
            Assert.Equal(layer.Positions.Length / 3 * 4, colors.Length);
        });
    }

    /// <summary>
    ///     Re-derives the twelve dome moments of Fallout76ExteriorAmbient from the retail Atmosphere.nif: each Sky
    ///     triangle is split <see cref="MomentSplit" /> x <see cref="MomentSplit" />, each piece weighted by its solid
    ///     angle seen from the NIF origin (Van Oosterom and Strackee) and by the vertex colors / 255 at its centroid
    ///     (R Horizon, G Sky-Lower, B Sky-Upper), and assigned to the upper half when its centroid direction has z > 0,
    ///     else to the lower half; constant moment = sum(solid angle x weight) / (4 pi), up moment = sum(solid angle x
    ///     weight x z) / (2 pi) (the band-1 moment with the 2/3 of the cosine convolution). Each of the four vectors must
    ///     lie within 0.001 of the production constants. This is the one test that compares every constant with the
    ///     game's file: it catches a changed or replaced Atmosphere.nif, a typo in any of the twelve constants and a
    ///     swap between bands or halves (the smallest swap, Sky-Upper's lower constant 0.0006 against Horizon's 0.0273,
    ///     moves an entry by 0.027). The dome must also close around the origin (total solid angle 4 pi within 1e-4),
    ///     or the origin is not the one the moments were measured from.
    /// </summary>
    [Fact]
    public void DomeMomentsMatchTheRetailNif()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var dataDirectory = Environment.GetEnvironmentVariable("FALLOUT76_DATA_DIR") ??
                            RealAssetPaths.SteamGameDirectory("Fallout76", "Data");
        Assert.SkipUnless(dataDirectory is not null,
            RealAssetPaths.SkipMessage("Fallout 76 Data folder"));

        var archivePath = Path.Combine(dataDirectory, "SeventySix - Meshes.ba2");
        Assert.SkipUnless(File.Exists(archivePath),
            RealAssetPaths.SkipMessage("SeventySix - Meshes.ba2"));

        using var archive = ArchiveReader.Open(archivePath);
        var data = Assert.IsType<byte[]>(archive.ReadFile(@"meshes\sky\Atmosphere.nif"));
        var nif = Assert.IsType<NifInfo>(NifParser.Parse(data));
        var model = Assert.IsType<NifRenderableModel>(NifGeometryExtractor.Extract(
            data,
            nif,
            skipSkinning: true,
            treatRootsAsIdentity: true));
        var skyLayers = model.Submeshes
            .Where(static submesh => submesh.SkyType == SkyObjectType.Sky)
            .ToArray();
        Assert.NotEmpty(skyLayers);

        // Sums in double: about ten million pieces, each a few hundredths of a microsteradian.
        var upperConstant = new double[3];
        var upperUp = new double[3];
        var lowerConstant = new double[3];
        var lowerUp = new double[3];
        var totalSolidAngle = 0.0;
        foreach (var layer in skyLayers)
        {
            var colors = Assert.IsType<byte[]>(layer.VertexColors);
            for (var t = 0; t + 2 < layer.Triangles.Length; t += 3)
            {
                var a = Corner(layer, colors, layer.Triangles[t]);
                var b = Corner(layer, colors, layer.Triangles[t + 1]);
                var c = Corner(layer, colors, layer.Triangles[t + 2]);
                for (var i = 0; i < MomentSplit; i++)
                {
                    for (var j = 0; j < MomentSplit - i; j++)
                    {
                        AddPiece(a, b, c, (i, j), (i + 1, j), (i, j + 1));
                        if (i + j < MomentSplit - 1)
                        {
                            AddPiece(a, b, c, (i + 1, j), (i + 1, j + 1), (i, j + 1));
                        }
                    }
                }
            }
        }

        // The dome is closed around its origin (p3_retail_moments_check.txt: "total solid angle 12.56637 (4 pi
        // 12.56637)").
        Assert.Equal(4.0 * Math.PI, totalSolidAngle, 1e-4);
        AssertMoments(Fallout76ExteriorAmbient.UpperConstantMoments, upperConstant, 4.0 * Math.PI);
        AssertMoments(Fallout76ExteriorAmbient.UpperUpMoments, upperUp, 2.0 * Math.PI);
        AssertMoments(Fallout76ExteriorAmbient.LowerConstantMoments, lowerConstant, 4.0 * Math.PI);
        AssertMoments(Fallout76ExteriorAmbient.LowerUpMoments, lowerUp, 2.0 * Math.PI);

        void AddPiece(DomeCorner a, DomeCorner b, DomeCorner c, (int U, int V) p0, (int U, int V) p1,
            (int U, int V) p2)
        {
            var q0 = At(a, b, c, p0.U, p0.V);
            var q1 = At(a, b, c, p1.U, p1.V);
            var q2 = At(a, b, c, p2.U, p2.V);
            var solidAngle = SolidAngle(q0, q1, q2);
            totalSolidAngle += solidAngle;

            // Centroid of the piece in barycentric terms: the mean of its three corners' (u, v).
            var u = (p0.U + p1.U + p2.U) / (3.0 * MomentSplit);
            var v = (p0.V + p1.V + p2.V) / (3.0 * MomentSplit);
            var wa = 1.0 - u - v;
            var centroid = a.Position * wa + b.Position * u + c.Position * v;
            var z = centroid.Z / centroid.Length();
            var weight = a.Weight * wa + b.Weight * u + c.Weight * v;
            var constant = z > 0.0 ? upperConstant : lowerConstant;
            var up = z > 0.0 ? upperUp : lowerUp;
            constant[0] += solidAngle * weight.X;
            constant[1] += solidAngle * weight.Y;
            constant[2] += solidAngle * weight.Z;
            up[0] += solidAngle * weight.X * z;
            up[1] += solidAngle * weight.Y * z;
            up[2] += solidAngle * weight.Z * z;
        }
    }

    // 128 x 128 pieces per triangle: at 32 the lower up moment of Sky-Lower is -0.49712, 0.00098 from the constant
    // -0.4981, inside 0.001 by 0.00002; at 64 -0.49783 and at 128 -0.49801 (largest error 0.00009), converging as
    // 1 / k^2 on the closed bottom's large triangles (p3_retail_moments_check.txt, _k64.txt, _k128.txt).
    private const int MomentSplit = 128;

    private static DomeCorner Corner(RenderableSubmesh layer, byte[] colors, int index)
    {
        return new DomeCorner(
            new DomePoint(layer.Positions[index * 3], layer.Positions[index * 3 + 1], layer.Positions[index * 3 + 2]),
            new DomePoint(colors[index * 4] / 255.0, colors[index * 4 + 1] / 255.0, colors[index * 4 + 2] / 255.0));
    }

    private static DomePoint At(DomeCorner a, DomeCorner b, DomeCorner c, int u, int v)
    {
        var bu = (double)u / MomentSplit;
        var bv = (double)v / MomentSplit;
        return a.Position * (1.0 - bu - bv) + b.Position * bu + c.Position * bv;
    }

    // Van Oosterom and Strackee: the solid angle of the triangle (a, b, c) seen from the origin.
    private static double SolidAngle(DomePoint a, DomePoint b, DomePoint c)
    {
        var la = a.Length();
        var lb = b.Length();
        var lc = c.Length();
        var numerator = Math.Abs(DomePoint.Dot(a, DomePoint.Cross(b, c)));
        var denominator = la * lb * lc + DomePoint.Dot(a, b) * lc + DomePoint.Dot(a, c) * lb +
                          DomePoint.Dot(b, c) * la;
        return 2.0 * Math.Atan2(numerator, denominator);
    }

    private static void AssertMoments(Vector3 expected, double[] sums, double normalization)
    {
        Assert.Equal(expected.X, sums[0] / normalization, 0.001);
        Assert.Equal(expected.Y, sums[1] / normalization, 0.001);
        Assert.Equal(expected.Z, sums[2] / normalization, 0.001);
    }

    private readonly record struct DomeCorner(DomePoint Position, DomePoint Weight);

    private readonly record struct DomePoint(double X, double Y, double Z)
    {
        public static DomePoint operator +(DomePoint l, DomePoint r)
        {
            return new DomePoint(l.X + r.X, l.Y + r.Y, l.Z + r.Z);
        }

        public static DomePoint operator *(DomePoint p, double s)
        {
            return new DomePoint(p.X * s, p.Y * s, p.Z * s);
        }

        public static double Dot(DomePoint l, DomePoint r)
        {
            return l.X * r.X + l.Y * r.Y + l.Z * r.Z;
        }

        public static DomePoint Cross(DomePoint l, DomePoint r)
        {
            return new DomePoint(l.Y * r.Z - l.Z * r.Y, l.Z * r.X - l.X * r.Z, l.X * r.Y - l.Y * r.X);
        }

        public double Length()
        {
            return Math.Sqrt(Dot(this, this));
        }
    }
}
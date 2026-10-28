using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using Slfx77.Multitool.Core.Models;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Shadowkey.ShadowkeyModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Shadowkey;

/// <summary>
///     The unit row, the two bases, the placement matrix and the game option of the Shadowkey documents (cut-2 plan
///     section 5.3 and decision D7, slice 3), pinned as literals, each with the control that must fail. The placement
///     matrix is 6r51.app's mesh composite on the reader's mirrored record (read and emulated 2026-10-27,
///     docs/formats/shadowkey-6r51-entity-composite-20261027.md): its rows are the drawn rows of the RE's crafted cases
///     with the first row negated, computed in binary64.
/// </summary>
public class ShadowkeyModelUnitsTests
{
    private static ShadowkeyEntity Placement(int angle2, ushort scale = 256, int x = 1000, int y = 2000, int z = -300)
    {
        return new ShadowkeyEntity(x, y, z, 0, 0, angle2, scale, 100, "p", "s");
    }

    private static ShadowkeyEntity Tilted(int angle0, int angle1, int angle2, ushort scale = 256, int z = 500)
    {
        return new ShadowkeyEntity(1000, 2000, z, angle0, angle1, angle2, scale, 100, "p", "s");
    }

    /// <summary>The 3 x 3 of a matrix as row-major nine floats.</summary>
    private static float[] Rows(Matrix4x4 m)
    {
        return [m.M11, m.M12, m.M13, m.M21, m.M22, m.M23, m.M31, m.M32, m.M33];
    }

    private static double MaxDifference(float[] a, double[] b)
    {
        return a.Select((value, i) => Math.Abs(value - b[i])).Max();
    }

    [Fact]
    public void TheUnitRow_IsOneFiveHundredTwelfthMeter_Assumed_WithItsEvidence()
    {
        Assert.Equal(0.001953125, ShadowkeyModelUnits.MetersPerUnit);
        Assert.Equal(0.001953125, ShadowkeyModelUnits.Units.MetersPerUnit);
        Assert.Equal(SceneValueProvenance.Assumed, ShadowkeyModelUnits.Units.Provenance);
        Assert.Contains("RE-6", ShadowkeyModelUnits.Units.Evidence, StringComparison.Ordinal);
        // The mesh unit is the placement unit (the drawer adds each scaled vertex to the 24.8 position); the
        // unreproducible "2,025 of 8,255" floor figure is gone (census-14).
        Assert.Contains("0x10057284", ShadowkeyModelUnits.Units.Evidence, StringComparison.Ordinal);
        Assert.DoesNotContain("2,025 of 8,255", ShadowkeyModelUnits.Units.Evidence, StringComparison.Ordinal);
        Assert.Equal(ShadowkeyModelUnits.MetersPerUnit, ShadowkeyModelUnits.PlacementUnits.MetersPerUnit);
        Assert.True(ShadowkeyModelUnits.PlacementUnits.Evidence!.Length < 80);
    }

    [Fact]
    public void TheBases_AreYUpForMeshesAndZUpMinusYForwardForZones()
    {
        Assert.Equal(Vector3.UnitY, ShadowkeyModelUnits.MeshBasis.Up);
        Assert.Equal(Vector3.UnitZ, ShadowkeyModelUnits.MeshBasis.Forward);
        Assert.Equal(SceneHandedness.RightHanded, ShadowkeyModelUnits.MeshBasis.Handedness);
        Assert.Contains("x is negated", ShadowkeyModelUnits.MeshBasis.Evidence, StringComparison.Ordinal);
        Assert.Equal(Vector3.UnitZ, ShadowkeyModelUnits.ZoneBasis.Up);
        Assert.Equal(-Vector3.UnitY, ShadowkeyModelUnits.ZoneBasis.Forward);
        Assert.Equal(SceneHandedness.RightHanded, ShadowkeyModelUnits.ZoneBasis.Handedness);
        Assert.Equal(SceneValueProvenance.Assumed, ShadowkeyModelUnits.ZoneBasis.Provenance);
        Assert.DoesNotContain("248 against 251", ShadowkeyModelUnits.ZoneBasis.Evidence, StringComparison.Ordinal);
    }

    [Fact]
    public void MeshToZone_IsTheProperMap_AndTheLegacySwapIsAReflection()
    {
        var mapped = Vector3.Transform(new Vector3(1, 2, 3), ShadowkeyModelUnits.MeshToZone);

        Assert.Equal(new Vector3(1, -3, 2), mapped);
        Assert.Equal(1f, ShadowkeyModelUnits.MeshToZone.GetDeterminant());
        // Control: the legacy viewer's (x, y, z) to (x, z, y) is a reflection, determinant -1.
        var legacy = new Matrix4x4(1, 0, 0, 0, 0, 0, 1, 0, 0, 1, 0, 0, 0, 0, 0, 1);
        Assert.Equal(-1f, legacy.GetDeterminant());
    }

    [Theory]
    [InlineData(0, 256, 1f, 0f)]
    [InlineData(16384, 256, 0f, -1f)]
    [InlineData(-16384, 256, 0f, 1f)]
    [InlineData(32768, 512, -2f, 0f)]
    [InlineData(-32768, 128, -0.5f, 0f)]
    [InlineData(65536, 256, 1f, 0f)]
    public void QuarterTurns_AreExact(int angle2, int scale, float m00, float m01)
    {
        var matrix = ShadowkeyModelUnits.PlacementMatrix(Placement(angle2, (ushort)scale));

        var s = scale / 256f;
        // The drawn origin is 64 below the stored z (0x10057190): -300 draws at -364.
        var expected = new Matrix4x4(
            m00, m01, 0, 0,
            0, 0, s, 0,
            m01, -m00, 0, 0,
            1000, 2000, -364, 1);
        Assert.Equal(expected, matrix);
    }

    [Fact]
    public void TheYawSign_IsNegative_TheLegacyPositiveYawIsTheControl()
    {
        // A quarter turn (16384) takes mesh +X (1, 0, 0) to zone (0, -1, 0): a clockwise turn seen from +Z.
        var matrix = ShadowkeyModelUnits.PlacementMatrix(Placement(16384, x: 0, y: 0, z: 0));
        Assert.Equal(new Vector3(0, -1, 0), Vector3.TransformNormal(Vector3.UnitX, matrix));
        // The translation alone carries the drop: a placement stored at z 0 draws its origin at -64.
        Assert.Equal(new Vector3(0, 0, -64), matrix.Translation);
        // Mesh +Y (up) goes to zone +Z at the placement's scale, and mesh +Z (forward) to zone -Y before the yaw.
        var unturned = ShadowkeyModelUnits.PlacementMatrix(Placement(0, 512, 0, 0, 0));
        Assert.Equal(new Vector3(0, 0, 2), Vector3.TransformNormal(Vector3.UnitY, unturned));
        Assert.Equal(new Vector3(0, -2, 0), Vector3.TransformNormal(Vector3.UnitZ, unturned));
        // Control: +yaw (the legacy sign) would take +X to (0, +1, 0).
        var legacy = Matrix4x4.CreateRotationZ(16384 * MathF.Tau / 65536f);
        Assert.NotEqual(new Vector3(0, -1, 0), Vector3.Transform(Vector3.UnitX, legacy), new RoundedVectorComparer());
    }

    [Theory]
    [InlineData(8192, 256)]
    [InlineData(-5000, 300)]
    [InlineData(12345, 7424)]
    public void OtherAngles_RoundEachEntryOnce_AndAgreeWithTheComposedTransform(int angle2, int scale)
    {
        var matrix = ShadowkeyModelUnits.PlacementMatrix(Placement(angle2, (ushort)scale));

        var theta = -Math.Tau * angle2 / 65536;
        Assert.Equal((float)(scale / 256.0 * Math.Cos(theta)), matrix.M11);
        Assert.Equal((float)(scale / 256.0 * Math.Sin(theta)), matrix.M12);
        Assert.Equal(matrix.M12, matrix.M31);
        Assert.Equal(-matrix.M11, matrix.M32);
        Assert.Equal(ShadowkeyModelUnits.RotationEntries(angle2, (ushort)scale), (matrix.M11, matrix.M12));
        // At Angle0 = Angle1 = 0 the composite is scale x MeshToZone x rotateZ(-A2) x translate(x, y, z - 64).
        var composed = Matrix4x4.CreateScale(scale / 256f) * ShadowkeyModelUnits.MeshToZone *
                       Matrix4x4.CreateRotationZ((float)theta) * Matrix4x4.CreateTranslation(1000, 2000, -364);
        var point = new Vector3(37, -12, 250);
        Assert.True(Vector3.Distance(Vector3.Transform(point, composed), Vector3.Transform(point, matrix)) < 0.05f);
    }

    /// <summary>
    ///     The crafted cases of re-composite/out/composite2.txt: each expected row set is the RE table's drawn rows with
    ///     the first row negated (the reader's mirror), computed in binary64 (the game's own 8.8 table and truncated
    ///     products are not reproduced: a stated approximation). Near miss: Angle0 and Angle1 swapped (the camera's roles)
    ///     differs by more than 0.1 on every case whose two angles differ.
    /// </summary>
    [Theory]
    [InlineData(0x1000, 0, 0, new[] { 1.0, 0, 0, 0, -0.382683, 0.923880, 0, -0.923880, -0.382683 })]
    [InlineData(0, 0x1000, 0, new[] { 0.923880, 0, 0.382683, -0.382683, 0, 0.923880, 0, -1, 0 })]
    [InlineData(0x4000, 0, 0, new[] { 1.0, 0, 0, 0, -1, 0, 0, 0, -1 })]
    [InlineData(0, 0x4000, 0, new[] { 0.0, 0, 1, -1, 0, 0, 0, -1, 0 })]
    [InlineData(0x1000, 0x2000, 0x3000,
        new[] { 0.020598, -0.756835, 0.653281, -0.520598, 0.549728, 0.653281, -0.853553, -0.353553, -0.382683 })]
    [InlineData(-16640, 0, 0x4000, new[] { 0.0, -1, 0, 0.999699, 0, -0.024541, 0.024541, 0, 0.999699 })]
    public void PlacementMatrix_IsTheGamesComposite_OnTheMirroredRecord(int angle0, int angle1, int angle2,
        double[] expected)
    {
        var matrix = ShadowkeyModelUnits.PlacementMatrix(Tilted(angle0, angle1, angle2));

        Assert.True(MaxDifference(Rows(matrix), expected) < 5e-6, string.Join(", ", Rows(matrix)));
        // The translation: z 500 draws at 436 at every scale.
        Assert.Equal(new Vector3(1000, 2000, 436), matrix.Translation);
        Assert.Equal(436f, ShadowkeyModelUnits.PlacementMatrix(Tilted(angle0, angle1, angle2, 7424)).M43);
        if (angle0 != angle1)
        {
            var swapped = ShadowkeyModelUnits.PlacementMatrix(Tilted(angle1, angle0, angle2));
            Assert.True(MaxDifference(Rows(swapped), expected) > 0.1);
        }
    }

    /// <summary>
    ///     A quarter turn on any angle is exact (no libm rounding), and the two record-space rotations taken in the other
    ///     order (rotateX(A0) x rotateZ(A1), the near miss) give another matrix.
    /// </summary>
    [Fact]
    public void QuarterTurnsOnEveryAngle_AreExact_AndTheOtherRotationOrderIsTheNearMiss()
    {
        Assert.Equal(new float[] { 1, 0, 0, 0, -1, 0, 0, 0, -1 },
            Rows(ShadowkeyModelUnits.RotationMatrix(0x4000, 0, 0, 256)));
        Assert.Equal(new float[] { 0, 0, 1, -1, 0, 0, 0, -1, 0 },
            Rows(ShadowkeyModelUnits.RotationMatrix(0, 0x4000, 0, 256)));
        const double k = Math.Tau / 65536;
        var other = Matrix4x4.CreateRotationX((float)(0x1000 * k)) * Matrix4x4.CreateRotationZ((float)(0x2000 * k)) *
                    ShadowkeyModelUnits.MeshToZone * Matrix4x4.CreateRotationZ((float)(-0x3000 * k));
        var matrix = ShadowkeyModelUnits.RotationMatrix(0x1000, 0x2000, 0x3000, 256);
        Assert.True(MaxDifference(Rows(matrix), Rows(other).Select(static v => (double)v).ToArray()) > 0.1);
        var factored = Matrix4x4.CreateRotationZ((float)(0x2000 * k)) * Matrix4x4.CreateRotationX((float)(0x1000 * k)) *
                       ShadowkeyModelUnits.MeshToZone * Matrix4x4.CreateRotationZ((float)(-0x3000 * k));
        Assert.True(MaxDifference(Rows(matrix), Rows(factored).Select(static v => (double)v).ToArray()) < 1e-5);
    }

    /// <summary>
    ///     The placement matrix is proper (determinant +s^3) because the mirror lives in the reader; the near miss, the
    ///     composite on the unmirrored record (its first row negated), is a reflection (-s^3).
    /// </summary>
    [Fact]
    public void PlacementMatrix_IsProper_AndTheMirrorLivesInTheReader()
    {
        var random = new Random(20261027);
        for (var i = 0; i < 50; i++)
        {
            var scale = (ushort)random.Next(32, 1024);
            var matrix = ShadowkeyModelUnits.RotationMatrix(random.Next(-32768, 32768), random.Next(-32768, 32768),
                random.Next(-32768, 32768), scale);
            var cube = Math.Pow(scale / 256.0, 3);
            Assert.True(Math.Abs(matrix.GetDeterminant() - cube) < 1e-4 * cube, $"{matrix.GetDeterminant()} against {cube}");
            var unmirrored = Matrix4x4.CreateScale(-1, 1, 1) * matrix;
            Assert.True(Math.Abs(unmirrored.GetDeterminant() + cube) < 1e-4 * cube);
        }
    }

    /// <summary>
    ///     The sky node is the placement rule a further quarter turn on, doubled and lifted 270 (0x100579B4, 0x10026858,
    ///     0x1005794C): exact rows [0 -2 0] [0 0 2] [-2 0 0]. Near misses: the former MeshToZone placement and the mesh
    ///     rule at Angle2 0.
    /// </summary>
    [Fact]
    public void SkyMatrix_IsMirroredTurnedDoubledAndLifted()
    {
        var sky = ShadowkeyModelUnits.SkyMatrix;

        Assert.Equal(new float[] { 0, -2, 0, 0, 0, 2, -2, 0, 0 }, Rows(sky));
        Assert.Equal(new Vector3(0, 0, 270), sky.Translation);
        Assert.Equal(1f, sky.M44);
        Assert.Equal(8f, sky.GetDeterminant());
        Assert.NotEqual(ShadowkeyModelUnits.MeshToZone, sky);
        Assert.NotEqual(Rows(ShadowkeyModelUnits.RotationMatrix(0, 0, 0, ShadowkeyModelUnits.SkyRawScale)), Rows(sky));
    }

    /// <summary>
    ///     The 2D heading is the ground yaw of record +Z: Angle2 0 points map +Y (pi / 2), a quarter turn pi, a pitch of a
    ///     half turn reverses it, an upright pitch has none. Near miss: the camera convention noted by the script-state
    ///     lane (zero at document +Y) would give -pi / 2 at Angle2 0.
    /// </summary>
    [Theory]
    [InlineData(0, 0, Math.PI / 2)]
    [InlineData(0, 0x4000, Math.PI)]
    [InlineData(0, -0x4000, 0)]
    [InlineData(0, 0x2000, 3 * Math.PI / 4)]
    [InlineData(-0x8000, 0, -Math.PI / 2)]
    public void PlacementHeading_IsTheYawOfRecordPlusZ(int angle0, int angle2, double expected)
    {
        var heading = ShadowkeyModelUnits.PlacementHeading(Tilted(angle0, 0, angle2));

        Assert.NotNull(heading);
        Assert.Equal(expected, heading.Value, 12);
        Assert.True(Math.Abs(ShadowkeyModelUnits.PlacementHeading(Tilted(0, 0, 0))!.Value + Math.PI / 2) > 1e-6);
    }

    [Fact]
    public void PlacementHeading_IsNullForAnUprightPitch_AndIgnoresTheRoll()
    {
        Assert.Null(ShadowkeyModelUnits.PlacementHeading(Tilted(0x4000, 0, 0x1234)));
        Assert.Null(ShadowkeyModelUnits.PlacementHeading(Tilted(-0x4000, 0, 0)));
        Assert.Equal(ShadowkeyModelUnits.PlacementHeading(Tilted(0, 0, 0x1234)),
            ShadowkeyModelUnits.PlacementHeading(Tilted(0, 0x2345, 0x1234)));
    }

    /// <summary>
    ///     The angles and z are read as the drawer reads them, their low 16 bits signed (the loader stores u16 with strh):
    ///     Angle2 0x00018000 is -0x8000, and RawZ 0x12345 draws at 0x2345 - 64 = 8,965. Near miss: the int32 reading
    ///     draws at 74,501.
    /// </summary>
    [Fact]
    public void AnglesAndHeight_AreReadAsTheDrawerReadsThem()
    {
        var wide = ShadowkeyModelUnits.PlacementMatrix(Tilted(0, 0, 0x00018000));
        var narrow = ShadowkeyModelUnits.PlacementMatrix(Tilted(0, 0, -0x8000));
        Assert.Equal(narrow, wide);
        var high = ShadowkeyModelUnits.PlacementMatrix(Tilted(0, 0, 0, z: 0x12345));
        Assert.Equal(8_965f, high.M43);
        Assert.NotEqual(0x12345 - 64, (int)high.M43);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("auto")]
    [InlineData("shadowkey")]
    [InlineData("Shadowkey")]
    public void TheGameOption_AcceptsShadowkeyOrNothing(string? game)
    {
        ShadowkeyModelUnits.RequireShadowkey(game is null ? new Dictionary<string, string>() : Game(game));
    }

    [Theory]
    [InlineData("fnv")]
    [InlineData("redguard")]
    [InlineData("Starfield")]
    public void TheGameOption_RefusesAnotherGame(string game)
    {
        Assert.Throws<ArgumentException>(() => ShadowkeyModelUnits.RequireShadowkey(Game(game)));
    }

    [Fact]
    public void TheFormatMetadata_NamesBothReaders_WithTheUnitRow()
    {
        Assert.Equal("bmt.shadowkey.mesh", new ShadowkeyMeshModelReader().FormatId);
        Assert.Equal("bmt.shadowkey.zone", new ShadowkeyZoneModelReader().FormatId);
        Assert.Equal(ShadowkeyModelFormatMetadata.MeshVariants, new ShadowkeyMeshModelReader().FormatMetadata.SupportedVariants);
        Assert.Equal(ShadowkeyModelFormatMetadata.ZoneVariants, new ShadowkeyZoneModelReader().FormatMetadata.SupportedVariants);
        Assert.Same(ShadowkeyModelUnits.Units, ShadowkeyModelFormatMetadata.Mesh.DefaultUnits);
        Assert.Contains(ShadowkeyModelFormatMetadata.Zone.AdmissionRules, static rule => rule.Id == "placements");
        Assert.Contains("0.001953125", ShadowkeyModelUnits.DescribeRow(), StringComparison.Ordinal);
    }

    /// <summary>Compares vectors to six decimals (the legacy rotation's cosine of a quarter turn is not exactly zero).</summary>
    private sealed class RoundedVectorComparer : IEqualityComparer<Vector3>
    {
        public bool Equals(Vector3 x, Vector3 y)
        {
            return Vector3.Distance(x, y) < 1e-6f;
        }

        public int GetHashCode(Vector3 obj)
        {
            return 0;
        }
    }
}

using System.Numerics;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Rendering.TopDown;

/// <summary>
///     The top view's front rule (<see cref="TopDownFacing" />, design section 3.3, finding 7): the truth table of Shared's
///     <c>SceneWindingPolicy</c> (a rigid draw's reflection compensated unless the document declares the drawn winding, a
///     skinned draw never, an exactly singular draw dropped), the exact determinant sign on the vectors of Shared's
///     <c>SceneRigidOrientationTests</c>, checked against BigInteger arithmetic that shares no code with it, and a
///     reflected placement kept with its authored front up.
/// </summary>
public sealed class TopDownFacingTests
{
    private static readonly SceneReflectedFaces DrawnWinding = new(SceneReflectedFaceRule.DrawnWinding);

    private static readonly SceneReflectedFaces AuthoredFront = new(SceneReflectedFaceRule.AuthoredFront);

    /// <summary>
    ///     The truth table: a rigid draw keeps the drawn winding at det &gt; 0 and reverses it at det &lt; 0 (with no
    ///     declaration or an authored-front one); a document declaring the drawn winding, and every skinned draw, keeps the
    ///     drawn winding; an exactly singular rigid draw has no front.
    /// </summary>
    [Fact]
    public void FrontSign_FollowsTheReflectionRule()
    {
        var mirror = Matrix4x4.CreateScale(-1, 1, 1);
        var singular = Matrix4x4.CreateScale(1, 0, 1);

        Assert.Equal(1, TopDownFacing.FrontSign(Matrix4x4.Identity, false, null));
        Assert.Equal(-1, TopDownFacing.FrontSign(mirror, false, null));
        Assert.Equal(-1, TopDownFacing.FrontSign(mirror, false, AuthoredFront));
        Assert.Equal(1, TopDownFacing.FrontSign(mirror, false, DrawnWinding));
        Assert.Equal(1, TopDownFacing.FrontSign(mirror, true, null));
        Assert.Equal(1, TopDownFacing.FrontSign(mirror, true, AuthoredFront));
        Assert.Equal(0, TopDownFacing.FrontSign(singular, false, null));
        Assert.Equal(1, TopDownFacing.FrontSign(singular, false, DrawnWinding));
    }

    /// <summary>The identity is positively oriented; a zero linear block is exactly singular.</summary>
    [Fact]
    public void DeterminantSign_IdentityAndZero()
    {
        Assert.Equal(1, TopDownFacing.DeterminantSign(Matrix4x4.Identity));
        Assert.Equal(0, TopDownFacing.DeterminantSign(Linear([[0, 0, 0], [0, 0, 0], [0, 0, 0]])));
    }

    /// <summary>A single mirrored axis reflects; two mirrored axes restore orientation.</summary>
    /// <param name="x">The x scale.</param>
    /// <param name="y">The y scale.</param>
    /// <param name="z">The z scale.</param>
    /// <param name="expected">The sign.</param>
    [Theory]
    [InlineData(-1, 1, 1, -1)]
    [InlineData(1, -1, 1, -1)]
    [InlineData(1, 1, -1, -1)]
    [InlineData(-1, -1, 1, 1)]
    [InlineData(-1, -1, -1, -1)]
    [InlineData(2, 3, 5, 1)]
    public void DeterminantSign_AxisScales(int x, int y, int z, int expected)
    {
        long[][] values = [[x, 0, 0], [0, y, 0], [0, 0, z]];

        Assert.Equal(expected, ExactSign(values));
        Assert.Equal(expected, TopDownFacing.DeterminantSign(Linear(values)));
    }

    /// <summary>A duplicated row and a linearly dependent row are exactly singular.</summary>
    [Fact]
    public void DeterminantSign_DependentRowsAreSingular()
    {
        long[][] duplicated = [[7, 11, 13], [7, 11, 13], [17, 19, 23]];
        long[][] dependent = [[1, 2, 3], [4, 5, 6], [5, 7, 9]];

        Assert.Equal(0, ExactSign(duplicated));
        Assert.Equal(0, TopDownFacing.DeterminantSign(Linear(duplicated)));
        Assert.Equal(0, ExactSign(dependent));
        Assert.Equal(0, TopDownFacing.DeterminantSign(Linear(dependent)));
    }

    /// <summary>
    ///     A determinant-one integer matrix the Double filter provably cannot decide resolves to +1, and its row swap to -1,
    ///     through the exact dyadic path; the precondition is asserted, not assumed.
    /// </summary>
    [Fact]
    public void DeterminantSign_ResolvesWhatTheDoubleFilterCannot()
    {
        var values = LargeUnimodular();
        Assert.True(DoubleFilterIsInconclusive(values), "This case must reach the exact dyadic path.");
        Assert.Equal(1, ExactSign(values));
        Assert.Equal(1, TopDownFacing.DeterminantSign(Linear(values)));

        (values[0], values[1]) = (values[1], values[0]);
        Assert.True(DoubleFilterIsInconclusive(values), "This case must reach the exact dyadic path.");
        Assert.Equal(-1, ExactSign(values));
        Assert.Equal(-1, TopDownFacing.DeterminantSign(Linear(values)));
    }

    /// <summary>Four hundred random integer transforms agree with exact arithmetic, both orientations among them.</summary>
    [Fact]
    public void DeterminantSign_AgreesWithExactArithmetic()
    {
        var random = new Random(20260911);
        var signs = new HashSet<int>();
        for (var iteration = 0; iteration < 400; iteration++)
        {
            long[][] values = [new long[3], new long[3], new long[3]];
            for (var row = 0; row < 3; row++)
            {
                for (var column = 0; column < 3; column++)
                {
                    values[row][column] = random.Next(-(1 << 20), 1 << 20);
                }
            }

            var expected = ExactSign(values);
            signs.Add(expected);
            Assert.Equal(expected, TopDownFacing.DeterminantSign(Linear(values)));
        }

        Assert.Contains(1, signs);
        Assert.Contains(-1, signs);
    }

    /// <summary>Translation does not change orientation.</summary>
    [Fact]
    public void DeterminantSign_IgnoresTranslation()
    {
        var matrix = Linear([[1, 0, 0], [0, 1, 0], [0, 0, 1]]);
        matrix.M41 = 5000f;
        matrix.M42 = -250f;
        matrix.M43 = 12.5f;

        Assert.Equal(1, TopDownFacing.DeterminantSign(matrix));
    }

    /// <summary>
    ///     An up-facing quad placed by a mirror (x scaled by -1) has its drawn winding facing down; the reflection rule keeps
    ///     its authored front, so it is kept. Near miss: the geometric winding alone (the document declaring the drawn winding)
    ///     drops it; and a quad whose front faces down is dropped either way unless the view is two-sided.
    /// </summary>
    [Fact]
    public void ReflectedPlacement_KeepsItsAuthoredFrontUp()
    {
        var token = TestContext.Current.CancellationToken;
        var scene = new TopDownTestScene();
        scene.AddQuad((-4, 0, 0, 4), 0, scene.AddFactor("red", new Vector4(1, 0, 0, 1)));
        var document = scene.Build();
        var mirror = Matrix4x4.CreateScale(-1, 1, 1);

        var reflected = new TopDownSurfaceBuilder(TopDownTestScene.Projection, TopDownTestScene.Options(1, 1));
        reflected.Add(document, mirror, token);
        var drawn = new TopDownSurfaceBuilder(TopDownTestScene.Projection, TopDownTestScene.Options(1, 1));
        drawn.Add(new ModelDocument(document.SourceFormat, document.Name, document.Scenes, document.Nodes,
            document.Meshes, document.Materials, document.Images, document.Samplers)
        {
            ReflectedFaces = DrawnWinding
        }, mirror, token);

        var kept = reflected.Build(token);
        Assert.Equal(2L, kept.Census.TrianglesKept);
        Assert.NotNull(kept.TopAt(new MapPoint(2, 2)));
        Assert.Equal(2L, drawn.Census.DroppedByFacing);
        Assert.Equal(0L, drawn.Census.TrianglesKept);
    }

    /// <summary>
    ///     The up test keeps anything short of vertical: a slope of 89 degrees is kept, a vertical face and a degenerate one
    ///     are not, and the back counts only for a two-sided view.
    /// </summary>
    [Fact]
    public void FacesUp_KeepsSlopes_DropsVerticalAndDegenerateFaces()
    {
        (double X, double Y, double Z) up = (0, 1, 0);
        var a = new Vector3(0, 0, 1);
        var b = new Vector3(1, 0, 1);
        var steep = new Vector3(0, 57.29f, 0);
        var vertical = new Vector3(0, 1, 1);

        Assert.True(TopDownFacing.FacesUp(a, b, new Vector3(0, 0, 0), 1, up));
        Assert.False(TopDownFacing.FacesUp(a, b, new Vector3(0, 0, 0), -1, up));
        Assert.True(TopDownFacing.FacesUp(a, b, new Vector3(0, 0, 0), -1, up, bothSides: true));
        Assert.True(TopDownFacing.FacesUp(a, b, new Vector3(0, 1, 0) + steep, 1, up));
        Assert.False(TopDownFacing.FacesUp(a, b, vertical, 1, up));
        Assert.False(TopDownFacing.FacesUp(a, b, b, 1, up));
        Assert.False(TopDownFacing.FacesUp(a, b, new Vector3(0, 0, 0), 0, up));
    }

    /// <summary>Computes the exact 3 x 3 determinant sign of an integer matrix independently.</summary>
    private static int ExactSign(long[][] values)
    {
        BigInteger Value(int row, int column)
        {
            return new BigInteger(values[row][column]);
        }

        var determinant =
            Value(0, 0) * (Value(1, 1) * Value(2, 2) - Value(1, 2) * Value(2, 1)) -
            Value(0, 1) * (Value(1, 0) * Value(2, 2) - Value(1, 2) * Value(2, 0)) +
            Value(0, 2) * (Value(1, 0) * Value(2, 1) - Value(1, 1) * Value(2, 0));
        return determinant.Sign;
    }

    /// <summary>An affine transform whose linear block holds the given exact integers (each below 2^24).</summary>
    private static Matrix4x4 Linear(long[][] values)
    {
        foreach (var row in values)
        {
            foreach (var value in row)
            {
                Assert.True(Math.Abs(value) < 1 << 24, "Entries must stay exactly representable in Float32.");
            }
        }

        return new Matrix4x4(
            values[0][0], values[0][1], values[0][2], 0,
            values[1][0], values[1][1], values[1][2], 0,
            values[2][0], values[2][1], values[2][2], 0,
            0, 0, 0, 1);
    }

    /// <summary>Whether the Double error filter alone cannot decide a matrix's sign (sixteen unit roundoffs, as carried).</summary>
    private static bool DoubleFilterIsInconclusive(long[][] values)
    {
        const double errorFactor = 16d / 9007199254740992d;
        var a = (double)values[0][0] * values[1][1] * values[2][2];
        var b = (double)values[0][1] * values[1][2] * values[2][0];
        var c = (double)values[0][2] * values[1][0] * values[2][1];
        var d = (double)values[0][2] * values[1][1] * values[2][0];
        var e = (double)values[0][1] * values[1][0] * values[2][2];
        var f = (double)values[0][0] * values[1][2] * values[2][1];
        var determinant = a + b + c - d - e - f;
        var magnitude = Math.Abs(a) + Math.Abs(b) + Math.Abs(c) + Math.Abs(d) + Math.Abs(e) + Math.Abs(f);
        return magnitude > 0 && Math.Abs(determinant) <= magnitude * errorFactor;
    }

    /// <summary>
    ///     A determinant-one integer matrix the Double filter provably cannot decide (Shared's vector, composed of integer
    ///     shears until the six triple products summed to about 8.2e15 with every entry below 2^24).
    /// </summary>
    private static long[][] LargeUnimodular()
    {
        return
        [
            [192680, -173705, -2959419],
            [44326, -39932, -680323],
            [-11573, 10422, 177560]
        ];
    }
}

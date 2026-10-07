using System.Numerics;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The Daggerfall placement transform against matrices worked out by hand from FALL.EXE's rules (RE-26: 2,048 units per
///     turn, the Y angle negated as FALL.EXE builds it, Rz(Z) Rx(X) Ry(-Y), Y then X then Z, translation, the grid offset
///     +2048 X and +2048 Z natively) and the proper frame Q = diag(1, -1, -1) on both sides (the scene's map of the engine's
///     world plus 2048 along z, and the reader's normalization of a native point), then x256. Each expected array is
///     written as the column-vector rows; the comment beside it gives the value each wrong reading would produce, so the
///     test fails under every one of them (values: TestOutput/xngine-chirality-s2s3-20261006/scripts/expected_values.py).
/// </summary>
public sealed class DaggerfallSceneUnitsTests
{
    /// <summary>
    ///     A quarter turn about Y at (10, -20, 30): FALL.EXE's Ry(-Y) under Q R Q gives the linear part
    ///     [[0,0,1],[0,1,0],[-1,0,0]] (determinant +1, a rotation) and the translation (2560, 5120, 516608) = 256 (10, 20,
    ///     2048 - 30). Wrong readings: the per-placement mirror (Q R F, the representation staged before the proper reader)
    ///     gives [[0,0,-1],[0,1,0],[-1,0,0]], determinant -1; the unnegated Y gives [[0,0,-1],[0,1,0],[1,0,0]]; the rotation
    ///     multiplied by 5.68889 turns 2,912.7 degrees (32.7 modulo a turn: entries of magnitude 0.841 and 0.540 where 0 and
    ///     1 are expected); the frame's z flip omitted gives the row (1, 0, 0, 7680) for z.
    /// </summary>
    [Fact]
    public void QuarterTurnAboutY_IsProperAndExact()
    {
        var matrix = DaggerfallSceneUnits.ModelMatrix(10, -20, 30, 0, 512, 0, 0, 0);
        Bs6SceneTestSupport.MatrixMatches(matrix, [0, 0, 1, 2560, 0, 1, 0, 5120, -1, 0, 0, 516608, 0, 0, 0, 1], 0);
        Assert.Equal(1, DaggerfallSceneTestSupport.Determinant(matrix), 12);
    }

    /// <summary>
    ///     Quarter turns about X and Z together do not commute: Y then X then Z under Q R Q gives the linear part
    ///     [[0,0,-1],[-1,0,0],[0,1,0]]; applying Z before X would give [[0,1,0],[0,0,-1],[-1,0,0]] instead, and the
    ///     per-placement mirror [[0,0,1],[-1,0,0],[0,1,0]].
    /// </summary>
    [Fact]
    public void QuarterTurnsAboutXAndZ_ApplyXBeforeZ()
    {
        var matrix = DaggerfallSceneUnits.ModelMatrix(0, 0, 2048, 512, 0, 512, 0, 0);
        Bs6SceneTestSupport.MatrixMatches(matrix, [0, 0, -1, 0, -1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1], 0);
        Assert.Equal(1, DaggerfallSceneTestSupport.Determinant(matrix), 12);
    }

    /// <summary>
    ///     A dungeon block at grid (2, -3), offset +2048 X and +2048 Z natively, lands at (2048 x 2, 0, -2048 x -3) in the
    ///     scene frame: an object at (100, 0, 100) lands at 256 (100 + 4096, 0, 2048 - 100 + 6144) = (1074176, 0, 2071552).
    ///     Z not negated would give 256 (2048 - 100 - 6144) = -1074176 for z; X negated would give -1022976 for x.
    /// </summary>
    [Fact]
    public void GridOffset_NegatesZOnly()
    {
        var matrix = DaggerfallSceneUnits.ModelMatrix(100, 0, 100, 0, 0, 0, 2, -3);
        Assert.Equal(new Vector3(1074176, 0, 2071552), matrix.Translation);
        Assert.Equal(new Vector3(1074176, 0, 2071552), DaggerfallSceneUnits.FlatMatrix(100, 0, 100, 2, -3).Translation);
        Assert.Equal(Matrix4x4.Identity with { M41 = 1074176, M42 = 0, M43 = 2071552 },
            DaggerfallSceneUnits.FlatMatrix(100, 0, 100, 2, -3));
    }

    /// <summary>
    ///     An unrotated model's linear part is the identity: the scene frame and the reader's normalization are the same Q,
    ///     so they cancel, and the placement is a pure translation; the position's Y is negated (50 down is -12800 native
    ///     units up) and z = 0 lands at 256 x 2048. The per-placement mirror would leave diag(1, 1, -1) (determinant -1).
    /// </summary>
    [Fact]
    public void Unrotated_IsAPureTranslation()
    {
        var matrix = DaggerfallSceneUnits.ModelMatrix(0, 50, 0, 0, 0, 0, 0, 0);
        Bs6SceneTestSupport.MatrixMatches(matrix, [1, 0, 0, 0, 0, 1, 0, -12800, 0, 0, 1, 524288, 0, 0, 0, 1], 0);
    }

    /// <summary>
    ///     Rotation values reduce modulo a turn (retail Y rotations span -9,728 to 6,144): -1536, 512 and 2560 are one
    ///     quarter turn, and 256 is an eighth turn whose entries are the square root of one half: under FALL.EXE's Ry(-Y)
    ///     and Q R Q [[h,0,h],[0,1,0],[-h,0,h]]; the unnegated Y gives [[h,0,-h],[0,1,0],[h,0,h]] and the per-placement
    ///     mirror [[h,0,-h],[0,1,0],[-h,0,-h]].
    /// </summary>
    [Fact]
    public void Rotations_ReduceModuloATurn()
    {
        var quarter = DaggerfallSceneUnits.ModelMatrix(0, 0, 0, 0, 512, 0, 0, 0);
        Assert.Equal(quarter, DaggerfallSceneUnits.ModelMatrix(0, 0, 0, 0, -1536, 0, 0, 0));
        Assert.Equal(quarter, DaggerfallSceneUnits.ModelMatrix(0, 0, 0, 0, 2560, 0, 0, 0));
        var eighth = DaggerfallSceneUnits.ModelMatrix(0, 0, 0, 0, 256, 0, 0, 0);
        var half = Math.Sqrt(0.5);
        Bs6SceneTestSupport.MatrixMatches(eighth, [half, 0, half, 0, 0, 1, 0, 0, -half, 0, half, 524288, 0, 0, 0, 1],
            1e-6);
        Assert.Equal((1d, 0d), DaggerfallSceneUnits.SinCos(512));
        Assert.Equal((0d, -1d), DaggerfallSceneUnits.SinCos(-1024));
    }

    /// <summary>
    ///     The Y sign is written into the matrix rather than negating the angle, so the extreme stored value is safe:
    ///     int.MinValue (-2,147,483,648) is a whole number of turns (-1,048,576 x 2,048), so it is the identity rotation.
    /// </summary>
    [Fact]
    public void ExtremeYRotation_DoesNotOverflow()
    {
        Bs6SceneTestSupport.MatrixMatches(DaggerfallSceneUnits.ModelMatrix(0, 0, 0, 0, int.MinValue, 0, 0, 0),
            [1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 524288, 0, 0, 0, 1], 0);
    }
}

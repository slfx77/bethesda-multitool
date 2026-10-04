using System.Numerics;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The change of basis from an NiCamera's local frame to the camera frame Shared's <c>SceneCamera</c> and glTF
///     define (cut 2). Pure: no state, no source access.
/// </summary>
/// <remarks>
///     <para>
///         ReverseEngineered (FNV PC 1.4.0.525 runtime image; two independent reads that agree,
///         TestOutput/cut2-nif-cameras-20261002/re/read-a.md sections 1 and 5 and read-b.md Q1): an NiCamera looks along
///         its local +X, its up vector is local +Y and its right vector local +Z, the three columns of its rotation.
///         <c>NiCamera::GetViewerStrings</c> (0xA71920) labels the world-rotation columns 0, 1 and 2
///         m_kWorldDir, m_kWorldUp and m_kWorldRight; <c>NiCamera::WorldToCameraMatrix</c> (0xA70BA0) measures depth
///         along column 0; the renderer receives column 2, 1 and 0 as the D3D camera x, y and z
///         (<c>NiDX9Renderer::Do_SetCameraData</c>, 0xE6C780, through the accessors 0x45BBA0, 0x4E9C10 and 0x4E9C50 over
///         <c>NiMatrix3::GetCol</c>, 0x439F50); the engine's own SceneGraph camera (0xC517B0) fixes the sign of the right
///         vector independently. The X360 MemDebug PDB names the same functions. The nine stored floats are the rows
///         m[i][j] (<c>NiMatrix3::LoadBinary</c>, 0xA59A30), the convention <see cref="NifModelTransform" /> already
///         reads.
///     </para>
///     <para>
///         A Shared or glTF camera looks along local -Z with +Y up and +X right, so the camera node's local rotation R
///         becomes R P with P = [[0, 0, -1], [0, 1, 0], [1, 0, 0]] (column-vector convention: glTF +X to NiCamera +Z,
///         +Y to +Y, -Z to +X), a proper rotation of -90 degrees about local +Y whose quaternion (x, y, z, w) is
///         (0, -sqrt(1/2), 0, sqrt(1/2)). R P has the columns (c2, c1, -c0) of R, an exact permutation with one
///         negation, so it is computed on the stored floats without rounding and keeps R's orthonormality error and
///         determinant; translation and scale are unchanged. On the exporter's camera basis (rows (0, 0, 1),
///         (0, 1, 0), (-1, 0, 0); 602 of 627 retail cameras, every element within 7.41e-8 of it) R P is the identity
///         within the same bound.
///     </para>
/// </remarks>
internal static class NifModelCameraBasis
{
    /// <summary>The evidence the camera node's rest-pose provenance carries.</summary>
    public const string Evidence =
        "The stored NiAVObject rotation R of this NiCamera is post-multiplied by P = R_y(-90 deg), quaternion " +
        "(0, -0.7071068, 0, 0.7071068), because an NiCamera looks along local +X with +Y up and +Z right while a " +
        "Shared and glTF camera looks along local -Z with +Y up and +X right: R P has the columns (c2, c1, -c0) of R, " +
        "an exact permutation; translation and scale are kept. ReverseEngineered, FNV PC 1.4.0.525: " +
        "NiCamera::GetViewerStrings 0xA71920 (world columns 0, 1, 2 are m_kWorldDir, m_kWorldUp, m_kWorldRight), " +
        "NiCamera::WorldToCameraMatrix 0xA70BA0 (depth along column 0), NiDX9Renderer::Do_SetCameraData 0xE6C780 " +
        "(right, up, dir as D3D camera x, y, z through NiMatrix3::GetCol 0x439F50), NiMatrix3::LoadBinary 0xA59A30 " +
        "(file order is m[i][j]); X360 MemDebug PDB names agree " +
        "(TestOutput/cut2-nif-cameras-20261002/re/read-a.md, read-b.md).";

    /// <summary>The quaternion of P in the (x, y, z, w) order of <see cref="Quaternion" />, rounded once to float.</summary>
    public static Quaternion Rotation { get; } = new(0f, (float)-Math.Sqrt(0.5), 0f, (float)Math.Sqrt(0.5));

    /// <summary>
    ///     R P for a stored rotation: the nine floats in file order (rows m[i][j]) become the rows of the rotation whose
    ///     columns are (c2, c1, -c0), exactly.
    /// </summary>
    /// <param name="rowMajorRotation">The nine stored Matrix33 floats in file order.</param>
    /// <returns>The nine floats of R P in the same order.</returns>
    /// <exception cref="ArgumentException">The rotation does not have nine elements.</exception>
    public static float[] PostMultiply(IReadOnlyList<float> rowMajorRotation)
    {
        ArgumentNullException.ThrowIfNull(rowMajorRotation);
        if (rowMajorRotation.Count != 9)
        {
            throw new ArgumentException(
                $"A Matrix33 has nine elements, not {rowMajorRotation.Count}.", nameof(rowMajorRotation));
        }

        var result = new float[9];
        for (var row = 0; row < 3; row++)
        {
            result[row * 3] = rowMajorRotation[row * 3 + 2];
            result[row * 3 + 1] = rowMajorRotation[row * 3 + 1];
            result[row * 3 + 2] = -rowMajorRotation[row * 3];
        }

        return result;
    }

    /// <summary>
    ///     The camera node's local transform: the TRS rule (<see cref="NifModelTransform.Resolve" />) over the stored
    ///     translation, R P and the stored scale.
    /// </summary>
    /// <param name="facts">The camera block's node facts.</param>
    /// <returns>The transform the camera node carries.</returns>
    public static NifModelTransformResult Resolve(NifModelNodeFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        return NifModelTransform.Resolve(facts.Translation, PostMultiply(facts.RowMajorRotation), facts.Scale);
    }
}

using System.Buffers.Binary;
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     An entity's placement: the 64-byte RenderWare <c>RwMatrix</c> of its <c>CSystemCommands</c> command 1.
/// </summary>
/// <remarks>
///     <para>
///         Four rows of three floats, each followed by a word that is not part of the transform (the first is RenderWare's
///         flags word, the others padding; the stored values are left over and are ignored here): right, up, at, position.
///         They apply as ROW vectors, a model point p going to <c>p.x right + p.y up + p.z at + position</c>, which is
///         <see cref="System.Numerics.Matrix4x4" />'s own convention (verifier section 9.B: doors seat in the world's door
///         openings 19 of 20 as read, 7 of 20 with the rotation transposed, 0 of 20 mirrored or turned a half turn).
///     </para>
///     <para>
///         Every one of the 17,501 zone-entry matrices has a positive determinant; the rotation is orthonormal on most
///         patrol points and carries scale on lights and trigger boxes.
///     </para>
/// </remarks>
/// <param name="Right">The first row: the model's +X in the zone.</param>
/// <param name="Up">The second row: the model's +Y.</param>
/// <param name="At">The third row: the model's +Z, RenderWare's "at".</param>
/// <param name="Position">The fourth row: the placement's origin in the zone.</param>
internal readonly record struct OblivionPspMatrix(Vector3 Right, Vector3 Up, Vector3 At, Vector3 Position)
{
    /// <summary>The bytes of a stored matrix.</summary>
    public const int Length = 64;

    /// <summary>Whether every component is finite.</summary>
    public bool IsFinite => Finite(Right) && Finite(Up) && Finite(At) && Finite(Position);

    /// <summary>Reads a stored matrix.</summary>
    /// <param name="data">Exactly <see cref="Length" /> bytes.</param>
    /// <returns>The matrix.</returns>
    /// <exception cref="ArgumentException">The data is not 64 bytes.</exception>
    public static OblivionPspMatrix Read(ReadOnlySpan<byte> data)
    {
        if (data.Length != Length)
        {
            throw new ArgumentException("A stored RwMatrix is 64 bytes.", nameof(data));
        }

        return new OblivionPspMatrix(Row(data, 0), Row(data, 16), Row(data, 32), Row(data, 48));
    }

    /// <summary>The affine row-vector transform: rows right, up, at and position.</summary>
    /// <returns>The matrix.</returns>
    public Matrix4x4 ToMatrix4x4()
    {
        return new Matrix4x4(
            Right.X, Right.Y, Right.Z, 0,
            Up.X, Up.Y, Up.Z, 0,
            At.X, At.Y, At.Z, 0,
            Position.X, Position.Y, Position.Z, 1);
    }

    private static bool Finite(Vector3 value)
    {
        return float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
    }

    private static Vector3 Row(ReadOnlySpan<byte> data, int offset)
    {
        return new Vector3(BinaryPrimitives.ReadSingleLittleEndian(data[offset..]),
            BinaryPrimitives.ReadSingleLittleEndian(data[(offset + 4)..]),
            BinaryPrimitives.ReadSingleLittleEndian(data[(offset + 8)..]));
    }
}

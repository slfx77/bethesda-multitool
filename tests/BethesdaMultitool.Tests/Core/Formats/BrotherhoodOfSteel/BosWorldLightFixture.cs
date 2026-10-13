using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Synthetic world light records, effects and elements for the S11 lighting tests, written from the V-LIGHT reports'
///     layouts (light record <c>+0xB8</c> color A, <c>+0xBC</c> color B, <c>+0xC0</c> group, <c>+0xC8</c> radius,
///     <c>+0xCC</c> radius B, <c>+0xD0</c> / <c>+0xD4</c> dwell, <c>+0xD8</c> lifetime, <c>+0xDC</c> N.L clamp, 0xE0 bytes;
///     effect <c>+0x100</c> child count and <c>+0x104</c> child name hashes), never read back from the code under test.
/// </summary>
internal static class BosWorldLightFixture
{
    /// <summary>A class-10 light record.</summary>
    /// <param name="key">The record key (the name hash).</param>
    /// <param name="color">State A's R, G, B, A.</param>
    /// <param name="radius">State A's radius.</param>
    /// <param name="lifetime">The lifetime (negative: persistent).</param>
    /// <param name="normalClamp">The N.L clamp (+0xDC).</param>
    /// <param name="group">The group byte.</param>
    /// <returns>The payload.</returns>
    public static byte[] LightRecord(uint key, (byte R, byte G, byte B, byte A) color, float radius,
        float lifetime = -1f, float normalClamp = 1f, sbyte group = 0)
    {
        var b = new byte[0xE0];
        BinaryPrimitives.WriteUInt32LittleEndian(b, BosWorldLight.LightClass);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), key);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x10), (uint)b.Length);
        b[0xB8] = color.R;
        b[0xB9] = color.G;
        b[0xBA] = color.B;
        b[0xBB] = color.A;
        b[0xBC] = color.R;
        b[0xBD] = color.G;
        b[0xBE] = color.B;
        b[0xBF] = color.A;
        b[0xC0] = unchecked((byte)group);
        BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(0xC8), radius);
        BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(0xCC), radius);
        BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(0xD8), lifetime);
        BinaryPrimitives.WriteSingleLittleEndian(b.AsSpan(0xDC), normalClamp);
        return b;
    }

    /// <summary>A class-6 effect record naming its children by name hash.</summary>
    /// <param name="key">The record key.</param>
    /// <param name="children">The child name hashes.</param>
    /// <returns>The payload.</returns>
    public static byte[] EffectRecord(uint key, params uint[] children)
    {
        ArgumentNullException.ThrowIfNull(children);
        var b = new byte[0x104 + 4 * children.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(b, BosWorldLightSet.EffectClass);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), key);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x10), (uint)b.Length);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(0x100), children.Length);
        for (var i = 0; i < children.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x104 + 4 * i), children[i]);
        }

        return b;
    }

    /// <summary>A light placed at a position (read through <see cref="BosWorldLight.Read" />).</summary>
    /// <param name="position">The world position.</param>
    /// <param name="color">State A's color.</param>
    /// <param name="radius">The radius.</param>
    /// <param name="normalClamp">The N.L clamp.</param>
    /// <returns>The light, disposition Kept.</returns>
    public static BosWorldLight Light(Vector3 position, (byte R, byte G, byte B, byte A) color, float radius,
        float normalClamp = 1f)
    {
        return BosWorldLight.Read(LightRecord(0x1234, color, radius, normalClamp: normalClamp), 0x1234, 0,
            new BosWorldLightOrigin(0, "light", null, 0, 0, false), (position.X, position.Y, position.Z));
    }

    /// <summary>An element with the fields the lighting reads.</summary>
    /// <param name="flags">The flags (0x1 axis-aligned, else the cosine/sine form).</param>
    /// <param name="word3E">The rotation code, or the stored cosine.</param>
    /// <param name="word40">The stored sine.</param>
    /// <param name="position">The position, quarter units.</param>
    /// <param name="minimum">The box minimum.</param>
    /// <param name="maximum">The box maximum.</param>
    /// <returns>The element.</returns>
    public static BosWorldElement Element(ushort flags, ushort word3E, ushort word40, (short X, short Y, short Z) position,
        Vector3 minimum, Vector3 maximum)
    {
        return new BosWorldElement
        {
            Index = 0,
            PayloadOffset = 0,
            EmbeddedTextureOffset = 0,
            Word08 = 14,
            BoundsMin = minimum,
            BoundsMax = maximum,
            DescriptorOffset = 0,
            TextureCell = 0,
            PositionX = position.X,
            PositionY = position.Y,
            PositionZ = position.Z,
            Flags = flags,
            Word3E = word3E,
            Word40 = word40,
            ReservedBytesZero = true
        };
    }

    /// <summary>An axis-aligned element of rotation code 0 at the origin with a box.</summary>
    /// <param name="minimum">The box minimum.</param>
    /// <param name="maximum">The box maximum.</param>
    /// <returns>The element.</returns>
    public static BosWorldElement Identity(Vector3 minimum, Vector3 maximum)
    {
        return Element(BosWorldElement.AxisAlignedFlag, 0, 0, (0, 0, 0), minimum, maximum);
    }
}

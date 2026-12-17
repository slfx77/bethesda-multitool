// SPDX-License-Identifier: 0BSD
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Havok.Cloth;

/// <summary>
///     Runs a cloth's Animate state on posed bones. A still person is the state's steady result, so the state runs twice:
///     an operator that reads vertices written later in the order (Fallout 76's Valorous Alistair outfit deforms its bones
///     before it copies their buffer) then reads the previous frame's values, as the game's next frame would.
/// </summary>
internal static class HavokClothPose
{
    /// <summary>Where the cloth's Animate state puts each bone it sets.</summary>
    /// <param name="cloth">A cloth whose Animate state was read.</param>
    /// <param name="bone">A skeleton bone's posed transform in the model, or null when the model has no such bone.</param>
    /// <exception cref="InvalidOperationException">The cloth's Animate state was not read.</exception>
    /// <exception cref="InvalidDataException">The cloth skins to a bone the model lacks, or sets a bone from vertices nothing writes.</exception>
    internal static Dictionary<string, Matrix4x4> Place(HavokCloth cloth, Func<string, Matrix4x4?> bone)
    {
        if (cloth.Unsupported is { } reason)
        {
            throw new InvalidOperationException($"The cloth {cloth.Name}, {reason}, has no Animate state to run.");
        }
        var positions = cloth.Buffers.Select(static count => new Vector3[count]).ToArray();
        var written = cloth.Buffers.Select(static count => new bool[count]).ToArray();
        var placed = new Dictionary<string, Matrix4x4>(StringComparer.OrdinalIgnoreCase);
        for (var pass = 0; pass < 2; pass++)
        {
            foreach (var op in cloth.Operators)
            {
                switch (op)
                {
                    case HavokClothSkin skin:
                        Skin(skin, bone, positions[skin.OutputBuffer], written[skin.OutputBuffer]);
                        break;
                    case HavokClothGather gather:
                        foreach (var (input, output) in gather.Pairs)
                        {
                            if (written[gather.InputBuffer][input])
                            {
                                positions[gather.OutputBuffer][output] = positions[gather.InputBuffer][input];
                                written[gather.OutputBuffer][output] = true;
                            }
                        }
                        break;
                    case HavokClothBoneDeform deform:
                        Deform(deform, positions[deform.InputBuffer], written[deform.InputBuffer], placed, pass == 1);
                        break;
                }
            }
        }
        return placed;
    }

    private static void Skin(HavokClothSkin skin, Func<string, Matrix4x4?> bone, Vector3[] positions, bool[] written)
    {
        var transforms = new Matrix4x4[skin.Bones.Length];
        for (var index = 0; index < transforms.Length; index++)
        {
            var world = bone(skin.Bones[index]) ?? throw new InvalidDataException(
                $"The cloth skins to the bone '{skin.Bones[index]}', which the model does not have.");
            transforms[index] = skin.BoneFromSkin.IsEmpty ? world : skin.BoneFromSkin[index] * world;
        }
        foreach (var (vertex, first, count) in skin.Vertices)
        {
            var sum = Vector4.Zero;
            for (var influence = first; influence < first + count; influence++)
            {
                sum += Vector4.Transform(skin.Influences[influence].Local, transforms[skin.Influences[influence].Transform]);
            }
            positions[vertex] = new Vector3(sum.X, sum.Y, sum.Z);
            written[vertex] = true;
        }
    }

    private static void Deform(HavokClothBoneDeform deform, Vector3[] positions, bool[] written,
        Dictionary<string, Matrix4x4> placed, bool last)
    {
        foreach (var frame in deform.Bones)
        {
            if (!written[frame.A] || !written[frame.B] || !written[frame.C])
            {
                if (last)
                {
                    throw new InvalidDataException($"The cloth sets the bone '{frame.Bone}' from vertices nothing writes.");
                }
                return;
            }
        }
        foreach (var frame in deform.Bones)
        {
            placed[frame.Bone] = frame.Local * Frame(positions[frame.A], positions[frame.B], positions[frame.C]);
        }
    }

    /// <summary>A triangle's frame: its first two corners less the centroid and their cross product, about the centroid.</summary>
    internal static Matrix4x4 Frame(Vector3 a, Vector3 b, Vector3 c)
    {
        var centre = (a + b + c) / 3f;
        var u = a - centre;
        var v = b - centre;
        var w = Vector3.Cross(u, v);
        return new Matrix4x4(u.X, u.Y, u.Z, 0, v.X, v.Y, v.Z, 0, w.X, w.Y, w.Z, 0, centre.X, centre.Y, centre.Z, 1);
    }
}

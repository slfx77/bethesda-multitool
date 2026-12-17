// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.Formats.Havok;
using BethesdaMultitool.Core.Formats.Havok.Cloth;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>
///     Places the cloth bones of a Fallout 4 or 76 model on a standing person as the game's cloth does when it is not
///     simulated: each cloth of the model's cloth data (BSClothExtraData) runs its Animate state on the posed skeleton,
///     which skins the cloth's mesh to the legs, hips or head and sets each cloth bone from a triangle of it
///     (<see cref="HavokClothPose" />). A skirt then follows the thighs instead of moving rigidly with the one bone it
///     shares the most weight with (<see cref="FalloutLooseBones" />), which a bent knee would come through. A cloth that
///     has no such state keeps those carried bones, and the scene's notes say why.
/// </summary>
internal static class FalloutClothBones
{
    private const string ClothData = "BSClothExtraData";

    /// <summary>The bone transforms to skin with: each bone a cloth sets, placed by it.</summary>
    /// <param name="data">The model's NIF.</param>
    /// <param name="nif">Its blocks.</param>
    /// <param name="worlds">The model's bone transforms, the skeleton's posed and the loose bones carried.</param>
    /// <param name="path">The model's path, for the notes.</param>
    /// <param name="notes">Receives what was placed and what was left out.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    internal static Dictionary<string, Matrix4x4> Place(byte[] data, NifInfo nif,
        IReadOnlyDictionary<string, Matrix4x4> worlds, string path, ICollection<string> notes,
        CancellationToken cancellationToken)
    {
        var placed = new Dictionary<string, Matrix4x4>(worlds, StringComparer.OrdinalIgnoreCase);
        foreach (var payload in Read(data, nif))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                foreach (var cloth in Havok2010PackfileReader.ReadModern(payload, cancellationToken).Cloths)
                {
                    if (cloth.Unsupported is { } reason)
                    {
                        notes.Add($"Left out: the cloth {cloth.Name} of {path}, {reason}; its bones move with the body.");
                        continue;
                    }
                    var bones = HavokClothPose.Place(cloth, bone => worlds.TryGetValue(bone, out var world) ? world : null);
                    var count = 0;
                    foreach (var (bone, world) in bones)
                    {
                        if (placed.ContainsKey(bone))
                        {
                            placed[bone] = world;
                            count++;
                        }
                    }
                    notes.Add($"Placed {count} bones of the cloth {cloth.Name} of {path} as its Animate state does.");
                }
            }
            catch (Exception error) when (error is NotSupportedException or InvalidDataException)
            {
                notes.Add($"Left out: the cloth data of {path}. {error.Message}");
            }
        }
        return placed;
    }

    /// <summary>Each cloth data block's Havok file: the block is a length and that many bytes.</summary>
    /// <param name="data">The model's NIF.</param>
    /// <param name="nif">Its blocks.</param>
    /// <exception cref="InvalidDataException">A block's length does not fill it.</exception>
    internal static IEnumerable<byte[]> Read(byte[] data, NifInfo nif)
    {
        foreach (var block in nif.Blocks)
        {
            if (block.TypeName != ClothData)
            {
                continue;
            }
            var length = block.Size >= 4 ? BinaryUtils.ReadUInt32(data, block.DataOffset, nif.IsBigEndian) : uint.MaxValue;
            if (length != (uint)block.Size - 4 || block.DataOffset + block.Size > data.Length)
            {
                throw new InvalidDataException($"The cloth data block {block.Index} does not hold its stated length.");
            }
            yield return data.AsSpan(block.DataOffset + 4, (int)length).ToArray();
        }
    }
}

using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>
///     Colors a Fallout 4 or 76 actor's skin. The game ships one body texture per sex and race and gives every SkinTint
///     surface of the assembled actor the same color: for an actor with a baked face, the one its NPC_ record stores
///     (docs/formats/fallout4-bslighting-materials-20261029.md, R19).
/// </summary>
internal static class Fallout4ActorSkinTint
{
    /// <summary>
    ///     The stored QNAM color as the game keeps it: TESNPC::Load multiplies each float by 255 and truncates it to a
    ///     byte, and CalculateBodyTintColor returns the bytes over 255.
    /// </summary>
    /// <param name="stored">The record's four floats: red, green, blue and the weight of the color.</param>
    /// <returns>The color, or null when a component is not a number between 0 and 1.</returns>
    internal static Vector4? FromRecord(Vector4 stored)
    {
        for (var i = 0; i < 4; i++)
        {
            if (stored[i] is not (>= 0f and <= 1f))
            {
                return null;
            }
        }

        return new Vector4((byte)(stored.X * 255f), (byte)(stored.Y * 255f), (byte)(stored.Z * 255f),
            (byte)(stored.W * 255f)) / 255f;
    }

    /// <summary>
    ///     Gives a SkinTint surface the actor's color. Every other surface keeps its material, and so does skin that
    ///     glows or fades by the view angle in Fallout 76: the color and those two use the same shader constant.
    /// </summary>
    /// <param name="mesh">One assembled surface of the actor; its tint is set in place.</param>
    /// <param name="appearance">The actor whose stored color applies.</param>
    /// <returns>Whether the surface took the color.</returns>
    internal static bool Apply(RenderableSubmesh mesh, NpcAppearance appearance)
    {
        if (appearance.Fallout4BodyTint is not { } tint || !TakesColor(mesh))
        {
            return false;
        }

        mesh.Fallout4SkinTint = tint;
        return true;
    }

    private static bool TakesColor(RenderableSubmesh mesh)
    {
        if (mesh.Fallout4Material?.IsSkinTinted == true)
        {
            return true;
        }

        return mesh is { IsFallout76Skin: true, EffectFalloff: null, BgsmGlowMapTexturePath: null } &&
            mesh.BgsmEmissionColor == Vector3.Zero;
    }
}

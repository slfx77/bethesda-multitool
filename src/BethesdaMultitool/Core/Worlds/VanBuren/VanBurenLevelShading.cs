using System.Globalization;
using System.Text.Json;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.VanBuren;

/// <summary>
///     What a Van Buren surface's pixels need besides its material: the number its color product is multiplied by and
///     whether its texture's alpha counts. A scene material carries it in its extras, where the world view's draw
///     route finds it: a material with it is drawn with the arithmetic of <c>F3.exe</c>, one without it with the
///     viewer's own.
/// </summary>
/// <param name="Scale">What texture x light map x vertex color is multiplied by: 1, 2 or 4.</param>
/// <param name="TextureAlpha">Whether the texture's alpha multiplies the surface's.</param>
internal readonly record struct VanBurenLevelShading(int Scale, bool TextureAlpha)
{
    /// <summary>The extras member that holds it.</summary>
    public const string ExtrasKey = "bmt.van-buren.surface";

    private const string ScaleName = "scale";
    private const string TextureAlphaName = "textureAlpha";

    /// <summary>The extras of a material drawn this way.</summary>
    /// <returns>A JSON object.</returns>
    public string ToExtras()
    {
        var alpha = TextureAlpha ? "true" : "false";
        return string.Create(CultureInfo.InvariantCulture,
            $"{{\"{ExtrasKey}\":{{\"{ScaleName}\":{Scale},\"{TextureAlphaName}\":{alpha}}}}}");
    }

    /// <summary>Reads it back from a material.</summary>
    /// <param name="material">The material.</param>
    /// <param name="shading">What it holds.</param>
    /// <returns>Whether the material is a Van Buren surface's.</returns>
    /// <exception cref="InvalidDataException">The member is not what <see cref="ToExtras" /> writes.</exception>
    public static bool TryRead(SceneMaterial material, out VanBurenLevelShading shading)
    {
        ArgumentNullException.ThrowIfNull(material);
        shading = default;
        if (material.ExtrasJson is not { } extras || !extras.Contains(ExtrasKey, StringComparison.Ordinal))
        {
            return false;
        }

        using var parsed = JsonDocument.Parse(extras);
        if (!parsed.RootElement.TryGetProperty(ExtrasKey, out var surface))
        {
            return false;
        }

        if (surface.ValueKind != JsonValueKind.Object || !surface.TryGetProperty(ScaleName, out var scale) ||
            !scale.TryGetInt32(out var factor) || factor is not (1 or 2 or 4) ||
            !surface.TryGetProperty(TextureAlphaName, out var alpha) ||
            alpha.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            throw new InvalidDataException($"Material '{material.Name}' holds a Van Buren surface that does not read.");
        }

        shading = new VanBurenLevelShading(factor, alpha.GetBoolean());
        return true;
    }
}

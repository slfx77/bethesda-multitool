using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>
///     Finds the decals of a cell: the references whose base is a texture set. Read in Fallout 4's ApplyDecal. Across
///     the picture is the reference's own X, down the picture is its -Z, and it is projected along its Y. A box in the
///     reference is the decal's box. Without one the decal has a random size between the limits of its texture set,
///     times the reference's factors, and lies on the first surface in front of the reference. A set that holds four
///     pictures shows one of them. The game draws these numbers anew each time; here a reference always gets the same.
/// </summary>
internal static class PlacedDecalReader
{
    /// <summary>The decals of a cell.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="textureSets">The texture sets of the load, by FormID.</param>
    /// <param name="categories">The categories of the base records, or null.</param>
    /// <param name="packIns">The pack-ins of the load, or null.</param>
    /// <param name="disabled">The references that start disabled through their enable parent, or null.</param>
    internal static PlacedDecal[] Read(
        CellRecord cell,
        IReadOnlyDictionary<uint, TextureSetRecord>? textureSets,
        IReadOnlyDictionary<uint, PlacedObjectCategory>? categories = null,
        PackInCatalog? packIns = null,
        IReadOnlyCollection<uint>? disabled = null)
    {
        if (textureSets is not { Count: > 0 })
        {
            return [];
        }

        List<PlacedDecal>? found = null;
        foreach (var (reference, group) in PackInCatalog.Pieces(cell, packIns, disabled))
        {
            if (textureSets.TryGetValue(reference.BaseFormId, out var set) &&
                TryPlace(reference, group, set, categories, disabled) is { } decal)
            {
                (found ??= []).Add(decal);
            }
        }

        return found?.ToArray() ?? [];
    }

    private static PlacedDecal? TryPlace(
        PlacedReference reference,
        PackInGroup? group,
        TextureSetRecord set,
        IReadOnlyDictionary<uint, PlacedObjectCategory>? categories,
        IReadOnlyCollection<uint>? disabled)
    {
        var settings = set.DecalData;
        Vector3 size;
        if (reference.DecalBox?.HalfExtents is { } half)
        {
            size = new Vector3(half.X, half.Z, half.Y) * 2f;
        }
        else if (settings is not null)
        {
            var factors = reference.DecalBox?.SizeFactors ?? Vector2.One;
            size = new Vector3(
                Between(settings.MinWidth, settings.MaxWidth, reference.FormId, 1) * factors.X,
                Between(settings.MinHeight, settings.MaxHeight, reference.FormId, 2) * factors.Y,
                settings.Depth);
        }
        else
        {
            return null;
        }

        if (size is not { X: > 0f, Y: > 0f, Z: > 0f } || !float.IsFinite(size.X + size.Y + size.Z))
        {
            return null;
        }

        var place = PlacedReferenceTransform.ComposeWorldMatrix(
            reference.X, reference.Y, reference.Z, reference.RotX, reference.RotY, reference.RotZ, 1f);
        var box = new Matrix4x4(
            place.M11 * size.X, place.M12 * size.X, place.M13 * size.X, 0f,
            -place.M31 * size.Y, -place.M32 * size.Y, -place.M33 * size.Y, 0f,
            place.M21 * size.Z, place.M22 * size.Z, place.M23 * size.Z, 0f,
            place.M41, place.M42, place.M43, 1f);
        if (group is not null)
        {
            box *= group.World;
        }

        if (!float.IsFinite(box.GetDeterminant()) || !float.IsFinite(box.Translation.LengthSquared()))
        {
            return null;
        }

        var quarter = settings is null || (settings.Flags & TxstDecalData.WholeTexture) != 0
            ? 0
            : 1 + (int)(Fraction(reference.FormId, 3) * 4f);
        return new PlacedDecal(
            group?.Reference.FormId ?? reference.FormId,
            set.FormId,
            quarter,
            box,
            reference.DecalBox?.HalfExtents is null,
            reference.IsInitiallyDisabled || group?.IsInitiallyDisabled == true ||
            disabled?.Contains(reference.FormId) == true,
            categories?.GetValueOrDefault(reference.BaseFormId) ?? PlacedObjectCategory.Unknown);
    }

    private static float Between(float least, float most, uint formId, uint salt)
    {
        return least + (most - least) * Fraction(formId, salt);
    }

    // A number from 0 up to 1 that looks random and depends only on the reference.
    private static float Fraction(uint formId, uint salt)
    {
        var mixed = unchecked((formId ^ salt * 0x9E3779B9u) * 0x85EBCA6Bu);
        mixed ^= mixed >> 13;
        mixed = unchecked(mixed * 0xC2B2AE35u);
        mixed ^= mixed >> 16;
        return (mixed >> 8) / 16777216f;
    }
}

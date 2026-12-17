using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>
///     Finds the decals of a cell.
///     <para>
///         Up to Fallout 76 their base is a texture set. Read in Fallout 4's ApplyDecal: across the picture is the
///         reference's own X, down the picture is its -Z, and it is projected along its Y. A box in the reference is
///         the decal's box. Without one the decal has a random size between the limits of its texture set, times the
///         reference's factors, and lies on the first surface in front of the reference. A set that holds four
///         pictures shows one of them. The game draws these numbers anew each time; here a reference always gets the
///         same.
///     </para>
///     <para>
///         Starfield's decals are records of their own. Down the picture is the reference's Y and it is projected
///         along its Z, as measured on floors, walls and ceilings. Without a box it has the size of its record, times
///         the reference's factors.
///     </para>
/// </summary>
internal static class PlacedDecalReader
{
    /// <summary>The decals of a cell.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="textureSets">The texture sets of the load, by FormID.</param>
    /// <param name="categories">The categories of the base records, or null.</param>
    /// <param name="packIns">The pack-ins of the load, or null.</param>
    /// <param name="disabled">The references that start disabled through their enable parent, or null.</param>
    /// <param name="projected">Starfield's decals by FormID, or null.</param>
    internal static PlacedDecal[] Read(
        CellRecord cell,
        IReadOnlyDictionary<uint, TextureSetRecord>? textureSets,
        IReadOnlyDictionary<uint, PlacedObjectCategory>? categories = null,
        PackInCatalog? packIns = null,
        IReadOnlyCollection<uint>? disabled = null,
        IReadOnlyDictionary<uint, ProjectedDecalRecord>? projected = null)
    {
        if (textureSets is not { Count: > 0 } && projected is not { Count: > 0 })
        {
            return [];
        }

        List<PlacedDecal>? found = null;
        foreach (var (reference, group) in PackInCatalog.Pieces(cell, packIns, disabled))
        {
            PlacedDecal? decal = null;
            if (textureSets?.TryGetValue(reference.BaseFormId, out var set) == true)
            {
                decal = TryPlace(reference, group, set);
            }
            else if (projected?.TryGetValue(reference.BaseFormId, out var record) == true)
            {
                decal = TryPlace(reference, group, record);
            }

            if (decal is not null)
            {
                (found ??= []).Add(decal with
                {
                    IsInitiallyDisabled = reference.IsInitiallyDisabled || group?.IsInitiallyDisabled == true ||
                                          disabled?.Contains(reference.FormId) == true,
                    Category = categories?.GetValueOrDefault(reference.BaseFormId) ?? PlacedObjectCategory.Unknown
                });
            }
        }

        return found?.ToArray() ?? [];
    }

    private static PlacedDecal? TryPlace(PlacedReference reference, PackInGroup? group, TextureSetRecord set)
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

        var place = Place(reference);
        if (TryMakeBox(size, Row(place, 0), -Row(place, 2), Row(place, 1), place.Translation, group) is not { } box)
        {
            return null;
        }

        var quarter = settings is null || (settings.Flags & TxstDecalData.WholeTexture) != 0
            ? 0
            : 1 + (int)(Fraction(reference.FormId, 3) * 4f);
        return new PlacedDecal(
            group?.Reference.FormId ?? reference.FormId, set.FormId, quarter, box, reference.DecalBox?.HalfExtents is null,
            false, PlacedObjectCategory.Unknown);
    }

    private static PlacedDecal? TryPlace(PlacedReference reference, PackInGroup? group, ProjectedDecalRecord decal)
    {
        var factors = reference.DecalBox?.SizeFactors ?? Vector2.One;
        var size = reference.DecalBox?.HalfExtents * 2f ?? decal.Size * new Vector3(factors, 1f);
        var place = Place(reference);
        return TryMakeBox(size, Row(place, 0), Row(place, 1), Row(place, 2), place.Translation, group) is { } box
            ? new PlacedDecal(
                group?.Reference.FormId ?? reference.FormId, decal.FormId, 0, box, false, false,
                PlacedObjectCategory.Unknown, reference.DecalBox?.Opacity ?? 1f)
            : null;
    }

    private static Matrix4x4 Place(PlacedReference reference)
    {
        return PlacedReferenceTransform.ComposeWorldMatrix(
            reference.X, reference.Y, reference.Z, reference.RotX, reference.RotY, reference.RotZ, 1f);
    }

    private static Vector3 Row(Matrix4x4 matrix, int row)
    {
        return new Vector3(matrix[row, 0], matrix[row, 1], matrix[row, 2]);
    }

    // The box in the world, or null when it has no size.
    private static Matrix4x4? TryMakeBox(
        Vector3 size, Vector3 across, Vector3 down, Vector3 into, Vector3 center, PackInGroup? group)
    {
        if (size is not { X: > 0f, Y: > 0f, Z: > 0f } || !float.IsFinite(size.X + size.Y + size.Z))
        {
            return null;
        }

        across *= size.X;
        down *= size.Y;
        into *= size.Z;
        var box = new Matrix4x4(
            across.X, across.Y, across.Z, 0f,
            down.X, down.Y, down.Z, 0f,
            into.X, into.Y, into.Z, 0f,
            center.X, center.Y, center.Z, 1f);
        if (group is not null)
        {
            box *= group.World;
        }

        return float.IsFinite(box.GetDeterminant()) && float.IsFinite(box.Translation.LengthSquared()) ? box : null;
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

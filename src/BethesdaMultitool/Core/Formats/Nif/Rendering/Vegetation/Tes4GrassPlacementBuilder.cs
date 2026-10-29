using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Vegetation;

/// <summary>
///     Oblivion's LAND/GRAS grass: <see cref="Tes4GrassPlacementRules" /> (Oblivion.exe 1.2.0416's CreateGrass) turned
///     into instanced placements. Each instance carries the engine's per-instance record the way FO3/FNV grass already
///     does, in the world matrix's otherwise unused w-lanes (HLSL world[3]): M14..M34 the normal GRASS2020.vso decodes
///     from the packed position (2 (frac(P) - 0.5), quantized by P's own float precision as the engine's is) and
///     M44 frac(W), the per-instance dimmer GRASS2020 multiplies into the vertex color. The yaw and the height scale
///     GRASS2020 derives from the record are composed into the matrix here, on the CPU, by the shader's own rules
///     (C16): c = 2 (frac((x + y) x f32(1/17)) - 0.5), s = +sqrt(1 - c^2), about Z; scale 1 + 0.01 W per ScaleMask
///     axis. The yaw takes the AddGrass record's ABSOLUTE world x and y: that GRASS2020's c20 (InstanceData) holds
///     the record unchanged is Inferred (SA-13; C15 reads the record handed to 0x00812510 and C16 the shader over
///     c20, and the upload between them is unread, Open O-10). The normal decode frac(P) survives any integer
///     rebase; the yaw does not (an offset K with K mod 17 != 0 turns every blade). Docs:
///     docs/formats/oblivion-grass-creategrass-20261028.md.
/// </summary>
internal static class Tes4GrassPlacementBuilder
{
    /// <summary>
    ///     GRASS2020.vso's yaw factor, c3.w of its <c>def</c>: the float bits 0x3D70F0F1, f32(1/17). The listing
    ///     prints it as 0.0588235, whose own float (0x3D70F0E9) is the near miss.
    /// </summary>
    internal const float YawPhaseFactor = (float)(1.0 / 17.0);

    private const byte GrassFlagUniformScale = 0x02;
    private const byte GrassFlagFitToSlope = 0x04;

    /// <summary>
    ///     Builds one cell's grass: the cell's land (<see cref="Tes4GrassLand.TryCreate" />), the rules' single build
    ///     from <see cref="Tes4GrassRandom.CellStartState" />, and one placement an instance (a GRAS without a model
    ///     consumed its draws and emits nothing). <paramref name="neighborCell" /> answers a candidate that the
    ///     jitter moved onto another cell (the west or south neighbor), as TES does; without it such a candidate is
    ///     dropped (SA-5).
    /// </summary>
    internal static IReadOnlyList<RenderableReference> Build(
        CellRecord cell,
        float[] heights,
        IReadOnlyDictionary<uint, LandscapeTextureRecord> landTextures,
        IReadOnlyDictionary<uint, GrassRecord> grasses,
        float? waterHeight,
        Func<int, int, (CellRecord Cell, float[] Heights)?>? neighborCell)
    {
        ArgumentNullException.ThrowIfNull(grasses);
        if (Tes4GrassLand.TryCreate(cell, heights, landTextures) is not { } land)
        {
            return Array.Empty<RenderableReference>();
        }

        Func<int, int, Tes4GrassLand?>? neighbor = null;
        if (neighborCell is not null)
        {
            var lands = new Dictionary<(int X, int Y), Tes4GrassLand?>();
            neighbor = (x, y) =>
            {
                if (lands.TryGetValue((x, y), out var known))
                {
                    return known;
                }

                var found = neighborCell(x, y) is { } other
                    ? Tes4GrassLand.TryCreate(other.Cell, other.Heights, landTextures)
                    : null;
                lands[(x, y)] = found;
                return found;
            };
        }

        var profile = GrassScatterProfile.ForGame(BethesdaGame.Oblivion);
        var result = Tes4GrassPlacementRules.Run(land, landTextures, grasses, neighbor, waterHeight, profile);
        if (result.Instances.Count == 0)
        {
            return Array.Empty<RenderableReference>();
        }

        var models = new Dictionary<uint, (string Path, uint MeshId)?>();
        var placements = new List<RenderableReference>(result.Instances.Count);
        foreach (var instance in result.Instances)
        {
            if (!grasses.TryGetValue(instance.GrassFormId, out var grass) || grass.Data is not { } data)
            {
                continue;
            }

            if (!models.TryGetValue(grass.FormId, out var model))
            {
                model = string.IsNullOrWhiteSpace(grass.ModelPath)
                    ? null
                    : (grass.ModelPath.Trim(), RenderableReference.ComputeMeshId(grass.ModelPath.Trim()));
                models[grass.FormId] = model;
            }

            if (model is not { } resolved)
            {
                continue;
            }

            var uniformScale = (data.Flags & GrassFlagUniformScale) != 0;
            var fitToSlope = (data.Flags & GrassFlagFitToSlope) != 0;
            var world = ComposeWorldMatrix(instance.Packed, instance.W, fitToSlope, uniformScale);
            var authoredRadius = grass.ModelBound is > 0f ? grass.ModelBound.Value : 64f;
            var boundsScale = MathF.Max(1f, HeightScale(instance.W));
            placements.Add(new RenderableReference(
                grass.FormId,
                world,
                resolved.Path,
                instance.Packed,
                MathF.Max(16f, authoredRadius * boundsScale),
                resolved.MeshId,
                false,
                false,
                false,
                PlacedObjectCategory.Plants,
                null,
                true,
                0f));
        }

        return placements.Count == 0 ? Array.Empty<RenderableReference>() : placements;
    }

    /// <summary>
    ///     The instance's world matrix (row-vector: local x maps to row 0). Without fit to slope GRASS2020's turn about
    ///     Z: rows (c, s, 0) and (-s, c, 0), so local x goes to (c vx - s vy, s vx + c vy). With fit to slope (an
    ///     nrm-frame permutation; the flag that selects it is Open, Inferred to be bit 2) the up axis is the decoded
    ///     normal N UNNORMALIZED, as GRASS2022 uses it (Designer-Read), and the in-plane pair is BMT's tangent frame
    ///     about N turned by the same yaw (SA-9: GRASS2022's own tangent build is not decoded). Row 2 is scaled by
    ///     1 + 0.01 W, rows 0 and 1 too with the uniform-scale flag (ScaleMask (1, 1, 1) or (0, 0, 1): SA-8, the c2
    ///     fill is unread). Translation P. w-lanes: (N, frac(W)).
    /// </summary>
    internal static Matrix4x4 ComposeWorldMatrix(Vector3 packed, float w, bool fitToSlope, bool uniformScale)
    {
        var (yawCos, yawSin) = Yaw(packed.X, packed.Y);
        var normal = DecodePackedNormal(packed);
        var heightScale = HeightScale(w);
        var xyScale = uniformScale ? heightScale : 1f;
        Vector3 xAxis;
        Vector3 yAxis;
        Vector3 zAxis;
        if (fitToSlope && normal.LengthSquared() > 1e-12f)
        {
            var up = Vector3.Normalize(normal);
            var helper = MathF.Abs(up.Z) < 0.999f ? Vector3.UnitZ : Vector3.UnitX;
            var tangent = Vector3.Normalize(Vector3.Cross(helper, up));
            var bitangent = Vector3.Normalize(Vector3.Cross(up, tangent));
            xAxis = tangent * yawCos + bitangent * yawSin;
            yAxis = tangent * -yawSin + bitangent * yawCos;
            zAxis = normal;
        }
        else
        {
            xAxis = new Vector3(yawCos, yawSin, 0f);
            yAxis = new Vector3(-yawSin, yawCos, 0f);
            zAxis = Vector3.UnitZ;
        }

        xAxis *= xyScale;
        yAxis *= xyScale;
        zAxis *= heightScale;
        return new Matrix4x4(
            xAxis.X, xAxis.Y, xAxis.Z, normal.X,
            yAxis.X, yAxis.Y, yAxis.Z, normal.Y,
            zAxis.X, zAxis.Y, zAxis.Z, normal.Z,
            packed.X, packed.Y, packed.Z, Frac(w));
    }

    /// <summary>
    ///     GRASS2020's yaw from the packed position: c = f32(f32(frac(f32(f32(x + y) x f32(1/17))) - 0.5) x 2),
    ///     s = f32(sqrt(max(0, f32(1 - f32(c^2))))) (exact float; the GPU's rsq and rcp are not reproduced, SA-11).
    ///     x and y are the absolute world position the AddGrass record holds (SA-13: c20's frame is Inferred).
    /// </summary>
    internal static (float Cos, float Sin) Yaw(float x, float y)
    {
        var phase = (float)((double)(float)((double)x + y) * YawPhaseFactor);
        var cos = (float)((double)(float)(Frac(phase) - 0.5) * 2.0);
        var sin = (float)Math.Sqrt(Math.Max(0.0, (float)(1.0 - (float)((double)cos * cos))));
        return (cos, sin);
    }

    /// <summary>GRASS2020's decode of the packed normal: 2 (frac(P) - 0.5) per component, in float.</summary>
    internal static Vector3 DecodePackedNormal(Vector3 packed)
    {
        return new Vector3(Decode(packed.X), Decode(packed.Y), Decode(packed.Z));
    }

    /// <summary>frac(v) = v - floor(v), in float (GRASS2020's <c>frc</c>).</summary>
    internal static float Frac(float value)
    {
        return (float)((double)value - (float)Math.Floor(value));
    }

    private static float Decode(float packed)
    {
        return (float)((double)(float)(Frac(packed) - 0.5) * 2.0);
    }

    private static float HeightScale(float w)
    {
        return (float)(1.0 + 0.01 * w);
    }
}

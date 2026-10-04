using System.Globalization;
using System.Text.Json.Nodes;

namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     Plan section 5.1 rows 26 to 37 (the probe's <c>extract_tags</c> node, geometry-stream, skin and linkage branches):
///     <c>hidden=1</c>, <c>rot=nonorthonormal</c> and <c>rot=reflected</c>, <c>billboard=N</c>, <c>switch=1</c>,
///     <c>lod=1</c>, <c>vcolors=1</c>, <c>uvsets=N</c>, <c>normals=0|1</c>, <c>tangents=1</c>, <c>packedgeom=1</c>,
///     <c>skin=1</c>, <c>dismember=1</c>, <c>partitions=N</c>, <c>furniture=N</c> and the additive linkage
///     (<c>additive+nonuniformvcolor=1</c>, <c>additive+psys=1</c>, <c>additive+lit=1</c>).
/// </summary>
internal static class NifCensusNodeTags
{
    /// <summary>The probe's <c>ROT_TOL</c>: the largest |R R^T - I| entry an orthonormal rotation may show.</summary>
    public const double RotationTolerance = 1e-3;

    private static readonly string[] MatrixFields = ["m11", "m21", "m31", "m12", "m22", "m32", "m13", "m23", "m33"];

    /// <summary>Tags the node, geometry-data, skin and linkage rows.</summary>
    /// <param name="file">The NIF read.</param>
    public static void Tag(NifCensusFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var tags = file.Tags;
        foreach (var block in file.Blocks)
        {
            TypeTags(tags, block.Type);
            if (block.IsOpaque)
            {
                continue;
            }

            if (file.Inherits(block.Type, "NiAVObject") && block.Has("Flags") && block.Has("Translation") &&
                block.Has("Rotation") && !string.Equals(block.Type, "NiSkinData", StringComparison.Ordinal))
            {
                AvObjectTags(tags, block);
            }

            if (block.Type is "NiTriShapeData" or "NiTriStripsData")
            {
                StreamTags(tags, block);
            }

            if (block.Type is "NiSkinInstance" or "BSDismemberSkinInstance")
            {
                var partition = file.Block(block.Ref("Skin Partition"));
                if (partition is { IsOpaque: true })
                {
                    tags.MarkUndecidable("partitions");
                }
                else if (partition?.Int("Num Partitions") is { } partitions)
                {
                    tags.Add(string.Create(CultureInfo.InvariantCulture, $"partitions={partitions}"));
                }
            }

            if (string.Equals(block.Type, "BSFurnitureMarker", StringComparison.Ordinal) &&
                block.Int("Num Positions") is { } positions)
            {
                tags.Add(string.Create(CultureInfo.InvariantCulture, $"furniture={positions}"));
            }

            if (block.Has("Data") && block.Has("Properties"))
            {
                AdditiveTags(file, block);
            }
        }
    }

    /// <summary>
    ///     The probe's <c>rotation_checks</c>: the nine stored floats as columns in nif.xml storage order
    ///     (m11 m21 m31 | m12 m22 m32 | m13 m23 m33), the largest |c_x . c_y - delta(x, y)| over the column pairs and the
    ///     determinant, both in double exactly as the probe evaluates them (a NaN entry never raises the error, as Python's
    ///     <c>max</c> keeps the first operand on an unordered comparison).
    /// </summary>
    /// <param name="m">The nine floats in storage order.</param>
    /// <returns>The orthonormality error and the determinant.</returns>
    public static (double Error, double Determinant) RotationChecks(IReadOnlyList<double> m)
    {
        ArgumentNullException.ThrowIfNull(m);
        if (m.Count != 9)
        {
            throw new ArgumentException("A rotation has nine entries.", nameof(m));
        }

        double a = m[0], b = m[1], cc = m[2], d = m[3], e = m[4], f = m[5], g = m[6], hh = m[7], i = m[8];
        double[][] columns = [[a, b, cc], [d, e, f], [g, hh, i]];
        var error = 0.0;
        for (var x = 0; x < 3; x++)
        {
            for (var y = 0; y < 3; y++)
            {
                var dot = columns[x][0] * columns[y][0] + columns[x][1] * columns[y][1] + columns[x][2] * columns[y][2];
                var deviation = Math.Abs(dot - (x == y ? 1.0 : 0.0));
                if (deviation > error)
                {
                    error = deviation;
                }
            }
        }

        var determinant = a * (e * i - f * hh) - d * (b * i - cc * hh) + g * (b * f - cc * e);
        return (error, determinant);
    }

    /// <summary>The tags a block's type alone decides (the probe emits them for every block of the type it parsed).</summary>
    private static void TypeTags(MeshCensusTagSet tags, string type)
    {
        switch (type)
        {
            case "NiSwitchNode":
                tags.Add("switch=1");
                break;
            case "NiLODNode":
                tags.Add("lod=1");
                break;
            case "NiSkinInstance":
                tags.Add("skin=1");
                break;
            case "BSDismemberSkinInstance":
                tags.Add("skin=1");
                tags.Add("dismember=1");
                break;
            case "BSPackedAdditionalGeometryData":
                tags.Add("packedgeom=1");
                break;
            case "BSShaderNoLightingProperty":
                tags.Add("unlit=1");
                break;
        }
    }

    /// <summary>The NiAVObject branch: hidden, the rotation checks and the billboard mode.</summary>
    private static void AvObjectTags(MeshCensusTagSet tags, NifCensusBlock block)
    {
        if (block.Int("Flags") is { } flags && (flags & 1) != 0)
        {
            tags.Add("hidden=1");
        }

        var matrix = MatrixOf(block.Struct("Rotation"));
        if (matrix is null)
        {
            tags.MarkUndecidable("rot");
        }
        else
        {
            var (error, determinant) = RotationChecks(matrix);
            if (error > RotationTolerance)
            {
                tags.Add("rot=nonorthonormal");
            }

            if (determinant < 0)
            {
                tags.Add("rot=reflected");
            }
        }

        if (string.Equals(block.Type, "NiBillboardNode", StringComparison.Ordinal) &&
            block.Int("Billboard Mode") is { } mode)
        {
            tags.Add(string.Create(CultureInfo.InvariantCulture, $"billboard={mode}"));
        }
    }

    /// <summary>
    ///     The stream tags of an NiTriShapeData or NiTriStripsData block (the blocks whose streams the probe reads): Has
    ///     Vertex Colors, the UV bit 0 and tangent bit 12 of the BS202 data flags, and Has Normals.
    /// </summary>
    private static void StreamTags(MeshCensusTagSet tags, NifCensusBlock block)
    {
        if (block.Int("Has Vertex Colors") is { } colors && colors != 0)
        {
            tags.Add("vcolors=1");
        }

        var flags = block.Int("BS Data Flags") ?? block.Int("Data Flags") ?? 0;
        tags.Add(string.Create(CultureInfo.InvariantCulture, $"uvsets={flags & 1}"));
        tags.Add((block.Int("Has Normals") ?? 0) != 0 ? "normals=1" : "normals=0");
        if ((flags & 4096) != 0)
        {
            tags.Add("tangents=1");
        }
    }

    /// <summary>
    ///     The probe's geometry linkage: for a geometry whose last NiAlphaProperty blends additively or mixed (destination
    ///     ONE, or SRC_COLOR over a source other than ZERO), <c>additive+nonuniformvcolor=1</c> when its NiTri*Data stores
    ///     vertex colors that are not all equal, <c>additive+psys=1</c> when its data is particle data (whose streams the
    ///     file does not store), and <c>additive+lit=1</c> unless its last shader property is unlit.
    /// </summary>
    private static void AdditiveTags(NifCensusFile file, NifCensusBlock geometry)
    {
        var tags = file.Tags;
        if (!NifCensusBlockFields.TryArray(geometry.Fields, "Properties", out var properties, out _) ||
            properties is null)
        {
            tags.MarkUndecidable("additive+nonuniformvcolor", "additive+psys", "additive+lit");
            return;
        }

        NifCensusBlock? alpha = null;
        NifCensusBlock? shader = null;
        foreach (var node in properties)
        {
            if (!MeshCensusJson.TryGetInt64(node, out var reference) || file.Block(reference) is not { } property)
            {
                continue;
            }

            var isAlpha = string.Equals(property.Type, "NiAlphaProperty", StringComparison.Ordinal);
            var isShader = file.Inherits(property.Type, "BSShaderProperty");
            if (property.IsOpaque)
            {
                if (isAlpha || isShader)
                {
                    tags.MarkUndecidable("additive+nonuniformvcolor", "additive+psys", "additive+lit");
                    return;
                }

                continue;
            }

            if (isAlpha)
            {
                alpha = property;
            }
            else if (property.Has("Shader Flags"))
            {
                shader = property;
            }
        }

        if (alpha?.Int("Flags") is not { } flags || (flags & 1) == 0 ||
            !IsAdditiveOrMixed(NifCensusVocabulary.NameOf(NifCensusVocabulary.AlphaFunction, (flags >> 1) & 15),
                NifCensusVocabulary.NameOf(NifCensusVocabulary.AlphaFunction, (flags >> 5) & 15)))
        {
            return;
        }

        var data = file.Block(geometry.Ref("Data"));
        if (data is not null && data.Type is "NiTriShapeData" or "NiTriStripsData")
        {
            if (data.IsOpaque)
            {
                tags.MarkUndecidable("additive+nonuniformvcolor");
            }
            else if ((data.Int("Has Vertex Colors") ?? 0) != 0)
            {
                var uniform = file.ColorsUniform(data);
                if (uniform is null)
                {
                    tags.MarkUndecidable("additive+nonuniformvcolor");
                }
                else if (uniform == false)
                {
                    tags.Add("additive+nonuniformvcolor=1");
                }
            }
        }
        else if (data is not null && data.Type is "NiPSysData" or "BSStripPSysData")
        {
            if (data.IsOpaque)
            {
                tags.MarkUndecidable("additive+psys");
            }
            else
            {
                tags.Add("additive+psys=1");
            }
        }

        if (shader is null || !NifCensusVocabulary.UnlitShaders.Contains(shader.Type))
        {
            tags.Add("additive+lit=1");
        }
    }

    /// <summary>The probe's <c>additive_or_mixed</c>: destination ONE, or SRC_COLOR over a source other than ZERO.</summary>
    /// <param name="source">The source factor name.</param>
    /// <param name="destination">The destination factor name.</param>
    /// <returns>Whether the blend is additive or mixed.</returns>
    public static bool IsAdditiveOrMixed(string source, string destination)
    {
        return string.Equals(destination, "ONE", StringComparison.Ordinal) ||
               (string.Equals(destination, "SRC_COLOR", StringComparison.Ordinal) &&
                !string.Equals(source, "ZERO", StringComparison.Ordinal));
    }

    /// <summary>The nine Matrix33 entries a struct stores, in storage order, or null when one is not a float.</summary>
    /// <param name="rotation">A Matrix33 struct.</param>
    /// <returns>The entries in storage order, or null.</returns>
    internal static double[]? MatrixOf(JsonObject? rotation)
    {
        var matrix = new double[MatrixFields.Length];
        for (var k = 0; k < MatrixFields.Length; k++)
        {
            if (NifCensusBlockFields.Float(rotation, MatrixFields[k]) is not { } entry)
            {
                return null;
            }

            matrix[k] = entry;
        }

        return matrix;
    }
}

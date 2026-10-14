using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Schema;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The two stored geometry property references for the exact Skyrim LE key, (cut-2 package K5) the exact Skyrim SE
///     key, (cut-2 package K6) the exact Fallout 4 key, (cut-2 package K7) the exact Fallout 76 key and (cut-2 package
///     K10) the three Starfield keys. This view does not interpret either property's shader or rendering semantics.
/// </summary>
/// <remarks>
///     At BS 83 nif.xml NiGeometry stores Shader Property then Alpha Property in place of the older NiAVObject
///     Properties list. At BS 100 NiGeometry keeps both links (its rows for BS 100 and later exclude only
///     NiParticleSystem) and BSTriShape, the SE geometry, stores them itself after its Bounding Sphere and Skin; its
///     subclasses BSDynamicTriShape and BSSubIndexTriShape inherit them. At BS 130 BSTriShape stores them the same way
///     (only a Bounding Box above BS 130 would come between), and BSSubIndexTriShape and BSMeshLODTriShape inherit them.
///     At BS 155 BSTriShape stores that Bounding Box (nif.xml, #BS_GTE_F76#) between the Bounding Sphere and the Skin,
///     then the two links as at BS 130; BSSubIndexTriShape inherits them, and nif.xml defines BSMeshLODTriShape for
///     Fallout 4 only (no BS 155 file stores one: <c>TestOutput/cut2-k7-fallout76-reader-20261012/receipts/k7-keys.json</c>).
///     At BS 172, 173 and 175 (Starfield) the geometry is a BSGeometry (nif.xml: an NiAVObject whose Bounding Sphere
///     and Bounding Box precede its Skin, Shader Property and Alpha Property links, with the same templates); no
///     Starfield file stores another geometry type
///     (<c>TestOutput/cut2-k10-starfield-nif-reader-20261013/receipts/k10-census.json</c>).
/// </remarks>
internal sealed class NifSkyrimGeometryPropertyLinks
{
    private NifSkyrimGeometryPropertyLinks(int sourceBlockIndex, int shaderPropertyIndex, int alphaPropertyIndex)
    {
        SourceBlockIndex = sourceBlockIndex;
        ShaderPropertyIndex = shaderPropertyIndex;
        AlphaPropertyIndex = alphaPropertyIndex;
    }

    /// <summary>The original geometry block index, not a placed node or material index.</summary>
    public int SourceBlockIndex { get; }

    /// <summary>The first stored reference, Shader Property; -1 remains the authored null reference.</summary>
    public int ShaderPropertyIndex { get; }

    /// <summary>The second stored reference, Alpha Property; -1 remains the authored null reference.</summary>
    public int AlphaPropertyIndex { get; }

    /// <summary>
    ///     Reads complete decoded geometry at 20.2.0.7, user 12, BS 83 (NiTriShape, NiTriStrips, BSLODTriShape and
    ///     BSSegmentedTriShape), BS 100 (those and BSTriShape, BSDynamicTriShape and BSSubIndexTriShape), BS 130
    ///     (BSTriShape, BSSubIndexTriShape and BSMeshLODTriShape), BS 155 (BSTriShape and BSSubIndexTriShape) or BS
    ///     172, 173 and 175 (BSGeometry), little-endian. The view requires both fields even when their values are null
    ///     and verifies each non-null target against its schema template.
    /// </summary>
    /// <exception cref="NotSupportedException">The source key or geometry family is outside this view.</exception>
    /// <exception cref="InvalidDataException">Identity, decode completeness, field shape or target is invalid.</exception>
    public static NifSkyrimGeometryPropertyLinks Read(NifInfo info, NifSchema schema, NifDecodedBlock block,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(block);
        cancellationToken.ThrowIfCancellationRequested();
        var specialEdition = info.BsVersion == 100;
        var fallout4 = info.BsVersion == 130;
        var fallout76 = info.BsVersion == 155;
        var starfield = NifModelProbe.StarfieldBsVersions.Contains(info.BsVersion);
        if (info.BinaryVersion != 0x14020007u || info.UserVersion != 12 ||
            (info.BsVersion is not (83 or 100 or 130 or 155) && !starfield) || info.IsBigEndian)
        {
            throw new NotSupportedException(
                "Skyrim geometry property links require 20.2.0.7/user12/BS83/LE or 20.2.0.7/user12/BS100/LE (Fallout 4: " +
                "20.2.0.7/user12/BS130/LE; Fallout 76: 20.2.0.7/user12/BS155/LE; Starfield: 20.2.0.7/user12 at BS172, " +
                "BS173 or BS175, LE).");
        }

        bool covered;
        if (starfield)
        {
            covered = NifStarfieldGeometryData.IsShape(block.Type);
        }
        else if (fallout76)
        {
            covered = block.Type is "BSTriShape" or "BSSubIndexTriShape";
        }
        else if (fallout4)
        {
            covered = block.Type is "BSTriShape" or "BSSubIndexTriShape" or "BSMeshLODTriShape";
        }
        else
        {
            covered = block.Type is "NiTriShape" or "NiTriStrips" or "BSLODTriShape" or "BSSegmentedTriShape" ||
                      (specialEdition && block.Type is "BSTriShape" or "BSDynamicTriShape" or "BSSubIndexTriShape");
        }
        if (!covered)
        {
            throw new NotSupportedException($"Skyrim geometry property links do not cover {block.Type}.");
        }

        if ((uint)block.Index >= (uint)info.Blocks.Count)
        {
            throw new InvalidDataException("Geometry block index does not name an original source block.");
        }

        var original = info.Blocks[block.Index];
        if (original.Index != block.Index || original.TypeName != block.Type || original.DataOffset != block.Offset ||
            original.Size != block.Size || block.Root.TypeName != block.Type || !block.IsComplete)
        {
            throw new InvalidDataException("Geometry identity or exact decoded extent differs from its source block.");
        }

        if (block.Root.Contains("Properties") || block.Root.Contains("Num Properties"))
        {
            throw new InvalidDataException("Skyrim geometry cannot carry the older NiAVObject Properties layout.");
        }

        var shader = ReadLink(info, schema, block, "Shader Property", "BSShaderProperty", cancellationToken);
        var alpha = ReadLink(info, schema, block, "Alpha Property", "NiAlphaProperty", cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return new NifSkyrimGeometryPropertyLinks(block.Index, shader, alpha);
    }

    private static int ReadLink(NifInfo info, NifSchema schema, NifDecodedBlock block, string fieldName,
        string targetType, CancellationToken cancellationToken)
    {
        NifField? found = null;
        foreach (var field in block.Root.Fields)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (field.Name != fieldName)
            {
                continue;
            }

            if (found is not null || field.Ordinal != 0)
            {
                throw new InvalidDataException($"Geometry {fieldName} must occur exactly once at ordinal zero.");
            }

            found = field;
        }

        if (found?.Value is not NifRefValue link || link.TypeName != "Ref" || link.Template != targetType)
        {
            throw new InvalidDataException($"Geometry {fieldName} must be a Ref<{targetType}> field.");
        }

        if (link.IsNone)
        {
            return -1;
        }

        if ((uint)link.Index >= (uint)info.Blocks.Count || !schema.Inherits(info.Blocks[link.Index].TypeName, targetType))
        {
            throw new InvalidDataException($"Geometry {fieldName} = {link.Index} does not name a {targetType} block.");
        }

        return link.Index;
    }
}

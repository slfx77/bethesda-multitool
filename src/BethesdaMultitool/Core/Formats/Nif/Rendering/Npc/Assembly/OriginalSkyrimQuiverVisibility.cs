using System.Buffers.Binary;
using System.Collections.ObjectModel;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Schema;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;

/// <summary>Reads original TESV ammunition-count visibility without patching the borrowed model.</summary>
internal static class OriginalSkyrimQuiverVisibility
{
    /// <summary>The original integer default, qualified only where no iMaxArrowsInQuiver override is selected.</summary>
    internal const int QualifiedMaxArrowsInQuiver = 20;

    /// <summary>Resolves final shape visibility before export removes source-hidden geometry.</summary>
    /// <param name="data">Borrowed original ammunition NIF bytes; never patched or retained.</param>
    /// <param name="info">Parsed metadata for the same original LE BS83 source.</param>
    /// <param name="count">The selected ammunition's nonnegative actual inventory count.</param>
    /// <param name="initialShapeVisibilityOverrides">Optional local geometry visibility after earlier model texture swaps; false means APP_CULLED.</param>
    /// <returns>An owned, read-only map from classified source shape blocks to effective visibility.</returns>
    /// <exception cref="ArgumentNullException">A required source input is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The inventory count is negative.</exception>
    /// <exception cref="InvalidDataException">Source extents, names, headers or hierarchy references are invalid.</exception>
    /// <exception cref="NotSupportedException">The source version, root count or scene class is unqualified.</exception>
    /// <remarks>Scoped to original Skyrim's integer iMaxArrowsInQuiver=20. TESV AdjustArrowsInQuiver
    /// 007EDD30 finds ArrowQuiver, unculls its first Arrow:0, then sets Arrow1..19 APP_CULLED iff
    /// i &gt;= count. GetObjectByName 00C2A0D0 searches self and raw child-order descendants, including
    /// hidden objects. Missing names keep their flags; siblings are never targets. Ancestor culling
    /// is flattened only in the returned decisions. Time and temporary storage are linear in source
    /// blocks and child references. This does not select ammunition or qualify setting overrides.</remarks>
    internal static IReadOnlyDictionary<int, bool> ReadVisibility(byte[] data, NifInfo info, int count,
        IReadOnlyDictionary<int, bool>? initialShapeVisibilityOverrides = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(info);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        var hierarchy = ReadHierarchy(data, info);
        if (initialShapeVisibilityOverrides is not null)
        {
            var geometry = hierarchy.Where(item => item.IsGeometry).Select(item => item.Index).ToHashSet();
            if (initialShapeVisibilityOverrides.Keys.Any(index => !geometry.Contains(index)))
            {
                throw new InvalidDataException("Initial Skyrim quiver visibility requires authored geometry block identities.");
            }
        }
        var localCulled = new bool[info.Blocks.Count];
        var inQuiver = new bool[info.Blocks.Count];
        var scopedNames = new Dictionary<string, int>(StringComparer.Ordinal);
        var foundQuiver = false;
        foreach (var item in hierarchy)
        {
            localCulled[item.Index] = initialShapeVisibilityOverrides is not null &&
                                     initialShapeVisibilityOverrides.TryGetValue(item.Index, out var visible)
                ? !visible : item.Culled;
            var isFirstQuiver = !foundQuiver && item.Name == "ArrowQuiver";
            foundQuiver |= isFirstQuiver;
            inQuiver[item.Index] = isFirstQuiver || item.Parent >= 0 && inQuiver[item.Parent];
            if (inQuiver[item.Index] && item.Name is not null)
            {
                scopedNames.TryAdd(item.Name, item.Index);
            }
        }
        if (scopedNames.TryGetValue("Arrow:0", out var baseArrow))
        {
            localCulled[baseArrow] = false;
        }
        for (var arrow = 1; arrow < QualifiedMaxArrowsInQuiver; arrow++)
        {
            if (scopedNames.TryGetValue($"Arrow{arrow}", out var index))
            {
                localCulled[index] = arrow >= count;
            }
        }

        // Match the extractor's candidates exactly: an override never admits an excluded helper,
        // collision mesh or inactive switch branch merely because it has a matching name.
        var shapes = new Dictionary<int, int>();
        NifSceneGraphWalker.ClassifyBlocks(data, info, new(), shapes, new(), new());
        var effectiveVisible = new bool[info.Blocks.Count];
        var visibility = new Dictionary<int, bool>();
        foreach (var item in hierarchy)
        {
            effectiveVisible[item.Index] = !localCulled[item.Index] &&
                                           (item.Parent < 0 || effectiveVisible[item.Parent]);
            if (shapes.ContainsKey(item.Index))
            {
                visibility.Add(item.Index, effectiveVisible[item.Index]);
            }
        }
        if (visibility.Count != shapes.Count)
        {
            throw new InvalidDataException("Skyrim quiver has classified geometry outside its authored root.");
        }
        return new ReadOnlyDictionary<int, bool>(visibility);
    }

    /// <summary>Reads one validated original hierarchy in native first-match search order.</summary>
    /// <param name="data">Borrowed source bytes.</param>
    /// <param name="info">Matching parsed block metadata.</param>
    /// <returns>Owned parent-before-child entries, including hidden objects.</returns>
    /// <exception cref="InvalidDataException">An extent, header, name, footer or child reference is malformed.</exception>
    /// <exception cref="NotSupportedException">The source profile, root count or runtime class is unqualified.</exception>
    /// <remarks>Uses an iterative traversal with linear time and storage; repeated or cyclic references are refused.</remarks>
    private static List<SourceObject> ReadHierarchy(byte[] data, NifInfo info)
    {
        if (info.IsBigEndian || info.BinaryVersion != 0x14020007 || info.UserVersion != 12 ||
            info.BsVersion is not (83 or 100) || info.HasInlineStrings)
        {
            throw new NotSupportedException("Skyrim quiver visibility requires a Skyrim NIF for the PC.");
        }
        var special = info.BsVersion == 100;
        var end = 0;
        for (var index = 0; index < info.Blocks.Count; index++)
        {
            var block = info.Blocks[index];
            if (block.Index != index || block.DataOffset < 0 || block.Size < 0 || block.DataOffset > data.Length ||
                block.Size > data.Length - block.DataOffset || index > 0 && block.DataOffset != end)
            {
                throw new InvalidDataException("Skyrim quiver source has an invalid block extent or identity.");
            }
            end = block.DataOffset + block.Size;
        }
        var roots = NifFooterReader.Read(data, false, end, info.Blocks.Count).Roots;
        if (roots.Count != 1)
        {
            throw new NotSupportedException("Skyrim quiver visibility requires one authored model root.");
        }
        var schema = NifSchema.LoadEmbedded();
        var pending = new Stack<(int Index, int Parent)>();
        var visited = new HashSet<int>();
        var hierarchy = new List<SourceObject>();
        pending.Push((roots[0], -1));
        while (pending.TryPop(out var entry))
        {
            if ((uint)entry.Index >= (uint)info.Blocks.Count || !visited.Add(entry.Index))
            {
                throw new InvalidDataException("Skyrim quiver hierarchy has an invalid, repeated or cyclic reference.");
            }
            var block = info.Blocks[entry.Index];
            var triShape = schema.Objects.ContainsKey(block.TypeName) && schema.Inherits(block.TypeName, "BSTriShape");
            if (!schema.Objects.ContainsKey(block.TypeName) || !schema.Inherits(block.TypeName, "NiAVObject") ||
                triShape && !special || schema.Inherits(block.TypeName, "BSGeometry"))
            {
                throw new NotSupportedException($"Skyrim quiver hierarchy class {block.TypeName} is unqualified.");
            }
            var (name, culled) = ReadObjectHeader(data, info, block);
            hierarchy.Add(new(entry.Index, entry.Parent, name, culled,
                triShape || schema.Inherits(block.TypeName, "NiGeometry")));
            if (!schema.Inherits(block.TypeName, "NiNode"))
            {
                continue;
            }
            var children = NifSceneGraphBlockReader.ParseNodeChildren(data, block, info.BsVersion,
                info.BinaryVersion, false, preserveNullSlots: true)
                ?? throw new InvalidDataException("Skyrim quiver source has an invalid child array.");
            for (var child = children.Count - 1; child >= 0; child--)
            {
                if (children[child] < -1 || children[child] >= info.Blocks.Count)
                {
                    throw new InvalidDataException("Skyrim quiver source has an invalid child reference.");
                }
                if (children[child] != -1)
                {
                    pending.Push((children[child], entry.Index));
                }
            }
        }
        return hierarchy;
    }

    /// <summary>Reads a complete original NiAVObject header instead of accepting the permissive hidden-flag fallback.</summary>
    /// <param name="data">Borrowed source bytes with validated extents.</param>
    /// <param name="info">Matching original string table.</param>
    /// <param name="block">The traversed scene object.</param>
    /// <returns>The exact object name and its authored APP_CULLED bit.</returns>
    /// <exception cref="InvalidDataException">The name or header cannot be read completely.</exception>
    /// <exception cref="NotSupportedException">The extra-data count exceeds the shared scene decoder's supported range.</exception>
    /// <remarks>Constant time; neither the header nor the string table is modified.</remarks>
    private static (string? Name, bool Culled) ReadObjectHeader(byte[] data, NifInfo info, BlockInfo block)
    {
        if (block.Size < 12)
        {
            throw new InvalidDataException("Skyrim quiver scene object has a truncated header.");
        }
        var bytes = data.AsSpan(block.DataOffset, block.Size);
        var name = BinaryPrimitives.ReadInt32LittleEndian(bytes);
        if (name < -1 || name >= info.Strings.Count)
        {
            throw new InvalidDataException("Skyrim quiver scene object has an invalid name index.");
        }
        var extraCount = BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]);
        if (extraCount > 100)
        {
            throw new NotSupportedException("Skyrim quiver extra-data count exceeds the qualified scene decoder.");
        }
        var flagsOffset = 12 + (int)extraCount * 4;
        if (flagsOffset > bytes.Length - 60)
        {
            throw new InvalidDataException("Skyrim quiver scene object has a truncated NiAVObject header.");
        }
        return (name < 0 ? null : info.Strings[name],
            (BinaryPrimitives.ReadUInt32LittleEndian(bytes[flagsOffset..]) & 1u) != 0);
    }

    /// <summary>A borrowed name plus owned traversal identity and authored culling state.</summary>
    private readonly record struct SourceObject(int Index, int Parent, string? Name, bool Culled, bool IsGeometry);
}

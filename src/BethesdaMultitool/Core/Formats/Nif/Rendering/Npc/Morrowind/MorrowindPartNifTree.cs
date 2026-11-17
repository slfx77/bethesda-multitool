using System.Globalization;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     The object tree of one Morrowind part NIF as Morrowind.exe walks it when it attaches the part to a slot: the
///     children of every node in stored order, each object's name and whether a geometry holds a skin instance. Read
///     for the Steam executable of 2026-6-15 (MW-ACTORS-READS A, confirmed by A-verify); none of it is read for the
///     Xbox executable, whose row inherits these rules as inferred. <para> The rules: the skinned switch (A R2.1), the
///     "Bip01" search root and the whole-NIF case without one (A R2.6), the shape search (A R2.4), the suffix walk (A
///     R2.5) and the skinned-only keep (A R2.7) are read. Measured on the Steam Morrowind.bsa (MW-ACTORS-VIEW
///     design/scripts/skin_parentage.py, A open 7): all 1,033 skinned shapes of the 1,370 NIFs under meshes\a\,
///     meshes\b\ and meshes\c\ hang under an object named "Bip01". </para>
/// </summary>
internal sealed class MorrowindPartNifTree
{
    /// <summary>The object the program searches a skinned part's shapes under (A R2.6, 0x4a1860..0x4a186a).</summary>
    internal const string SearchRootName = "Bip01";

    /// <summary>The prefix the shape names the program builds start with (A R2.3, R2.4).</summary>
    internal const string ShapePrefix = "Tri ";

    /// <summary>
    ///     The highest suffix number the walk tries (ours: a bound for the loop; the program stops at the first missing
    ///     number, A R2.5, and no retail NIF comes near it).
    /// </summary>
    internal const int MaximumSuffix = 1024;

    private readonly Dictionary<int, List<int>> _children = [];
    private readonly NifInfo _nif;
    private readonly string?[] _names;
    private readonly bool[] _skinned;

    /// <summary>Reads the tree of a parsed NIF; nothing of <paramref name="data" /> is kept.</summary>
    internal MorrowindPartNifTree(byte[] data, NifInfo nif)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(nif);
        _nif = nif;
        _names = new string?[nif.Blocks.Count];
        _skinned = new bool[nif.Blocks.Count];
        var allChildren = new HashSet<int>();
        for (var index = 0; index < nif.Blocks.Count; index++)
        {
            var block = nif.Blocks[index];
            if (IsNodeType(block.TypeName))
            {
                _names[index] = NifBlockParsers.ReadBlockName(data, block, nif);
                var children = NifBlockParsers.ParseNodeChildren(data, block, nif.BsVersion, nif.BinaryVersion,
                    nif.IsBigEndian, nif.HasInlineStrings) ?? [];
                var valid = children.Where(child => child >= 0 && child < nif.Blocks.Count).ToList();
                _children[index] = valid;
                allChildren.UnionWith(valid);
            }
            else if (IsGeometryType(block.TypeName))
            {
                _names[index] = NifBlockParsers.ReadBlockName(data, block, nif);
                var skin = NifBlockParsers.ParseShapeSkinInstanceRef(data, block, nif.BsVersion, nif.BinaryVersion,
                    nif.IsBigEndian, nif.HasInlineStrings);
                _skinned[index] = skin >= 0 && skin < nif.Blocks.Count &&
                                  nif.Blocks[skin].TypeName == "NiSkinInstance";
            }
        }

        Root = -1;
        for (var index = 0; index < nif.Blocks.Count; index++)
        {
            var type = nif.Blocks[index].TypeName;
            if ((IsNodeType(type) || IsGeometryType(type)) && !allChildren.Contains(index))
            {
                Root = index;
                break;
            }
        }
    }

    /// <summary>
    ///     The root object: the first node or geometry block no node lists as a child (ours: the footer's root list is
    ///     not read; Morrowind's part NIFs store one root); -1 when there is none.
    /// </summary>
    internal int Root { get; }

    /// <summary>
    ///     Whether the root is a node (an NiNode or a type derived from it), whose transform the slot replaces.
    /// </summary>
    internal bool RootIsNode => Root >= 0 && IsNodeType(_nif.Blocks[Root].TypeName);

    /// <summary>
    ///     A R2.1 (read; 0x46c640): whether a geometry holding a skin instance hangs anywhere under the root, through
    ///     node children only. A root that is not a node gives false (0x4a17e6).
    /// </summary>
    internal bool HasSkinnedGeometry => RootIsNode && ContainsSkinned(Root, 0);

    /// <summary>The stored name of block <paramref name="index" />, or null.</summary>
    internal string? Name(int index) => index >= 0 && index < _names.Length ? _names[index] : null;

    /// <summary>Whether block <paramref name="index" /> is a geometry holding a skin instance.</summary>
    internal bool IsSkinned(int index) => index >= 0 && index < _skinned.Length && _skinned[index];

    /// <summary>
    ///     A R2.6 (read, the NiNode name lookup 0x6ca0a0): the first object named <paramref name="name" /> ignoring
    ///     case, the object's own name first, then its children in stored order, depth first; -1 when none.
    /// </summary>
    internal int FindObject(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Root < 0 ? -1 : FindObject(Root, name, 0);
    }

    /// <summary>
    ///     A R2.4 (read, 0x4f18a0): the first geometry under <paramref name="start" /> whose name matches
    ///     <paramref name="name" />, in a depth-first walk that visits each node's children from the LAST to the first.
    ///     A geometry's name is compared ignoring case; a geometry whose name does not start with "Tri " is compared
    ///     with the searched name from its fifth character. -1 when none.
    /// </summary>
    internal int FindShape(int start, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return start >= 0 && _children.ContainsKey(start) ? FindShape(start, name, 0) : -1;
    }

    /// <summary>
    ///     A R2.5 to R2.7 (read): the skinned geometries a skinned part gives its slot, searched under
    ///     <paramref name="start" />: <paramref name="baseName" />, then the same with " 0", " 1", ... until the first
    ///     missing number (the bare name never stops the walk); a geometry found without a skin instance counts as
    ///     found and is not kept. Each block at most once, in the order found.
    /// </summary>
    internal List<int> SelectSkinnedShapes(int start, string baseName)
    {
        ArgumentNullException.ThrowIfNull(baseName);
        var kept = new List<int>();
        if (baseName.Length == 0)
        {
            return kept;
        }

        for (var suffix = -1; suffix <= MaximumSuffix; suffix++)
        {
            var name = suffix < 0
                ? baseName
                : baseName + " " + suffix.ToString(CultureInfo.InvariantCulture);
            var found = FindShape(start, name);
            if (found < 0)
            {
                if (suffix < 0)
                {
                    continue;
                }

                break;
            }

            if (IsSkinned(found) && !kept.Contains(found))
            {
                kept.Add(found);
            }
        }

        return kept;
    }

    private static bool IsNodeType(string type) => NifSceneGraphWalker.NodeTypes.Contains(type) ||
                                                   NifSceneGraphWalker.CollisionNodeTypes.Contains(type);

    private static bool IsGeometryType(string type) => NifSceneGraphWalker.ShapeTypes.Contains(type);

    private static bool NameMatches(string? leafName, string searched)
    {
        if (leafName is null)
        {
            return false;
        }

        if (leafName.StartsWith(ShapePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return string.Equals(leafName, searched, StringComparison.OrdinalIgnoreCase);
        }

        return searched.Length >= ShapePrefix.Length &&
               string.Equals(leafName, searched[ShapePrefix.Length..], StringComparison.OrdinalIgnoreCase);
    }

    private bool ContainsSkinned(int node, int depth)
    {
        if (depth > _nif.Blocks.Count || !_children.TryGetValue(node, out var children))
        {
            return false;
        }

        foreach (var child in children)
        {
            if (IsSkinned(child) || ContainsSkinned(child, depth + 1))
            {
                return true;
            }
        }

        return false;
    }

    private int FindObject(int index, string name, int depth)
    {
        if (depth > _nif.Blocks.Count)
        {
            return -1;
        }

        if (string.Equals(Name(index), name, StringComparison.OrdinalIgnoreCase))
        {
            return index;
        }

        if (!_children.TryGetValue(index, out var children))
        {
            return -1;
        }

        foreach (var child in children)
        {
            var found = FindObject(child, name, depth + 1);
            if (found >= 0)
            {
                return found;
            }
        }

        return -1;
    }

    private int FindShape(int node, string name, int depth)
    {
        if (depth > _nif.Blocks.Count || !_children.TryGetValue(node, out var children))
        {
            return -1;
        }

        for (var position = children.Count - 1; position >= 0; position--)
        {
            var child = children[position];
            if (_children.ContainsKey(child))
            {
                var found = FindShape(child, name, depth + 1);
                if (found >= 0)
                {
                    return found;
                }
            }
            else if (IsGeometryType(_nif.Blocks[child].TypeName) && NameMatches(Name(child), name))
            {
                return child;
            }
        }

        return -1;
    }
}

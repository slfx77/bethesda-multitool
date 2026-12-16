using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;

/// <summary>One part of an effect model and the place it hangs on.</summary>
/// <param name="Block">The node that is hung, with everything below it.</param>
/// <param name="Bone">The bone, or null for the root of the person.</param>
/// <param name="Local">The place of the node's parent on the bone.</param>
internal sealed record SkyrimEffectPiece(int Block, string? Bone, Matrix4x4 Local);

/// <summary>
///     Finds where the parts of a worn effect model hang, as TESV.exe does for an art object. The text list "AttachT" names
///     the way: "NamedNode&amp;bone" hangs its node on that bone. "MultiTechnique" on the root hands the choice to the
///     children, and each child that finds its bone loses its own place, turn and size. Everything else hangs on the
///     person's root.
/// </summary>
internal sealed class SkyrimEffectPlacement
{
    private const string ListName = "AttachT";
    private const string ByChild = "MultiTechnique";
    private const string ByBone = "NamedNode&";

    private readonly byte[] _data;
    private readonly NifInfo _nif;
    private readonly Dictionary<int, List<int>> _children = [];
    private readonly Dictionary<int, int> _parents = [];
    private readonly List<SkyrimEffectPiece> _pieces = [];

    /// <summary>Reads the attachment of a model.</summary>
    /// <param name="data">An owned copy of the model; the stored transforms of the nodes that lose them are overwritten.</param>
    /// <param name="nif">The model's blocks.</param>
    /// <param name="hasBone">Whether the person has a bone of that name.</param>
    /// <exception cref="InvalidDataException">The model has no root node, or a node's transform cannot be found.</exception>
    internal SkyrimEffectPlacement(byte[] data, NifInfo nif, Func<string, bool> hasBone)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(nif);
        ArgumentNullException.ThrowIfNull(hasBone);
        _data = data;
        _nif = nif;
        NifSceneGraphWalker.ClassifyBlocks(data, nif, _children, []);
        foreach (var (parent, children) in _children)
        {
            foreach (var child in children)
            {
                _parents.TryAdd(child, parent);
            }
        }

        var root = _children.Keys.Where(node => !_parents.ContainsKey(node)).DefaultIfEmpty(-1).Min();
        if (root < 0)
        {
            throw new InvalidDataException("The effect model has no root node.");
        }

        var ways = Ways(root);
        var nodes = _children[root].Where(child => (uint)child < (uint)nif.Blocks.Count).ToArray();
        if (ways is [ByChild] && Array.TrueForAll(nodes, child => Ways(child).Count > 0))
        {
            HangChildren(root, nodes, hasBone);
        }
        else
        {
            _pieces.Add(new SkyrimEffectPiece(root, Bone(ways, hasBone), Matrix4x4.Identity));
        }
    }

    /// <summary>The parts, in the order of the model.</summary>
    internal IReadOnlyList<SkyrimEffectPiece> Pieces => _pieces;

    /// <summary>The part that a block belongs to.</summary>
    internal SkyrimEffectPiece PieceOf(int block)
    {
        var at = block;
        while (_pieces.Find(piece => piece.Block == at) is not { } found)
        {
            if (!_parents.TryGetValue(at, out at))
            {
                throw new InvalidDataException($"Block {block} of the effect model hangs on no node.");
            }
        }

        return _pieces.Find(piece => piece.Block == at)!;
    }

    private void HangChildren(int root, int[] nodes, Func<string, bool> hasBone)
    {
        var place = NifObjectBlockReader.ParseNiAVObjectTransform(_data, _nif.Blocks[root], _nif.BsVersion, _nif.BinaryVersion,
            _nif.IsBigEndian, _nif.HasInlineStrings);
        ClearTransform(root);
        foreach (var node in nodes)
        {
            var bone = Bone(Ways(node), hasBone);
            _pieces.Add(new SkyrimEffectPiece(node, bone, bone is null ? place : Matrix4x4.Identity));
            if (bone is not null)
            {
                ClearTransform(node);
            }
        }
    }

    private static string? Bone(IReadOnlyList<string> ways, Func<string, bool> hasBone) => ways
        .Where(static way => way.StartsWith(ByBone, StringComparison.OrdinalIgnoreCase))
        .Select(static way => way[ByBone.Length..])
        .FirstOrDefault(hasBone);

    private IReadOnlyList<string> Ways(int node)
    {
        var block = _nif.Blocks[node];
        var (at, end) = (block.DataOffset, block.DataOffset + block.Size);
        if (!NifBinaryCursor.SkipName(_data, ref at, end, _nif.IsBigEndian, _nif.HasInlineStrings) || at + 4 > end)
        {
            return [];
        }

        var count = BinaryUtils.ReadUInt32(_data, at, _nif.IsBigEndian);
        for (at += 4; count > 0 && at + 4 <= end; at += 4, count--)
        {
            var extra = BinaryUtils.ReadInt32(_data, at, _nif.IsBigEndian);
            if ((uint)extra < (uint)_nif.Blocks.Count && _nif.Blocks[extra].TypeName == "NiStringsExtraData" &&
                NifObjectBlockReader.ReadBlockName(_data, _nif.Blocks[extra], _nif) == ListName)
            {
                return Texts(_nif.Blocks[extra]);
            }
        }

        return [];
    }

    private List<string> Texts(BlockInfo block)
    {
        var texts = new List<string>();
        var (at, end) = (block.DataOffset + 4, block.DataOffset + block.Size);
        var count = at + 4 <= end ? BinaryUtils.ReadUInt32(_data, at, _nif.IsBigEndian) : 0;
        for (at += 4; count > 0 && NifBinaryCursor.ReadSizedString(_data, ref at, end, _nif.IsBigEndian) is { } text; count--)
        {
            texts.Add(text);
        }

        return texts;
    }

    /// <summary>Overwrites the stored place, turn and size of a node with those of a node that has none.</summary>
    private void ClearTransform(int node)
    {
        var block = _nif.Blocks[node];
        var (at, end) = (block.DataOffset, block.DataOffset + block.Size);
        ReadOnlySpan<float> plain = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 1f];
        if (!NifBinaryCursor.SkipNiObjectNET(_data, ref at, end, _nif.IsBigEndian, _nif.HasInlineStrings, _nif.BinaryVersion) ||
            at + 4 + plain.Length * 4 > end)
        {
            throw new InvalidDataException($"Node {node} of the effect model has no transform.");
        }

        at += 4;
        foreach (var value in plain)
        {
            if (_nif.IsBigEndian)
            {
                BinaryPrimitives.WriteSingleBigEndian(_data.AsSpan(at), value);
            }
            else
            {
                BinaryPrimitives.WriteSingleLittleEndian(_data.AsSpan(at), value);
            }

            at += 4;
        }
    }
}

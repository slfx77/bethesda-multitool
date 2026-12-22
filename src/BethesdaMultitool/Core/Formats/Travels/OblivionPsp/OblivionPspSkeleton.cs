using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.RenderWare;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>One node of a clump's animation hierarchy.</summary>
/// <param name="Id">The node's identity, which its frame carries too.</param>
/// <param name="FrameIndex">The clump frame that carries the identity.</param>
/// <param name="Parent">The parent node's index in the hierarchy, or -1.</param>
/// <param name="Local">The frame's stored matrix below its parent node (row vectors).</param>
internal readonly record struct OblivionPspSkeletonNode(int Id, int FrameIndex, int Parent, Matrix4x4 Local);

/// <summary>
///     The animation hierarchy of an Oblivion PSP clump: RenderWare's HAnim frame plugin <c>0x11E</c>, whose nodes a
///     skin's bone indices and a clip's tracks both number. Little-endian.
/// </summary>
/// <remarks>
///     Layout: i32 version 0x100, i32 node id, i32 node count; when the count is not zero, i32 flags, i32 key frame size,
///     then <c>{i32 id, i32 index, i32 flags}</c> a node. Flag 2 keeps the parent for later, flag 1 returns to the parent
///     kept last. Measured over the six builds (TestOutput/mobile-20261111/PSP-ACTORS/stage2/pose_check.py): every skinned
///     clump has one hierarchy, each of its ids is on exactly one frame, and the parents its flags give are the frame
///     tree's.
/// </remarks>
/// <param name="Nodes">The nodes, in hierarchy order: a parent precedes its children.</param>
internal sealed record OblivionPspSkeleton(IReadOnlyList<OblivionPspSkeletonNode> Nodes)
{
    /// <summary>RenderWare's HAnim frame plugin.</summary>
    public const uint HAnimPlugin = 0x11E;

    /// <summary>The most nodes read: a skin numbers its bones with one byte (the retail maximum is 35).</summary>
    public const int MaximumNodes = 256;

    private const int Version = 0x100;
    private const int HeadLength = 3 * sizeof(int);
    private const int NodesOffset = 5 * sizeof(int);
    private const int NodeLength = 3 * sizeof(int);
    private const int PopFlag = 1;
    private const int PushFlag = 2;

    /// <summary>Reads a clump's hierarchy.</summary>
    /// <param name="clump">The clump.</param>
    /// <param name="error">Why there is none, or null.</param>
    /// <returns>The hierarchy, or null.</returns>
    public static OblivionPspSkeleton? TryRead(RwClump clump, out string? error)
    {
        ArgumentNullException.ThrowIfNull(clump);
        var frameOfId = new Dictionary<int, int>();
        var repeated = new HashSet<int>();
        ReadOnlyMemory<byte>? hierarchy = null;
        for (var frame = 0; frame < clump.Frames.Count; frame++)
        {
            foreach (var plugin in clump.Frames[frame].Extensions)
            {
                if (plugin.Type != HAnimPlugin)
                {
                    continue;
                }

                var body = plugin.Payload.Span;
                if (body.Length < HeadLength || I32(body, 0) != Version)
                {
                    error = string.Create(CultureInfo.InvariantCulture,
                        $"The HAnim plugin of frame {frame} is not version 0x100.");
                    return null;
                }

                if (!frameOfId.TryAdd(I32(body, 4), frame))
                {
                    repeated.Add(I32(body, 4));
                }

                if (I32(body, 8) == 0)
                {
                    continue;
                }

                if (hierarchy is not null)
                {
                    error = "The clump holds more than one animation hierarchy.";
                    return null;
                }

                hierarchy = plugin.Payload;
            }
        }

        if (hierarchy is not { } found)
        {
            error = "The clump holds no animation hierarchy.";
            return null;
        }

        return ReadNodes(clump, found.Span, frameOfId, repeated, out error);
    }

    private static OblivionPspSkeleton? ReadNodes(RwClump clump, ReadOnlySpan<byte> body, Dictionary<int, int> frameOfId,
        HashSet<int> repeated, out string? error)
    {
        var count = I32(body, 8);
        if (count is < 0 or > MaximumNodes || body.Length != NodesOffset + count * NodeLength)
        {
            error = string.Create(CultureInfo.InvariantCulture,
                $"The animation hierarchy declares {count} nodes in {body.Length} bytes.");
            return null;
        }

        var nodes = new OblivionPspSkeletonNode[count];
        var nodeOfFrame = new Dictionary<int, int>(count);
        var kept = new Stack<int>();
        var parent = -1;
        for (var index = 0; index < count; index++)
        {
            var at = NodesOffset + index * NodeLength;
            var id = I32(body, at);
            var flags = I32(body, at + 8);
            if (!frameOfId.TryGetValue(id, out var frame) || repeated.Contains(id) || !nodeOfFrame.TryAdd(frame, index))
            {
                error = string.Create(CultureInfo.InvariantCulture, $"Node {id} is not on exactly one frame.");
                return null;
            }

            if (LocalBelow(clump.Frames, frame, nodeOfFrame, index) is not { } place || place.Parent != parent)
            {
                error = string.Create(CultureInfo.InvariantCulture,
                    $"Node {id} has another parent in the hierarchy than in the frame tree.");
                return null;
            }

            nodes[index] = new OblivionPspSkeletonNode(id, frame, parent, place.Local);
            if ((flags & PushFlag) != 0)
            {
                kept.Push(parent);
            }

            parent = index;
            if ((flags & PopFlag) != 0)
            {
                parent = kept.TryPop(out var last) ? last : -1;
            }
        }

        error = null;
        return new OblivionPspSkeleton(Array.AsReadOnly(nodes));
    }

    /// <summary>
    ///     The nearest node above a frame and the matrix below it; the matrix below the clump's root, whose own is
    ///     discarded as a placement discards it, when there is none.
    /// </summary>
    private static (int Parent, Matrix4x4 Local)? LocalBelow(IReadOnlyList<RwClumpFrame> frames, int frame,
        Dictionary<int, int> nodeOfFrame, int self)
    {
        var local = Matrix4x4.Identity;
        // Bound: a frame chain visits each frame at most once.
        for (var step = 0; step <= frames.Count; step++)
        {
            if (nodeOfFrame.TryGetValue(frame, out var node) && node != self)
            {
                return (node, local);
            }

            if (frame == 0)
            {
                return (-1, local);
            }

            local *= frames[frame].LocalTransform;
            frame = frames[frame].ParentIndex;
            if (frame < 0)
            {
                return null;
            }
        }

        return null;
    }

    private static int I32(ReadOnlySpan<byte> body, int offset) => BinaryPrimitives.ReadInt32LittleEndian(body[offset..]);
}

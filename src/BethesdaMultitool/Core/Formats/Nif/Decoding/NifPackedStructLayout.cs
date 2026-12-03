using System.Diagnostics.CodeAnalysis;

namespace BethesdaMultitool.Core.Formats.Nif.Decoding;

/// <summary>
///     The element layout of one packed struct array (<see cref="NifPackedStructArray" />), learned from the walker's own
///     decode of element 0: the element's fields, nested structs and leaves with each leaf's byte offset and width. No
///     nif.xml rule is restated here; field presence, order, widths and type names are the walker's by construction.
/// </summary>
/// <remarks>
///     <see cref="TryCreate" /> refuses (returns null) unless the element's leaves, laid end to end in decoded order,
///     cover exactly the element's bytes, and each leaf re-read from those bytes equals the decoded value's bits.
/// </remarks>
internal sealed class NifPackedStructLayout
{
    private readonly NifPackedStructNode[] _leaves;

    private NifPackedStructLayout(NifPackedStructNode root, NifPackedStructNode[] leaves, int stride)
    {
        Root = root;
        _leaves = leaves;
        Stride = stride;
    }

    /// <summary>The element's struct node.</summary>
    public NifPackedStructNode Root { get; }

    /// <summary>The bytes one element occupies.</summary>
    public int Stride { get; }

    /// <summary>The leaves in byte order.</summary>
    public IReadOnlyList<NifPackedStructNode> Leaves => _leaves;

    /// <summary>The element struct's nif.xml type.</summary>
    public string TypeName => Root.TypeName;

    /// <summary>
    ///     Learns the layout from element 0's decoded value and its stored bytes, or returns null when they do not
    ///     tile (see the type remarks) or the element holds no byte.
    /// </summary>
    /// <param name="prototype">The walker's decode of element 0.</param>
    /// <param name="element">The bytes the walker consumed for it.</param>
    public static NifPackedStructLayout? TryCreate(NifStructValue prototype, ReadOnlySpan<byte> element)
    {
        ArgumentNullException.ThrowIfNull(prototype);
        if (element.IsEmpty)
        {
            return null;
        }

        var leaves = new List<NifPackedStructNode>();
        var offset = 0;
        var root = NifPackedStructNode.Learn(prototype, element, leaves, ref offset);
        return root is null || offset != element.Length
            ? null
            : new NifPackedStructLayout(root, leaves.ToArray(), element.Length);
    }

    /// <summary>Finds a field of the element by name (ordinal 0), as <see cref="NifStructValue.TryGet" /> does.</summary>
    public bool TryFindField(string name, [MaybeNullWhen(false)] out NifPackedStructNode field)
    {
        return Root.TryGetField(name, out field);
    }

    /// <summary>Rebuilds one element's decoded value from its bytes.</summary>
    /// <param name="element">Exactly <see cref="Stride" /> bytes.</param>
    /// <exception cref="ArgumentException"><paramref name="element" /> is not one element long.</exception>
    public NifStructValue Materialize(ReadOnlySpan<byte> element)
    {
        if (element.Length != Stride)
        {
            throw new ArgumentException($"An element is {Stride} bytes, not {element.Length}.", nameof(element));
        }

        return (NifStructValue)Root.Materialize(element);
    }
}

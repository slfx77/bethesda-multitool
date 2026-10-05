using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     What <see cref="NifModelNodeReader" /> reads once from one NiAVObject block that is placed in the scene graph.
///     Every occurrence of the block (one per parent edge) shares these facts; the native state keeps them per block.
/// </summary>
internal sealed class NifModelNodeFacts
{
    /// <summary>
    ///     The name source of a name stored inline (cut-2 slice K1): nif.xml <c>string</c> is an inline SizedString until
    ///     20.0.0.5 (nif.xml:5613-5623), so a 20.0.0.4 node carries its name bytes in the block, with no string-table index.
    /// </summary>
    public const string InlineNameSource = "inline";

    /// <summary>Creates the facts for one block.</summary>
    /// <param name="blockIndex">The block's index in the header block table.</param>
    /// <param name="typeName">The block's type name.</param>
    /// <param name="role">The node role from the block type.</param>
    /// <param name="nameValue">
    ///     The decoded NiObjectNET Name: a <see cref="NifStringValue" /> (a header string-table index, 20.1.0.3 and later)
    ///     or a <see cref="NifSizedStringValue" /> (the inline string of the 20.0.0.4 key, cut-2 slice K1).
    /// </param>
    /// <param name="name">The display name.</param>
    /// <param name="nameSource">Where the display name came from.</param>
    /// <param name="flags">The NiAVObject Flags as stored.</param>
    /// <param name="translation">The stored Translation.</param>
    /// <param name="rowMajorRotation">The stored Matrix33 floats in file order.</param>
    /// <param name="scale">The stored Scale.</param>
    /// <param name="transform">The TRS rule's outcome.</param>
    /// <param name="childBlocks">The non-null child block indices in stored order.</param>
    /// <param name="nullChildOrdinals">The ordinals of null Children entries.</param>
    /// <param name="childSlotCount">The stored Children array length.</param>
    /// <param name="palette">The NiDefaultAVObjectPalette entry that names the block, or null.</param>
    /// <exception cref="ArgumentException"><paramref name="nameValue" /> is neither string shape.</exception>
    public NifModelNodeFacts(
        int blockIndex,
        string typeName,
        SceneNodeRole role,
        NifValue nameValue,
        string name,
        string nameSource,
        NifIntegerValue flags,
        Vector3 translation,
        IReadOnlyList<float> rowMajorRotation,
        float scale,
        NifModelTransformResult transform,
        IReadOnlyList<int> childBlocks,
        IReadOnlyList<int> nullChildOrdinals,
        int childSlotCount,
        NifModelPaletteEntry? palette = null)
    {
        ArgumentNullException.ThrowIfNull(nameValue);
        if (nameValue is not (NifStringValue or NifSizedStringValue))
        {
            throw new ArgumentException(
                $"A node name is a string-table reference or an inline string, not a {nameValue.Kind} value.",
                nameof(nameValue));
        }

        BlockIndex = blockIndex;
        TypeName = typeName;
        Role = role;
        NameValue = nameValue;
        Name = name;
        NameSource = nameSource;
        Flags = flags;
        Translation = translation;
        RowMajorRotation = rowMajorRotation;
        Scale = scale;
        Transform = transform;
        ChildBlocks = childBlocks;
        NullChildOrdinals = nullChildOrdinals;
        ChildSlotCount = childSlotCount;
        Palette = palette;
    }

    /// <summary>The block's index in the header block table.</summary>
    public int BlockIndex { get; }

    /// <summary>The block's type name.</summary>
    public string TypeName { get; }

    /// <summary>
    ///     The node role from the block type: Transform for nodes and geometry placements, Helper for cameras, lights and
    ///     particles. A skin joint's occurrence becomes Joint when placements are applied.
    /// </summary>
    public SceneNodeRole Role { get; }

    /// <summary>
    ///     The decoded NiObjectNET Name: a <see cref="NifStringValue" /> (string-table index plus raw bytes) or, at the
    ///     20.0.0.4 key (cut-2 slice K1), the inline <see cref="NifSizedStringValue" />.
    /// </summary>
    public NifValue NameValue { get; }

    /// <summary>
    ///     True when the name is stored inline in the block (the 20.0.0.4 key) rather than as a string-table index.
    /// </summary>
    public bool IsInlineName => NameValue is NifSizedStringValue;

    /// <summary>The stored string-table index (-1 for none), or null for an inline name, which has no index.</summary>
    public int? NameIndex => NameValue is NifStringValue reference ? reference.Index : null;

    /// <summary>
    ///     True when the name has bytes: a string-table index that resolved, or an inline name (an empty one included,
    ///     since its zero length is stored).
    /// </summary>
    public bool HasNameBytes => NameValue switch
    {
        NifStringValue reference => reference.IsResolved,
        NifSizedStringValue => true,
        _ => false
    };

    /// <summary>The name's exact bytes: the resolved string-table entry or the inline string; empty when it has none.</summary>
    public ReadOnlyMemory<byte> NameBytes => NameValue switch
    {
        NifStringValue reference => reference.RawBytes,
        NifSizedStringValue inline => inline.RawBytes,
        _ => ReadOnlyMemory<byte>.Empty
    };

    /// <summary>True when the name's bytes include one at or above 0x80.</summary>
    public bool NameHasNonAsciiBytes => NameBytes.Span.IndexOfAnyInRange((byte)0x80, (byte)0xFF) >= 0;

    /// <summary>
    ///     The display name: the Latin-1 text of the string-table entry or of the inline string, else the palette name
    ///     (see <see cref="NameSource" />), else empty.
    /// </summary>
    public string Name { get; }

    /// <summary>
    ///     Where the display name came from: <c>stringTable</c>, <c>none</c> (index -1), <c>unresolved</c>,
    ///     <see cref="InlineNameSource" /> (the inline string of a 20.0.0.4 node, cut-2 slice K1), or
    ///     <see cref="NifModelPaletteNames.PaletteNameSource" /> when the node's own name is null, unresolved or empty and
    ///     an NiDefaultAVObjectPalette names the block.
    /// </summary>
    public string NameSource { get; }

    /// <summary>
    ///     The NiDefaultAVObjectPalette entry that names this block, or null. It is the display name only when
    ///     <see cref="NameSource" /> says so; otherwise it is kept in native state beside the node's own name.
    /// </summary>
    public NifModelPaletteEntry? Palette { get; }

    /// <summary>The NiAVObject Flags exactly as stored (ushort below BS 27, uint from BS 27).</summary>
    public NifIntegerValue Flags { get; }

    /// <summary>True when Flags bit 0 (hidden) is set.</summary>
    public bool IsHidden => (Flags.RawBits & 1UL) != 0;

    /// <summary>The stored Translation.</summary>
    public Vector3 Translation { get; }

    /// <summary>The stored Matrix33 floats in file order (row-major R for column vectors).</summary>
    public IReadOnlyList<float> RowMajorRotation { get; }

    /// <summary>The stored uniform Scale.</summary>
    public float Scale { get; }

    /// <summary>The TRS rule's outcome for this block.</summary>
    public NifModelTransformResult Transform { get; }

    /// <summary>The non-null child block indices in stored order (empty for blocks that are not NiNode subclasses).</summary>
    public IReadOnlyList<int> ChildBlocks { get; }

    /// <summary>The ordinals of null (-1) entries in the stored Children array.</summary>
    public IReadOnlyList<int> NullChildOrdinals { get; }

    /// <summary>The stored Children array length, null entries included.</summary>
    public int ChildSlotCount { get; }

    /// <summary>True when the stored transform is exactly the identity (zero translation, identity rotation, scale 1).</summary>
    public bool IsIdentityTransform
    {
        get
        {
            if (Translation != Vector3.Zero || Scale != 1f)
            {
                return false;
            }

            for (var i = 0; i < 9; i++)
            {
                if (RowMajorRotation[i] != (i % 4 == 0 ? 1f : 0f))
                {
                    return false;
                }
            }

            return true;
        }
    }
}

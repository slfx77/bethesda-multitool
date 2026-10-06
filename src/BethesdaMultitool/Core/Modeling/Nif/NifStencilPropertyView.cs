using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Decoding;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     A typed view of NiStencilProperty: old enable byte and uint fields, or the modern StencilFlags bitfield
///     (nif.xml:5482-5497) plus Stencil Ref and Stencil Mask. Members: Enable bit 0, Fail Action bits 1-3, ZFail Action
///     bits 4-6, Pass Action bits 7-9 (StencilAction), Draw Mode bits 10-11 (StencilDrawMode), Test Func from bit 12
///     (StencilTestFunc).
/// </summary>
/// <remarks>
///     Test Func is decoded by its declared width of 3 (bits 12-14). nif.xml also gives it the mask 0xF000, which
///     contradicts the width (plan section 1); a set bit 15 therefore does not change the function, and the raw flags are
///     kept in native state.
/// </remarks>
internal sealed class NifStencilPropertyView
{
    private NifStencilPropertyView(ushort? flags, uint reference, uint mask, byte enabled, long fail,
        long depthFail, long pass, long draw, long function)
    {
        Flags = flags;
        Reference = reference;
        Mask = mask;
        EnabledValue = enabled;
        FailAction = fail;
        DepthFailAction = depthFail;
        PassAction = pass;
        DrawMode = draw;
        TestFunction = function;
    }

    /// <summary>The stored StencilFlags.</summary>
    public ushort? Flags { get; }

    /// <summary>The exact legacy enable byte, or the modern enable bit.</summary>
    public byte EnabledValue { get; }

    /// <summary>The stored Stencil Ref.</summary>
    public uint Reference { get; }

    /// <summary>The stored Stencil Mask.</summary>
    public uint Mask { get; }

    /// <summary>Enable (bit 0).</summary>
    public bool Enabled => EnabledValue != 0;

    /// <summary>Fail Action (bits 1-3).</summary>
    public long FailAction { get; }

    /// <summary>ZFail Action (bits 4-6).</summary>
    public long DepthFailAction { get; }

    /// <summary>Pass Action (bits 7-9).</summary>
    public long PassAction { get; }

    /// <summary>Draw Mode (bits 10-11).</summary>
    public long DrawMode { get; }

    /// <summary>Test Func (bits 12-14, by the declared width 3).</summary>
    public long TestFunction { get; }

    /// <summary>Reads the view.</summary>
    public static NifStencilPropertyView Read(NifDecodedBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        var reference = NifModelPropertyFields.Integer(block, block.Root, "Stencil Ref");
        var mask = NifModelPropertyFields.Integer(block, block.Root, "Stencil Mask");
        if (block.Root.TryGet("Stencil Enabled", out _))
        {
            return new NifStencilPropertyView(null, (uint)reference.RawBits, (uint)mask.RawBits,
                (byte)NifModelPropertyFields.Integer(block, block.Root, "Stencil Enabled").RawBits,
                (uint)NifModelPropertyFields.Integer(block, block.Root, "Fail Action").RawBits,
                (uint)NifModelPropertyFields.Integer(block, block.Root, "Z Fail Action").RawBits,
                (uint)NifModelPropertyFields.Integer(block, block.Root, "Pass Action").RawBits,
                (uint)NifModelPropertyFields.Integer(block, block.Root, "Draw Mode").RawBits,
                (uint)NifModelPropertyFields.Integer(block, block.Root, "Stencil Function").RawBits);
        }

        var flags = (ushort)NifModelPropertyFields.Integer(block, block.Root, "Flags").RawBits;
        return new NifStencilPropertyView(flags, (uint)reference.RawBits, (uint)mask.RawBits,
            (byte)(flags & 1), (flags >> 1) & 7, (flags >> 4) & 7, (flags >> 7) & 7,
            (flags >> 10) & 3, (flags >> 12) & 7);
    }

    /// <summary>The decoded members for native state.</summary>
    public JsonObject ToJson()
    {
        return new JsonObject
        {
            ["flags"] = Flags,
            ["enable"] = Enabled,
            ["enableValue"] = EnabledValue,
            ["failAction"] = FailAction,
            ["zFailAction"] = DepthFailAction,
            ["passAction"] = PassAction,
            ["drawMode"] = DrawMode,
            ["testFunc"] = TestFunction,
            ["testFuncRule"] = Flags.HasValue
                ? "decoded by the declared width 3 (bits 12-14); nif.xml's mask 0xF000 contradicts it"
                : "separate uint fields through 20.0.0.5",
            ["stencilRef"] = Reference,
            ["stencilMask"] = Mask
        };
    }
}

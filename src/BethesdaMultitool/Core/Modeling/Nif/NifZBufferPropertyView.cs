using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Decoding;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     A typed view of NiZBufferProperty from 20.1.0.3 (nif.xml:12786-12795): the ZBufferFlags bitfield
///     (nif.xml:5529-5537). Members: ZBuffer Test bit 0, ZBuffer Write bit 1, Test Func from bit 2 (TestFunction).
/// </summary>
/// <remarks>
///     Test Func is decoded by its declared width of 3 (bits 2-4), the same rule as the stencil test function: nif.xml's
///     mask 0x003C spans four bits and contradicts the width. The raw flags stay in native state. From 4.1.0.12 to
///     20.0.0.5 the function is the separate uint Function field. Before 4.1.0.12 (cut-2 package K8: NetImmerse 4.0.0.2,
///     Morrowind) neither is stored (<see cref="IsFunctionStored" /> false): Morrowind.exe's creator gives every such
///     property TestFunc 3 and its loader reads the flags only, and 3 maps to LESSEQUAL (<see cref="UnstoredFunctionRule" />,
///     Read; MW-K8). Its SetState then uses that function only while Flags bit 0 is set, else ALWAYS, and the write bit
///     still decides the write (<see cref="Tes3TestOffRule" />). The Morrowind retail flags are 1 (1,070 blocks) and 3
///     (307) in the three archives (the verifier's census, and the stager's scan, which finds every one of the 1,377
///     followed by a block type name or the footer; K8's earlier receipt said 1,069), whose bits 2-4 are 0
///     (TEST_ALWAYS), so reading the flags' function bits there would disable every depth test the property enables.
/// </remarks>
internal sealed class NifZBufferPropertyView
{
    /// <summary>The first version that stores the separate Function field (nif.xml: since 4.1.0.12).</summary>
    public const uint FunctionFieldSince = 0x0401000C;

    /// <summary>
    ///     The function of a property that stores none: TEST_LESS_EQUAL (TestFunction 3), nif.xml's default for the later
    ///     field and the value Morrowind.exe's creator sets (0x6e76c0).
    /// </summary>
    public const long DefaultFunction = 3;

    /// <summary>The rule stated when the version stores no depth function (cut-2 package K8; MW-K8, Read).</summary>
    public const string UnstoredFunctionRule =
        "an NiZBufferProperty stores no depth function before 4.1.0.12; Morrowind.exe's creator (0x6e76c0) gives every " +
        "4.0.0.2 property TestFunc 3, its LoadBinary (0x6e9610) reads the flags only, and the renderer maps 3 to " +
        "D3DCMP_LESSEQUAL (0x6b7d70) (Read)";

    /// <summary>The rule stated for a 4.0.0.2 property whose Flags bit 0 is clear (MW-K8, Read and emulated).</summary>
    public const string Tes3TestOffRule =
        "Flags bit 0 clear is ZFUNC ALWAYS with the depth buffer still enabled and Flags bit 1 still deciding the " +
        "write (Morrowind.exe SetState 0x6b82a0, Read and emulated)";

    private NifZBufferPropertyView(ushort flags, uint? legacyFunction, bool isFunctionStored)
    {
        Flags = flags;
        LegacyFunction = legacyFunction;
        IsFunctionStored = isFunctionStored;
    }

    /// <summary>The stored ZBufferFlags.</summary>
    public ushort Flags { get; }

    /// <summary>The separate pre-20.1 function, retaining every bit instead of reading flags bits 2-4.</summary>
    public uint? LegacyFunction { get; }

    /// <summary>
    ///     False before 4.1.0.12, where the property stores no depth function at all (cut-2 package K8); true otherwise.
    /// </summary>
    public bool IsFunctionStored { get; }

    /// <summary>ZBuffer Test (bit 0).</summary>
    public bool Test => (Flags & 0x0001) != 0;

    /// <summary>ZBuffer Write (bit 1).</summary>
    public bool Write => (Flags & 0x0002) != 0;

    /// <summary>
    ///     Test Func: the separate Function field, else bits 2-4 (by the declared width 3), else (nothing stored, before
    ///     4.1.0.12) <see cref="DefaultFunction" />.
    /// </summary>
    public long TestFunction
    {
        get
        {
            if (LegacyFunction is { } value)
            {
                return value;
            }

            return IsFunctionStored ? (Flags >> 2) & 0x7 : DefaultFunction;
        }
    }

    /// <summary>Reads the view of a block whose version stores a depth function (in a field or in the flags).</summary>
    public static NifZBufferPropertyView Read(NifDecodedBlock block)
    {
        return Read(block, uint.MaxValue);
    }

    /// <summary>
    ///     Reads the view for the file's binary version (cut-2 package K8): before <see cref="FunctionFieldSince" /> no
    ///     function is stored.
    /// </summary>
    /// <param name="block">The decoded block.</param>
    /// <param name="version">The file's binary version.</param>
    public static NifZBufferPropertyView Read(NifDecodedBlock block, uint version)
    {
        ArgumentNullException.ThrowIfNull(block);
        var legacy = block.Root.TryGet("Function", out _)
            ? (uint?)NifModelPropertyFields.Integer(block, block.Root, "Function").RawBits
            : null;
        return new NifZBufferPropertyView((ushort)NifModelPropertyFields.Integer(block, block.Root, "Flags").RawBits,
            legacy, legacy.HasValue || version >= FunctionFieldSince);
    }

    /// <summary>The decoded members for native state.</summary>
    public JsonObject ToJson()
    {
        var json = new JsonObject
        {
            ["flags"] = Flags,
            ["zBufferTest"] = Test,
            ["zBufferWrite"] = Write,
            ["testFunc"] = TestFunction,
            ["testFuncRule"] = TestFunctionRule()
        };
        if (!IsFunctionStored && !Test)
        {
            // MW-K8: with no stored function, a clear bit 0 is ALWAYS (Tes3TestOffRule), not a disabled test.
            json["compare"] = "Always";
            json["compareRule"] = Tes3TestOffRule;
        }

        return json;
    }

    private string TestFunctionRule()
    {
        if (LegacyFunction.HasValue)
        {
            return "separate uint Function through 20.0.0.5";
        }

        return IsFunctionStored
            ? "decoded by the declared width 3 (bits 2-4); nif.xml's mask 0x003C contradicts it"
            : UnstoredFunctionRule;
    }
}

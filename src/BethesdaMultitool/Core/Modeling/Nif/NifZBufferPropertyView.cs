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
///     Morrowind) neither is stored (<see cref="IsFunctionStored" /> false): the function is then nif.xml's default for the
///     later Function field, TEST_LESS_EQUAL, Assumed (<see cref="UnstoredFunctionRule" />). The Morrowind retail flags are
///     1 (1,069 blocks) and 3 (307) in the three archives, whose bits 2-4 are 0 (TEST_ALWAYS), so reading the flags'
///     function bits there would disable every depth test the property enables.
/// </remarks>
internal sealed class NifZBufferPropertyView
{
    /// <summary>The first version that stores the separate Function field (nif.xml: since 4.1.0.12).</summary>
    public const uint FunctionFieldSince = 0x0401000C;

    /// <summary>The nif.xml default of the Function field, TEST_LESS_EQUAL (TestFunction 3).</summary>
    public const long DefaultFunction = 3;

    /// <summary>The rule stated when the version stores no depth function (cut-2 package K8).</summary>
    public const string UnstoredFunctionRule =
        "an NiZBufferProperty stores no depth function before 4.1.0.12 (nif.xml's Function field arrives then; the " +
        "flags' bits 2-4 are 0 on every Morrowind retail block), so the test is LessEqual, nif.xml's default for that " +
        "field (Assumed)";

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
        return new JsonObject
        {
            ["flags"] = Flags,
            ["zBufferTest"] = Test,
            ["zBufferWrite"] = Write,
            ["testFunc"] = TestFunction,
            ["testFuncRule"] = TestFunctionRule()
        };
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

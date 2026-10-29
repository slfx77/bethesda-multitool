using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;

/// <summary>
///     Reads the type-specific fields of the three property controllers that store any (nif.xml at 20.2.0.7):
///     NiTextureTransformController (Shader Map, Texture Slot, Operation after the 30-byte NiSingleInterpController
///     header), NiMaterialColorController (Target Color after that header) and NiUVController (Texture Set and Data
///     after the 26-byte NiTimeController header). NiAlphaController, BSMaterialEmittanceMultController and
///     NiVisController store nothing beyond their Interpolator ref, which <see cref="NifTimeControllerReader" /> and the
///     model reader's Interpolator read already cover. ONE decode path serves the renderer and the model reader (cut-1b
///     owner ruling D5): the renderer's NifTextureAnimationEvaluator and NifRenderPropertyReader read the same bytes
///     and can adopt these views. Each block must have its type's exact size; nothing else is validated (an undefined
///     slot, operation or color is kept as stored). NiFlipController (10.1.0.104 and later: the single-interpolator
///     header, with NiInterpController's Manager Controlled bool before the Interpolator at 10.1.0.104 through
///     10.1.0.108, Texture Slot and the Num Sources refs) is read here too, for the world view's flipbook playback
///     (NifFlipbookReader, design OB-FIRE2).
/// </summary>
internal static class NifPropertyControllerReader
{
    /// <summary>The bytes an NiSingleInterpController stores: the NiTimeController header and the Interpolator ref.</summary>
    public const int SingleInterpControllerSize = NifTimeControllerHeader.HeaderSize + sizeof(int);

    /// <summary>The bytes an NiTextureTransformController stores: the single-interpolator header, a bool, two words.</summary>
    public const int TextureTransformControllerSize = SingleInterpControllerSize + 1 + 2 * sizeof(uint);

    /// <summary>The bytes an NiMaterialColorController stores: the single-interpolator header and a ushort.</summary>
    public const int MaterialColorControllerSize = SingleInterpControllerSize + sizeof(ushort);

    /// <summary>The bytes an NiUVController stores: the NiTimeController header, a ushort and the Data ref.</summary>
    public const int UvControllerSize = NifTimeControllerHeader.HeaderSize + sizeof(ushort) + sizeof(int);

    /// <summary>The largest Num Sources a flip view accepts; the retail maximum is 23.</summary>
    public const int MaxFlipSources = 4096;

    /// <summary>The first version whose NiSingleInterpController stores an Interpolator ref (10.1.0.104).</summary>
    public const uint FlipInterpolatorVersion = 0x0A010068;

    /// <summary>
    ///     The first version whose NiInterpController stores the Manager Controlled bool, between the NiTimeController
    ///     header and the Interpolator ref (nif.xml: since 10.1.0.104).
    /// </summary>
    public const uint ManagerControlledFirstVersion = 0x0A010068;

    /// <summary>
    ///     The last version that stores the Manager Controlled bool (nif.xml: until 10.1.0.108, inclusive as BMT's schema
    ///     walk reads it; Oblivion's 10.1.0.106 key lies inside).
    /// </summary>
    public const uint ManagerControlledLastVersion = 0x0A01006C;

    private const string FlipControllerType = "NiFlipController";
    private const string TextureTransformControllerType = "NiTextureTransformController";
    private const string MaterialColorControllerType = "NiMaterialColorController";
    private const string UvControllerType = "NiUVController";

    /// <summary>Reads an NiTextureTransformController's own fields losslessly.</summary>
    /// <param name="data">The file bytes.</param>
    /// <param name="nif">NifParser's header and block table.</param>
    /// <param name="block">The controller block.</param>
    /// <param name="view">The view.</param>
    /// <returns>False when the block is not an NiTextureTransformController or is not exactly its 39 bytes.</returns>
    public static bool TryReadTextureTransformView(
        byte[] data, NifInfo nif, BlockInfo block, out NifTextureTransformControllerView view)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(nif);
        ArgumentNullException.ThrowIfNull(block);
        view = default;
        if (!string.Equals(block.TypeName, TextureTransformControllerType, StringComparison.Ordinal) ||
            !HasExactReadableSpan(data, block, TextureTransformControllerSize))
        {
            return false;
        }

        var be = nif.IsBigEndian;
        var pos = block.DataOffset + SingleInterpControllerSize;
        view = new NifTextureTransformControllerView(
            data[pos],
            BinaryUtils.ReadUInt32(data, pos + 1, be),
            BinaryUtils.ReadUInt32(data, pos + 5, be));
        return true;
    }

    /// <summary>Reads an NiMaterialColorController's Target Color losslessly.</summary>
    /// <param name="data">The file bytes.</param>
    /// <param name="nif">NifParser's header and block table.</param>
    /// <param name="block">The controller block.</param>
    /// <param name="view">The view.</param>
    /// <returns>False when the block is not an NiMaterialColorController or is not exactly its 32 bytes.</returns>
    public static bool TryReadMaterialColorView(
        byte[] data, NifInfo nif, BlockInfo block, out NifMaterialColorControllerView view)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(nif);
        ArgumentNullException.ThrowIfNull(block);
        view = default;
        if (!string.Equals(block.TypeName, MaterialColorControllerType, StringComparison.Ordinal) ||
            !HasExactReadableSpan(data, block, MaterialColorControllerSize))
        {
            return false;
        }

        view = new NifMaterialColorControllerView(
            BinaryUtils.ReadUInt16(data, block.DataOffset + SingleInterpControllerSize, nif.IsBigEndian));
        return true;
    }

    /// <summary>Reads an NiUVController's own fields losslessly.</summary>
    /// <param name="data">The file bytes.</param>
    /// <param name="nif">NifParser's header and block table.</param>
    /// <param name="block">The controller block.</param>
    /// <param name="view">The view.</param>
    /// <returns>False when the block is not an NiUVController or is not exactly its 32 bytes.</returns>
    public static bool TryReadUvControllerView(
        byte[] data, NifInfo nif, BlockInfo block, out NifUvControllerView view)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(nif);
        ArgumentNullException.ThrowIfNull(block);
        view = default;
        if (!string.Equals(block.TypeName, UvControllerType, StringComparison.Ordinal) ||
            !HasExactReadableSpan(data, block, UvControllerSize))
        {
            return false;
        }

        var be = nif.IsBigEndian;
        var pos = block.DataOffset + NifTimeControllerHeader.HeaderSize;
        view = new NifUvControllerView(BinaryUtils.ReadUInt16(data, pos, be), BinaryUtils.ReadInt32(data, pos + 2, be));
        return true;
    }

    /// <summary>Reads an NiFlipController's own fields losslessly (10.1.0.104 and later).</summary>
    /// <param name="data">The file bytes.</param>
    /// <param name="nif">NifParser's header and block table.</param>
    /// <param name="block">The controller block.</param>
    /// <param name="view">The view.</param>
    /// <returns>
    ///     False when the block is not an NiFlipController, the stream is older than 10.1.0.104 (the delta form, no
    ///     interpolator, whose LoadBinary was not read), Num Sources exceeds <see cref="MaxFlipSources" />, or the block
    ///     is not exactly 30 + 8 + 4 x Num Sources bytes (31 + 8 + 4 x Num Sources where the version stores the Manager
    ///     Controlled bool, <see cref="StoresManagerControlledBool" />).
    /// </returns>
    public static bool TryReadFlipView(byte[] data, NifInfo nif, BlockInfo block, out NifFlipControllerView view)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(nif);
        ArgumentNullException.ThrowIfNull(block);
        view = default;
        if (!string.Equals(block.TypeName, FlipControllerType, StringComparison.Ordinal) ||
            nif.BinaryVersion < FlipInterpolatorVersion)
        {
            return false;
        }

        // At 10.1.0.104 through 10.1.0.108 NiInterpController's Manager Controlled bool (one byte) sits between the
        // 26-byte NiTimeController header and the Interpolator ref, so every later field moves one byte (nif.xml).
        var managerBytes = StoresManagerControlledBool(nif.BinaryVersion) ? 1 : 0;
        var fixedSize = SingleInterpControllerSize + managerBytes + 8;
        if (block.DataOffset < 0 || block.Size < fixedSize || (long)block.DataOffset + block.Size > data.LongLength)
        {
            return false;
        }

        var be = nif.IsBigEndian;
        var interpolatorPos = block.DataOffset + NifTimeControllerHeader.HeaderSize + managerBytes;
        var pos = interpolatorPos + sizeof(int);
        var count = BinaryUtils.ReadUInt32(data, pos + 4, be);
        if (count > MaxFlipSources || block.Size != fixedSize + (int)count * sizeof(int))
        {
            return false;
        }

        var sources = new int[count];
        for (var i = 0; i < sources.Length; i++)
        {
            sources[i] = BinaryUtils.ReadInt32(data, pos + 8 + i * sizeof(int), be);
        }

        bool? managerControlled = managerBytes == 0
            ? null
            : data[block.DataOffset + NifTimeControllerHeader.HeaderSize] != 0;
        view = new NifFlipControllerView(
            BinaryUtils.ReadInt32(data, interpolatorPos, be),
            BinaryUtils.ReadUInt32(data, pos, be),
            sources,
            managerControlled);
        return true;
    }

    /// <summary>
    ///     True when an NiInterpController of this version stores the Manager Controlled bool before its Interpolator
    ///     (10.1.0.104 through 10.1.0.108, nif.xml).
    /// </summary>
    /// <param name="version">The stream's binary version.</param>
    /// <returns>
    ///     True from <see cref="ManagerControlledFirstVersion" /> through <see cref="ManagerControlledLastVersion" />.
    /// </returns>
    public static bool StoresManagerControlledBool(uint version)
    {
        return version is >= ManagerControlledFirstVersion and <= ManagerControlledLastVersion;
    }

    private static bool HasExactReadableSpan(byte[] data, BlockInfo block, int size)
    {
        return block.DataOffset >= 0 && block.Size == size && (long)block.DataOffset + size <= data.LongLength;
    }
}

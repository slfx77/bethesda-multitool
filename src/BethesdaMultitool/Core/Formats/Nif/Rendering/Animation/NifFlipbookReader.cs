using System.Diagnostics.CodeAnalysis;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;

/// <summary>
///     A shape's played NiFlipController: one base-map texture path per frame (as the NiSourceTexture stores it, the
///     same raw form the extractor gives the base map) and the controller's clock.
/// </summary>
/// <param name="FramePaths">One path per source in stored order; null where a source ref names no NiSourceTexture.</param>
/// <param name="Playback">The controller's clock, keys and frame count.</param>
internal sealed record NifFlipbook(string?[] FramePaths, NifFlipControllerPlayback Playback)
{
    /// <summary>Copies the mutable frame-path and key arrays for an independently owned playback snapshot.</summary>
    /// <returns>A descriptor whose arrays cannot be changed through the source descriptor.</returns>
    public NifFlipbook Snapshot()
    {
        return this with
        {
            FramePaths = (string?[])FramePaths.Clone(),
            Playback = Playback with { Keys = (NifFloatKey[])Playback.Keys.Clone() }
        };
    }

    /// <summary>Estimates retained flipbook bytes for decoded-mesh cache admission.</summary>
    /// <returns>A conservative charge for descriptors, arrays, keys and all frame-path characters.</returns>
    /// <remarks>
    ///     Strings are charged per occurrence even when a live snapshot shares them: disk-cache reads allocate
    ///     independent strings. Fresh and warm payloads therefore receive the same charge. This method scans
    ///     frame paths once, using constant auxiliary space, and does not run on the per-frame playback path.
    /// </remarks>
    public long EstimateRetainedBytes()
    {
        // Descriptor/array headers, frame references and string overhead, then key data. Strings can be 8 KiB
        // on disk and become UTF-16 in memory; sharing a path does not remove its conservative charge.
        var total = 256L + FramePaths.Length * 64L + Playback.Keys.Length * 8L;
        foreach (var path in FramePaths)
        {
            total += (path?.Length ?? 0) * 2L;
        }

        return total;
    }

    /// <summary>
    ///     The frame a draw shows: the viewer clock (0 when animations are off) through the playback, with an attached
    ///     flame's per-reference phase (R6) when <paramref name="flameAttachmentOrdinal" /> and
    ///     <paramref name="referenceFormId" /> name one, else the stored phase.
    /// </summary>
    /// <param name="clockSeconds">The viewer's animation clock.</param>
    /// <param name="animationsEnabled">False parks every flipbook at clock 0.</param>
    /// <param name="flameAttachmentOrdinal">The submesh's flame attachment ordinal, or -1.</param>
    /// <param name="referenceFormId">The drawn reference's FormID, or 0 when the draw has none (instanced).</param>
    /// <returns>A frame index in [0, FramePaths.Length - 1].</returns>
    public int ResolveFrame(double clockSeconds, bool animationsEnabled, int flameAttachmentOrdinal, uint referenceFormId)
    {
        float? phase = flameAttachmentOrdinal >= 0 && referenceFormId != 0
            ? NifFlipControllerPlayback.AttachmentPhase(referenceFormId, flameAttachmentOrdinal)
            : null;
        return Playback.FrameIndex(animationsEnabled ? clockSeconds : 0.0, phase);
    }
}

/// <summary>
///     Reads the NiFlipController a TES4-era shape's NiTexturingProperty drives (design OB-FIRE2, sections 3.4 and 3.5).
///     <para>
///         Gate (design review DR-09): only TES4-era streams (above 4.2.2.0 through 20.0.0.5) are read, because only
///         Oblivion.exe's NiFlipController was read; every other game keeps its stored base texture, byte-identical
///         to before. Morrowind's 4.0.0.2 flips are the delta form below 10.1.0.104 and would be refused anyway.
///     </para>
///     <para>
///         Read rules: the first NiTexturingProperty in the shape's property list, the first NiFlipController on its
///         NiObjectNET controller chain, its NiFloatInterpolator and NiFloatData. Refused, with the reason, the stored
///         base texture kept: a stream below 10.1.0.104 (no interpolator; LoadBinary unread, Open O-7), a texture slot
///         other than 0 (C3: slot 0 is the base map; BMT draws no other slot from a flip), a property without a base
///         map (C3: the engine then binds nothing), an inactive or manager-controlled controller, a key type other
///         than STEP (CONST_KEY, 5) or LINEAR (1), keys out of order, and no keys with no finite stored value.
///     </para>
///     <para>
///         Manager-controlled means flags bit 5 or, at 10.1.0.104 through 10.1.0.108 (Oblivion's 10.1.0.106 key), the
///         Manager Controlled bool NiInterpController stores before the Interpolator (nif.xml), which the view reads
///         past. Inferred: the bool means what bit 5 means (Oblivion.exe's NiInterpController::LoadBinary was not
///         read), so a set bool refuses with bit 5 clear. Retail: the three 10.1.0.106 flips, all in menu meshes
///         (enemy health bar health_bar01_old and health_bar_old, spell effect timer), store the bool set with flags
///         0x28 and an NiBlendFloatInterpolator: read, and refused as manager-controlled.
///     </para>
/// </summary>
internal static class NifFlipbookReader
{
    private const string FlipControllerType = "NiFlipController";
    private const string TexturingPropertyType = "NiTexturingProperty";
    private const int MaxControllerChain = 64;

    /// <summary>Reads every TES4-era shape's played flipbook, keyed by shape block.</summary>
    /// <param name="data">The (little-endian) NIF bytes.</param>
    /// <param name="nif">Its parsed header and block table.</param>
    /// <param name="refusals">One line per flip that was found but not played.</param>
    /// <returns>Shape block to flipbook; empty outside TES4-era streams.</returns>
    public static IReadOnlyDictionary<int, NifFlipbook> ReadAll(
        byte[] data, NifInfo nif, out IReadOnlyList<string> refusals)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(nif);
        var found = new Dictionary<int, NifFlipbook>();
        var reasons = new List<string>();
        refusals = reasons;
        if (!NifVersions.IsTes4Era(nif.BinaryVersion) ||
            !nif.Blocks.Exists(static block => block.TypeName == FlipControllerType))
        {
            return found;
        }

        var nodeChildren = new Dictionary<int, List<int>>();
        var shapeDataMap = new Dictionary<int, int>();
        var shapePropertyMap = new Dictionary<int, List<int>>();
        NifSceneGraphWalker.ClassifyBlocks(data, nif, nodeChildren, shapeDataMap, shapePropertyMap);
        foreach (var (shape, properties) in shapePropertyMap.OrderBy(static pair => pair.Key))
        {
            if (TryRead(data, nif, properties, out var flipbook, out var refusal))
            {
                found[shape] = flipbook;
            }
            else if (refusal is not null)
            {
                reasons.Add($"shape {shape}: {refusal}");
            }
        }

        return found;
    }

    /// <summary>Reads the flipbook one shape's property list carries.</summary>
    /// <param name="data">The NIF bytes.</param>
    /// <param name="nif">Its header and block table.</param>
    /// <param name="propertyRefs">The shape's effective property refs.</param>
    /// <param name="flipbook">The played flipbook.</param>
    /// <param name="refusal">Why a flip that exists is not played, or null when the shape has no flip.</param>
    /// <returns>True when a flipbook is played.</returns>
    public static bool TryRead(
        byte[] data,
        NifInfo nif,
        IReadOnlyList<int> propertyRefs,
        [NotNullWhen(true)] out NifFlipbook? flipbook,
        out string? refusal)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(nif);
        ArgumentNullException.ThrowIfNull(propertyRefs);
        flipbook = null;
        refusal = null;
        if (!NifVersions.IsTes4Era(nif.BinaryVersion))
        {
            return false;
        }

        var propertyRef = -1;
        foreach (var candidate in propertyRefs)
        {
            if (candidate >= 0 && candidate < nif.Blocks.Count &&
                nif.Blocks[candidate].TypeName == TexturingPropertyType)
            {
                propertyRef = candidate;
                break;
            }
        }

        if (propertyRef < 0 || FindFlipController(data, nif, nif.Blocks[propertyRef]) is not { } controller)
        {
            return false;
        }

        var block = nif.Blocks[controller];
        if (nif.BinaryVersion < NifPropertyControllerReader.FlipInterpolatorVersion)
        {
            refusal = $"NiFlipController {controller}: stream below 10.1.0.104 (delta form, no interpolator)";
            return false;
        }

        if (!NifPropertyControllerReader.TryReadFlipView(data, nif, block, out var view) ||
            !NifTimeControllerReader.TryRead(data, block, nif.IsBigEndian, out var header))
        {
            refusal = $"NiFlipController {controller}: block does not have the NiFlipController layout of its version";
            return false;
        }

        if (view.ManagerControlled == true)
        {
            refusal = $"NiFlipController {controller}: manager-controlled (the stored Manager Controlled bool is set)";
            return false;
        }

        if (view.TextureSlot != 0)
        {
            refusal = $"NiFlipController {controller}: texture slot {view.TextureSlot} (only the base map is played)";
            return false;
        }

        if (NifTexturingPropertyReader.ResolveBaseTexturePath(data, nif, [propertyRef]) is null)
        {
            refusal = $"NiFlipController {controller}: NiTexturingProperty {propertyRef} has no base map";
            return false;
        }

        if (!TryReadInterpolator(data, nif, view.InterpolatorRef, out var keyType, out var keys, out var constant))
        {
            refusal = $"NiFlipController {controller}: interpolator {view.InterpolatorRef} is not a readable " +
                      "NiFloatInterpolator";
            return false;
        }

        var playback = new NifFlipControllerPlayback(
            header.Flags, header.Frequency, header.Phase, header.StartTime, header.StopTime,
            keyType, keys, constant, view.SourceRefs.Length);
        if (!playback.IsPlayable)
        {
            refusal = $"NiFlipController {controller}: not played (flags 0x{header.Flags:X4}, key type {keyType}, " +
                      $"{keys.Length} keys, {view.SourceRefs.Length} sources)";
            return false;
        }

        var paths = new string?[view.SourceRefs.Length];
        for (var i = 0; i < paths.Length; i++)
        {
            var source = view.SourceRefs[i];
            if (source >= 0 && source < nif.Blocks.Count &&
                NifTexturingPropertyReader.TryReadSourceTextureFileName(data, nif, source, out var path))
            {
                paths[i] = path;
            }
        }

        flipbook = new NifFlipbook(paths, playback);
        return true;
    }

    /// <summary>Finds the first flip controller on a property's bounded, cycle-checked controller chain.</summary>
    /// <param name="data">The NIF bytes.</param>
    /// <param name="nif">The parsed header and block table.</param>
    /// <param name="property">The texturing property whose controller chain is searched.</param>
    /// <returns>The flip controller block, or null on an absent, malformed, cyclic or overlong chain.</returns>
    private static int? FindFlipController(byte[] data, NifInfo nif, BlockInfo property)
    {
        var controller = NifBinaryCursor.ReadNiObjectNETControllerRef(
            data, property.DataOffset, property.DataOffset + property.Size, nif.IsBigEndian, nif.HasInlineStrings,
            nif.BinaryVersion);
        var visited = new HashSet<int>();
        while (controller >= 0 && controller < nif.Blocks.Count && visited.Count < MaxControllerChain &&
               visited.Add(controller))
        {
            var block = nif.Blocks[controller];
            if (block.TypeName == FlipControllerType)
            {
                return controller;
            }

            if (!NifTimeControllerReader.TryRead(data, block, nif.IsBigEndian, out var header))
            {
                return null;
            }

            controller = header.NextControllerRef;
        }

        return null;
    }

    /// <summary>Reads a float interpolator's key group or its stored constant without deciding playback eligibility.</summary>
    /// <param name="data">The NIF bytes.</param>
    /// <param name="nif">The parsed header and block table.</param>
    /// <param name="interpolatorRef">The expected NiFloatInterpolator block reference.</param>
    /// <param name="keyType">The stored interpolation kind; Linear when no key group supplies one.</param>
    /// <param name="keys">The decoded keys, or an empty array when no key data is present.</param>
    /// <param name="constant">The stored interpolator value when keys are empty; otherwise null.</param>
    /// <returns>False for an invalid interpolator or unreadable key group; playback validates finite values later.</returns>
    private static bool TryReadInterpolator(
        byte[] data,
        NifInfo nif,
        int interpolatorRef,
        out NifKeyInterpolation keyType,
        out NifFloatKey[] keys,
        out float? constant)
    {
        keyType = NifKeyInterpolation.Linear;
        keys = [];
        constant = null;
        if (interpolatorRef < 0 || interpolatorRef >= nif.Blocks.Count)
        {
            return false;
        }

        var interpolator = nif.Blocks[interpolatorRef];
        if (interpolator.TypeName != "NiFloatInterpolator" || interpolator.Size < 8 ||
            (long)interpolator.DataOffset + 8 > data.LongLength)
        {
            return false;
        }

        var be = nif.IsBigEndian;
        var stored = BinaryUtils.ReadFloat(data, interpolator.DataOffset, be);
        var dataRef = BinaryUtils.ReadInt32(data, interpolator.DataOffset + 4, be);
        if (dataRef >= 0 && dataRef < nif.Blocks.Count && nif.Blocks[dataRef].TypeName == "NiFloatData")
        {
            var floatData = nif.Blocks[dataRef];
            var pos = floatData.DataOffset;
            var end = (int)Math.Min(data.LongLength, (long)floatData.DataOffset + floatData.Size);
            if (!NifKeyGroupReader.TryReadFloatKeys(data, ref pos, end, be, out keyType, out keys))
            {
                return false;
            }
        }

        // An empty group (or no data block) plays the interpolator's stored value (Inferred: 0x006D2CA0's no-data
        // path was not traced). A key group stored with zero keys reads as LINEAR; with no keys the type is unused.
        if (keys.Length == 0)
        {
            constant = stored;
        }

        return true;
    }
}

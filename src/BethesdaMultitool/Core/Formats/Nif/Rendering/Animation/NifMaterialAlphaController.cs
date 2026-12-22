using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;

/// <summary>
///     The opacity an <c>NiAlphaController</c> plays on an <c>NiMaterialProperty</c>: dust sheets, casino windows, the
///     arcs of Tesla armor.
/// </summary>
internal sealed record NifMaterialAlphaController(
    int MaterialPropertyRef,
    string TargetName,
    NifMorphScalarCurve Curve,
    NifControllerClock Clock)
{
    /// <summary>What a script plays on this material by the hour of the day; null for every other material.</summary>
    internal NifHourGroups<NifMaterialAlphaController>? HourGroups { get; init; }

    /// <summary>
    ///     This fade while its script can be playing <paramref name="playing" /> (the same rule as
    ///     <see cref="NifMaterialGlowAnimation.At" />).
    /// </summary>
    internal NifMaterialAlphaController At(IReadOnlyList<string>? playing)
    {
        return playing is not null && HourGroups?.Settled(playing) is { } settled
            ? settled with { Clock = settled.Clock.Settled() }
            : this;
    }

    /// <summary>
    ///     Samples the authored target-property alpha value. Values are bounded to the legal material
    ///     opacity range so malformed animation data cannot amplify a transparent draw.
    /// </summary>
    internal float Sample(float rendererTimeSeconds)
    {
        var time = float.IsFinite(rendererTimeSeconds) ? rendererTimeSeconds : 0f;
        var value = NifGeometryMorphEvaluator.Sample(Curve, Clock.Map(time));
        return float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : 1f;
    }

    /// <summary>
    ///     Resolves the alpha value written to the target <c>NiMaterialProperty</c>. The controller
    ///     REPLACES that property's stored alpha; it is not a multiplier for the static value loaded
    ///     from the NIF. FNV's recovered <c>NiAlphaController::Update</c> (0x82DCB390) writes the
    ///     interpolator result directly to target + 0x3C and increments the target revision at + 0x44.
    ///     This distinction is load-bearing for <c>SandDust02</c>: its two storm-sheet materials start
    ///     at alpha zero and are made visible solely by their controller keys. Turning animation off
    ///     parks the sequence at its authored time-zero frame, matching the renderer's other clocks.
    /// </summary>
    internal float ResolveTargetAlpha(float rendererTimeSeconds, bool animationsEnabled)
    {
        return Sample(animationsEnabled ? rendererTimeSeconds : 0f);
    }
}

/// <summary>
///     Collects the fades a Fallout 3 / New Vegas model plays by itself, at most one per material:
///     <list type="bullet">
///         <item>
///             Those of its Idle-named sequence, on the sequence's clock alone: a controller under a manager skips its
///             own clock and active flag (see <see cref="NifMaterialGlowCollector" />).
///         </item>
///         <item>The active controllers outside a manager, on their own clock.</item>
///     </list>
///     A present BSXFlags block must carry the Animated bit. This is deliberately table-driven; it never scans
///     arbitrary aligned words for controller refs.
/// </summary>
internal static class NifMaterialAlphaControllerCollector
{
    private const string ControllerType = "NiAlphaController";
    private const int InterpolatorRefOffset = NifTimeControllerHeader.HeaderSize;
    private const int SequenceHeaderSize = 12;
    private const int ControlledBlockStride = 29;
    private const int NodeNameFieldOffset = 9;
    private const int SequenceTailSize = 32;
    private const int MaxControlledBlocks = 512;

    internal static IReadOnlyDictionary<int, NifMaterialAlphaController> Collect(byte[] data, NifInfo nif)
    {
        var fades = new Dictionary<int, NifMaterialAlphaController>();
        if (nif.BinaryVersion != NifVersions.Gamebryo202007 || nif.BsVersion == 0 ||
            !nif.Blocks.Any(static block => block.TypeName == ControllerType) ||
            (ReadBsxFlags(data, nif) is { } bsxFlags && (bsxFlags & 0x1) == 0))
        {
            return fades;
        }

        if (SelectIdleSequence(data, nif) is { } sequence)
        {
            CollectSequence(data, nif, sequence, fades);
        }

        foreach (var block in nif.Blocks)
        {
            if (TryReadController(data, nif, block.Index, out var header) &&
                header is { IsActive: true, IsManagerControlled: false } &&
                block.Size >= InterpolatorRefOffset + 4)
            {
                Claim(data, nif, header.TargetRef,
                    BinaryUtils.ReadInt32(data, block.DataOffset + InterpolatorRefOffset, nif.IsBigEndian),
                    ReadString(data, nif, nif.Blocks[header.TargetRef].DataOffset),
                    new NifControllerClock(
                        header.Frequency, header.Phase, header.StartTime, header.StopTime, header.CycleType),
                    fades);
            }
        }

        return fades;
    }

    /// <summary>The fade each material plays in the sequence named <paramref name="group" />, which a script starts.</summary>
    internal static IReadOnlyDictionary<int, NifMaterialAlphaController> CollectGroup(
        byte[] data, NifInfo nif, string group)
    {
        var fades = new Dictionary<int, NifMaterialAlphaController>();
        if (nif.Blocks.FirstOrDefault(block =>
                block.TypeName == "NiControllerSequence" && block.Size >= SequenceHeaderSize &&
                ReadString(data, nif, block.DataOffset).Equals(group, StringComparison.OrdinalIgnoreCase)) is { } sequence)
        {
            CollectSequence(data, nif, sequence, fades);
        }

        return fades;
    }

    /// <summary>Gives a shape the fade of the first of its property blocks that has one.</summary>
    internal static void Apply(
        List<int>? propertyRefs,
        IReadOnlyDictionary<int, NifMaterialAlphaController> fades,
        RenderableSubmesh submesh)
    {
        if (propertyRefs is null || fades.Count == 0)
        {
            return;
        }

        foreach (var propertyRef in propertyRefs)
        {
            if (fades.TryGetValue(propertyRef, out var fade))
            {
                submesh.MaterialAlphaController = fade;
                return;
            }
        }
    }

    private static void CollectSequence(
        byte[] data, NifInfo nif, BlockInfo sequence, Dictionary<int, NifMaterialAlphaController> fades)
    {
        var be = nif.IsBigEndian;
        var end = Math.Min(data.Length, sequence.DataOffset + sequence.Size);
        var first = sequence.DataOffset + SequenceHeaderSize;
        if (first > end)
        {
            return;
        }

        var count = BinaryUtils.ReadInt32(data, sequence.DataOffset + 4, be);
        if (count is <= 0 or > MaxControlledBlocks ||
            first + count * ControlledBlockStride + SequenceTailSize > end)
        {
            return;
        }

        var tail = first + count * ControlledBlockStride;
        var clock = new NifControllerClock(
            BinaryUtils.ReadFloat(data, tail + 12, be),
            0f,
            BinaryUtils.ReadFloat(data, tail + 16, be),
            BinaryUtils.ReadFloat(data, tail + 20, be),
            BinaryUtils.ReadInt32(data, tail + 8, be) switch
            {
                0 => NifCycleType.Loop,
                1 => NifCycleType.Reverse,
                _ => NifCycleType.Clamp
            });
        for (var i = 0; i < count; i++)
        {
            var controlled = first + i * ControlledBlockStride;
            if (TryReadController(data, nif, BinaryUtils.ReadInt32(data, controlled + 4, be), out var header))
            {
                Claim(data, nif, header.TargetRef, BinaryUtils.ReadInt32(data, controlled, be),
                    ReadString(data, nif, controlled + NodeNameFieldOffset), clock, fades);
            }
        }
    }

    private static void Claim(
        byte[] data,
        NifInfo nif,
        int materialRef,
        int interpolatorRef,
        string targetName,
        NifControllerClock clock,
        Dictionary<int, NifMaterialAlphaController> fades)
    {
        if (!fades.ContainsKey(materialRef) && (uint)interpolatorRef < (uint)nif.Blocks.Count &&
            NifFloatCurveReader.Read(data, nif, nif.Blocks[interpolatorRef]) is { } curve)
        {
            fades.Add(materialRef, new NifMaterialAlphaController(materialRef, targetName, curve, clock));
        }
    }

    private static bool TryReadController(
        byte[] data, NifInfo nif, int controllerRef, out NifTimeControllerHeader header)
    {
        header = default;
        return (uint)controllerRef < (uint)nif.Blocks.Count &&
               nif.Blocks[controllerRef].TypeName == ControllerType &&
               NifTimeControllerReader.TryRead(data, nif.Blocks[controllerRef], nif.IsBigEndian, out header) &&
               (uint)header.TargetRef < (uint)nif.Blocks.Count &&
               nif.Blocks[header.TargetRef].TypeName == "NiMaterialProperty";
    }

    private static string ReadString(byte[] data, NifInfo nif, int fieldOffset)
    {
        var index = BinaryUtils.ReadInt32(data, fieldOffset, nif.IsBigEndian);
        return (uint)index < (uint)nif.Strings.Count ? nif.Strings[index] : string.Empty;
    }

    private static BlockInfo? SelectIdleSequence(byte[] data, NifInfo nif)
    {
        return nif.Blocks.FirstOrDefault(block =>
            block.TypeName == "NiControllerSequence" && block.Size >= SequenceHeaderSize &&
            ReadString(data, nif, block.DataOffset).Contains("idle", StringComparison.OrdinalIgnoreCase));
    }

    private static uint? ReadBsxFlags(byte[] data, NifInfo nif)
    {
        return nif.Blocks.FirstOrDefault(static block => block.TypeName == "BSXFlags" && block.Size >= 8) is { } block
            ? BinaryUtils.ReadUInt32(data, block.DataOffset + 4, nif.IsBigEndian)
            : null;
    }
}

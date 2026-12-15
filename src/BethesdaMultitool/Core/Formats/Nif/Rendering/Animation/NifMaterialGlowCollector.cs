using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;

/// <summary>
///     Finds the Fallout 3 / New Vegas materials whose emission plays by itself on a placed object, by the rules read
///     in the X360 MemDebug 2010-8-22:
///     <list type="bullet">
///         <item>
///             TESObjectREFR::InitAnimation (0x823B4C00) starts the sequences named exactly Idle (only when it loops)
///             and SpecialIdle. Every other sequence waits for a script or a switch, so its glow stays at rest.
///         </item>
///         <item>
///             A controller under a controller manager takes its time from the sequence alone: both Update functions
///             skip NiTimeController::ComputeScaledTime when the manager-controlled flag is set, so the controller's
///             own start, stop, cycle and active flag do not count (the mainframes' lights are stored inactive and
///             play).
///         </item>
///         <item>
///             A controller outside a manager runs on its own clock while its active flag is set (0x82A06570).
///         </item>
///     </list>
/// </summary>
internal static class NifMaterialGlowCollector
{
    private const string ColorControllerType = "NiMaterialColorController";
    private const string MultiplierControllerType = "BSMaterialEmittanceMultController";
    private const uint FalloutBsVersion = 34;
    private const ushort SelfIlluminationTarget = 3;
    private const int InterpolatorRefOffset = NifTimeControllerHeader.HeaderSize;
    private const int TargetColorOffset = InterpolatorRefOffset + 4;

    // NiControllerSequence, 20.2.0.7: name, block count, grow by, then 29 bytes per controlled block and the tail.
    private const int SequenceHeaderSize = 12;
    private const int ControlledBlockStride = 29;
    private const int SequenceTailSize = 32;
    private const int MaxControlledBlocks = 512;

    private static readonly IReadOnlyDictionary<int, NifMaterialGlowAnimation> None =
        new Dictionary<int, NifMaterialGlowAnimation>();

    /// <summary>The self-playing emission of each NiMaterialProperty block that has one, by block index.</summary>
    internal static IReadOnlyDictionary<int, NifMaterialGlowAnimation> Collect(byte[] data, NifInfo nif)
    {
        if (nif.BinaryVersion != NifVersions.Gamebryo202007 || nif.BsVersion != FalloutBsVersion ||
            !nif.Blocks.Any(static block => block.TypeName is ColorControllerType or MultiplierControllerType) ||
            !IsAnimated(data, nif))
        {
            return None;
        }

        var colors = new Dictionary<int, NifGlowColorTrack>();
        var multipliers = new Dictionary<int, NifGlowMultiplierTrack>();
        // Idle first: when both sequences drive one material, the first claim stays.
        foreach (var name in (ReadOnlySpan<string>)["Idle", "SpecialIdle"])
        {
            CollectSequence(data, nif, name, colors, multipliers);
        }

        foreach (var block in nif.Blocks)
        {
            if (TryReadController(data, nif, block.Index, out var header) &&
                header is { IsActive: true, IsManagerControlled: false })
            {
                var clock = new NifGlowClock(
                    header.Frequency, header.Phase, header.StartTime, header.StopTime, header.CycleType);
                var interpolatorRef = BinaryUtils.ReadInt32(
                    data, block.DataOffset + InterpolatorRefOffset, nif.IsBigEndian);
                Claim(data, nif, block, header.TargetRef, interpolatorRef, clock, colors, multipliers);
            }
        }

        var result = new Dictionary<int, NifMaterialGlowAnimation>();
        foreach (var material in colors.Keys.Union(multipliers.Keys))
        {
            if (NifBlockParsers.ReadMaterialEmissionSource(data, nif, [material]) is not { } stored)
            {
                continue;
            }

            result[material] = new NifMaterialGlowAnimation(
                new Vector3(stored.R, stored.G, stored.B),
                stored.Mult,
                colors.GetValueOrDefault(material),
                multipliers.GetValueOrDefault(material));
        }

        return result;
    }

    private static void CollectSequence(
        byte[] data,
        NifInfo nif,
        string name,
        Dictionary<int, NifGlowColorTrack> colors,
        Dictionary<int, NifGlowMultiplierTrack> multipliers)
    {
        var be = nif.IsBigEndian;
        foreach (var sequence in nif.Blocks)
        {
            if (sequence.TypeName != "NiControllerSequence" || !IsReadable(data, sequence, SequenceHeaderSize))
            {
                continue;
            }

            var nameIndex = BinaryUtils.ReadInt32(data, sequence.DataOffset, be);
            if ((uint)nameIndex >= (uint)nif.Strings.Count ||
                !string.Equals(nif.Strings[nameIndex], name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var count = BinaryUtils.ReadInt32(data, sequence.DataOffset + 4, be);
            if (count is <= 0 or > MaxControlledBlocks ||
                !IsReadable(data, sequence, SequenceHeaderSize + count * ControlledBlockStride + SequenceTailSize))
            {
                return;
            }

            var first = sequence.DataOffset + SequenceHeaderSize;
            var tail = first + count * ControlledBlockStride;
            var cycle = (NifCycleType)BinaryUtils.ReadInt32(data, tail + 8, be);
            if (name == "Idle" && cycle != NifCycleType.Loop)
            {
                return; // the engine logs "Idle animation must be looping" and does not start it
            }

            var clock = new NifGlowClock(
                BinaryUtils.ReadFloat(data, tail + 12, be),
                0f,
                BinaryUtils.ReadFloat(data, tail + 16, be),
                BinaryUtils.ReadFloat(data, tail + 20, be),
                cycle);
            for (var i = 0; i < count; i++)
            {
                var controlled = first + i * ControlledBlockStride;
                var controllerRef = BinaryUtils.ReadInt32(data, controlled + 4, be);
                if (TryReadController(data, nif, controllerRef, out var header))
                {
                    Claim(data, nif, nif.Blocks[controllerRef], header.TargetRef,
                        BinaryUtils.ReadInt32(data, controlled, be), clock, colors, multipliers);
                }
            }

            return; // the engine looks a sequence up by name and gets one
        }
    }

    private static void Claim(
        byte[] data,
        NifInfo nif,
        BlockInfo controller,
        int materialRef,
        int interpolatorRef,
        NifGlowClock clock,
        Dictionary<int, NifGlowColorTrack> colors,
        Dictionary<int, NifGlowMultiplierTrack> multipliers)
    {
        if ((uint)interpolatorRef >= (uint)nif.Blocks.Count)
        {
            return;
        }

        var interpolator = nif.Blocks[interpolatorRef];
        if (controller.TypeName == ColorControllerType)
        {
            if (!colors.ContainsKey(materialRef) && ReadColorTrack(data, nif, interpolator, clock) is { } color)
            {
                colors.Add(materialRef, color);
            }
        }
        else if (!multipliers.ContainsKey(materialRef) &&
                 ReadMultiplierTrack(data, nif, interpolator, clock) is { } multiplier)
        {
            multipliers.Add(materialRef, multiplier);
        }
    }

    // A controller of either kind that writes the emission of an NiMaterialProperty.
    private static bool TryReadController(
        byte[] data, NifInfo nif, int controllerRef, out NifTimeControllerHeader header)
    {
        header = default;
        if ((uint)controllerRef >= (uint)nif.Blocks.Count)
        {
            return false;
        }

        var block = nif.Blocks[controllerRef];
        var isColor = block.TypeName == ColorControllerType;
        if ((!isColor && block.TypeName != MultiplierControllerType) ||
            !IsReadable(data, block, isColor ? TargetColorOffset + 2 : TargetColorOffset) ||
            !NifTimeControllerReader.TryRead(data, block, nif.IsBigEndian, out header) ||
            (uint)header.TargetRef >= (uint)nif.Blocks.Count ||
            nif.Blocks[header.TargetRef].TypeName != "NiMaterialProperty")
        {
            return false;
        }

        // Targets 0 (ambient) and 1 (diffuse) do nothing in this engine, and 2 writes the specular color.
        return !isColor || BinaryUtils.ReadUInt16(
            data, block.DataOffset + TargetColorOffset, nif.IsBigEndian) == SelfIlluminationTarget;
    }

    private static NifGlowColorTrack? ReadColorTrack(
        byte[] data, NifInfo nif, BlockInfo interpolator, NifGlowClock clock)
    {
        if (!NifPropertyInterpolatorReader.TryReadPoint3InterpolatorView(data, nif, interpolator, out var view))
        {
            return null;
        }

        if ((uint)view.DataRef < (uint)nif.Blocks.Count && nif.Blocks[view.DataRef] is
                { TypeName: "NiPosData" } block && IsReadable(data, block, 4))
        {
            var pos = block.DataOffset;
            if (!NifKeyGroupReader.TryReadVector3Keys(
                    data, ref pos, block.DataOffset + block.Size, nif.IsBigEndian, out var interpolation, out var keys))
            {
                return null;
            }

            if (keys.Length > 0)
            {
                return IsSampled(interpolation) && IsAscending(keys.Select(static key => key.Time)) &&
                       keys.All(static key => NifQuadraticVectorCurve.IsFiniteAuthored(key.Value))
                    ? new NifGlowColorTrack(interpolation, keys, default, clock)
                    : null;
            }
        }

        var constant = new Vector3(
            BitConverter.UInt32BitsToSingle(view.XBits),
            BitConverter.UInt32BitsToSingle(view.YBits),
            BitConverter.UInt32BitsToSingle(view.ZBits));
        return NifQuadraticVectorCurve.IsFiniteAuthored(constant)
            ? new NifGlowColorTrack(NifKeyInterpolation.Linear, [], constant, clock)
            : null;
    }

    private static NifGlowMultiplierTrack? ReadMultiplierTrack(
        byte[] data, NifInfo nif, BlockInfo interpolator, NifGlowClock clock)
    {
        if (interpolator.TypeName != "NiFloatInterpolator" || !IsReadable(data, interpolator, 8))
        {
            return null;
        }

        var dataRef = BinaryUtils.ReadInt32(data, interpolator.DataOffset + 4, nif.IsBigEndian);
        if ((uint)dataRef < (uint)nif.Blocks.Count && nif.Blocks[dataRef] is { TypeName: "NiFloatData" } block)
        {
            if (!NifKeyGroupReader.TryReadDataBlockView(data, nif, block, out var view))
            {
                return null;
            }

            if (view.Count > 0)
            {
                var interpolation = (NifKeyInterpolation)view.KeyType;
                if (!IsSampled(interpolation))
                {
                    return null;
                }

                var quadratic = interpolation == NifKeyInterpolation.Quadratic;
                var keys = new NifMorphScalarKey[view.Count];
                for (var i = 0; i < keys.Length; i++)
                {
                    keys[i] = new NifMorphScalarKey(view.Time(i), view.Value(i, 0),
                        quadratic ? view.Forward(i, 0) : 0f,
                        quadratic ? view.Backward(i, 0) : 0f);
                    if (!IsAuthored(keys[i].Value) || !IsAuthored(keys[i].InTangent) || !IsAuthored(keys[i].OutTangent))
                    {
                        return null;
                    }
                }

                return IsAscending(keys.Select(static key => key.Time))
                    ? new NifGlowMultiplierTrack(new NifMorphScalarCurve(interpolation, 1f, keys), clock)
                    : null;
            }
        }

        var constant = BinaryUtils.ReadFloat(data, interpolator.DataOffset, nif.IsBigEndian);
        return IsAuthored(constant)
            ? new NifGlowMultiplierTrack(new NifMorphScalarCurve(NifKeyInterpolation.Linear, constant, []), clock)
            : null;
    }

    // The two key types these controllers use in the retail Fallout 3 and New Vegas mesh archives.
    private static bool IsSampled(NifKeyInterpolation interpolation) =>
        interpolation is NifKeyInterpolation.Linear or NifKeyInterpolation.Quadratic;

    private static bool IsAuthored(float value) => float.IsFinite(value) && MathF.Abs(value) < 1e30f;

    private static bool IsAscending(IEnumerable<float> times)
    {
        var prior = float.NegativeInfinity;
        foreach (var time in times)
        {
            if (!float.IsFinite(time) || time < prior)
            {
                return false;
            }

            prior = time;
        }

        return true;
    }

    // BSXFlags without the Animated bit: the same veto the node, alpha and sequence collectors apply.
    private static bool IsAnimated(byte[] data, NifInfo nif)
    {
        foreach (var block in nif.Blocks)
        {
            if (block.TypeName == "BSXFlags" && IsReadable(data, block, 8))
            {
                return (BinaryUtils.ReadUInt32(data, block.DataOffset + 4, nif.IsBigEndian) & 1u) != 0;
            }
        }

        return true;
    }

    private static bool IsReadable(byte[] data, BlockInfo block, int size) =>
        block.DataOffset >= 0 && block.Size >= size && (long)block.DataOffset + block.Size <= data.LongLength;
}

using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;

/// <summary>
///     Puts a Skyrim model into the look of one of its sequences: the values that the sequence gives to colors, glows and
///     opacities replace those stored in the shader and alpha properties. A spriggan's body glows eight times in the
///     sequence that it rests in, and three times by the stored value.
/// </summary>
internal static class SkyrimSequenceValues
{
    private const uint Clamp = 2;
    private const float Unset = 1e30f;
    private const int AfterInterpolator = NifTimeControllerHeader.HeaderSize + 4;

    /// <summary>Writes the values of a sequence into the model and marks the sequence as the one that plays.</summary>
    /// <param name="data">An owned copy of the model.</param>
    /// <param name="nif">The model's blocks.</param>
    /// <param name="name">The sequence.</param>
    /// <returns>Whether the model has the sequence.</returns>
    internal static bool Apply(byte[] data, NifInfo nif, string name)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(nif);
        ArgumentNullException.ThrowIfNull(name);
        if (nif.BsVersion is not (83 or 100))
        {
            return false;
        }

        foreach (var block in nif.Blocks.Where(static block => block.TypeName == "NiControllerSequence"))
        {
            if (NifControllerSequenceNameTrackReader.TryReadSequenceView(data, nif, block, out var view) &&
                (uint)view.NameIndex < (uint)nif.Strings.Count && nif.Strings[view.NameIndex] == name)
            {
                nif.PlayedSequence = block.Index;
                foreach (var track in view.ControlledBlocks)
                {
                    Apply(data, nif, track, view.RawCycle == Clamp);
                }

                return true;
            }
        }

        return false;
    }

    private static void Apply(byte[] data, NifInfo nif, NifControlledBlockView track, bool isOver)
    {
        if ((uint)track.ControllerRef >= (uint)nif.Blocks.Count || (uint)track.InterpolatorRef >= (uint)nif.Blocks.Count ||
            !NifTimeControllerReader.TryRead(data, nif.Blocks[track.ControllerRef], nif.IsBigEndian, out var header) ||
            (uint)header.TargetRef >= (uint)nif.Blocks.Count)
        {
            return;
        }

        var controller = nif.Blocks[track.ControllerRef];
        var target = nif.Blocks[header.TargetRef];
        var value = Value(data, nif, nif.Blocks[track.InterpolatorRef], isOver);
        var field = value is null ? -1 : Field(data, nif, controller, target);
        if (field < 0)
        {
            return;
        }

        if (controller.TypeName == "BSNiAlphaPropertyTestRefController")
        {
            data[field] = (byte)Math.Clamp(MathF.Round(value![0]), 0f, 255f);
            return;
        }

        if (value!.Length != (controller.TypeName.EndsWith("ColorController", StringComparison.Ordinal) ? 3 : 1) ||
            field + value.Length * 4 > target.DataOffset + target.Size)
        {
            return;
        }

        for (var index = 0; index < value.Length; index++)
        {
            Write(data, field + index * 4, value[index], nif.IsBigEndian);
        }
    }

    /// <summary>The value of a track: its first key while the sequence goes round, its last once the sequence has ended.</summary>
    private static float[]? Value(byte[] data, NifInfo nif, BlockInfo interpolator, bool isOver)
    {
        var size = interpolator.TypeName switch
        {
            "NiFloatInterpolator" => 1,
            "NiPoint3Interpolator" => 3,
            _ => 0
        };
        if (size == 0 || interpolator.Size < (size + 1) * 4)
        {
            return null;
        }

        var value = new float[size];
        var keys = BinaryUtils.ReadInt32(data, interpolator.DataOffset + size * 4, nif.IsBigEndian);
        if ((uint)keys < (uint)nif.Blocks.Count &&
            NifKeyGroupReader.TryReadDataBlockView(data, nif, nif.Blocks[keys], out var view) && view.Count > 0 &&
            view.ComponentCount == size)
        {
            for (var index = 0; index < size; index++)
            {
                value[index] = view.Value(isOver ? view.Count - 1 : 0, index);
            }
        }
        else
        {
            for (var index = 0; index < size; index++)
            {
                value[index] = BinaryUtils.ReadFloat(data, interpolator.DataOffset + index * 4, nif.IsBigEndian);
            }
        }

        return Array.TrueForAll(value, static number => float.IsFinite(number) && MathF.Abs(number) < Unset) ? value : null;
    }

    /// <summary>Where the value that a controller drives is stored; -1 for one that is not drawn.</summary>
    private static int Field(byte[] data, NifInfo nif, BlockInfo controller, BlockInfo target)
    {
        var isLit = target.TypeName == "BSLightingShaderProperty";
        var (at, end) = (target.DataOffset + (isLit ? 4 : 0), target.DataOffset + target.Size);
        if (!NifBinaryCursor.SkipNiObjectNET(data, ref at, end, nif.IsBigEndian, nif.HasInlineStrings, nif.BinaryVersion))
        {
            return -1;
        }

        if (controller.TypeName == "BSNiAlphaPropertyTestRefController")
        {
            return target.TypeName == "NiAlphaProperty" && at + 3 <= end ? at + 2 : -1;
        }

        if (controller.Size < AfterInterpolator + 4)
        {
            return -1;
        }

        var driven = BinaryUtils.ReadUInt32(data, controller.DataOffset + AfterInterpolator, nif.IsBigEndian);
        var offset = (controller.TypeName, target.TypeName) switch
        {
            ("BSLightingShaderPropertyFloatController", "BSLightingShaderProperty") => LitNumber(driven),
            ("BSLightingShaderPropertyColorController", "BSLightingShaderProperty") => driven == 0 ? 60 : 28,
            ("BSEffectShaderPropertyFloatController", "BSEffectShaderProperty") => EffectNumber(driven, AfterTexture(data, nif, at, end)),
            ("BSEffectShaderPropertyColorController", "BSEffectShaderProperty") => AfterTexture(data, nif, at, end) + 20,
            _ => -1
        };
        return offset < 0 ? -1 : at + offset;
    }

    /// <summary>The numbers of a lit surface, counted from its flags.</summary>
    private static int LitNumber(uint driven) => driven switch
    {
        0 => 52, // refraction
        9 => 56, // glossiness
        10 => 72, // specular strength
        11 => 40, // glow
        12 => 48, // opacity
        20 => 8, // the texture's place and size
        21 => 16,
        22 => 12,
        23 => 20,
        _ => -1
    };

    /// <summary>The numbers of an effect surface: those before its texture path, and those after it.</summary>
    private static int EffectNumber(uint driven, int afterTexture) => driven switch
    {
        0 => afterTexture + 36, // color scale
        >= 1 and <= 4 => afterTexture + (int)driven * 4, // fading by the view angle
        5 => afterTexture + 32, // opacity
        6 => 8, // the texture's place and size
        7 => 16,
        8 => 12,
        9 => 20,
        _ => -1
    };

    private static int AfterTexture(byte[] data, NifInfo nif, int flags, int end)
    {
        const int texture = 24;
        return flags + texture + 4 <= end
            ? texture + 4 + BinaryUtils.ReadInt32(data, flags + texture, nif.IsBigEndian)
            : end - flags;
    }

    private static void Write(byte[] data, int at, float value, bool isBigEndian)
    {
        if (isBigEndian)
        {
            BinaryPrimitives.WriteSingleBigEndian(data.AsSpan(at), value);
        }
        else
        {
            BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(at), value);
        }
    }
}

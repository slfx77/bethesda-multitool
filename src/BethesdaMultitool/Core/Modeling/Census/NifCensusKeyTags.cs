using System.Globalization;
using System.Text.Json.Nodes;

namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     The key-data rows of plan section 5.2 (the probe's <c>animation_tags</c> key, TBC, quadratic, quaternion,
///     B-spline, channel-state and text items): <c>anim:key:&lt;block&gt;/&lt;channel&gt;/&lt;KEY_TYPE&gt;</c> and
///     <c>anim:key:negTime</c>, <c>anim:tbc:&lt;channel&gt;</c> and its <c>:cneb</c>,
///     <c>anim:quad:&lt;block&gt;/&lt;channel&gt;:fneb</c>, <c>anim:quat:nonUnit|dotNeg|ge170</c> and their <c>:unit</c> forms,
///     <c>anim:bspline:&lt;type&gt;/&lt;channel&gt;/handle|absent</c>, <c>anim:state:&lt;type&gt;/&lt;channel&gt;/&lt;state&gt;</c> and
///     <c>anim:text:crlf|twoEvents|empty</c>. The key counts, key types and handles are scalars every row keeps; an item
///     that reads the keys themselves is derived only from inline key arrays (64 keys or fewer) and is undecidable for
///     the file when a group it applies to was summarized.
/// </summary>
internal static class NifCensusKeyTags
{
    /// <summary>The probe's <c>UNIT_QUATERNION_TOL</c>: |q|^2 - 1, evaluated in double.</summary>
    public const double UnitQuaternionTolerance = 1e-4;

    /// <summary>The probe's <c>ANGLE_170_DEGREES</c>.</summary>
    public const double Angle170Degrees = 170.0;

    private const double RadiansToDegrees = 180.0 / Math.PI;
    private const long NoHandle16 = 0xFFFF;
    private const long NoHandle32 = 0xFFFFFFFF;

    private static readonly string[] TransformChannels = ["translation", "rotation", "scale"];

    /// <summary>True for the data types whose payload is one key group (the probe's NiFloatData family and NiVisData).</summary>
    /// <param name="type">A block type.</param>
    /// <returns>Whether the type stores one key group.</returns>
    public static bool IsSingleGroupType(string type)
    {
        return type is "NiFloatData" or "NiPosData" or "NiBoolData" or "NiColorData" or "NiVisData";
    }

    /// <summary>
    ///     The one key group of a single-group data block (<see cref="IsSingleGroupType" />): its <c>Data</c> KeyGroup, or for
    ///     NiVisData its Num Keys and byte keys as a LINEAR group, as the probe reads it; null when the fields are missing.
    /// </summary>
    /// <param name="data">A non-opaque single-group data block.</param>
    /// <returns>The group, or null.</returns>
    public static NifCensusKeyGroup? SingleGroup(NifCensusBlock data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (string.Equals(data.Type, "NiVisData", StringComparison.Ordinal))
        {
            if (data.Int("Num Keys") is not { } count)
            {
                return null;
            }

            NifCensusBlockFields.TryArray(data.Fields, "Keys", out var keys, out _);
            return new NifCensusKeyGroup(count, count > 0 ? 1 : null, keys, false);
        }

        return Group(data.Struct("Data"), false);
    }

    /// <summary>Tags every non-opaque block's key items (see the type summary).</summary>
    /// <param name="file">The NIF read.</param>
    public static void Tag(NifCensusFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        foreach (var block in file.Blocks)
        {
            if (block.IsOpaque)
            {
                continue;
            }

            foreach (var (channel, group) in Groups(block))
            {
                if (group.NumKeys > 0)
                {
                    KeyGroupItems(file.Tags, block.Type, channel, group);
                }
            }

            BsplineItems(file.Tags, block);
            ChannelStateItems(file, block);
            if (string.Equals(block.Type, "NiTextKeyExtraData", StringComparison.Ordinal))
            {
                TextItems(file.Tags, block);
            }
        }
    }

    /// <summary>The probe's channel state of one static value: <c>keyed+fallback</c>, <c>keyed</c>, <c>constant</c>,
    ///     <c>notDriven</c> or <c>mixed</c> (some components the #INV_FLT# sentinel -FLT_MAX, some not).</summary>
    /// <param name="keyed">Whether keys drive the channel.</param>
    /// <param name="components">The static value's components.</param>
    /// <returns>The state name.</returns>
    public static string ChannelState(bool keyed, IReadOnlyList<float> components)
    {
        ArgumentNullException.ThrowIfNull(components);
        var hits = components.Count(static v => v == -float.MaxValue);
        if (hits > 0 && hits < components.Count)
        {
            return "mixed";
        }

        var sentinel = hits == components.Count && components.Count > 0;
        return (keyed, sentinel) switch
        {
            (true, false) => "keyed+fallback",
            (true, true) => "keyed",
            (false, false) => "constant",
            _ => "notDriven"
        };
    }

    /// <summary>A KeyGroup struct as a group, or null when it is missing or carries no count.</summary>
    private static NifCensusKeyGroup? Group(JsonObject? group, bool quaternion)
    {
        if (group is null || NifCensusBlockFields.Int(group, "Num Keys") is not { } count)
        {
            return null;
        }

        NifCensusBlockFields.TryArray(group, "Keys", out var keys, out _);
        return new NifCensusKeyGroup(count, NifCensusBlockFields.Int(group, "Interpolation"), keys, quaternion);
    }

    /// <summary>The probe's <c>animation_groups</c>: (channel, group) for every key group of a data block.</summary>
    private static List<(string Channel, NifCensusKeyGroup Group)> Groups(NifCensusBlock block)
    {
        var groups = new List<(string, NifCensusKeyGroup)>();
        switch (block.Type)
        {
            case "NiTransformData":
            case "NiKeyframeData":
            {
                var count = block.Int("Num Rotation Keys") ?? 0;
                var type = block.Int("Rotation Type");
                if (count > 0 && type != 4)
                {
                    NifCensusBlockFields.TryArray(block.Fields, "Quaternion Keys", out var keys, out _);
                    groups.Add(("rotation", new NifCensusKeyGroup(count, type, keys, true)));
                }

                if (type == 4 && NifCensusBlockFields.TryArray(block.Fields, "XYZ Rotations", out var axes, out _) &&
                    axes is not null)
                {
                    for (var axis = 0; axis < axes.Count; axis++)
                    {
                        if (Group(axes[axis] as JsonObject, false) is { } group)
                        {
                            groups.Add((string.Create(CultureInfo.InvariantCulture, $"xyz{axis}"), group));
                        }
                    }
                }

                if (Group(block.Struct("Translations"), false) is { } translations)
                {
                    groups.Add(("translation", translations));
                }

                if (Group(block.Struct("Scales"), false) is { } scales)
                {
                    groups.Add(("scale", scales));
                }

                break;
            }
            case "NiUVData":
            {
                if (NifCensusBlockFields.TryArray(block.Fields, "UV Groups", out var uv, out _) && uv is not null)
                {
                    for (var k = 0; k < uv.Count; k++)
                    {
                        if (Group(uv[k] as JsonObject, false) is { } group)
                        {
                            groups.Add((string.Create(CultureInfo.InvariantCulture, $"uv{k}"), group));
                        }
                    }
                }

                break;
            }
            default:
            {
                if (IsSingleGroupType(block.Type) && SingleGroup(block) is { } group)
                {
                    groups.Add(("data", group));
                }

                break;
            }
        }

        return groups;
    }

    /// <summary>The probe's <c>_key_group_items</c> for one non-empty group.</summary>
    private static void KeyGroupItems(MeshCensusTagSet tags, string type, string channel, NifCensusKeyGroup group)
    {
        var name = channel.StartsWith("xyz", StringComparison.Ordinal) ? "xyz"
            : channel.StartsWith("uv", StringComparison.Ordinal) ? "uv"
            : channel;
        var keyType = group.KeyType ?? 0;
        tags.Add($"anim:key:{type}/{name}/{NifCensusVocabulary.KeyTypeName(keyType)}");
        var keys = group.Keys;
        if (keys is null || keys.Count == 0)
        {
            tags.MarkUndecidable("anim:key:negTime");
        }
        else if (NifCensusBlockFields.Float(keys[0], "Time") is { } first)
        {
            if (first < 0)
            {
                tags.Add("anim:key:negTime");
            }
        }
        else
        {
            tags.MarkUndecidable("anim:key:negTime");
        }

        if (keyType == 3)
        {
            tags.Add("anim:tbc:" + name);
            TbcItems(tags, name, keys);
        }

        if (keyType == 2 && !group.IsQuaternion && group.NumKeys >= 2)
        {
            QuadraticItems(tags, type, name, keys);
        }

        if (string.Equals(channel, "rotation", StringComparison.Ordinal))
        {
            QuaternionItems(tags, keys, keyType);
        }
    }

    /// <summary><c>anim:tbc:&lt;channel&gt;:cneb</c>: some key's second and third TBC floats (continuity, bias) differ.</summary>
    private static void TbcItems(MeshCensusTagSet tags, string name, JsonArray? keys)
    {
        if (keys is null)
        {
            tags.MarkUndecidable("anim:tbc:cneb");
            return;
        }

        foreach (var key in keys)
        {
            var tbc = NifCensusBlockFields.Struct(key, "TBC");
            if (NifCensusBlockFields.Float(tbc, "b") is not { } continuity ||
                NifCensusBlockFields.Float(tbc, "c") is not { } bias)
            {
                tags.MarkUndecidable("anim:tbc:cneb");
                return;
            }

            if (continuity != bias)
            {
                tags.Add($"anim:tbc:{name}:cneb");
                return;
            }
        }
    }

    /// <summary><c>anim:quad:&lt;block&gt;/&lt;channel&gt;:fneb</c>: some key's Forward differs from its Backward.</summary>
    private static void QuadraticItems(MeshCensusTagSet tags, string type, string name, JsonArray? keys)
    {
        if (keys is null)
        {
            tags.MarkUndecidable("anim:quad:fneb");
            return;
        }

        foreach (var key in keys)
        {
            if (!MeshCensusJson.TryGetMember(key, "Forward", out var forward) ||
                !MeshCensusJson.TryGetMember(key, "Backward", out var backward))
            {
                tags.MarkUndecidable("anim:quad:fneb");
                return;
            }

            if (ValuesDiffer(forward, backward) is not { } differ)
            {
                tags.MarkUndecidable("anim:quad:fneb");
                return;
            }

            if (differ)
            {
                tags.Add($"anim:quad:{type}/{name}:fneb");
                return;
            }
        }
    }

    /// <summary>
    ///     The quaternion items of the rotation group: <c>anim:quat:nonUnit</c> for a key with | |q|^2 - 1 | over 1e-4,
    ///     and for a LINEAR group <c>anim:quat:dotNeg</c> (adjacent keys with a negative dot) and <c>anim:quat:ge170</c>
    ///     (170 degrees or more apart), each with its <c>:unit</c> form when every key of the group is unit.
    /// </summary>
    private static void QuaternionItems(MeshCensusTagSet tags, JsonArray? keys, long keyType)
    {
        if (keys is null)
        {
            tags.MarkUndecidable("anim:quat");
            return;
        }

        var values = new List<double[]>(keys.Count);
        foreach (var key in keys)
        {
            var value = NifCensusBlockFields.Struct(key, "Value");
            if (NifCensusBlockFields.Float(value, "w") is not { } w || NifCensusBlockFields.Float(value, "x") is not { } x ||
                NifCensusBlockFields.Float(value, "y") is not { } y || NifCensusBlockFields.Float(value, "z") is not { } z)
            {
                tags.MarkUndecidable("anim:quat");
                return;
            }

            values.Add([w, x, y, z]);
        }

        var unit = true;
        foreach (var q in values)
        {
            var deviation = Math.Abs(0.0 + q[0] * q[0] + q[1] * q[1] + q[2] * q[2] + q[3] * q[3] - 1);
            if (deviation > UnitQuaternionTolerance)
            {
                tags.Add("anim:quat:nonUnit");
            }

            if (!(deviation <= UnitQuaternionTolerance))
            {
                unit = false;
            }
        }

        if (keyType != 1)
        {
            return;
        }

        for (var i = 1; i < values.Count; i++)
        {
            var a = values[i - 1];
            var c = values[i];
            var dot = 0.0 + a[0] * c[0] + a[1] * c[1] + a[2] * c[2] + a[3] * c[3];
            var angle = PairAngleDegrees(a, c, dot);
            if (dot < 0)
            {
                tags.Add("anim:quat:dotNeg");
                if (unit)
                {
                    tags.Add("anim:quat:dotNeg:unit");
                }
            }

            if (angle is { } degrees && degrees >= Angle170Degrees)
            {
                tags.Add("anim:quat:ge170");
                if (unit)
                {
                    tags.Add("anim:quat:ge170:unit");
                }
            }
        }
    }

    /// <summary>
    ///     The probe's <c>_pair_angle_degrees</c>: twice the arccosine of |dot| over the norms' product, the ratio clamped
    ///     to [-1, 1] the way Python's <c>min</c> and <c>max</c> clamp it (a NaN ratio reads 1); null for a zero product.
    /// </summary>
    private static double? PairAngleDegrees(double[] a, double[] c, double dot)
    {
        var norms = Math.Sqrt(0.0 + a[0] * a[0] + a[1] * a[1] + a[2] * a[2] + a[3] * a[3]) *
                    Math.Sqrt(0.0 + c[0] * c[0] + c[1] * c[1] + c[2] * c[2] + c[3] * c[3]);
        if (norms == 0)
        {
            return null;
        }

        var ratio = Math.Abs(dot) / norms;
        var low = ratio < 1.0 ? ratio : 1.0;
        var clamped = low > -1.0 ? low : -1.0;
        return 2 * Math.Acos(clamped) * RadiansToDegrees;
    }

    /// <summary>
    ///     Whether two stored key values differ the way Python's <c>!=</c> compares them (floats numerically, so a NaN
    ///     differs from everything; vectors element by element); null when either value cannot be read.
    /// </summary>
    private static bool? ValuesDiffer(JsonNode? first, JsonNode? second)
    {
        if (first is JsonObject left && second is JsonObject right)
        {
            if (left.Count != right.Count)
            {
                return true;
            }

            foreach (var (name, value) in left)
            {
                if (!right.TryGetPropertyValue(name, out var other))
                {
                    return true;
                }

                if (ValuesDiffer(value, other) is not { } differ)
                {
                    return null;
                }

                if (differ)
                {
                    return true;
                }
            }

            return false;
        }

        if (MeshCensusJson.TryGetInt64(first, out var a) && MeshCensusJson.TryGetInt64(second, out var b))
        {
            return a != b;
        }

        if (MeshCensusJson.TryGetSingle(first, out var x) && MeshCensusJson.TryGetSingle(second, out var y))
        {
            return x != y;
        }

        return null;
    }

    /// <summary>
    ///     <c>anim:bspline:&lt;type&gt;/&lt;channel&gt;/handle|absent</c> for the four B-spline interpolators the probe parses,
    ///     a handle of 0xFFFF or 0xFFFFFFFF being absent.
    /// </summary>
    private static void BsplineItems(MeshCensusTagSet tags, NifCensusBlock block)
    {
        (string Channel, string Field)[] handles = block.Type switch
        {
            "NiBSplineTransformInterpolator" or "NiBSplineCompTransformInterpolator" =>
                [("translation", "Translation Handle"), ("rotation", "Rotation Handle"), ("scale", "Scale Handle")],
            "NiBSplineCompFloatInterpolator" => [("float", "Handle")],
            "NiBSplineCompPoint3Interpolator" => [("position", "Handle")],
            _ => []
        };
        foreach (var (channel, field) in handles)
        {
            if (block.Int(field) is not { } handle)
            {
                tags.MarkUndecidable("anim:bspline");
                continue;
            }

            tags.Add($"anim:bspline:{block.Type}/{channel}/{(IsAbsentHandle(handle) ? "absent" : "handle")}");
        }
    }

    /// <summary>
    ///     <c>anim:state:&lt;type&gt;/&lt;channel&gt;/&lt;state&gt;</c> for the probe's transform interpolators: keyed by the
    ///     NiTransformData key counts (NiTransformInterpolator, BSRotAccumTransfInterpolator) or by a handle other than
    ///     0xFFFF and 0xFFFFFFFF (the two B-spline transform interpolators), against the static Transform value.
    /// </summary>
    private static void ChannelStateItems(NifCensusFile file, NifCensusBlock block)
    {
        bool[] keyed;
        switch (block.Type)
        {
            case "NiTransformInterpolator":
            case "BSRotAccumTransfInterpolator":
            {
                keyed = [false, false, false];
                var data = file.Block(block.Ref("Data"));
                if (data is not null && data.Type is "NiTransformData" or "NiKeyframeData")
                {
                    if (data.IsOpaque)
                    {
                        file.Tags.MarkUndecidable("anim:state");
                        return;
                    }

                    keyed = TransformKeyed(data);
                }

                break;
            }
            case "NiBSplineTransformInterpolator":
            case "NiBSplineCompTransformInterpolator":
            {
                keyed =
                [
                    block.Int("Translation Handle") is { } t && !IsAbsentHandle(t),
                    block.Int("Rotation Handle") is { } r && !IsAbsentHandle(r),
                    block.Int("Scale Handle") is { } s && !IsAbsentHandle(s)
                ];
                break;
            }
            default:
                return;
        }

        var transform = block.Struct("Transform");
        if (transform is null)
        {
            file.Tags.MarkUndecidable("anim:state");
            return;
        }

        for (var channel = 0; channel < TransformChannels.Length; channel++)
        {
            if (Components(transform, channel) is not { } components)
            {
                file.Tags.MarkUndecidable("anim:state");
                continue;
            }

            file.Tags.Add($"anim:state:{block.Type}/{TransformChannels[channel]}/{ChannelState(keyed[channel], components)}");
        }
    }

    /// <summary>Whether NiTransformData keys drive translation, rotation and scale (the probe's keyed-ness).</summary>
    private static bool[] TransformKeyed(NifCensusBlock data)
    {
        var rotationCount = data.Int("Num Rotation Keys") ?? 0;
        var rotationType = data.Int("Rotation Type");
        var rotation = rotationCount > 0 && rotationType != 4;
        if (rotationType == 4 && NifCensusBlockFields.TryArray(data.Fields, "XYZ Rotations", out var axes, out _) &&
            axes is not null)
        {
            rotation = axes.Any(static axis => (NifCensusBlockFields.Int(axis, "Num Keys") ?? 0) > 0);
        }

        return
        [
            (NifCensusBlockFields.Int(data.Struct("Translations"), "Num Keys") ?? 0) > 0,
            rotation,
            (NifCensusBlockFields.Int(data.Struct("Scales"), "Num Keys") ?? 0) > 0
        ];
    }

    /// <summary>The static value of one transform channel: Translation x, y, z; Rotation w, x, y, z; Scale.</summary>
    private static float[]? Components(JsonObject transform, int channel)
    {
        if (channel == 2)
        {
            return NifCensusBlockFields.Float(transform, "Scale") is { } scale ? [scale] : null;
        }

        var value = NifCensusBlockFields.Struct(transform, channel == 0 ? "Translation" : "Rotation");
        string[] names = channel == 0 ? ["x", "y", "z"] : ["w", "x", "y", "z"];
        var components = new float[names.Length];
        for (var i = 0; i < names.Length; i++)
        {
            if (NifCensusBlockFields.Float(value, names[i]) is not { } component)
            {
                return null;
            }

            components[i] = component;
        }

        return components;
    }

    /// <summary>
    ///     <c>anim:text:empty</c> (an empty or none value), <c>anim:text:twoEvents</c> (CR LF inside the value once its
    ///     trailing CR and LF characters are stripped) and otherwise <c>anim:text:crlf</c> (a value ending in CR LF).
    /// </summary>
    private static void TextItems(MeshCensusTagSet tags, NifCensusBlock block)
    {
        if (!NifCensusBlockFields.TryArray(block.Fields, "Text Keys", out var keys, out var summarized) ||
            keys is null)
        {
            if (summarized)
            {
                tags.MarkUndecidable("anim:text");
            }

            return;
        }

        foreach (var key in keys)
        {
            if (!NifCensusBlockFields.TryText(key, "Value", out var text))
            {
                tags.MarkUndecidable("anim:text");
                continue;
            }

            var value = text ?? string.Empty;
            if (value.Length == 0)
            {
                tags.Add("anim:text:empty");
            }

            if (value.TrimEnd('\r', '\n').Contains("\r\n", StringComparison.Ordinal))
            {
                tags.Add("anim:text:twoEvents");
            }
            else if (value.EndsWith("\r\n", StringComparison.Ordinal))
            {
                tags.Add("anim:text:crlf");
            }
        }
    }

    /// <summary>A B-spline handle meaning no channel data: 0xFFFF or 0xFFFFFFFF.</summary>
    private static bool IsAbsentHandle(long handle)
    {
        return handle is NoHandle16 or NoHandle32;
    }
}

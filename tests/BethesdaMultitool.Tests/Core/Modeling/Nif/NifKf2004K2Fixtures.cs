using System.Text;
using BethesdaMultitool.Tests.Helpers;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelAnimationReaderTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut-2 slice K2 fixtures: one little-endian 20.0.0.4 (user 11, BS 11) <c>.kf</c> per K2 scenario, each holding the
///     transform stream of <see cref="NifKf2004Fixtures.Build" /> plus a second controlled block over the K2 block types
///     the 686 Oblivion 20.0.0.4 <c>.kf</c> use, and its 20.2.0.7 twin (user 11, BS 34) with the same K2 block bodies, byte
///     for byte, at the same block indices. Every body is written field by field from nif.xml (never through the reader's
///     decoder), so the values the tests pin are the ones written here.
/// </summary>
/// <remarks>
///     <para>
///         Blocks of the 20.0.0.4 file: 0 NiControllerSequence <see cref="SequenceName" /> with two controlled blocks (0:
///         <see cref="NifKf2004Fixtures.TargetName" /> under NiTransformController, priority 7; 1: the scenario's target,
///         Controller Type and strings, priority 7), 1 NiTransformInterpolator (identity, Data 3), 2 NiStringPalette, 3
///         NiTransformData (one LINEAR rotation key, one LINEAR translation key), 4 NiTextKeyExtraData ('start' at 0, 'end'
///         at 1), then the scenario's blocks from <see cref="K2InterpolatorBlock" /> on, and a one-root footer. The twin
///         keeps the same order, the NiStringPalette included (unreferenced at 20.2.0.7, whose sequence names its strings
///         through the header string table), so every K2 block and every ref inside it has the same index in both files.
///     </para>
///     <para>
///         Scenarios (<see cref="Scenarios" />), each with the type pair the corpus census measured
///         (TestOutput/cut2-nif-k2-20261003/receipts/k2_measure.json):
///     </para>
///     <list type="bullet">
///         <item><see cref="FloatMorph" />: NiFloatInterpolator + NiFloatData (two QUADRATIC keys) under NiGeomMorpherController on 'Box'.</item>
///         <item><see cref="BoolVisibility" />: NiBoolInterpolator + NiBoolData (two CONST keys) under NiVisController on 'Bip01 Pelvis'.</item>
///         <item><see cref="Point3Color" />: NiPoint3Interpolator + NiPosData (two QUADRATIC keys) under NiMaterialColorController SELF_ILLUM on 'Box'.</item>
///         <item><see cref="BsplineFloatEmitter" />: NiBSplineCompFloatInterpolator + NiBSplineData (four compact points) + NiBSplineBasisData under NiPSysEmitterInitialRadiusCtlr on 'Box'.</item>
///         <item><see cref="BsplineTransform" />: NiBSplineTransformInterpolator + NiBSplineData (four float translation points) + NiBSplineBasisData under NiTransformController on 'Bip01 Pelvis'.</item>
///     </list>
///     <para>
///         The targets are nodes of <see cref="NifKf2004Fixtures.BuildSkeleton" /> ('Box' is its placed NiTriStrips), so
///         every K2 controlled block binds its target and the classification is the controller kind's alone.
///     </para>
/// </remarks>
internal static class NifKf2004K2Fixtures
{
    /// <summary>NiFloatInterpolator and NiFloatData driving a morph weight.</summary>
    public const string FloatMorph = "float-morph";

    /// <summary>NiBoolInterpolator and NiBoolData driving a node's visibility.</summary>
    public const string BoolVisibility = "bool-visibility";

    /// <summary>NiPoint3Interpolator and NiPosData driving a material color.</summary>
    public const string Point3Color = "point3-color";

    /// <summary>NiBSplineCompFloatInterpolator (with its B-spline data and basis) driving a particle emitter.</summary>
    public const string BsplineFloatEmitter = "bspline-float-emitter";

    /// <summary>NiBSplineTransformInterpolator (with its B-spline data and basis) driving a node transform.</summary>
    public const string BsplineTransform = "bspline-transform";

    /// <summary>The sequence block's name.</summary>
    public const string SequenceName = "IdleK2";

    /// <summary>The block index of the scenario's interpolator in both files.</summary>
    public const int K2InterpolatorBlock = 5;

    /// <summary>The block index of the scenario's key data or B-spline data in both files.</summary>
    public const int K2DataBlock = 6;

    /// <summary>The block index of a B-spline scenario's NiBSplineBasisData in both files.</summary>
    public const int K2BasisBlock = 7;

    /// <summary>The #INV_FLT# bits (-FLT_MAX): a static value an animation key or curve stands in for.</summary>
    public const uint InvalidFloatBits = 0xFF7FFFFF;

    /// <summary>The NiBoolInterpolator Value stored (2: no value, nif.xml's default; the keys carry the value).</summary>
    public const byte BoolInterpolatorValue = 2;

    /// <summary>NiBSplineCompFloatInterpolator Float Offset.</summary>
    public const float FloatOffset = 0.5f;

    /// <summary>NiBSplineCompFloatInterpolator Float Half Range.</summary>
    public const float FloatHalfRange = 0.25f;

    /// <summary>Num Control Points of both B-spline scenarios' NiBSplineBasisData.</summary>
    public const uint ControlPointCount = 4;

    /// <summary>The five scenarios, in the order the theories list them.</summary>
    public static readonly string[] Scenarios =
        [FloatMorph, BoolVisibility, Point3Color, BsplineFloatEmitter, BsplineTransform];

    /// <summary>NiFloatData's two QUADRATIC keys: time, value, forward and backward tangents.</summary>
    public static readonly (float Time, float Value, float Forward, float Backward)[] FloatKeys =
        [(0f, 0.25f, 0.5f, -0.5f), (1f, 0.75f, 0.125f, 1.5f)];

    /// <summary>NiBoolData's two CONST keys: time and the byte value.</summary>
    public static readonly (float Time, byte Value)[] BoolKeys = [(0f, (byte)1), (0.5f, (byte)0)];

    /// <summary>NiPoint3Interpolator's static Value (x, y, z).</summary>
    public static readonly float[] Point3Value = [0.25f, 0.5f, 0.75f];

    /// <summary>NiPosData's two QUADRATIC keys: time, then value, forward and backward as x, y, z.</summary>
    public static readonly (float Time, float[] Value, float[] Forward, float[] Backward)[] PosKeys =
    [
        (0f, new[] { 1f, 0f, 0f }, new[] { 0f, 1f, 0f }, new[] { 0f, 0f, 1f }),
        (2f, new[] { 0.5f, 0.25f, 0.125f }, new[] { 1f, 1f, 1f }, new[] { -1f, -1f, -1f })
    ];

    /// <summary>The compact control points of the float B-spline (signed shorts, scaled by SHRT_MAX).</summary>
    public static readonly short[] CompactControlPoints = [-32767, 0, 16384, 32767];

    /// <summary>The float control points of the transform B-spline's translation channel: four points of x, y, z.</summary>
    public static readonly float[] TranslationControlPoints = [0f, 0f, 0f, 1f, 0f, 0f, 2f, 0.5f, 0f, 3f, 1f, 0.25f];

    /// <summary>The block types of a scenario's K2 blocks, from <see cref="K2InterpolatorBlock" /> on.</summary>
    public static string[] K2BlockTypes(string scenario)
    {
        return scenario switch
        {
            FloatMorph => ["NiFloatInterpolator", "NiFloatData"],
            BoolVisibility => ["NiBoolInterpolator", "NiBoolData"],
            Point3Color => ["NiPoint3Interpolator", "NiPosData"],
            BsplineFloatEmitter => ["NiBSplineCompFloatInterpolator", "NiBSplineData", "NiBSplineBasisData"],
            BsplineTransform => ["NiBSplineTransformInterpolator", "NiBSplineData", "NiBSplineBasisData"],
            _ => throw new ArgumentOutOfRangeException(nameof(scenario), scenario, "Not a K2 scenario.")
        };
    }

    /// <summary>
    ///     The second controlled block's five strings: target (Node Name), Property Type, Controller Type, Controller ID and
    ///     Interpolator ID; null stores the empty sentinel.
    /// </summary>
    public static (string Target, string? PropertyType, string ControllerType, string? ControllerId,
        string? InterpolatorId) Strings(string scenario)
    {
        return scenario switch
        {
            FloatMorph => ("Box", null, "NiGeomMorpherController", null, "Blink"),
            BoolVisibility => ("Bip01 Pelvis", null, "NiVisController", null, null),
            Point3Color => ("Box", "NiMaterialProperty", "NiMaterialColorController", "SELF_ILLUM", null),
            BsplineFloatEmitter => ("Box", null, "NiPSysEmitterInitialRadiusCtlr", "NiPSysMeshEmitter:0", null),
            BsplineTransform => ("Bip01 Pelvis", null, NifKf2004Fixtures.TransformControllerType, null, null),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario), scenario, "Not a K2 scenario.")
        };
    }

    /// <summary>The block types of the whole 20.0.0.4 file (and of its twin), in block order.</summary>
    public static string[] BlockTypes(string scenario)
    {
        return
        [
            "NiControllerSequence", "NiTransformInterpolator", "NiStringPalette", "NiTransformData",
            "NiTextKeyExtraData", .. K2BlockTypes(scenario)
        ];
    }

    /// <summary>Builds the 20.0.0.4 <c>.kf</c> of a scenario.</summary>
    public static byte[] Build(string scenario)
    {
        return Build(scenario, out _);
    }

    /// <summary>
    ///     Builds the 20.0.0.4 <c>.kf</c> of a scenario and reports every block's byte length as written, the size the legacy
    ///     measure walk must find (the header stores none).
    /// </summary>
    /// <param name="scenario">One of <see cref="Scenarios" />.</param>
    /// <param name="blockSizes">The written length of every block, in block order.</param>
    /// <returns>The file.</returns>
    public static byte[] Build(string scenario, out int[] blockSizes)
    {
        var types = BlockTypes(scenario);
        var distinct = types.Distinct(StringComparer.Ordinal).ToArray();
        var palette = Palette(scenario, out var offsets);
        var bodies = new List<byte[]>
        {
            LegacySequence(scenario, offsets),
            TransformInterpolatorBody(),
            Body(w =>
            {
                w.Write((uint)palette.Length);
                w.Write(palette);
                w.Write((uint)palette.Length);
            }),
            TransformDataBody(),
            Body(w =>
            {
                WriteSizedString(w, ""); // NiExtraData Name
                w.Write(2u); // Num Text Keys
                w.Write(0f);
                WriteSizedString(w, "start");
                w.Write(1f);
                WriteSizedString(w, "end");
            })
        };
        bodies.AddRange(K2Bodies(scenario));
        blockSizes = bodies.Select(static body => body.Length).ToArray();

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.Latin1, leaveOpen: true);
        writer.Write(Encoding.ASCII.GetBytes("Gamebryo File Format, Version 20.0.0.4\n"));
        writer.Write(0x14000004u);
        writer.Write((byte)1); // little-endian
        writer.Write(11u); // User Version
        writer.Write((uint)types.Length); // Num Blocks
        writer.Write(11u); // BSStreamHeader BS Version
        WriteExportString(writer, "bmt");
        WriteExportString(writer, ""); // Process Script (BS < 131)
        WriteExportString(writer, ""); // Export Script
        writer.Write((ushort)distinct.Length);
        foreach (var type in distinct)
        {
            WriteSizedString(writer, type);
        }

        foreach (var type in types)
        {
            writer.Write((ushort)Array.IndexOf(distinct, type)); // Block Type Index
        }

        writer.Write(0u); // Num Groups; no Block Size array, no string table before 20.2.0.5 and 20.1.0.1
        foreach (var body in bodies)
        {
            writer.Write(body);
        }

        writer.Write(1u); // Num Roots
        writer.Write(0); // the sequence
        writer.Flush();
        return stream.ToArray();
    }

    /// <summary>
    ///     The 20.2.0.7 twin (user 11, BS 34): the same blocks in the same order, the sequence and the text keys naming their
    ///     strings through the header string table, the NiStringPalette kept unreferenced so the indices match, and the
    ///     scenario's K2 bodies byte for byte the 20.0.0.4 file's (nif.xml gives each the same layout at both versions).
    /// </summary>
    public static byte[] BuildTwin(string scenario)
    {
        var (target, propertyType, controllerType, controllerId, interpolatorId) = Strings(scenario);
        var builder = new NifTestFileBuilder(false, Bs);
        var name = builder.AddString(SequenceName);
        var root = builder.AddString(NifKf2004Fixtures.TargetName);
        var transform = builder.AddString(NifKf2004Fixtures.TransformControllerType);
        var start = builder.AddString("start");
        var end = builder.AddString("end");
        var k2Target = builder.AddString(target);
        var k2Type = builder.AddString(controllerType);
        var k2Property = propertyType is null ? -1 : builder.AddString(propertyType);
        var k2Id = controllerId is null ? -1 : builder.AddString(controllerId);
        var k2Interpolator = interpolatorId is null ? -1 : builder.AddString(interpolatorId);
        var palette = Palette(scenario, out _);
        Add(builder, 0, "NiControllerSequence", Sequence(name,
            [
                Controlled(1, root, transform, 7),
                Controlled(K2InterpolatorBlock, k2Target, k2Type, 7, propertyType: k2Property, controllerId: k2Id,
                    interpolatorId: k2Interpolator)
            ],
            textKeys: 4, accumRoot: root));
        Add(builder, 1, "NiTransformInterpolator", w => w.Bytes(TransformInterpolatorBody()));
        Add(builder, 2, "NiStringPalette", w => w.U32((uint)palette.Length).Bytes(palette).U32((uint)palette.Length));
        Add(builder, 3, "NiTransformData", w => w.Bytes(TransformDataBody()));
        Add(builder, 4, "NiTextKeyExtraData", TextKeys((0f, start), (1f, end)));
        var bodies = K2Bodies(scenario);
        var types = K2BlockTypes(scenario);
        for (var k = 0; k < bodies.Count; k++)
        {
            var body = bodies[k];
            Add(builder, K2InterpolatorBlock + k, types[k], w => w.Bytes(body));
        }

        return builder.Build();
    }

    /// <summary>
    ///     The scenario's K2 block bodies, little-endian, from <see cref="K2InterpolatorBlock" /> on; identical at 20.0.0.4 and
    ///     20.2.0.7 (nif.xml: the interpolators 8855-8921 and 9019-9033, the B-splines 10378-10485, the key data 10365,
    ///     10697 and 11473 over KeyGroup and Key, 6401-6435; NiQuatTransform's TRS Valid flags end at 10.1.0.109, 6838).
    /// </summary>
    public static IReadOnlyList<byte[]> K2Bodies(string scenario)
    {
        return scenario switch
        {
            FloatMorph =>
            [
                Body(w =>
                {
                    w.Write(InvalidFloatBits); // Value: #INV_FLT#, the keys carry the weight
                    w.Write(K2DataBlock); // Data
                }),
                Body(w =>
                {
                    w.Write((uint)FloatKeys.Length); // Num Keys
                    w.Write(2u); // Interpolation QUADRATIC_KEY
                    foreach (var (time, value, forward, backward) in FloatKeys)
                    {
                        w.Write(time);
                        w.Write(value);
                        w.Write(forward);
                        w.Write(backward);
                    }
                })
            ],
            BoolVisibility =>
            [
                Body(w =>
                {
                    w.Write(BoolInterpolatorValue); // Value (bool, one byte since 4.1.0.1)
                    w.Write(K2DataBlock); // Data
                }),
                Body(w =>
                {
                    w.Write((uint)BoolKeys.Length); // Num Keys
                    w.Write(5u); // Interpolation CONST_KEY
                    foreach (var (time, value) in BoolKeys)
                    {
                        w.Write(time);
                        w.Write(value);
                    }
                })
            ],
            Point3Color =>
            [
                Body(w =>
                {
                    foreach (var component in Point3Value)
                    {
                        w.Write(component); // Value x, y, z
                    }

                    w.Write(K2DataBlock); // Data
                }),
                Body(w =>
                {
                    w.Write((uint)PosKeys.Length); // Num Keys
                    w.Write(2u); // Interpolation QUADRATIC_KEY
                    foreach (var (time, value, forward, backward) in PosKeys)
                    {
                        w.Write(time);
                        foreach (var component in value.Concat(forward).Concat(backward))
                        {
                            w.Write(component);
                        }
                    }
                })
            ],
            BsplineFloatEmitter =>
            [
                Body(w =>
                {
                    WriteBsplineBase(w);
                    w.Write(InvalidFloatBits); // Value: #INV_FLT#, the curve carries the value
                    w.Write(0u); // Handle
                    w.Write(FloatOffset); // Float Offset
                    w.Write(FloatHalfRange); // Float Half Range
                }),
                Body(w =>
                {
                    w.Write(0u); // Num Float Control Points
                    w.Write((uint)CompactControlPoints.Length); // Num Compact Control Points
                    foreach (var point in CompactControlPoints)
                    {
                        w.Write(point);
                    }
                }),
                Body(w => w.Write(ControlPointCount))
            ],
            BsplineTransform =>
            [
                Body(w =>
                {
                    WriteBsplineBase(w);
                    w.Write(InvalidFloatBits);
                    w.Write(InvalidFloatBits);
                    w.Write(InvalidFloatBits); // Translation: #INV_FLT#, the curve carries it
                    w.Write(1f);
                    w.Write(0f);
                    w.Write(0f);
                    w.Write(0f); // Rotation w, x, y, z: identity, no curve
                    w.Write(1f); // Scale, no curve
                    w.Write(0u); // Translation Handle
                    w.Write(0xFFFFu); // Rotation Handle: none
                    w.Write(0xFFFFu); // Scale Handle: none
                }),
                Body(w =>
                {
                    w.Write((uint)TranslationControlPoints.Length); // Num Float Control Points
                    foreach (var point in TranslationControlPoints)
                    {
                        w.Write(point);
                    }

                    w.Write(0u); // Num Compact Control Points
                }),
                Body(w => w.Write(ControlPointCount))
            ],
            _ => throw new ArgumentOutOfRangeException(nameof(scenario), scenario, "Not a K2 scenario.")
        };
    }

    /// <summary>
    ///     The NiStringPalette text: 'Bip01', 'NiTransformController', then the scenario's new strings in first-seen order,
    ///     each NUL-terminated, with the offset of every string.
    /// </summary>
    private static byte[] Palette(string scenario, out Dictionary<string, uint> offsets)
    {
        var (target, propertyType, controllerType, controllerId, interpolatorId) = Strings(scenario);
        offsets = new Dictionary<string, uint>(StringComparer.Ordinal);
        var text = new StringBuilder();
        foreach (var entry in new[]
                 {
                     NifKf2004Fixtures.TargetName, NifKf2004Fixtures.TransformControllerType, target, propertyType,
                     controllerType, controllerId, interpolatorId
                 })
        {
            if (entry is null || offsets.ContainsKey(entry))
            {
                continue;
            }

            offsets[entry] = (uint)text.Length;
            text.Append(entry).Append('\0');
        }

        return Encoding.ASCII.GetBytes(text.ToString());
    }

    /// <summary>
    ///     The NiControllerSequence at 20.0.0.4 (nif.xml NiSequence 10582-10612, NiControllerSequence 10614-10651,
    ///     ControlledBlock 6177-6260): inline Name, the two 33-byte palette-form controlled blocks, then the tail.
    /// </summary>
    private static byte[] LegacySequence(string scenario, IReadOnlyDictionary<string, uint> offsets)
    {
        var (target, propertyType, controllerType, controllerId, interpolatorId) = Strings(scenario);
        return Body(w =>
        {
            WriteSizedString(w, SequenceName);
            w.Write(2u); // Num Controlled Blocks
            w.Write(1u); // Array Grow By
            WriteControlledBlock(w, 1, offsets[NifKf2004Fixtures.TargetName], null,
                offsets[NifKf2004Fixtures.TransformControllerType], null, null);
            WriteControlledBlock(w, K2InterpolatorBlock, offsets[target], Offset(offsets, propertyType),
                offsets[controllerType], Offset(offsets, controllerId), Offset(offsets, interpolatorId));
            w.Write(1f); // Weight
            w.Write(4); // Text Keys
            w.Write(2u); // Cycle Type CYCLE_CLAMP
            w.Write(1f); // Frequency
            w.Write(0f); // Start Time
            w.Write(1f); // Stop Time
            w.Write(-1); // Manager
            WriteSizedString(w, NifKf2004Fixtures.TargetName); // Accum Root Name (inline at 20.0.0.4)
            w.Write(2); // String Palette (since 10.1.0.113 until 20.1.0.0)
        });
    }

    /// <summary>One ControlledBlock at 20.0.0.4: Interpolator, Controller, Priority, String Palette, five StringOffsets.</summary>
    private static void WriteControlledBlock(BinaryWriter w, int interpolator, uint node, uint? propertyType,
        uint controllerType, uint? controllerId, uint? interpolatorId)
    {
        w.Write(interpolator);
        w.Write(-1); // Controller
        w.Write((byte)7); // Priority (vercond #BSSTREAM#)
        w.Write(2); // String Palette
        w.Write(node);
        w.Write(propertyType ?? 0xFFFFFFFFu);
        w.Write(controllerType);
        w.Write(controllerId ?? 0xFFFFFFFFu);
        w.Write(interpolatorId ?? 0xFFFFFFFFu);
    }

    private static uint? Offset(IReadOnlyDictionary<string, uint> offsets, string? entry)
    {
        return entry is null ? null : offsets[entry];
    }

    /// <summary>NiTransformInterpolator: the identity NiQuatTransform (no TRS Valid after 10.1.0.109) and Data 3.</summary>
    private static byte[] TransformInterpolatorBody()
    {
        return Body(w =>
        {
            w.Write(0f);
            w.Write(0f);
            w.Write(0f); // Translation
            w.Write(1f);
            w.Write(0f);
            w.Write(0f);
            w.Write(0f); // Rotation (w, x, y, z)
            w.Write(1f); // Scale
            w.Write(3); // Data
        });
    }

    /// <summary>NiTransformData: one LINEAR rotation key, one LINEAR translation key (2, 3, 4), no scale keys.</summary>
    private static byte[] TransformDataBody()
    {
        return Body(w =>
        {
            w.Write(1u); // Num Rotation Keys
            w.Write(1u); // Rotation Type LINEAR_KEY
            w.Write(0f);
            w.Write(1f);
            w.Write(0f);
            w.Write(0f);
            w.Write(0f); // QuatKey time, w, x, y, z
            w.Write(1u); // Translations.Num Keys
            w.Write(1u); // LINEAR_KEY
            w.Write(0f);
            w.Write(2f);
            w.Write(3f);
            w.Write(4f);
            w.Write(0u); // Scales.Num Keys
        });
    }

    /// <summary>NiBSplineInterpolator (nif.xml 9019-9033): Start Time 0, Stop Time 1, Spline Data, Basis Data.</summary>
    private static void WriteBsplineBase(BinaryWriter w)
    {
        w.Write(0f);
        w.Write(1f);
        w.Write(K2DataBlock);
        w.Write(K2BasisBlock);
    }

    private static byte[] Body(Action<BinaryWriter> write)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.Latin1, leaveOpen: true);
        write(writer);
        writer.Flush();
        return stream.ToArray();
    }

    private static void WriteSizedString(BinaryWriter writer, string value)
    {
        var bytes = Encoding.ASCII.GetBytes(value);
        writer.Write((uint)bytes.Length);
        writer.Write(bytes);
    }

    private static void WriteExportString(BinaryWriter writer, string value)
    {
        var bytes = Encoding.ASCII.GetBytes(value + "\0");
        writer.Write((byte)bytes.Length);
        writer.Write(bytes);
    }
}

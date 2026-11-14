// SPDX-License-Identifier: MIT
// Serialized layouts reference serde-hkx, copyright (c) 2024 SARDONYX.
// See repository THIRD_PARTY_LICENSES for pinned source references and the MIT notice.
using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Reads packfile v8, hk_2010.2.0-r1, little-endian 32-bit layouts and 64-bit animation/skeleton layouts.</summary>
internal static class Havok2010PackfileReader
{
    /// <summary>Copies and structurally decodes the supported packfile without sampling or binding inference.</summary>
    /// <param name="bytes">Complete encoded packfile; returned storage does not alias this span.</param>
    /// <param name="cancellationToken">Cancellation checked before copying and during section, fixup and array traversal.</param>
    /// <returns>Immutable original storage and typed objects from validated known layouts.</returns>
    /// <exception cref="InvalidDataException">A range, fixup, string or structural invariant is malformed, or decoded expansion exceeds the supported budget.</exception>
    /// <exception cref="NotSupportedException">The profile, known class signature or external symbol tables are unsupported.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public static Havok2010Packfile Read(ReadOnlySpan<byte> bytes, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return new Reader(bytes.ToArray(), cancellationToken).Read();
    }

    /// <summary>One-call state over a private input copy; no pointers are written into the payload.</summary>
    /// <param name="bytes">Exclusively owned source copy.</param>
    /// <param name="cancellationToken">Cancellation propagated through bounded traversals.</param>
    private sealed class Reader(byte[] bytes, CancellationToken cancellationToken)
    {
        private static readonly UTF8Encoding StrictUtf8 = new(false, true);
        private readonly List<Havok2010Section> sections = new();
        private readonly Dictionary<Havok2010Address, Havok2010Address> fixups = new();
        private readonly Dictionary<Havok2010Address, Havok2010Object> objects = new();
        private int pointerSize;
        // Bound repeated expansion of aliased arrays/strings independently of their individually valid extents.
        // Small files receive 1 MiB; larger files receive eight times their encoded size, capped at 64 MiB.
        private long remainingDecodedBytes = Math.Min(64L * 1024 * 1024,
            Math.Max(1024L * 1024, (long)bytes.Length * 8));

        /// <summary>Validates file structure before decoding recognized objects and retaining unknown identities.</summary>
        public Havok2010Packfile Read()
        {
            RequireFileRange(0, 64);
            if (U32(0) != 0x57e0e057 || U32(4) != 0x10c0c010)
            {
                throw Invalid("Missing Havok packfile magic.");
            }

            if (U32(12) != 8 || bytes[16] is not (4 or 8) ||
                !bytes.AsSpan(17, 3).SequenceEqual(new byte[] { 1, 0, 1 }) ||
                ReadString(40, 56) != "hk_2010.2.0-r1")
            {
                throw new NotSupportedException("Only Havok 2010.2 packfile v8, little-endian layouts 04 01 00 01 and 08 01 00 01 are supported.");
            }
            pointerSize = bytes[16];

            var sectionCount = Nonnegative(I32(20), "section count");
            RequireFileRange(64, (long)sectionCount * 48);
            var headersEnd = 64L + (long)sectionCount * 48;
            for (var index = 0; index < sectionCount; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var header = 64 + index * 48;
                var tag = ReadString(header, header + 19);
                var start = Size(U32(header + 20));
                var local = Size(U32(header + 24));
                var global = Size(U32(header + 28));
                var virtualOffset = Size(U32(header + 32));
                var exports = Size(U32(header + 36));
                var imports = Size(U32(header + 40));
                var end = Size(U32(header + 44));
                if (start < headersEnd || local > global || global > virtualOffset ||
                    virtualOffset > exports || exports > imports || imports > end)
                {
                    throw Invalid("Section bounds are unordered or overlap the headers.");
                }

                RequireFileRange(start, end);
                // External symbol resolution is outside this deliberately narrow file-only reader.
                if (exports != imports || imports != end)
                {
                    throw new NotSupportedException("Havok external imports/exports are not supported.");
                }

                sections.Add(new Havok2010Section(tag, start, local, global, virtualOffset, exports, imports, end));
            }

            ValidateSectionOverlap();

            for (var index = 0; index < sections.Count; index++)
            {
                ReadFixupTable(index, sections[index].DataLength, sections[index].GlobalFixupsOffset, 8, false);
                ReadFixupTable(index, sections[index].GlobalFixupsOffset, sections[index].VirtualFixupsOffset, 12, false);
                ReadFixupTable(index, sections[index].VirtualFixupsOffset, sections[index].ExportsOffset, 12, true);
            }

            var root = new Havok2010Address(Size(U32(24)), Size(U32(28)));
            var rootObject = RequireObject(root);
            var rootClass = ReadClass(new Havok2010Address(Size(U32(32)), Size(U32(36))));
            if (rootObject.ClassName != rootClass.Name || rootObject.Signature != rootClass.Signature)
            {
                throw Invalid("Root header class disagrees with the virtual fixup.");
            }

            RequireClass(rootObject, "hkRootLevelContainer", 0x2772c11e, Layout(12, 16));
            var variants = ReadArray(root, Layout(12, 24), address => new Havok2010NamedVariant(
                StringPointer(address), StringPointer(Add(address, pointerSize)),
                ObjectPointer(Add(address, 2 * pointerSize))));
            var containers = ImmutableArray.CreateBuilder<Havok2010AnimationContainer>();
            var animations = ImmutableArray.CreateBuilder<Havok2010SplineAnimation>();
            var bindings = ImmutableArray.CreateBuilder<Havok2010AnimationBinding>();
            var skeletons = ImmutableArray.CreateBuilder<Havok2010Skeleton>();
            var projects = ImmutableArray.CreateBuilder<Havok2010ProjectData>();
            var projectStrings = ImmutableArray.CreateBuilder<Havok2010ProjectStringData>();
            var characters = ImmutableArray.CreateBuilder<Havok2010CharacterData>();
            var characterStrings = ImmutableArray.CreateBuilder<Havok2010CharacterStringData>();
            var blenders = ImmutableArray.CreateBuilder<Havok2010BlenderGenerator>();
            var blenderChildren = ImmutableArray.CreateBuilder<Havok2010BlenderGeneratorChild>();
            var boneWeights = ImmutableArray.CreateBuilder<Havok2010BoneWeightArray>();
            var clips = ImmutableArray.CreateBuilder<Havok2010ClipGenerator>();
            var clipTriggerArrays = ImmutableArray.CreateBuilder<Havok2010ClipTriggerArray>();
            var graphStrings = ImmutableArray.CreateBuilder<Havok2010BehaviorGraphStringData>();
            var modifierGenerators = ImmutableArray.CreateBuilder<Havok2010ModifierGenerator>();
            var expressionModifiers = ImmutableArray.CreateBuilder<Havok2010EvaluateExpressionModifier>();
            var expressionArrays = ImmutableArray.CreateBuilder<Havok2010ExpressionDataArray>();
            var behaviorReferences = ImmutableArray.CreateBuilder<Havok2010BehaviorReferenceGenerator>();
            var variableBindingSets = ImmutableArray.CreateBuilder<Havok2010VariableBindingSet>();
            var graphs = ImmutableArray.CreateBuilder<Havok2010BehaviorGraph>();
            var graphData = ImmutableArray.CreateBuilder<Havok2010BehaviorGraphData>();
            var valueSets = ImmutableArray.CreateBuilder<Havok2010VariableValueSet>();
            var stateMachines = ImmutableArray.CreateBuilder<Havok2010StateMachine>();
            var states = ImmutableArray.CreateBuilder<Havok2010StateMachineStateInfo>();
            var selectors = ImmutableArray.CreateBuilder<Havok2010ManualSelectorGenerator>();
            var offsets = ImmutableArray.CreateBuilder<Havok2010OffsetAnimationGenerator>();
            var boneSwitches = ImmutableArray.CreateBuilder<Havok2010BoneSwitchGenerator>();
            var boneSwitchChildren = ImmutableArray.CreateBuilder<Havok2010BoneSwitchGeneratorBoneData>();
            var modifierLists = ImmutableArray.CreateBuilder<Havok2010ModifierList>();
            foreach (var item in objects.Values)
            {
                cancellationToken.ThrowIfCancellationRequested();
                // Only the independently referenced animation/skeleton layouts below admit x64.
                // Do not decode behavior objects at the original Skyrim executable's x86 offsets.
                if (pointerSize == 8 && (item.ClassName.StartsWith("hkb", StringComparison.Ordinal) ||
                    item.ClassName.StartsWith("BS", StringComparison.Ordinal)))
                {
                    throw new NotSupportedException($"64-bit Havok behavior layout is not supported: {item.ClassName}.");
                }
                switch (item.ClassName)
                {
                    // Original Skyrim PC 2010.2 reflection layouts: TESV.exe SHA-256
                    // 311e71737b597ddc02a8d26d83bb5b0b2896c9041a69f580e1b4de875c4bb8bd,
                    // hkbProjectData/ClassStringData constructors 0130B070/0130B0E0 and
                    // hkbCharacterData/CharacterStringData 01307E20/01307F10. Signatures
                    // are independently retained in the original animation BSA class tables.
                    case "hkbProjectData":
                        RequireClass(item, item.ClassName, 0x13a39ba7, 0x30);
                        projects.Add(new(item.Address, ObjectPointer(Add(item.Address, 0x20))));
                        break;
                    case "hkbProjectStringData":
                        RequireClass(item, item.ClassName, 0x076ad60a, 0x4c);
                        projectStrings.Add(new(item.Address,
                            ReadArray(Add(item.Address, 0x08), 4, StringPointer),
                            ReadArray(Add(item.Address, 0x14), 4, StringPointer),
                            ReadArray(Add(item.Address, 0x20), 4, StringPointer),
                            ReadArray(Add(item.Address, 0x2c), 4, StringPointer),
                            StringPointer(Add(item.Address, 0x38)), StringPointer(Add(item.Address, 0x3c)),
                            StringPointer(Add(item.Address, 0x40)), StringPointer(Add(item.Address, 0x44)),
                            StringPointer(Add(item.Address, 0x48))));
                        break;
                    case "hkbCharacterData":
                        RequireClass(item, item.ClassName, 0x300d6808, 0x90);
                        characters.Add(new(item.Address, ObjectPointer(Add(item.Address, 0x74)))
                        {
                            CharacterPropertyInfos = ReadArray(Add(item.Address, 0x50), 6, ReadVariableInfo),
                            CharacterPropertyValues = ObjectPointer(Add(item.Address, 0x68))
                        });
                        break;
                    case "hkbCharacterStringData":
                        RequireClass(item, item.ClassName, 0x655b42bc, 0x84);
                        characterStrings.Add(new(item.Address,
                            ReadArray(Add(item.Address, 0x20), 4, StringPointer),
                            ReadArray(Add(item.Address, 0x2c), 4, StringPointer),
                            StringPointer(Add(item.Address, 0x74)), StringPointer(Add(item.Address, 0x78)),
                            StringPointer(Add(item.Address, 0x7c)), StringPointer(Add(item.Address, 0x80)))
                        {
                            CharacterPropertyNames = ReadArray(Add(item.Address, 0x38), 4, StringPointer),
                            RetargetingSkeletonMapperFilenames = ReadArray(Add(item.Address, 0x44), 4, StringPointer)
                        });
                        break;
                    case "hkaAnimationContainer":
                        RequireClass(item, item.ClassName, 0x8dc20333, Layout(68, 96));
                        containers.Add(new Havok2010AnimationContainer(item.Address,
                            PointerArray(Add(item.Address, Layout(8, 16))), PointerArray(Add(item.Address, Layout(20, 32))),
                            PointerArray(Add(item.Address, Layout(32, 48))), PointerArray(Add(item.Address, Layout(44, 64))),
                            PointerArray(Add(item.Address, Layout(56, 80)))));
                        break;
                    // Original Skyrim PC 2010.2 graph layouts, with class signatures retained
                    // in the authored MT_Behavior.hkx. Storage decoding does not admit an
                    // automatic neutral state or infer semantics from generator/clip names.
                    // Startup class extents are declared by TESV hkClass constructors
                    // 01307A60/01307AE0/0130BFA0/0130B910/0130B810/01308BF0/
                    // 01306C20/0130A370; signatures also occur in original 0_Master.hkx.
                    case "hkbBehaviorGraph":
                        RequireClass(item, item.ClassName, 0xb1218f86, 0xb0);
                        graphs.Add(new(item.Address, ObjectPointer(Add(item.Address, 0x08)),
                            StringPointer(Add(item.Address, 0x20)),
                            unchecked((sbyte)bytes[Absolute(Add(item.Address, 0x28), 1)]),
                            ObjectPointer(Add(item.Address, 0x4c)), ObjectPointer(Add(item.Address, 0x50))));
                        break;
                    case "hkbBehaviorGraphData":
                        RequireClass(item, item.ClassName, 0x095aca5d, 0x58);
                        // hkbVariableInfo is six bytes (0130BF40), including the final padding byte.
                        graphData.Add(new(item.Address, ReadArray(Add(item.Address, 0x14), 6, ReadVariableInfo),
                            ObjectPointer(Add(item.Address, 0x50)), ObjectPointer(Add(item.Address, 0x54))));
                        break;
                    case "hkbVariableValueSet":
                        RequireClass(item, item.ClassName, 0x27812d8d, 0x2c);
                        valueSets.Add(new(item.Address, ReadArray(Add(item.Address, 0x08), 4, U32At),
                            ReadArray(Add(item.Address, 0x14), 16, value => new Vector4(FloatAt(value),
                                FloatAt(Add(value, 4)), FloatAt(Add(value, 8)), FloatAt(Add(value, 12)))),
                            PointerArray(Add(item.Address, 0x20))));
                        break;
                    case "hkbStateMachine":
                        RequireClass(item, item.ClassName, 0x816c1dcb, 0xb4);
                        stateMachines.Add(new(item.Address, ObjectPointer(Add(item.Address, 0x08)),
                            StringPointer(Add(item.Address, 0x20)), ObjectPointer(Add(item.Address, 0x34)),
                            I32At(Add(item.Address, 0x38)), I32At(Add(item.Address, 0x4c)),
                            unchecked((sbyte)bytes[Absolute(Add(item.Address, 0x56), 1)]),
                            PointerArray(Add(item.Address, 0x5c)), ObjectPointer(Add(item.Address, 0x68))));
                        break;
                    case "hkbStateMachineStateInfo":
                        RequireClass(item, item.ClassName, 0x0ed7f9d0, 0x48);
                        states.Add(new(item.Address, ObjectPointer(Add(item.Address, 0x08)),
                            PointerArray(Add(item.Address, 0x1c)), ObjectPointer(Add(item.Address, 0x28)),
                            ObjectPointer(Add(item.Address, 0x2c)), ObjectPointer(Add(item.Address, 0x30)),
                            ObjectPointer(Add(item.Address, 0x34)), StringPointer(Add(item.Address, 0x38)),
                            I32At(Add(item.Address, 0x3c)), FloatAt(Add(item.Address, 0x40)),
                            BoolAt(Add(item.Address, 0x44))));
                        break;
                    case "hkbManualSelectorGenerator":
                        RequireClass(item, item.ClassName, 0xd932fab8, 0x38);
                        selectors.Add(new(item.Address, ObjectPointer(Add(item.Address, 0x08)),
                            StringPointer(Add(item.Address, 0x20)), PointerArray(Add(item.Address, 0x28)),
                            unchecked((sbyte)bytes[Absolute(Add(item.Address, 0x34), 1)])));
                        break;
                    case "BSOffsetAnimationGenerator":
                        RequireClass(item, item.ClassName, 0xb8571122, 0x80);
                        offsets.Add(new(item.Address, ObjectPointer(Add(item.Address, 0x08)),
                            StringPointer(Add(item.Address, 0x20)), ObjectPointer(Add(item.Address, 0x30)),
                            ObjectPointer(Add(item.Address, 0x40)), FloatAt(Add(item.Address, 0x44)),
                            FloatAt(Add(item.Address, 0x48)), FloatAt(Add(item.Address, 0x4c))));
                        break;
                    // TESV hkClass constructors 01306AB0/01306B20 declare these exact extents;
                    // original 0_Master.hkx independently retains both signatures and fields.
                    case "BSBoneSwitchGenerator":
                        RequireClass(item, item.ClassName, 0xf33d3eea, 0x40);
                        boneSwitches.Add(new(item.Address, ObjectPointer(Add(item.Address, 0x08)),
                            StringPointer(Add(item.Address, 0x20)), ObjectPointer(Add(item.Address, 0x30)),
                            PointerArray(Add(item.Address, 0x34))));
                        break;
                    case "BSBoneSwitchGeneratorBoneData":
                        RequireClass(item, item.ClassName, 0xc1215be6, 0x30);
                        boneSwitchChildren.Add(new(item.Address, ObjectPointer(Add(item.Address, 0x08)),
                            ObjectPointer(Add(item.Address, 0x20)), ObjectPointer(Add(item.Address, 0x24))));
                        break;
                    case "hkbModifierList":
                        RequireClass(item, item.ClassName, 0xa4180ca1, 0x38);
                        modifierLists.Add(new(item.Address, ObjectPointer(Add(item.Address, 0x08)),
                            StringPointer(Add(item.Address, 0x20)), BoolAt(Add(item.Address, 0x28)),
                            PointerArray(Add(item.Address, 0x2c))));
                        break;
                    case "hkbBlenderGenerator":
                        RequireClass(item, item.ClassName, 0x22df7147, 0x4c);
                        blenders.Add(new(item.Address, ObjectPointer(Add(item.Address, 0x08)),
                            StringPointer(Add(item.Address, 0x20)), FloatAt(Add(item.Address, 0x28)),
                            I16At(Add(item.Address, 0x3a)), BoolAt(Add(item.Address, 0x3c)),
                            PointerArray(Add(item.Address, 0x40)), I16At(Add(item.Address, 0x38))));
                        break;
                    case "hkbBlenderGeneratorChild":
                        RequireClass(item, item.ClassName, 0xe2b384b0, 0x30);
                        blenderChildren.Add(new(item.Address, ObjectPointer(Add(item.Address, 0x08)),
                            ObjectPointer(Add(item.Address, 0x20)), ObjectPointer(Add(item.Address, 0x24)),
                            FloatAt(Add(item.Address, 0x28)), FloatAt(Add(item.Address, 0x2c))));
                        break;
                    case "hkbBoneWeightArray":
                        RequireClass(item, item.ClassName, 0xcd902b77, 0x28);
                        boneWeights.Add(new(item.Address, ObjectPointer(Add(item.Address, 0x08)),
                            ReadArray(Add(item.Address, 0x1c), 4, FloatAt)));
                        break;
                    case "hkbClipGenerator":
                        RequireClass(item, item.ClassName, 0x333b85b9, 0x4c);
                        clips.Add(new(item.Address, ObjectPointer(Add(item.Address, 0x08)),
                            StringPointer(Add(item.Address, 0x20)), StringPointer(Add(item.Address, 0x28)),
                            ObjectPointer(Add(item.Address, 0x2c)), FloatAt(Add(item.Address, 0x30)),
                            FloatAt(Add(item.Address, 0x34)), FloatAt(Add(item.Address, 0x38)),
                            FloatAt(Add(item.Address, 0x3c)), FloatAt(Add(item.Address, 0x40)),
                            FloatAt(Add(item.Address, 0x44)), I16At(Add(item.Address, 0x48)),
                            bytes[Absolute(Add(item.Address, 0x4a), 1)], bytes[Absolute(Add(item.Address, 0x4b), 1)]));
                        break;
                    case "hkbClipTriggerArray":
                        // TESV reflection constructors 013089A0/013089D0: 16-byte events, 20-byte array.
                        // Original IdleBehavior.hkx declares this exact array signature.
                        RequireClass(item, item.ClassName, 0x59c23a0f, 0x14);
                        clipTriggerArrays.Add(new(item.Address, ReadArray(Add(item.Address, 0x08), 16,
                            trigger => new Havok2010ClipTrigger(FloatAt(trigger), I32At(Add(trigger, 4)),
                                ObjectPointer(Add(trigger, 8)), BoolAt(Add(trigger, 12)),
                                BoolAt(Add(trigger, 13)), BoolAt(Add(trigger, 14))))));
                        break;
                    case "hkbBehaviorGraphStringData":
                        RequireClass(item, item.ClassName, 0xc713064e, 0x38);
                        graphStrings.Add(new(item.Address, ReadArray(Add(item.Address, 0x08), 4, StringPointer),
                            ReadArray(Add(item.Address, 0x14), 4, StringPointer),
                            ReadArray(Add(item.Address, 0x20), 4, StringPointer),
                            ReadArray(Add(item.Address, 0x2c), 4, StringPointer)));
                        break;
                    case "hkbModifierGenerator":
                        RequireClass(item, item.ClassName, 0x1f81fae6, 0x30);
                        modifierGenerators.Add(new(item.Address, ObjectPointer(Add(item.Address, 0x08)),
                            StringPointer(Add(item.Address, 0x20)), ObjectPointer(Add(item.Address, 0x28)),
                            ObjectPointer(Add(item.Address, 0x2c))));
                        break;
                    case "hkbBehaviorReferenceGenerator":
                        RequireClass(item, item.ClassName, 0x0fcb5423, 0x2c);
                        behaviorReferences.Add(new(item.Address, ObjectPointer(Add(item.Address, 0x08)),
                            StringPointer(Add(item.Address, 0x20)), StringPointer(Add(item.Address, 0x28))));
                        break;
                    case "hkbEvaluateExpressionModifier":
                        RequireClass(item, item.ClassName, 0xf900f6be, 0x30);
                        expressionModifiers.Add(new(item.Address, ObjectPointer(Add(item.Address, 0x08)),
                            StringPointer(Add(item.Address, 0x20)), BoolAt(Add(item.Address, 0x28)),
                            ObjectPointer(Add(item.Address, 0x2c))));
                        break;
                    case "hkbExpressionDataArray":
                        RequireClass(item, item.ClassName, 0x4b9ee1a2, 0x14);
                        expressionArrays.Add(new(item.Address, ReadArray(Add(item.Address, 0x08), 16,
                            expression => new Havok2010ExpressionData(StringPointer(expression),
                                I32At(Add(expression, 0x04)), I32At(Add(expression, 0x08)),
                                unchecked((sbyte)bytes[Absolute(Add(expression, 0x0c), 1)])))));
                        break;
                    case "hkbVariableBindingSet":
                        RequireClass(item, item.ClassName, 0x338ad4ff, 0x18);
                        variableBindingSets.Add(new(item.Address, ReadArray(Add(item.Address, 0x08), 32,
                            binding => new Havok2010VariableBinding(StringPointer(binding),
                                I32At(Add(binding, 0x14)), unchecked((sbyte)bytes[Absolute(Add(binding, 0x18), 1)]),
                                unchecked((sbyte)bytes[Absolute(Add(binding, 0x19), 1)]))),
                            I32At(Add(item.Address, 0x14))));
                        break;
                    case "hkaSplineCompressedAnimation":
                        animations.Add(ReadSpline(item));
                        break;
                    case "hkaAnimationBinding":
                        RequireClass(item, item.ClassName, 0x66eac971, Layout(44, 72));
                        bindings.Add(new Havok2010AnimationBinding(item.Address,
                            StringPointer(Add(item.Address, Layout(8, 16))), ObjectPointer(Add(item.Address, Layout(12, 24))),
                            ReadArray(Add(item.Address, Layout(16, 32)), 2, I16At),
                            ReadArray(Add(item.Address, Layout(28, 48)), 2, I16At),
                            unchecked((sbyte)bytes[Absolute(Add(item.Address, Layout(40, 64)), 1)])));
                        break;
                    case "hkaSkeleton":
                        skeletons.Add(ReadSkeleton(item));
                        break;
                }
            }

            return new Havok2010Packfile(ImmutableArray.CreateRange(bytes), sections.ToImmutableArray(),
                fixups.Select(pair => new Havok2010PointerFixup(pair.Key, pair.Value)).ToImmutableArray(),
                objects.Values.ToImmutableArray(), root, variants, containers.ToImmutable(),
                animations.ToImmutable(), bindings.ToImmutable(), skeletons.ToImmutable())
            {
                Projects = projects.ToImmutable(), ProjectStrings = projectStrings.ToImmutable(),
                Characters = characters.ToImmutable(), CharacterStrings = characterStrings.ToImmutable(),
                BlenderGenerators = blenders.ToImmutable(), BlenderChildren = blenderChildren.ToImmutable(),
                BoneWeightArrays = boneWeights.ToImmutable(), ClipGenerators = clips.ToImmutable(),
                ClipTriggerArrays = clipTriggerArrays.ToImmutable(),
                BehaviorGraphStrings = graphStrings.ToImmutable(), ModifierGenerators = modifierGenerators.ToImmutable(),
                ExpressionModifiers = expressionModifiers.ToImmutable(), ExpressionArrays = expressionArrays.ToImmutable(),
                BehaviorReferences = behaviorReferences.ToImmutable(), VariableBindingSets = variableBindingSets.ToImmutable(),
                BehaviorGraphs = graphs.ToImmutable(), BehaviorGraphData = graphData.ToImmutable(),
                VariableValueSets = valueSets.ToImmutable(), StateMachines = stateMachines.ToImmutable(),
                StateMachineStates = states.ToImmutable(), ManualSelectors = selectors.ToImmutable(),
                OffsetGenerators = offsets.ToImmutable(), ModifierLists = modifierLists.ToImmutable(),
                BoneSwitchGenerators = boneSwitches.ToImmutable(), BoneSwitchChildren = boneSwitchChildren.ToImmutable()
            };
        }

        /// <summary>Checks adjacent nonempty ranges after one sort, without quadratic work on untrusted counts.</summary>
        private void ValidateSectionOverlap()
        {
            cancellationToken.ThrowIfCancellationRequested();
            var ranges = sections.Where(section => section.EndOffset != 0)
                .OrderBy(section => section.AbsoluteDataStart).ToArray();
            cancellationToken.ThrowIfCancellationRequested();
            for (var index = 1; index < ranges.Length; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var previous = ranges[index - 1];
                if (ranges[index].AbsoluteDataStart < (long)previous.AbsoluteDataStart + previous.EndOffset)
                {
                    throw Invalid("Packfile sections overlap.");
                }
            }
        }

        /// <summary>Reads unmodified spline metadata and all compressed storage arrays from a signature-checked object.</summary>
        private Havok2010SplineAnimation ReadSpline(Havok2010Object item)
        {
            RequireClass(item, item.ClassName, 0x792ee0bb, Layout(132, 176));
            var a = item.Address;
            return new Havok2010SplineAnimation(a, I32At(Add(a, Layout(8, 16))), FloatAt(Add(a, Layout(12, 20))),
                Nonnegative(I32At(Add(a, Layout(16, 24))), "transform track count"),
                Nonnegative(I32At(Add(a, Layout(20, 28))), "float track count"), ObjectPointer(Add(a, Layout(24, 32))),
                ReadArray(Add(a, Layout(28, 40)), Layout(16, 24), track => new Havok2010AnnotationTrack(StringPointer(track),
                    ReadArray(Add(track, pointerSize), Layout(8, 16), annotation => new Havok2010Annotation(
                        FloatAt(annotation), StringPointer(Add(annotation, pointerSize)))))),
                Nonnegative(I32At(Add(a, Layout(40, 56))), "frame count"),
                Nonnegative(I32At(Add(a, Layout(44, 60))), "block count"),
                Nonnegative(I32At(Add(a, Layout(48, 64))), "maximum frames per block"),
                Nonnegative(I32At(Add(a, Layout(52, 68))), "mask and quantization size"),
                FloatAt(Add(a, Layout(56, 72))), FloatAt(Add(a, Layout(60, 76))), FloatAt(Add(a, Layout(64, 80))),
                ReadArray(Add(a, Layout(68, 88)), 4, U32At), ReadArray(Add(a, Layout(80, 104)), 4, U32At),
                ReadArray(Add(a, Layout(92, 120)), 4, U32At), ReadArray(Add(a, Layout(104, 136)), 4, U32At),
                ReadArray(Add(a, Layout(116, 152)), 1, address => bytes[Absolute(address, 1)]), I32At(Add(a, Layout(128, 168))));
        }

        /// <summary>Reads every skeleton array and all reference-pose lanes without normalizing transforms.</summary>
        private Havok2010Skeleton ReadSkeleton(Havok2010Object item)
        {
            RequireClass(item, item.ClassName, 0x366e8220, Layout(84, 120));
            var a = item.Address;
            return new Havok2010Skeleton(a, StringPointer(Add(a, Layout(8, 16))),
                ReadArray(Add(a, Layout(12, 24)), 2, I16At),
                ReadArray(Add(a, Layout(24, 40)), Layout(8, 16), bone => new Havok2010Bone(StringPointer(bone), BoolAt(Add(bone, pointerSize)))),
                ReadArray(Add(a, Layout(36, 56)), 48, transform => new Havok2010ReferenceTransform(
                    VectorAt(transform), FloatAt(Add(transform, 12)),
                    new Quaternion(FloatAt(Add(transform, 16)), FloatAt(Add(transform, 20)),
                        FloatAt(Add(transform, 24)), FloatAt(Add(transform, 28))),
                    VectorAt(Add(transform, 32)), FloatAt(Add(transform, 44)))),
                ReadArray(Add(a, Layout(48, 72)), 4, FloatAt), ReadArray(Add(a, Layout(60, 88)), pointerSize, StringPointer),
                ReadArray(Add(a, Layout(72, 104)), Layout(8, 16), frame => new Havok2010LocalFrame(ObjectPointer(frame), I32At(Add(frame, pointerSize)))));
        }

        /// <summary>Validates fixed-size relocation records and all-FF tail padding before registering relationships.</summary>
        private void ReadFixupTable(int sectionIndex, int start, int end, int stride, bool isVirtual)
        {
            var section = sections[sectionIndex];
            for (var cursor = start; cursor < end;)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var remaining = end - cursor;
                var absolute = section.AbsoluteDataStart + cursor;
                if (remaining < stride || U32(absolute) == uint.MaxValue)
                {
                    if (!bytes.AsSpan(absolute, remaining).ContainsAnyExcept((byte)0xff))
                    {
                        return;
                    }

                    throw Invalid("Malformed fixup padding or incomplete fixup record.");
                }

                var source = new Havok2010Address(sectionIndex, Size(U32(absolute)));
                Absolute(source, isVirtual ? 1 : pointerSize);
                var target = stride == 8
                    ? new Havok2010Address(sectionIndex, Size(U32(absolute + 4)))
                    : new Havok2010Address(Size(U32(absolute + 4)), Size(U32(absolute + 8)));
                Absolute(target, 0);
                if (isVirtual)
                {
                    var classInfo = ReadClass(target);
                    if (!objects.TryAdd(source, new Havok2010Object(source, classInfo.Name, classInfo.Signature)))
                    {
                        throw Invalid("Duplicate virtual object fixup.");
                    }
                }
                else if (!fixups.TryAdd(source, target))
                {
                    throw Invalid("Duplicate pointer fixup, including local/global collisions.");
                }

                cursor += stride;
            }
        }

        /// <summary>Reads a bounded UTF-8 class name and its preceding signature from the class-name section.</summary>
        private (string Name, uint Signature) ReadClass(Havok2010Address address)
        {
            var absolute = Absolute(address, 1);
            var section = sections[address.SectionIndex];
            if (section.Tag != "__classnames__" || address.Offset < 5 || bytes[absolute - 1] != 9)
            {
                throw Invalid("Virtual fixup does not reference a class-name entry.");
            }

            return (ReadString(absolute, section.AbsoluteDataStart + section.DataLength), U32(absolute - 5));
        }

        /// <summary>Rejects unknown layouts and checks the complete fixed-size object extent.</summary>
        private void RequireClass(Havok2010Object item, string className, uint signature, int size)
        {
            if (item.ClassName != className || item.Signature != signature)
            {
                throw new NotSupportedException($"Unsupported Havok class layout: {item.ClassName}, signature 0x{item.Signature:x8}.");
            }

            Absolute(item.Address, size);
        }

        /// <summary>Requires a reference to identify an object declared by a virtual fixup.</summary>
        private Havok2010Object RequireObject(Havok2010Address address)
        {
            if (!objects.TryGetValue(address, out var item))
            {
                throw Invalid("Object reference does not target a declared virtual object.");
            }

            return item;
        }

        /// <summary>Resolves a validated fixup, preserving null and rejecting a nonzero unresolved pointer.</summary>
        private Havok2010Address? Pointer(Havok2010Address field)
        {
            var absolute = Absolute(field, pointerSize);
            if (fixups.TryGetValue(field, out var target))
            {
                return target;
            }

            if (bytes.AsSpan(absolute, pointerSize).ContainsAnyExcept((byte)0))
            {
                throw Invalid("Non-null serialized pointer has no fixup.");
            }

            return null;
        }

        /// <summary>Resolves a nullable pointer and requires a declared virtual object for non-null targets.</summary>
        private Havok2010Address? ObjectPointer(Havok2010Address field)
        {
            var target = Pointer(field);
            if (target is { } address)
            {
                RequireObject(address);
            }

            return target;
        }

        /// <summary>Resolves a nullable bounded string without conflating null and empty values.</summary>
        private string? StringPointer(Havok2010Address field)
        {
            var target = Pointer(field);
            if (target is not { } address)
            {
                return null;
            }

            var start = Absolute(address, 1);
            var section = sections[address.SectionIndex];
            return ReadString(start, section.AbsoluteDataStart + section.DataLength);
        }

        /// <summary>Reads all nullable object references in their serialized order.</summary>
        private ImmutableArray<Havok2010Address?> PointerArray(Havok2010Address field) =>
            ReadArray(field, pointerSize, ObjectPointer);

        /// <summary>Reads one raw six-byte metadata entry shared by graph variables and character properties.</summary>
        /// <param name="address">Entry whose complete extent was admitted by the containing array.</param>
        /// <returns>Signed role/type and exact flag bits without semantic coercion.</returns>
        private Havok2010VariableInfo ReadVariableInfo(Havok2010Address address) =>
            new(I16At(address), unchecked((ushort)I16At(Add(address, 2))),
                unchecked((sbyte)bytes[Absolute(Add(address, 4), 1)]));

        /// <summary>Checks count, capacity and complete extent before allocating and reading ordered elements.</summary>
        private ImmutableArray<T> ReadArray<T>(Havok2010Address field, int stride, Func<Havok2010Address, T> read)
        {
            var absolute = Absolute(field, pointerSize + 8);
            var count = Nonnegative(I32(absolute + pointerSize), "array element count");
            var capacity = U32(absolute + pointerSize + 4) & 0x3fffffff;
            if ((uint)count > capacity)
            {
                throw Invalid("Array element count exceeds its serialized capacity.");
            }

            var target = Pointer(field);
            if (target is not { } address)
            {
                if (count != 0)
                {
                    throw Invalid("Non-empty array has no pointer fixup.");
                }

                return ImmutableArray<T>.Empty;
            }

            Absolute(address, (long)count * stride);
            // Value arrays charge their managed element size. Reference arrays also allow 64 bytes per
            // current typed record, in addition to the reference slot; strings are charged separately.
            var elementBytes = Unsafe.SizeOf<T>() + (typeof(T).IsValueType ? 0 : 64);
            ChargeDecodedStorage(32L + (long)count * elementBytes);
            var builder = ImmutableArray.CreateBuilder<T>(count);
            for (var index = 0; index < count; index++)
            {
                if ((index & 1023) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                builder.Add(read(Add(address, index * stride)));
            }

            return builder.MoveToImmutable();
        }

        /// <summary>Decodes strict UTF-8 only up to a terminator inside the supplied exclusive bound.</summary>
        private string ReadString(int start, int exclusiveEnd)
        {
            var data = bytes.AsSpan(start, exclusiveEnd - start);
            var length = data.IndexOf((byte)0);
            if (length < 0)
            {
                throw Invalid("Unterminated string within its section.");
            }

            try
            {
                // UTF-8 has no more UTF-16 code units than encoded bytes. Charge before decoding,
                // including repeated references; empty strings still consume bounded traversal work.
                ChargeDecodedStorage(24L + (long)length * sizeof(char));
                return StrictUtf8.GetString(data[..length]);
            }
            catch (DecoderFallbackException exception)
            {
                throw new InvalidDataException("Invalid UTF-8 in a Havok string.", exception);
            }
        }

        /// <summary>Charges cumulative decoded allocation/work before expansion, while allowing bounded legitimate aliases.</summary>
        /// <param name="amount">Conservative storage charge for one array or string, including its managed overhead.</param>
        /// <exception cref="InvalidDataException">Repeated decoded content exceeds the per-read supported budget.</exception>
        private void ChargeDecodedStorage(long amount)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (amount > remainingDecodedBytes)
            {
                throw Invalid("Decoded array and string expansion exceeds the supported packfile budget.");
            }
            remainingDecodedBytes -= amount;
        }

        /// <summary>Converts a section-relative range only when it fits wholly inside that section payload.</summary>
        private int Absolute(Havok2010Address address, long length)
        {
            if ((uint)address.SectionIndex >= (uint)sections.Count)
            {
                throw Invalid("Fixup references a nonexistent section.");
            }

            var section = sections[address.SectionIndex];
            if (address.Offset < 0 || length < 0 || address.Offset > section.DataLength ||
                length > section.DataLength - (long)address.Offset)
            {
                throw Invalid("Data reference exceeds its section payload or enters a fixup table.");
            }

            return section.AbsoluteDataStart + address.Offset;
        }

        /// <summary>Rejects ranges outside the owned input using overflow-safe subtraction.</summary>
        private void RequireFileRange(long start, long length)
        {
            if (start < 0 || length < 0 || start > bytes.Length || length > bytes.Length - start)
            {
                throw Invalid("Packfile range exceeds the available source bytes.");
            }
        }

        /// <summary>Advances a serialized address without wrapping the integer offset.</summary>
        private static Havok2010Address Add(Havok2010Address address, int offset) =>
            new(address.SectionIndex, checked(address.Offset + offset));

        /// <summary>Selects a serialized offset or extent from the pinned x86 and x64 class declarations.</summary>
        /// <param name="x86">Value declared by the 32-bit layout.</param>
        /// <param name="x64">Value declared by the 64-bit layout.</param>
        /// <returns>The value for the already validated packfile pointer width.</returns>
        private int Layout(int x86, int x64) => pointerSize == 4 ? x86 : x64;

        /// <summary>Reads one little-endian unsigned field after its containing range was checked.</summary>
        private uint U32(int offset) => BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset, 4));
        /// <summary>Reads one little-endian signed field after its containing range was checked.</summary>
        private int I32(int offset) => BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(offset, 4));
        /// <summary>Reads a range-checked unsigned field from a serialized address.</summary>
        private uint U32At(Havok2010Address address) => U32(Absolute(address, 4));
        /// <summary>Reads a range-checked signed field from a serialized address.</summary>
        private int I32At(Havok2010Address address) => I32(Absolute(address, 4));
        /// <summary>Reads a range-checked signed index without changing its sentinel value.</summary>
        private short I16At(Havok2010Address address) => BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(Absolute(address, 2), 2));
        /// <summary>Preserves one stored Float32 bit pattern without arithmetic or normalization.</summary>
        private float FloatAt(Havok2010Address address) => BitConverter.Int32BitsToSingle(I32At(address));
        /// <summary>Reads three independent Float32 lanes.</summary>
        private Vector3 VectorAt(Havok2010Address address) => new(FloatAt(address), FloatAt(Add(address, 4)), FloatAt(Add(address, 8)));

        /// <summary>Accepts only the serialized hkBool values zero and one.</summary>
        private bool BoolAt(Havok2010Address address) => bytes[Absolute(address, 1)] switch
        {
            0 => false,
            1 => true,
            _ => throw Invalid("Invalid serialized hkBool value.")
        };

        /// <summary>Rejects negative structural counts without coercing them.</summary>
        private static int Nonnegative(int value, string label) =>
            value >= 0 ? value : throw Invalid($"Negative {label}.");

        /// <summary>Rejects serialized offsets outside the supported managed address range.</summary>
        private static int Size(uint value) => value <= int.MaxValue
            ? (int)value
            : throw Invalid("Serialized offset exceeds supported address range.");

        /// <summary>Creates a consistent malformed-input exception.</summary>
        private static InvalidDataException Invalid(string message) => new(message);
    }
}

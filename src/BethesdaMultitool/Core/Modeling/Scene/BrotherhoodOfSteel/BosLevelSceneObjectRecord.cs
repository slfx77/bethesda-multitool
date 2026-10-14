using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The fields of a level <c>.DDF</c> record the placed-object rule reads (BoS level plan, slices S9 and S9b;
///     docs/formats/bos-level-worlds.md sections 14.2, 15.1 and 15.4), every one as stored.
/// </summary>
/// <remarks>
///     <para>
///         Layout [C 0x0017FBD8, the base constructor every class 0, 1, 2, 3 and 13 spawn constructor calls first]:
///         <c>+0x00</c> the class, <c>+0x04</c> the key echo, <c>+0x08</c> the u64 flags the spawn switch tests (class 1
///         dispatches on them; class 0 takes 0x00187240 when 0x400 is set and the player constructor 0x00143C18 when 0x1
///         is; <see cref="SkeletonFlag" /> allocates the actor skeleton), <c>+0x18</c> and <c>+0x1C</c> the cull radius and
///         height (0x001813B8), <c>+0x24</c> the f32 scale (0.0 means 1.0), <c>+0x28</c> the f32 scale jitter, <c>+0x30</c>
///         the mesh tag (the type-1 slot every drawn class's table starts with, spec 15.1) and <c>+0x34</c> the texture tag
///         (the first type-2 slot after it; class 0's table is 1, 2, 2, 1, 2; the base constructor stores object
///         <c>+0x108</c> = <c>+0x30</c> and <c>+0x104</c> = <c>+0x34</c>, 0x0017FC5C..0x0017FC6C, the mesh and texture its
///         draw binds). Class 3 also reads <c>+0xC0</c>: the spawn switch (0x00151560) picks the object type by it, and the
///         class-3 slot table applies only when it is 0 (spec 15.1).
///     </para>
///     <para>
///         ⚑ Measured over every placed record of both discs (S9 scripts/census_objects.py and S9b
///         scripts/census_pairs.py, 2026-10-12): the smallest records of the drawn classes are class 0 816 bytes, class 1
///         224, class 2 412, class 3 232 and class 13 208, so every field read here is inside; the jitter is 0 on every
///         placed object of classes 1, 2, 3 and 13 and non-zero on 1,665 of the 2,568 PS2 actor placements (1,659 of 2,501
///         on the Xbox); class 3's <c>+0xC0</c> is 0 on all 612 class-3 placements; on the placed class 0 records the
///         flags carry 0x200 on all 2,568, 0x400 on 204 and 0x1 on none, and the slots after the texture (<c>+0x38</c>,
///         <c>+0x3C</c>, <c>+0x40</c>) are 0 on all.
///     </para>
/// </remarks>
internal sealed record BosLevelSceneObjectRecord
{
    /// <summary>Offset of the u64 flags.</summary>
    public const int FlagsOffset = 0x08;

    /// <summary>Offset of the f32 scale (0.0 means 1.0).</summary>
    public const int ScaleOffset = 0x24;

    /// <summary>Offset of the f32 scale jitter.</summary>
    public const int JitterOffset = 0x28;

    /// <summary>Offset of the mesh tag (slot 0, type 1).</summary>
    public const int MeshOffset = 0x30;

    /// <summary>Offset of the texture tag (slot 1, type 2: the first texture slot after the mesh slot).</summary>
    public const int TextureOffset = 0x34;

    /// <summary>Offset of class 3's object-type word.</summary>
    public const int ItemTypeOffset = 0xC0;

    /// <summary>
    ///     The flag (<c>+0x08</c>) that makes the base constructor allocate the 0x1D0-byte skeleton at object <c>+0xD8</c>
    ///     (0x0017FBD8): set on every placed actor of both discs.
    /// </summary>
    public const ulong SkeletonFlag = 0x200;

    /// <summary>Bytes a record must hold for the fields every drawn class has.</summary>
    public const int MinimumLength = TextureOffset + 4;

    /// <summary>Bytes a class-3 record must hold for <see cref="ItemTypeOffset" />.</summary>
    public const int MinimumItemLength = ItemTypeOffset + 4;

    /// <summary>The world object class.</summary>
    public const uint WorldObjectClass = 1;

    /// <summary>The weapon class.</summary>
    public const uint WeaponClass = 2;

    /// <summary>The inventory item class.</summary>
    public const uint ItemClass = 3;

    /// <summary>The trap class.</summary>
    public const uint TrapClass = 13;

    /// <summary>
    ///     The actor class, drawn at frame 0 of its rest animation (slices S9b and S9c,
    ///     <see cref="BosLevelSceneFormat.ActorPoseRuleId" />).
    /// </summary>
    public const uint ActorClass = 0;

    /// <summary>The debris-set class (its own render function, not traced).</summary>
    public const uint DebrisClass = 12;

    /// <summary>The record's class.</summary>
    public required uint Class { get; init; }

    /// <summary>The record's key (its name hash).</summary>
    public required uint Key { get; init; }

    /// <summary>The record's index in the <c>.DDF</c> directory.</summary>
    public required int Index { get; init; }

    /// <summary>The u64 flags at <c>+0x08</c>, raw.</summary>
    public required ulong Flags { get; init; }

    /// <summary>The f32 at <c>+0x24</c>, raw.</summary>
    public required float StoredScale { get; init; }

    /// <summary>The f32 at <c>+0x28</c>, raw.</summary>
    public required float Jitter { get; init; }

    /// <summary>The mesh tag at <c>+0x30</c>; 0 draws nothing (0x001813E4).</summary>
    public required uint MeshTag { get; init; }

    /// <summary>The texture tag at <c>+0x34</c>, or 0.</summary>
    public required uint TextureTag { get; init; }

    /// <summary>Class 3's <c>+0xC0</c>; 0 for every other class.</summary>
    public required uint ItemType { get; init; }

    /// <summary>
    ///     The scale the engine stores at object <c>+0x88</c> before the jitter: <see cref="StoredScale" />, or 1.0 when it
    ///     compares equal to 0.0 (the constructor's <c>c.eq.s</c> at 0x0017FC84..0x0017FCB0, so -0.0 counts as 0.0 too).
    /// </summary>
#pragma warning disable S1244 // The engine itself tests the stored float for exact equality with 0.0 (c.eq.s).
    public float Scale => StoredScale == 0f ? 1f : StoredScale;
#pragma warning restore S1244

    /// <summary>True for an actor (class 0) record.</summary>
    public bool IsActor => Class == ActorClass;

    /// <summary>True when the flags carry <see cref="SkeletonFlag" />.</summary>
    public bool HasSkeleton => (Flags & SkeletonFlag) != 0;

    /// <summary>
    ///     True for the classes whose placements the scene draws: 0 (actors, posed, slices S9b and S9c), 1, 2, 3 and 13.
    /// </summary>
    /// <param name="type">The record's class.</param>
    /// <returns>Whether the class is drawn by the placed-object rule.</returns>
    public static bool IsDrawnClass(uint type)
    {
        return type is ActorClass or WorldObjectClass or WeaponClass or ItemClass or TrapClass;
    }

    /// <summary>Reads the fields of a record (see the type remarks), or says why not.</summary>
    /// <param name="dataFile">The level <c>.DDF</c>'s bytes.</param>
    /// <param name="record">The record.</param>
    /// <param name="fields">The fields.</param>
    /// <param name="error">Why they do not read.</param>
    /// <returns>True when the record holds every field.</returns>
    public static bool TryRead(ReadOnlySpan<byte> dataFile, BosDataRecord record, out BosLevelSceneObjectRecord fields,
        out string error)
    {
        fields = null!;
        var culture = CultureInfo.InvariantCulture;
        var minimum = record.Type == ItemClass ? MinimumItemLength : MinimumLength;
        if (record.Offset < 0 || record.Size < minimum || (long)record.Offset + record.Size > dataFile.Length)
        {
            error = string.Create(culture,
                $"record {record.Index} is {record.Size} bytes, shorter than the {minimum} the object fields need");
            return false;
        }

        var payload = BosDataFile.Read(dataFile, record);
        fields = new BosLevelSceneObjectRecord
        {
            Class = record.Type,
            Key = record.Hash,
            Index = record.Index,
            Flags = BinaryPrimitives.ReadUInt64LittleEndian(payload[FlagsOffset..]),
            StoredScale = BinaryPrimitives.ReadSingleLittleEndian(payload[ScaleOffset..]),
            Jitter = BinaryPrimitives.ReadSingleLittleEndian(payload[JitterOffset..]),
            MeshTag = BinaryPrimitives.ReadUInt32LittleEndian(payload[MeshOffset..]),
            TextureTag = BinaryPrimitives.ReadUInt32LittleEndian(payload[TextureOffset..]),
            ItemType = record.Type == ItemClass ? BinaryPrimitives.ReadUInt32LittleEndian(payload[ItemTypeOffset..]) : 0
        };
        error = string.Empty;
        return true;
    }
}

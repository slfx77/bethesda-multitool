using System.Numerics;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     One light the Xbox builder gives a slot (<see cref="BosXboxWorldLighting.Packet" />): its color over 255 and its
///     position, r^2 and falloff in the element's quarter-unit frame, as the builder uploads them for world.xvu.
/// </summary>
internal sealed class BosXboxLightSlot
{
    /// <summary>The light, an index into the registered lights.</summary>
    public required int Light { get; init; }

    /// <summary>The slot, 3 (the nearest) down to 0.</summary>
    public required int Slot { get; init; }

    /// <summary>The squared distance from the element box's center (world units), the selection key.</summary>
    public required float CenterDistanceSquared { get; init; }

    /// <summary>R, G, B and A of the light's state-A color, each x 1/255 (c[11..14]).</summary>
    public required Vector4 Color { get; init; }

    /// <summary>R^-1 (L) x 4: the light in the element's unrotated frame, in quarter units (the stored positions' unit).</summary>
    public required Vector3 Position { get; init; }

    /// <summary>r^2 x 16 (c[9]).</summary>
    public required float RadiusSquared { get; init; }

    /// <summary>(1 / r^2) x -1/16 (c[10]).</summary>
    public required float Falloff { get; init; }
}

/// <summary>An element's Xbox light packet: up to four slots, the nearest in slot 3, and no ambient slot.</summary>
internal sealed class BosXboxLightPacket
{
    /// <summary>The grid query's list for the element, in list order (indices into the registered lights).</summary>
    public required IReadOnlyList<int> Candidates { get; init; }

    /// <summary>The filled slots in summation order: slot 0 first, slot 3 (the nearest) last.</summary>
    public required IReadOnlyList<BosXboxLightSlot> Slots { get; init; }

    /// <summary>True when a slot holds a light.</summary>
    public bool HasLights => Slots.Count > 0;

    /// <summary>
    ///     The lights by slot from slot 3 (the nearest) down to slot 0, null for an empty slot: the lighting rows' slots.
    /// </summary>
    public int?[] BySlot
    {
        get
        {
            var slots = new int?[BosXboxWorldLighting.SlotCount];
            foreach (var slot in Slots)
            {
                slots[BosXboxWorldLighting.SlotCount - 1 - slot.Slot] = slot.Light;
            }

            return slots;
        }
    }
}

/// <summary>
///     Fallout: Brotherhood of Steel world vertex lighting on the XBOX (rule <c>bmt.bos.level.xbox-lighting/2</c>; decided
///     by rule on 2026-11-23: the Xbox level scene draws the Xbox's own chain): the builder 0x00074DE0 and world.xvu, read
///     (the builder run under unicorn by the V-LIGHT investigator; the shader's layout inferred from the public NV2A
///     layout), and docs/formats/bos-vertex-lighting-20261013.md section 5.
/// </summary>
/// <remarks>
///     <para>
///         ⚑ Selection (Xbox 0x00074DE0): the same grid query as the PS2's (Xbox 0x00073640: 0xDD4, 0x102C, the grid at
///         0x0027E9C0, the group at 0x0027E958; <see cref="BosWorldLightGrid" />), but d^2 is recomputed per light through
///         the static 0x000FBE80 with no hoisted load, so the builder takes the FOUR NEAREST lights by the distance from the
///         element box's center, ties by list order, the nearest in slot 3 (<see cref="Packet" />). There is NO ambient
///         slot A: the level record's <c>+0xC0..+0xC2</c> (CRB_1a's (20, 20, 10)) never reaches an Xbox vertex. The
///         <c>+0xDC</c> values go to c[5], which world.xvu never reads; they only order the slots (section 5: <c>+0xDC</c>
///         &gt;= 1 fills slots 3 down to 0, below 1 from slot 0 up). ⚠ NOT modeled: <see cref="Packet" /> gives every
///         light the &gt;= 1 order and ignores <see cref="BosWorldLight.NormalClamp" />; every retail light has 1.0, so
///         retail is unaffected (rule <c>bmt.bos.level.xbox-lighting/2</c> states it).
///     </para>
///     <para>
///         ⚑ Constants the builder uploads: colors x 1/255 (0x000E5FB0) to c[11..14], positions x 4 (0x000E07E8), R^2 =
///         r^2 x 16 (0x000E0C80) to c[9], k = (1 / r^2) x -1/16 (0x000E617C) to c[10], and c[15] = the level object's
///         <c>+0x134</c> bytes x 1/256 (0x0007533B..0x000753B4): B, the same start state the PS2 draws
///         (<see cref="BosLevelAmbient" />).
///     </para>
///     <para>
///         ⚑ world.xvu: per light att = clamp((d^2 - c[9]) x c[10] x max(N.L, c[-87].x), c[-87].x, c[-87].y), c[-87] =
///         (0, 1, 0.001, 0.5) (written only at 0x00073E6F); oD0 = min(c[15] + sum att x c[11..14], c[-87].y): per
///         channel V = min(B / 256 + sum C / 255 x clamp(1 - d^2 / r^2, 0, 1) x max(0, N.L), 1), alpha the same with B_a
///         and C_a. The combiners draw R0 = T0 x V0 x 2 (normal.xpu, world.xpu stage 0, refworld.xpu), so 2 V is the
///         multiplier and 0x80 x 2 = 1.0, the PS2's scale: the scene carries V as the PS2-scale byte 256 V
///         (<see cref="Color" />), which the bake modulates and lowers exactly as a PS2 Cf. With no light B / 256 x 256 =
///         B exactly; at V = 1 the code is 256, kept as 255 (one 256th below the Xbox's 2.0).
///     </para>
///     <para>
///         ⚠ Assumed (rule <c>bmt.bos.level.xbox-lighting-precision/1</c>): float32 arithmetic rounding to nearest (the
///         x86 builder and the NV2A vertex shader; not traced), the sums in slot order 0 to 3; the light in the element's
///         unrotated frame through the same inverse rotation the PS2 builder uses (<see cref="BosWorldLighting.ElementFrame" />,
///         frame-invariant in exact arithmetic), the vertex at its stored position plus the element position, the normal
///         the stored NORMSHORT3 over 32,767 as stored (not renormalized; a zero normal lights nothing), the direction to
///         the light normalized (a vertex on the light lights nothing); the PS2-scale byte rounded half up from 256 V.
///     </para>
///     <para>
///         ⚠ Measured by the V-LIGHT verifier (not by this rule): N.L &lt;= 0 for the strongest light on 47.7% of the
///         vertices a light reaches, so the Xbox lights about half of the PS2's lit vertices with nothing; the
///         investigator's "more than 2 / 128 from the PS2 chain on 96.4% of lit vertices" was not re-run.
///     </para>
/// </remarks>
internal static class BosXboxWorldLighting
{
    /// <summary>Point-light slots: four, no ambient slot.</summary>
    public const int SlotCount = 4;

    /// <summary>The builder's x 4 (0x000E07E8): world units to the quarter units of the stored positions.</summary>
    public const float PositionScale = 4f;

    /// <summary>The x 16 that scales r^2 into quarter units (0x000E0C80).</summary>
    public const float RadiusSquaredScale = 16f;

    /// <summary>The x -1/16 that scales 1 / r^2 into quarter units (0x000E617C).</summary>
    public const float FalloffScale = -1f / 16f;

    /// <summary>The x 1/255 every light color takes (0x000E5FB0).</summary>
    public const float ColorScale = 1f / 255f;

    /// <summary>The x 1/256 the level's B takes into c[15] (0x0007533B..0x000753B4).</summary>
    public const float BaseScale = 1f / 256f;

    /// <summary>NORMSHORT: a stored normal component over 32,767.</summary>
    public const float NormalScale = 1f / BosXboxWorldMesh.NormalScale;

    /// <summary>The PS2-scale byte of V: 256 V (0x80 = 0.5 = the multiplier 1.0).</summary>
    public const float CodeScale = 256f;

    private const int ByteMax = 255;

    /// <summary>
    ///     The element's packet: the four nearest of <paramref name="candidates" /> by the squared distance from the element
    ///     box's center (world units, float32), ties by list order, the nearest in slot 3 (see the type remarks).
    /// </summary>
    /// <param name="element">The element (its box, flags and rotation words).</param>
    /// <param name="candidates">The grid query's list for the element, in list order.</param>
    /// <param name="lights">The registered lights the candidates index.</param>
    /// <returns>The packet.</returns>
    public static BosXboxLightPacket Packet(BosWorldElement element, IReadOnlyList<int> candidates,
        IReadOnlyList<BosWorldLight> lights)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(lights);
        var center = (element.BoundsMin + element.BoundsMax) * 0.5f;
        var ranked = candidates
            .Select((light, order) => (Light: light, Order: order,
                Distance: Vector3.DistanceSquared(new Vector3(lights[light].X, lights[light].Y, lights[light].Z), center)))
            .OrderBy(static entry => entry.Distance).ThenBy(static entry => entry.Order)
            .Take(SlotCount).ToList();
        var slots = new List<BosXboxLightSlot>(ranked.Count);
        for (var i = ranked.Count - 1; i >= 0; i--)
        {
            slots.Add(Slot(element, ranked[i].Light, lights[ranked[i].Light], SlotCount - 1 - i,
                ranked[i].Distance));
        }

        return new BosXboxLightPacket { Candidates = candidates, Slots = slots };
    }

    /// <summary>
    ///     The PS2-scale color of a vertex (see the type remarks): per channel min(255, round(256 x min(B / 256 + sum C /
    ///     255 x att x max(0, N.L), 1))), att = clamp(1 - d^2 / r^2, 0, 1) in the element's quarter-unit frame.
    /// </summary>
    /// <param name="packet">The element's packet.</param>
    /// <param name="offsetPosition">The stored position plus the element position (quarter units).</param>
    /// <param name="storedNormal">The stored NORMSHORT3 normal, raw.</param>
    /// <param name="baseColor">B (R, G, B) and B_a: the level's start state.</param>
    /// <returns>Cf on the PS2 scale (0x80 = 1.0).</returns>
    public static BosWorldVertexColor Color(BosXboxLightPacket packet, BosVifInt3 offsetPosition,
        BosVifInt3 storedNormal, BosWorldVertexColor baseColor)
    {
        ArgumentNullException.ThrowIfNull(packet);
        var sum = new Vector4(baseColor.Red, baseColor.Green, baseColor.Blue, baseColor.Alpha) * BaseScale;
        var position = new Vector3(offsetPosition.X, offsetPosition.Y, offsetPosition.Z);
        var normal = new Vector3(storedNormal.X, storedNormal.Y, storedNormal.Z) * NormalScale;
        foreach (var slot in packet.Slots)
        {
            var weight = Weight(slot, position, normal);
            if (weight > 0f)
            {
                sum += slot.Color * weight;
            }
        }

        return new BosWorldVertexColor(Code(sum.X), Code(sum.Y), Code(sum.Z), Code(sum.W));
    }

    /// <summary>A vertex no light reaches: B itself (no ambient slot A on the Xbox).</summary>
    /// <param name="baseColor">B and B_a.</param>
    /// <returns>Cf.</returns>
    public static BosWorldVertexColor Unlit(BosWorldVertexColor baseColor)
    {
        return baseColor;
    }

    /// <summary>
    ///     One light's weight at a vertex: clamp((d^2 - R^2) x k x max(N.L, 0), 0, 1), d the vertex-to-light vector in
    ///     quarter units, N.L with the direction normalized.
    /// </summary>
    internal static float Weight(BosXboxLightSlot slot, Vector3 position, Vector3 normal)
    {
        ArgumentNullException.ThrowIfNull(slot);
        var toLight = slot.Position - position;
        var squared = Vector3.Dot(toLight, toLight);
        if (!(squared > 0f))
        {
            return 0f;
        }

        var facing = Vector3.Dot(normal, toLight) / MathF.Sqrt(squared);
        var weight = (squared - slot.RadiusSquared) * slot.Falloff * MathF.Max(facing, 0f);
        return Math.Clamp(weight, 0f, 1f);
    }

    /// <summary>The PS2-scale byte of V: round half up of 256 x min(V, 1), at most 255.</summary>
    internal static byte Code(float value)
    {
        var clamped = Math.Clamp(value, 0f, 1f);
        return (byte)Math.Min(ByteMax, (int)(clamped * CodeScale + 0.5f));
    }

    /// <summary>One slot: the light's color over 255 and its position, R^2 and k in the element's quarter-unit frame.</summary>
    private static BosXboxLightSlot Slot(BosWorldElement element, int index, BosWorldLight light, int slot,
        float centerDistance)
    {
        // ElementFrame returns R^-1 (L) x 0.25; x 16 gives R^-1 (L) x 4 exactly (a power of two).
        var (x, y) = BosWorldLighting.ElementFrame(element, light.X, light.Y, BosGroundArithmetic.ToNearest);
        var squared = light.Radius * light.Radius;
        return new BosXboxLightSlot
        {
            Light = index,
            Slot = slot,
            CenterDistanceSquared = centerDistance,
            Color = new Vector4(light.Red, light.Green, light.Blue, light.Alpha) * ColorScale,
            Position = new Vector3(x * 16f, y * 16f, light.Z * PositionScale),
            RadiusSquared = squared * RadiusSquaredScale,
            Falloff = 1f / squared * FalloffScale
        };
    }
}

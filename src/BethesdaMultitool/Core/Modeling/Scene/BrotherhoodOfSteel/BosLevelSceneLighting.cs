using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     One drawn element's vertex lighting (slice S11): the grid query's list, the light packet, and the color of every
///     pool vertex (PS2: the batches' pool vertices in batch order; Xbox: the mesh record's vertices).
/// </summary>
internal sealed class BosLevelSceneElementLight
{
    private BosLevelSceneElementLight(BosWorldVertexColor[] colors, BosWorldVertexColor unlit)
    {
        Colors = colors;
        Unlit = unlit;
        IsConstant = Array.TrueForAll(colors, color => color == colors[0]);
        Constant = colors.Length == 0 ? unlit : colors[0];
        uint minimum = 0xFFFFFFFF;
        uint maximum = 0;
        foreach (var color in colors)
        {
            Lit += color != unlit ? 1 : 0;
            AlphaChanged += color.Alpha != unlit.Alpha ? 1 : 0;
            AboveUnit += color.AboveUnit ? 1 : 0;
            minimum = Fold(minimum, color.Packed, Math.Min);
            maximum = Fold(maximum, color.Packed, Math.Max);
        }

        Minimum = colors.Length == 0 ? unlit : Unpack(minimum);
        Maximum = colors.Length == 0 ? unlit : Unpack(maximum);
    }

    /// <summary>The grid query's list, in list order (indices into the registered lights).</summary>
    public required IReadOnlyList<int> Candidates { get; init; }

    /// <summary>The light packet the builder writes for the element.</summary>
    public required BosWorldLightPacket Packet { get; init; }

    /// <summary>PS2: the first pool ordinal of each batch in <see cref="Colors" />; Xbox: [0].</summary>
    public required IReadOnlyList<int> BatchStarts { get; init; }

    /// <summary>Why the rule does not light the element (flags 0x2000 or 0x800; none on retail), or null.</summary>
    public string? Note { get; init; }

    /// <summary>Cf per pool vertex.</summary>
    public BosWorldVertexColor[] Colors { get; }

    /// <summary>The element's unlit color: min(255, B + A), alpha B_a.</summary>
    public BosWorldVertexColor Unlit { get; }

    /// <summary>True when every pool vertex has one color (the palette bake is exact).</summary>
    public bool IsConstant { get; }

    /// <summary>The one color of a constant element (the unlit color when it has no pool vertex).</summary>
    public BosWorldVertexColor Constant { get; }

    /// <summary>Pool vertices whose color is not the unlit color.</summary>
    public int Lit { get; }

    /// <summary>Pool vertices whose alpha is not the level's Af (a light's alpha reaches them).</summary>
    public int AlphaChanged { get; }

    /// <summary>Pool vertices above 0x80 on a channel.</summary>
    public int AboveUnit { get; }

    /// <summary>The per-channel minimum over the pool vertices.</summary>
    public BosWorldVertexColor Minimum { get; }

    /// <summary>The per-channel maximum over the pool vertices.</summary>
    public BosWorldVertexColor Maximum { get; }

    /// <summary>The lighting of an element whose pool vertices have <paramref name="colors" />.</summary>
    /// <param name="candidates">The query's list.</param>
    /// <param name="packet">The light packet.</param>
    /// <param name="colors">Cf per pool vertex.</param>
    /// <param name="batchStarts">The first pool ordinal of each batch.</param>
    /// <param name="unlit">The unlit color.</param>
    /// <param name="note">Why the rule does not light the element, or null.</param>
    /// <returns>The element's lighting with its counts.</returns>
    public static BosLevelSceneElementLight Create(IReadOnlyList<int> candidates, BosWorldLightPacket packet,
        BosWorldVertexColor[] colors, IReadOnlyList<int> batchStarts, BosWorldVertexColor unlit, string? note = null)
    {
        ArgumentNullException.ThrowIfNull(colors);
        return new BosLevelSceneElementLight(colors, unlit)
        {
            Candidates = candidates,
            Packet = packet,
            BatchStarts = batchStarts,
            Note = note
        };
    }

    /// <summary>Each byte of two packed colors combined by <paramref name="pick" /> (the per-channel minimum or maximum).</summary>
    private static uint Fold(uint a, uint b, Func<uint, uint, uint> pick)
    {
        uint result = 0;
        for (var shift = 0; shift < 32; shift += 8)
        {
            result |= pick((a >> shift) & 0xFF, (b >> shift) & 0xFF) << shift;
        }

        return result;
    }

    private static BosWorldVertexColor Unpack(uint packed)
    {
        return new BosWorldVertexColor((byte)packed, (byte)(packed >> 8), (byte)(packed >> 16), (byte)(packed >> 24));
    }
}

/// <summary>
///     A level's world vertex lighting for the scene reader (slice S11; V-LIGHT verifier rules 1 to 3, binding): the static
///     light set, its grid, the level's B and A, and per drawn element the colors of its pool vertices, with the census the
///     rows and diagnostics report.
/// </summary>
/// <remarks>
///     <para>
///         B is <see cref="BosLevelAmbient" />'s first-visit start state (R, G, B and the Af S10 established; the start-up
///         scripts' colors with their provenance live there, not duplicated here); A the level record's
///         <c>+0xC0..+0xC2</c>; the lights <see cref="BosWorldLightSet" /> (the start light standing on
///         <see cref="BosGroundQuery" />'s height, toward-zero arithmetic as S7 rules); candidates
///         <see cref="BosWorldLightGrid.Query" />; the colors <see cref="BosWorldLighting" />, the EE half rounded toward
///         zero (<see cref="Arithmetic" />).
///     </para>
///     <para>
///         The PS2 positions are the batches' stored pool positions plus the element position (the VIF's offset mode with
///         the element's STROW); the Xbox's the mesh record's SHORT3 positions plus the element position, so the PS2 rule
///         applies to the Xbox data unchanged (Assumed, <see cref="BosLevelSceneFormat.XboxLightingRuleId" />). An element
///         with flag 0x2000 (not drawn by the game) or 0x800 (drawn by another path, 0x001ACF58) is not lit by the rule and
///         takes the unlit color; no retail element sets either.
///     </para>
/// </remarks>
internal sealed class BosLevelSceneLighting
{
    /// <summary>Offset of A (R, G, B) in the level record: the world ambient slot charDirectional_LightD writes.</summary>
    public const int AmbientSlotOffset = 0xC0;

    /// <summary>Element flag 0x2000: the element draw 0x001AD800 skips the element.</summary>
    public const ushort HiddenFlag = 0x2000;

    /// <summary>Element flag 0x0800: the element draw takes another path (0x001ACF58).</summary>
    public const ushort OtherPathFlag = 0x0800;

    private BosLevelSceneLighting(BosWorldLightSet set, (byte Red, byte Green, byte Blue) ambient,
        BosWorldVertexColor baseColor, BosGroundArithmetic arithmetic)
    {
        Set = set;
        Grid = new BosWorldLightGrid(set.Kept);
        Ambient = ambient;
        Base = baseColor;
        Arithmetic = arithmetic;
    }

    /// <summary>The level's static light set.</summary>
    public BosWorldLightSet Set { get; }

    /// <summary>The grid of the kept lights.</summary>
    public BosWorldLightGrid Grid { get; }

    /// <summary>A, the ambient slot's color.</summary>
    public (byte Red, byte Green, byte Blue) Ambient { get; }

    /// <summary>B and Af: the level's first-visit start state.</summary>
    public BosWorldVertexColor Base { get; }

    /// <summary>How the EE half is rounded.</summary>
    public BosGroundArithmetic Arithmetic { get; }

    /// <summary>The unlit color, min(255, B + A), alpha B_a.</summary>
    public BosWorldVertexColor Unlit => BosWorldLighting.Unlit(Ambient, Base);

    /// <summary>Drawn elements lit by the rule.</summary>
    public int Elements { get; private set; }

    /// <summary>Their pool vertices.</summary>
    public long PoolVertices { get; private set; }

    /// <summary>Pool vertices whose color is not the unlit color.</summary>
    public long LitVertices { get; private set; }

    /// <summary>Pool vertices above 0x80 on a channel.</summary>
    public long AboveUnitVertices { get; private set; }

    /// <summary>Pool vertices whose alpha a light changes.</summary>
    public long AlphaVertices { get; private set; }

    /// <summary>Elements the query lists a light for.</summary>
    public int CandidateElements { get; private set; }

    /// <summary>Elements with a lit pool vertex.</summary>
    public int LitElements { get; private set; }

    /// <summary>Elements whose pool vertices share one color.</summary>
    public int ConstantElements { get; private set; }

    /// <summary>Elements the query lists more than three lights for (the fourth and later unused).</summary>
    public int MoreThanThree { get; private set; }

    /// <summary>The longest list.</summary>
    public int MaximumCandidates { get; private set; }

    /// <summary>Elements whose selection a light's <c>+0xDC</c> below 1 ended (none on retail).</summary>
    public int EndedByNormalClamp { get; private set; }

    /// <summary>Elements the rule does not light (flags 0x2000 or 0x800).</summary>
    public int Unlightable { get; private set; }

    /// <summary>The level's lighting (see the type remarks).</summary>
    /// <param name="inputs">The loaded level.</param>
    /// <param name="ambient">The level's static ambient (B and Af).</param>
    /// <param name="arithmetic">How the EE half is rounded (toward zero: the EE FPU).</param>
    /// <param name="startScripts">
    ///     False leaves out the start-up scripts' light entries (<see cref="BosWorldLightSet.StartLights" />,
    ///     <see cref="BosWorldLightSet.StartHides" />): the retail census's controls, never the scene's reading.
    /// </param>
    /// <returns>The lighting.</returns>
    public static BosLevelSceneLighting Build(BosLevelSceneInputs inputs, BosLevelAmbient ambient,
        BosGroundArithmetic arithmetic = BosGroundArithmetic.TowardZero, bool startScripts = true)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(ambient);
        var world = inputs.Level.World;
        var record = inputs.Level.Record;
        var set = BosWorldLightSet.Build(inputs.DataFile, inputs.DataFileBytes, inputs.Placements,
            startScripts ? record.Key : 0u, (x, y) => BosGroundQuery.Highest(world, x, y) is { } height ? height : 0f);
        var bytes = record.Fixed.Span;
        return new BosLevelSceneLighting(set,
            (bytes[AmbientSlotOffset], bytes[AmbientSlotOffset + 1], bytes[AmbientSlotOffset + 2]),
            new BosWorldVertexColor(ambient.StartRed, ambient.StartGreen, ambient.StartBlue, ambient.Alpha), arithmetic);
    }

    /// <summary>One drawable element's lighting, counted in the census.</summary>
    /// <param name="element">The element.</param>
    /// <param name="packet">Its decoded PS2 packet, or null.</param>
    /// <param name="record">Its decoded Xbox mesh record, or null.</param>
    /// <returns>The lighting.</returns>
    public BosLevelSceneElementLight Light(BosWorldElement element, BosLevelScenePacket? packet,
        BosLevelSceneMeshRecord? record)
    {
        ArgumentNullException.ThrowIfNull(element);
        var positions = new List<BosVifInt3>();
        var starts = new List<int>();
        if (packet is not null)
        {
            foreach (var (batch, _) in packet.Batches)
            {
                starts.Add(positions.Count);
                positions.AddRange(batch.Positions);
            }
        }
        else if (record?.Mesh is { } mesh)
        {
            starts.Add(0);
            positions.AddRange(mesh.Vertices.Select(static vertex => vertex.Position));
        }

        var unlightable = (element.Flags & (HiddenFlag | OtherPathFlag)) != 0;
        List<int> candidates = unlightable ? [] : Grid.Query(element.BoundsMin, element.BoundsMax, Arithmetic);
        var lightPacket = BosWorldLighting.Packet(element, candidates, Grid.Lights, Ambient, Arithmetic);
        var unlit = BosWorldLighting.Unlit(Ambient, Base);
        var colors = new BosWorldVertexColor[positions.Count];
        for (var i = 0; i < colors.Length; i++)
        {
            var stored = positions[i];
            colors[i] = lightPacket.HasPoints
                ? BosWorldLighting.Color(lightPacket,
                    new BosVifInt3(stored.X + element.PositionX, stored.Y + element.PositionY,
                        stored.Z + element.PositionZ), Base)
                : unlit;
        }

        var light = BosLevelSceneElementLight.Create(candidates, lightPacket, colors, starts, unlit,
            unlightable
                ? "flag 0x2000 or 0x0800: the element draw 0x001AD800 does not light the element; drawn with the unlit color"
                : null);
        Count(light, unlightable);
        return light;
    }

    private void Count(BosLevelSceneElementLight light, bool unlightable)
    {
        Elements++;
        PoolVertices += light.Colors.Length;
        var lit = light.Lit;
        LitVertices += lit;
        AboveUnitVertices += light.AboveUnit;
        AlphaVertices += light.AlphaChanged;
        CandidateElements += light.Candidates.Count > 0 ? 1 : 0;
        LitElements += lit > 0 ? 1 : 0;
        ConstantElements += light.IsConstant ? 1 : 0;
        MoreThanThree += light.Candidates.Count > BosWorldLighting.PointSlots ? 1 : 0;
        MaximumCandidates = Math.Max(MaximumCandidates, light.Candidates.Count);
        EndedByNormalClamp += light.Packet.EndedByNormalClamp ? 1 : 0;
        Unlightable += unlightable ? 1 : 0;
    }
}

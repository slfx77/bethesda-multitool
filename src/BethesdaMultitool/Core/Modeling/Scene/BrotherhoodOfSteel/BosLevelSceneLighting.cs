using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>Which console's world vertex light chain a level's elements are colored by.</summary>
internal enum BosLevelSceneLightChain
{
    /// <summary>
    ///     The PS2's (<see cref="BosWorldLighting" />, rule <c>bmt.bos.level.vertex-light/1</c>): B + A plus the first three
    ///     lights the grid lists, no normal term, bit-exact.
    /// </summary>
    Ps2,

    /// <summary>
    ///     The Xbox's own (<see cref="BosXboxWorldLighting" />, rule <c>bmt.bos.level.xbox-lighting/2</c>): B plus the four
    ///     nearest lights, each x max(0, N.L), no A.
    /// </summary>
    Xbox
}

/// <summary>
///     One drawn element's vertex lighting (slice S11; the Xbox's own chain since BOS-XBOX-LIGHT): the grid query's list,
///     the lights given a slot, and the color of every pool vertex (PS2: the batches' pool vertices in batch order; Xbox:
///     the mesh record's vertices).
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

    /// <summary>
    ///     The lights by slot from the highest slot down, null for an empty slot: PS2 slots 3, 2, 1 (the first three
    ///     listed), Xbox slots 3 to 0 (the four nearest, the nearest first).
    /// </summary>
    public required IReadOnlyList<int?> Slots { get; init; }

    /// <summary>The PS2 builder's packet (<see cref="BosLevelSceneLightChain.Ps2" />), or null under the Xbox chain.</summary>
    public BosWorldLightPacket? Packet { get; init; }

    /// <summary>The Xbox builder's packet (<see cref="BosLevelSceneLightChain.Xbox" />), or null under the PS2 chain.</summary>
    public BosXboxLightPacket? XboxPacket { get; init; }

    /// <summary>True when a listed light's <c>+0xDC</c> below 1 ended the PS2 selection (none on retail; never on the Xbox).</summary>
    public bool EndedByNormalClamp => Packet?.EndedByNormalClamp ?? false;

    /// <summary>PS2: the first pool ordinal of each batch in <see cref="Colors" />; Xbox: [0].</summary>
    public required IReadOnlyList<int> BatchStarts { get; init; }

    /// <summary>Why the rule does not light the element (flags 0x2000 or 0x800; none on retail), or null.</summary>
    public string? Note { get; init; }

    /// <summary>Cf per pool vertex.</summary>
    public BosWorldVertexColor[] Colors { get; }

    /// <summary>The element's unlit color: PS2 chain min(255, B + A), alpha B_a; Xbox chain B itself (no slot A).</summary>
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

    /// <summary>The lighting of a PS2-chain element whose pool vertices have <paramref name="colors" />.</summary>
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
        ArgumentNullException.ThrowIfNull(packet);
        ArgumentNullException.ThrowIfNull(colors);
        return new BosLevelSceneElementLight(colors, unlit)
        {
            Candidates = candidates,
            Slots = [.. packet.Points.Reverse().Select(static slot => slot?.Light)],
            Packet = packet,
            BatchStarts = batchStarts,
            Note = note
        };
    }

    /// <summary>The lighting of an Xbox-chain element whose mesh record's vertices have <paramref name="colors" />.</summary>
    /// <param name="candidates">The query's list.</param>
    /// <param name="packet">The Xbox light packet.</param>
    /// <param name="colors">Cf per mesh record vertex, on the PS2 scale.</param>
    /// <param name="unlit">The unlit color (B).</param>
    /// <param name="note">Why the rule does not light the element, or null.</param>
    /// <returns>The element's lighting with its counts.</returns>
    public static BosLevelSceneElementLight CreateXbox(IReadOnlyList<int> candidates, BosXboxLightPacket packet,
        BosWorldVertexColor[] colors, BosWorldVertexColor unlit, string? note = null)
    {
        ArgumentNullException.ThrowIfNull(packet);
        ArgumentNullException.ThrowIfNull(colors);
        return new BosLevelSceneElementLight(colors, unlit)
        {
            Candidates = candidates,
            Slots = packet.BySlot,
            XboxPacket = packet,
            BatchStarts = [0],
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
///     A level's world vertex lighting for the scene reader (slice S11; V-LIGHT verifier rules 1 to 3, binding; the Xbox's
///     own chain since BOS-XBOX-LIGHT): the static light set, its grid, the level's B and A, the console's chain, and per
///     drawn element the colors of its pool vertices, with the census the rows and diagnostics report.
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
///         the element's STROW), lit by the PS2 chain. An Xbox level is lit by the Xbox's own chain
///         (<see cref="BosXboxWorldLighting" />, <see cref="BosLevelSceneFormat.XboxLightingRuleId" />): the mesh record's
///         SHORT3 positions plus the element position and its NORMSHORT3 normals, the four nearest lights, no A, B the
///         same start state; its query and frame round to nearest (an x86 and the NV2A, Assumed,
///         <see cref="BosLevelSceneFormat.XboxLightingPrecisionRuleId" />). <see cref="Build" /> takes the chain from the
///         console unless told otherwise: the retail census lights the Xbox data by the PS2 chain as its control, never
///         the scene. An element with flag 0x2000 (not drawn by the game) or 0x800 (drawn by another path, 0x001ACF58) is
///         not lit by the rule and takes the unlit color; no retail element sets either.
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
        BosWorldVertexColor baseColor, BosGroundArithmetic arithmetic, BosLevelSceneLightChain chain)
    {
        Set = set;
        Grid = new BosWorldLightGrid(set.Kept);
        Ambient = ambient;
        Base = baseColor;
        Arithmetic = arithmetic;
        Chain = chain;
    }

    /// <summary>The level's static light set.</summary>
    public BosWorldLightSet Set { get; }

    /// <summary>The grid of the kept lights.</summary>
    public BosWorldLightGrid Grid { get; }

    /// <summary>A, the ambient slot's color (the record's; the Xbox chain has no ambient slot and never adds it).</summary>
    public (byte Red, byte Green, byte Blue) Ambient { get; }

    /// <summary>The chain the elements are colored by.</summary>
    public BosLevelSceneLightChain Chain { get; }

    /// <summary>B and Af: the level's first-visit start state.</summary>
    public BosWorldVertexColor Base { get; }

    /// <summary>How the EE half is rounded (PS2 chain); the Xbox chain's query and frame round to nearest.</summary>
    public BosGroundArithmetic Arithmetic { get; }

    /// <summary>The unlit color: PS2 min(255, B + A), alpha B_a; Xbox B itself.</summary>
    public BosWorldVertexColor Unlit => Chain == BosLevelSceneLightChain.Xbox
        ? BosXboxWorldLighting.Unlit(Base)
        : BosWorldLighting.Unlit(Ambient, Base);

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

    /// <summary>Elements the query lists more than three lights for (on the PS2 the fourth and later unused).</summary>
    public int MoreThanThree { get; private set; }

    /// <summary>Elements the query lists more than four lights for (on the Xbox the fifth and later unused).</summary>
    public int MoreThanFour { get; private set; }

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
    /// <param name="chain">
    ///     The chain; null takes the console's (the scene's reading). The PS2 chain over Xbox data is the retail census's
    ///     control only.
    /// </param>
    /// <returns>The lighting.</returns>
    public static BosLevelSceneLighting Build(BosLevelSceneInputs inputs, BosLevelAmbient ambient,
        BosGroundArithmetic arithmetic = BosGroundArithmetic.TowardZero, bool startScripts = true,
        BosLevelSceneLightChain? chain = null)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(ambient);
        var world = inputs.Level.World;
        var record = inputs.Level.Record;
        var set = BosWorldLightSet.Build(inputs.DataFile, inputs.DataFileBytes, inputs.Placements,
            startScripts ? record.Key : 0u, (x, y) => BosGroundQuery.Highest(world, x, y) is { } height ? height : 0f);
        var bytes = record.Fixed.Span;
        var selected = chain ?? ChainOf(inputs.Level.Platform);
        return new BosLevelSceneLighting(set,
            (bytes[AmbientSlotOffset], bytes[AmbientSlotOffset + 1], bytes[AmbientSlotOffset + 2]),
            new BosWorldVertexColor(ambient.StartRed, ambient.StartGreen, ambient.StartBlue, ambient.Alpha),
            selected == BosLevelSceneLightChain.Xbox ? BosGroundArithmetic.ToNearest : arithmetic, selected);
    }

    /// <summary>The chain a console's scene is lit by: its own.</summary>
    /// <param name="platform">The console.</param>
    /// <returns><see cref="BosLevelSceneLightChain.Xbox" /> for the Xbox, else the PS2's.</returns>
    public static BosLevelSceneLightChain ChainOf(BosPlatform platform)
    {
        return platform == BosPlatform.Xbox ? BosLevelSceneLightChain.Xbox : BosLevelSceneLightChain.Ps2;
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
        if (Chain == BosLevelSceneLightChain.Xbox)
        {
            return LightXbox(element, record);
        }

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

    /// <summary>One element under the Xbox chain: the mesh record's vertices and normals, the four nearest lights.</summary>
    private BosLevelSceneElementLight LightXbox(BosWorldElement element, BosLevelSceneMeshRecord? record)
    {
        var vertices = record?.Mesh?.Vertices ?? [];
        var unlightable = (element.Flags & (HiddenFlag | OtherPathFlag)) != 0;
        List<int> candidates = unlightable ? [] : Grid.Query(element.BoundsMin, element.BoundsMax, Arithmetic);
        var packet = BosXboxWorldLighting.Packet(element, candidates, Grid.Lights);
        var unlit = BosXboxWorldLighting.Unlit(Base);
        var colors = new BosWorldVertexColor[vertices.Count];
        for (var i = 0; i < colors.Length; i++)
        {
            var vertex = vertices[i];
            colors[i] = packet.HasLights
                ? BosXboxWorldLighting.Color(packet,
                    new BosVifInt3(vertex.Position.X + element.PositionX, vertex.Position.Y + element.PositionY,
                        vertex.Position.Z + element.PositionZ), vertex.Normal, Base)
                : unlit;
        }

        var light = BosLevelSceneElementLight.CreateXbox(candidates, packet, colors, unlit,
            unlightable
                ? "flag 0x2000 or 0x0800: the element draw does not light the element; drawn with the unlit color"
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
        MoreThanFour += light.Candidates.Count > BosXboxWorldLighting.SlotCount ? 1 : 0;
        MaximumCandidates = Math.Max(MaximumCandidates, light.Candidates.Count);
        EndedByNormalClamp += light.EndedByNormalClamp ? 1 : 0;
        Unlightable += unlightable ? 1 : 0;
    }
}

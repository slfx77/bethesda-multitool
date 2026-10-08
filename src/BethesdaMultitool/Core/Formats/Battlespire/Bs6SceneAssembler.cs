using System.Numerics;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;

namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>What a flat assembly produced, which sprite names the archive lacks, and which FLADs are markers.</summary>
/// <param name="Instances">One billboard per drawn flat.</param>
/// <param name="Placed">Every flat handed in, markers included.</param>
/// <param name="MissingSprites">Each FILN of a drawn flat that resolved to no drawable image, once, in first-seen order.</param>
/// <param name="Markers">
///     The FLADs GAME.EXE makes markers (object type 0x22) and never draws, with their kind, in level order: kept,
///     never billboarded (<see cref="Bs6FlatRules.MarkerReason" />).
/// </param>
internal sealed record Bs6FlatAssembly(
    IReadOnlyList<XnGineMeshInstance> Instances,
    int Placed,
    IReadOnlyList<string> MissingSprites,
    IReadOnlyList<Bs6FlatMarker> Markers);

/// <summary>What an assembly run resolved, and what it could not.</summary>
internal sealed record Bs6SceneAssembly(
    IReadOnlyList<XnGineMeshInstance> Instances,
    int Placed,
    int Resolved,
    IReadOnlyList<string> MissingNames)
{
    /// <summary>Placements whose mesh could not be resolved.</summary>
    public int Missing => Placed - Resolved;
}

/// <summary>
///     Places a Battlespire level's meshes into one scene. Each <c>OBJS/OBJD</c> names a mesh by
///     index into the level's <c>LFIL</c> list and carries a <c>POSI</c> and an <c>ANGS</c>.
///     <para>
///         <b>Units are measured, the rotation is read from GAME.EXE.</b> <c>POSI</c> is in world units,
///         the same units a mesh's points reach after the 1/256 divisor: on the retail <c>L8.BS6</c>
///         the placements span x −7,025..8,578 and z −11,586..4,418 while <c>7arch</c> alone is
///         212,992 native (832 world) units wide, so <c>POSI</c> cannot be native units. Its second
///         component is the vertical one — over every retail level its median span is 960 units
///         against 2,300 and 2,176 for the other two — and mesh space agrees (CHAIR.3D is tallest
///         in local Y, BOOK.3D thinnest). <c>ANGS</c> is in the same 2,048-per-turn units as
///         Daggerfall's RDB rotations (DaggerfallConnect's <c>RotationDivisor</c> is 2048/360);
///         retail values cluster on 0/512/1024/1536 with a maximum of 1,829, which fits and nothing
///         else does.
///     </para>
///     <para>
///         ⚑ <b>The rotation is GAME.EXE's own</b> (RE-27, 2026-10-06; capstone and unicorn on the
///         shipped V1.5 executable). The ANGS words are sign-extended into <c>sub_89004</c>
///         (0x3D8B0..0x3D8F7), which builds <c>Rz(C) Rx(A) Ry(-B)</c> from standard right-handed
///         rotations on the native frame, with A, B and C components 0, 1 and 2 and 2,048 units per
///         turn: <b>the yaw is NEGATED, the pitch and the roll are not</b>, and the yaw applies first,
///         then the pitch, then the roll. Emulated on 208 triples, that closed form is within 7.8e-7 of
///         the shipped code, while the unnegated yaw, the reversed order and the transpose are each
///         about 2 off. On the 7,426 retail placements the unnegated yaw moves exactly the 1,718
///         whose yaw is not a multiple of 1,024 (a half turn hides the sign).
///     </para>
///     <para>
///         The retail statistics below (2026-09-04) found the axes and the order by what the angles
///         are USED FOR; they agree with the executable but could not see the yaw's sign:
///     </para>
///     <list type="bullet">
///         <item>
///             Component 0 is the pitch that stands flat-authored geometry up. Of the 1,132
///             placements of meshes authored lying flat in Y, 51% carry a +/-90 degree component 0
///             (466 at 1536, 107 at 512); of the 3,334 placements of meshes already standing tall
///             in Y, 72% carry none. <c>L8.BS6</c> shows the mechanism directly: its ring of
///             <c>7volc1..14</c> wall panels are 5,120 units long in Z and as little as 0 units
///             thick in Y, each placed at ANGS (512, 0, 0), and standing them up yields exactly the
///             level's 5,410-unit vertical extent.
///         </item>
///         <item>
///             Component 1 is the yaw: it is the most-used component overall (3,118 non-zero
///             placements) and the dominant one on already-upright meshes (1,286 against component
///             2's 657) — which is what a facing angle looks like. Component 2 is the roll, the
///             rarest at 1,279.
///         </item>
///         <item>
///             ⚠ <c>L8</c>'s ring settles only the PITCH sign: each of its 14 panels is placed at ANGS
///             (512, 0, 0), and with the raw pitch all 14 face inward, toward the arena the player
///             fights in; negated, only 8 do. Every panel's yaw is 0, so the ring cannot see the yaw's
///             sign, and facing inward survives any isometry, so it cannot see chirality either. Until
///             2026-10-06 this class carried the ring's verdict over to the yaw and left it unnegated.
///         </item>
///         <item>
///             Order matters for the 32% of placements that set two or more components. Applying Y
///             then X then Z stands up 88.7% of the flat, Z-long panels among them, the best of the
///             six orders, which is the order <c>sub_89004</c> builds.
///         </item>
///     </list>
///     <para>
///         The transforms stay in the game's native Y-down frame. FALL.EXE, GAME.EXE and RG.EXE all
///         display that frame right-handed, so the GLB exporter maps it once by the proper half turn
///         about X (<see cref="XnGineGlbFrame.HalfTurnAboutX" />) and a level comes out as the game's,
///         not as its mirror image.
///     </para>
///     <para>
///         Three statistical probes tried first — marker burial, prop uprightness, prop
///         floor-contact clustering — each picked a different winner and are recorded here as dead
///         ends so they are not repeated. Burial is confounded (rotating an object changes the AABB
///         volume the score counts) and uprightness inverts the truth, scoring the legitimate
///         stand-up pitch as a prop being tipped over.
///     </para>
/// </summary>
internal static class Bs6SceneAssembler
{
    /// <summary>Angle units in a full turn, as Daggerfall's RDB rotations also use.</summary>
    public const float AngleUnitsPerTurn = 2048f;

    /// <summary>
    ///     The placement transform of one object, in the game's own Y-down space: GAME.EXE's
    ///     <c>Rz(C) Rx(A) Ry(-B)</c> on the ANGS components (A, B, C) = (0, 1, 2), so the yaw
    ///     applies first and NEGATED, then the pitch, then the roll, and the translation last.
    ///     <para>
    ///         ⚠ <c>System.Numerics</c> is ROW-vector, so the product lists the factors in the order
    ///         they apply; <c>CreateRotationY(a)</c> applied to a row vector is the standard Ry(a).
    ///     </para>
    /// </summary>
    public static Matrix4x4 Placement(Bs6Vector position, Bs6Vector angles)
    {
        const float scale = float.Tau / AngleUnitsPerTurn;
        return Matrix4x4.CreateRotationY(-(angles.Y * scale))
               * Matrix4x4.CreateRotationX(angles.X * scale)
               * Matrix4x4.CreateRotationZ(angles.Z * scale)
               * Matrix4x4.CreateTranslation(position.X, position.Y, position.Z);
    }

    /// <summary>
    ///     Places the level's FLATS that GAME.EXE draws: the character sprites and the fires.
    ///     <para>
    ///         ⚑ Separate from <see cref="Assemble" /> deliberately: a flat resolves by NAME through
    ///         <c>BSI.BSA</c> while a mesh resolves by number through the mesh archives, and the two
    ///         had been wrongly coupled — the board recorded flats as blocked on the undecoded mesh
    ///         textures, which they never were. See <see cref="Bs6FlatBillboard" />.
    ///     </para>
    ///     <para>
    ///         ⚑ A FLAD whose FILN matches one of GAME.EXE's nine marker tests (start, rstart, bstart, restart,
    ///         trigger, stuff, monster1, monster2, user; <see cref="Bs6FlatRules.MarkerRules" />) is a marker the game
    ///         never draws: it is kept in <see cref="Bs6FlatAssembly.Markers" /> with its kind and never asked of
    ///         <paramref name="sizeOf" />. Retail: 2,182 markers, 90 drawn flats. Until 2026-10-07 every FLAD got a
    ///         billboard, and the markers' 64 x 64 placeholder art filled the levels.
    ///     </para>
    /// </summary>
    /// <param name="flats">The level's flats.</param>
    /// <param name="sizeOf">
    ///     Sprite name to the bound image's pixel size and BHDR +22 draw scale, or null when the archive has no drawable
    ///     image of that name (<see cref="BattlespireFlatSpriteSource.SizeOf" />).
    /// </param>
    /// <param name="register">Sprite name → the texture record index the billboard is keyed by.</param>
    /// <remarks>
    ///     Takes the flat list rather than the whole <see cref="Bs6File" /> for the same reason the
    ///     Daggerfall assemblers take their sub-records: that type is constructible only by its
    ///     parser, and placement needs nothing else from it.
    /// </remarks>
    public static Bs6FlatAssembly AssembleFlats(
        IReadOnlyList<Bs6Flat> flats, Func<string, Bs6FlatSpriteSize?> sizeOf, Func<string, int> register)
    {
        ArgumentNullException.ThrowIfNull(flats);
        ArgumentNullException.ThrowIfNull(sizeOf);
        ArgumentNullException.ThrowIfNull(register);

        var instances = new List<XnGineMeshInstance>();
        var missing = new List<string>();
        var markers = new List<Bs6FlatMarker>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var flat in flats)
        {
            if (string.IsNullOrEmpty(flat.FileName))
            {
                continue;
            }

            if (Bs6FlatRules.MarkerRuleOf(flat.FileName) is { } rule)
            {
                markers.Add(new Bs6FlatMarker(flat, rule));
                continue;
            }

            var size = sizeOf(flat.FileName);
            if (size is null)
            {
                if (seen.Add(flat.FileName))
                {
                    missing.Add(flat.FileName);
                }

                continue;
            }

            var mesh = Bs6FlatBillboard.Build(
                register(flat.FileName), size.Value.Width, size.Value.Height, size.Value.DrawScale);

            // ⚠ Position only. A flat carries no ANGS, and SCAL is 0 on 2,262 of the 2,272 retail
            // flats (GAME.EXE adds 0 for a FLAT), so the size is the sprite's own and nothing rotates.
            instances.Add(new XnGineMeshInstance(
                mesh,
                Matrix4x4.CreateTranslation(flat.Position.X, flat.Position.Y, flat.Position.Z),
                $"flat_{flat.Id}_{flat.FileName}"));
        }

        return new Bs6FlatAssembly(instances, flats.Count, missing, markers);
    }

    /// <summary>
    ///     Builds the scene. <paramref name="resolve" /> maps an <c>LFIL</c> name — extensionless in
    ///     every retail level, e.g. <c>7arch</c> — to a decomposed mesh, or null when the archive
    ///     holds no such record. Missing names are reported rather than thrown on: two retail
    ///     entries are not levels at all, and a level may list a mesh that ships loose.
    /// </summary>
    public static Bs6SceneAssembly Assemble(Bs6File level, Func<string, XnGineTriangleMesh?> resolve)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(resolve);

        var instances = new List<XnGineMeshInstance>(level.Objects.Count);
        var missing = new List<string>();
        var seenMissing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var placed = 0;

        foreach (var placement in level.Objects)
        {
            if (placement.MeshIndex < 0 || placement.MeshIndex >= level.MeshNames.Count)
            {
                continue;
            }

            placed++;
            var name = level.MeshNames[placement.MeshIndex];
            var mesh = resolve(name);
            if (mesh is null)
            {
                if (seenMissing.Add(name))
                {
                    missing.Add(name);
                }

                continue;
            }

            instances.Add(new XnGineMeshInstance(
                mesh,
                Placement(placement.Position, placement.Angles),
                $"{name}_{placement.Id}"));
        }

        return new Bs6SceneAssembly(instances, placed, instances.Count, missing);
    }
}

using System.Numerics;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>What an assembly produced, and what it could not resolve.</summary>
internal sealed record DaggerfallBlockAssembly(
    IReadOnlyList<XnGineMeshInstance> Instances,
    int Placed,
    int Resolved,
    IReadOnlyList<uint> MissingIds);

/// <summary>
///     Assembles a Daggerfall RMB block into placed meshes, so a block can be viewed or exported as
///     one scene rather than as a diagnostic plan.
///     <para>
///         The placement rules: a model's ARCH3D id is <c>ObjectId1 * 100 + ObjectId2</c>; it is
///         rotated about Y in <see cref="AngleUnitsPerTurn" /> units per full turn; and it is
///         offset by its sub-block's own position and rotation, exactly as FALL.EXE composes them
///         (see <see cref="TransformFor" />).
///     </para>
///     <para>
///         ⚠⚠
///         <b>
///             The angle unit is 2,048 per TURN, so a stored unit is 360/2048 of a degree — it is
///             DIVIDED by 5.68889, never multiplied by it.
///         </b>
///         This file multiplied until 2026-09-06,
///         which skewed every rotated sub-block by a factor of 32.36 (a quarter turn rendered as
///         32.7 degrees, a half turn as 65.4). Three independent retail populations settle it:
///     </para>
///     <list type="bullet">
///         <item>
///             The 9,005 RMB sub-block rotations take EXACTLY FOUR distinct values — 0, 512, 1,024
///             and 1,536 — and nothing else. Those are the four cardinal orientations a city block
///             can take, which fixes 512 as a right angle.
///         </item>
///         <item>
///             92.07% of the 236,250 RMB per-model rotations lie in <c>[0, 2048)</c> — one turn's
///             worth — with the same four cardinals taking 66.6% of all placements and the next
///             tier (513, 1, 1,025, 1,537) sitting a fine nudge off a cardinal.
///         </item>
///         <item>
///             96.0% of the 22,961 RDB model rotations are multiples of 512, while X and Z are zero
///             on 97.9% because dungeon models stand upright.
///         </item>
///     </list>
///     <para>
///         ⚑ The oracle that settles it rather than merely fitting it is each block's own authored
///         64x64 AUTOMAP, which is independent of the placement fields. Scored on the population
///         rotation actually MOVES (a rotated sub-block, a model at least 512 units off its origin),
///         2,048-per-turn puts 32 of 32 models on a built automap cell; the old 63.28-per-turn
///         reading manages 5 of 30, which is WORSE than applying no rotation at all (17 of 32).
///         ⚠ Measured on the whole corpus the gap collapses to 0.86 against 0.80 — most placements
///         sit too near their sub-block origin for any rotation to move them, so the affected
///         population is the only one that can discriminate.
///     </para>
///     <para>
///         ⚑ <b>The SIGN is read from FALL.EXE</b> (RE-26, 2026-10-06): every yaw is Ry(-yaw) on the
///         native frame (build_rotation_3x3 0x137000 for the mesh, sub_8302D for a model's offset:
///         <c>x' = c x - s z</c>, <c>z' = s x + c z</c>, emulated on 304 cases within 1.97 units while
///         Ry(+yaw) is 7,888 off). The automap oracle cannot see it: both signs score 32 of 32 on
///         the affected subset.
///     </para>
///     <para>
///         ⚑ <b>The only reflection is the sub-block's POSITION, about the block's far edge.</b>
///         load_city_blocks puts a block's origin at <c>Z0 = base.z + ((row + 1) &lt;&lt; 12)</c>
///         (0x1ED3C..0x1ED4F) and sub_1E854 places a sub-block at <c>Z = Z0 - slot.z</c>
///         (0x1E88E..0x1E8C1); a model's offset is turned by its sub-block's Ry(-yaw) and added
///         UNREFLECTED (0x84BFF..0x84C2B), and no geometry is ever reflected. The engine displays
///         that native frame right-handed, so the GLB exporter maps it once by the proper half turn
///         about X (<see cref="XnGineGlbFrame.HalfTurnAboutX" />).
///     </para>
///     <para>
///         ⛔ Until 2026-10-06 this class turned by Ry(+yaw) and then mirrored the SUMMED position
///         (<c>z -> 4096 - z</c>), a reflection that only compensated the exporter's former Y flip.
///         That is no rigid image of the engine's block (RESIAL07.RMB affine rms 80,854) and put 28
///         of the 9,982 retail exterior sub-block models outside their own block square, where the
///         engine's composition puts none.
///     </para>
/// </summary>
internal static class DaggerfallBlockSceneAssembler
{
    /// <summary>Side of one block in Daggerfall's coordinate units.</summary>
    public const int BlockSideUnits = 4096;

    /// <summary>
    ///     Y rotation units in a full turn, so a quarter turn is exactly 512 units. The same scale
    ///     the sibling engine uses (<see cref="Battlespire.Bs6SceneAssembler.AngleUnitsPerTurn" />)
    ///     and the reciprocal of <see cref="DaggerfallRmbBlock.RotationDivisor" />'s 2048/360.
    /// </summary>
    public const float AngleUnitsPerTurn = 2048f;

    /// <summary>Stored units in a quarter turn, the only rotation retail city blocks use.</summary>
    public const int QuarterTurnUnits = 512;

    /// <summary>
    ///     Places every model of every sub-block, resolving meshes through <paramref name="resolve" />.
    /// </summary>
    /// <param name="blockName">Name of the block, used to label the placed instances.</param>
    /// <param name="subRecords">The block's sub-blocks.</param>
    /// <param name="resolve">ARCH3D object id → mesh, or null when the archive has no such record.</param>
    /// <param name="interior">Place the interior object sets rather than the exterior ones.</param>
    /// <remarks>
    ///     Takes the sub-records rather than the whole <see cref="DaggerfallRmbBlock" /> deliberately:
    ///     that type is constructible only by its parser, and placement needs nothing else from it.
    /// </remarks>
    public static DaggerfallBlockAssembly Assemble(
        string blockName,
        IReadOnlyList<DaggerfallRmbSubRecord> subRecords,
        Func<uint, XnGineTriangleMesh?> resolve,
        bool interior = false)
    {
        ArgumentNullException.ThrowIfNull(blockName);
        ArgumentNullException.ThrowIfNull(subRecords);
        ArgumentNullException.ThrowIfNull(resolve);

        var instances = new List<XnGineMeshInstance>();
        var missing = new List<uint>();
        var placed = 0;

        foreach (var sub in subRecords)
        {
            var set = interior ? sub.Interior : sub.Exterior;
            foreach (var model in set.Models)
            {
                placed++;

                var mesh = resolve(model.ModelId);
                if (mesh is null)
                {
                    if (!missing.Contains(model.ModelId))
                    {
                        missing.Add(model.ModelId);
                    }

                    continue;
                }

                instances.Add(new XnGineMeshInstance(
                    mesh, TransformFor(sub, model), $"{blockName}_{sub.Index:D2}_{model.ModelId}"));
            }
        }

        return new DaggerfallBlockAssembly(instances, placed, instances.Count, missing);
    }

    /// <summary>
    ///     Builds one model's placement in the engine's native frame, for a block at column 0, row 0
    ///     and base 0: <c>W = (slot.x, 0, 4096 - slot.z) + Ry(-theta) (Pm + Ry(-psi) n)</c>, with
    ///     theta the sub-block's yaw, psi the model's and Pm the model's offset (FALL.EXE, see the
    ///     type remarks).
    ///     <para>
    ///         ⚠ <c>System.Numerics</c> is ROW-vector, so composing <c>A * B</c> applies A THEN B.
    ///         The model's own transform must therefore come first in the product, not last.
    ///         <c>CreateRotationY(a)</c> applied to a row vector is the standard Ry(a).
    ///     </para>
    ///     <para>
    ///         ⚠ Not modeled: FALL.EXE's vertical rule for sub-block models (0x84C38..0x84CB0; only 2 of
    ///         the 9,982 retail exterior models have y &gt; 0), terrain heights and the city layout. The
    ///         interior object sets take the same composition, which FALL.EXE was not read for.
    ///     </para>
    /// </summary>
    public static Matrix4x4 TransformFor(DaggerfallRmbSubRecord sub, DaggerfallRmbModel model)
    {
        ArgumentNullException.ThrowIfNull(sub);

        const float scale = float.Tau / AngleUnitsPerTurn;

        var model2Sub =
            Matrix4x4.CreateRotationY(-(model.YRotation * scale)) *
            Matrix4x4.CreateTranslation(model.XPos, model.YPos, model.ZPos);

        // The sub-block's POSITION is the one reflection FALL.EXE makes, about the block's far edge
        // (Z = Z0 - slot.z with Z0 = 4096 for row 0). The model's offset turns with the sub-block and
        // is added unreflected.
        var sub2Block =
            Matrix4x4.CreateRotationY(-(sub.YRotation * scale)) *
            Matrix4x4.CreateTranslation(sub.XPos, 0, BlockSideUnits - sub.ZPos);

        return model2Sub * sub2Block;
    }
}

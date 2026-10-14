using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     A Brotherhood of Steel level's walk collision, the engine's own over the world's ground tables (the walk reverse
///     engineering of 2026-10-13 and its independent verifier, whose section 12 is this provider's brief): the radius floor
///     search as the ground and the swept circle as the walls, both at the player's radius
///     (<see cref="BosLevelWorldWalkMotion.Radius" />, 22.68). It is the document's FULL collision
///     (<c>WorldSceneDocument.Collision</c>), so the world view walks with it alone: no drawn geometry is collided, as no
///     movement routine of the engine reads it.
/// </summary>
/// <remarks>
///     <para>
///         <b>Ground</b> (<see cref="SampleGround" />): <see cref="BosGroundFloorSearch.Floor" /> at the eye's column, the
///         highest walkable sample whose corner lies within 22.68 whatever the eye's height (0x001A98A0, the player's floor
///         at spawn 0x00143EE4 and after every physics substep 0x00181FA4); none where nothing qualifies.
///     </para>
///     <para>
///         <b>Walls</b> (<see cref="ResolveHorizontal" />). The feet stand <see cref="BosLevelWorldWalkMotion.EyeHeight" />
///         below the eye. The move is swept with <see cref="BosGroundSweep.Sweep" /> at radius 22.68 from the floor under
///         the feet, floor(feet), with no vertical term (the verifier's step rule: the engine's own vertical term only
///         offsets the hover its walking body keeps 0.2 to 0.4 above the floor, so a sample blocks when it is an obstruction
///         or stands 12 or more above the floor under the feet; a rise of 11 passes). At a contact the move is clipped,
///         the body is set back <see cref="ContactOffset" /> along the contact's normal, and the rest of the move slides
///         along the wall (its part into the wall removed), swept again and clipped at its own first contact with no further
///         slide. Then the floor-rise stop [0x00181FAC..0x00181FF0]: a move whose end has a floor more than
///         <see cref="BosGroundSweep.RiseLimit" /> above the feet is refused whole (the engine turns it into a wall whose
///         normal is minus the velocity, a full stop). The answer is never longer than the request.
///     </para>
///     <para>
///         <b>No ceiling</b>: no movement routine tests one (the verifier read the 95-function physics closure).
///     </para>
///     <para>
///         Not reproduced (the Shared walk cannot express them; <see cref="BosLevelWorldWalkMotion.NotReproduced" />): the
///         engine's walls while the body rises (any higher floor), its second-contact corner stop (it restores the substep's
///         x and y), its push-back by |v.n| x dt (the provider sees no velocity, so it sets back a fixed
///         <see cref="ContactOffset" />), restitution and friction, and the actor and object cylinders.
///     </para>
/// </remarks>
internal sealed class BosLevelWorldCollision : ICameraCollisionProvider
{
    /// <summary>
    ///     How far a contact sets the body back along the wall's normal, world units (Assumed): more than the sweep's 0.01
    ///     sample-unit (0.04-unit) path slack, so a slide along the touched corner does not meet it again.
    /// </summary>
    public const float ContactOffset = 0.1f;

    /// <summary>Wraps a parsed world.</summary>
    /// <param name="world">The world (its ground tables).</param>
    public BosLevelWorldCollision(BosWorldFile world)
    {
        ArgumentNullException.ThrowIfNull(world);
        World = world;
    }

    /// <summary>The world whose ground tables are walked.</summary>
    public BosWorldFile World { get; }

    /// <inheritdoc />
    public bool CanSampleGround => true;

    /// <inheritdoc />
    public bool CanSampleCeiling => false;

    /// <inheritdoc />
    public bool CanResolveHorizontal => true;

    /// <summary>The player's floor at a world column: the floor search at radius 22.68 (see the type remarks).</summary>
    /// <param name="world">The world.</param>
    /// <param name="x">World x.</param>
    /// <param name="y">World y.</param>
    /// <returns>The height, world units, or null where the search finds no walkable sample (or a coordinate is not finite).</returns>
    public static float? Ground(BosWorldFile world, float x, float y)
    {
        ArgumentNullException.ThrowIfNull(world);
        return BosGroundFloorSearch.Floor(world, x, y, BosLevelWorldWalkMotion.Radius) is { } height
            ? (float)height
            : null;
    }

    /// <inheritdoc />
    public float? SampleGround(Vector3 eye, Vector3 worldUp, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Ground(World, eye.X, eye.Y);
    }

    /// <inheritdoc />
    public float? SampleCeiling(Vector3 eye, Vector3 worldUp, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return null;
    }

    /// <inheritdoc />
    public Vector3 ResolveHorizontal(Vector3 eye, Vector3 requestedDisplacement, Vector3 worldUp,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var request = new Vector2(requestedDisplacement.X, requestedDisplacement.Y);
        var feet = eye.Z - BosLevelWorldWalkMotion.EyeHeight;
        if (request == Vector2.Zero || !float.IsFinite(request.X) || !float.IsFinite(request.Y) ||
            !float.IsFinite(feet))
        {
            return Vector3.Zero;
        }

        var reference = MathF.Floor(feet);
        var start = new Vector2(eye.X, eye.Y);
        var end = Clip(start, request, reference, out var contact);
        if (contact is { } wall)
        {
            var remainder = request * (1 - wall.Fraction);
            var slide = remainder - wall.Normal * MathF.Min(Vector2.Dot(remainder, wall.Normal), 0f);
            if (slide != Vector2.Zero)
            {
                end = Clip(end, slide, reference, out _);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (Ground(World, end.X, end.Y) is { } floor && floor - (double)feet > BosGroundSweep.RiseLimit)
        {
            return Vector3.Zero;
        }

        var displacement = end - start;
        var length = displacement.Length();
        var limit = request.Length();
        if (length > limit)
        {
            displacement *= limit / length;
        }

        return float.IsFinite(displacement.X) && float.IsFinite(displacement.Y)
            ? new Vector3(displacement, 0)
            : Vector3.Zero;
    }

    /// <summary>
    ///     Where a move from <paramref name="start" /> ends: its end when nothing blocks it, else its first contact set back
    ///     <see cref="ContactOffset" /> along the contact's normal.
    /// </summary>
    private Vector2 Clip(Vector2 start, Vector2 move, float reference, out BosGroundSweepContact? contact)
    {
        contact = BosGroundSweep.Sweep(World, BosLevelWorldWalkMotion.Radius, new Vector3(start, reference),
            new Vector3(move, 0));
        return contact is { } wall ? start + move * wall.Fraction + wall.Normal * ContactOffset : start + move;
    }
}

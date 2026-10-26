using System.Buffers.Binary;
using System.Collections.Frozen;
using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>What an entity class does with a model it attaches (<see cref="OblivionPspPlacementRules.RoleOf" />).</summary>
internal enum OblivionPspPlacementRole
{
    /// <summary>A class outside the read sets: its attachments are not a model of this path.</summary>
    None,

    /// <summary>Attaches a clone of its model and adds it to the zone world: a placed object.</summary>
    Drawn,

    /// <summary>Its attached model is data, never resolved (slot 3 is the frame-only 0x4343C).</summary>
    DataOnly,

    /// <summary>CSkyDome: drawn by the zone's sky path (0x62474), not as a placed object.</summary>
    SkyDome
}

/// <summary>Where a placement's model comes from.</summary>
internal enum OblivionPspPlacedModelKind
{
    /// <summary>The first <c>rwID_CLUMP</c> the entity attaches (0x185ADC).</summary>
    Clump,

    /// <summary>The first CLUMP of the first <c>rwID_RWS</c> attachment (0x17134), when no CLUMP is attached.</summary>
    Rws
}

/// <summary>A placement's model resource.</summary>
/// <param name="Kind">Where the model comes from.</param>
/// <param name="Resource">The attached resource.</param>
internal sealed record OblivionPspModelChoice(OblivionPspPlacedModelKind Kind, OblivionPspResourceWrapper Resource);

/// <summary>
///     The placed-object rules of an Oblivion PSP zone entity: which classes draw the model they attach, which model, when
///     the game hides it at load, and where it stands. Read from the EBOOT and bound by the placed-objects verifier
///     (<c>TestOutput/oblivion-psp-placed-objects-re-20261016-verify/VERDICT.txt</c>, sections 3 and 5).
/// </summary>
/// <remarks>
///     <para>
///         <b>Class gate</b> (claim 2, READ; 2007-1-31): a class draws a clump when its slot 3 (+0x18 of the +0x5C vtable) is
///         the base clump attach 0x42B78 or an override calling it and its activation adds the clone to the zone world
///         (0x429AC -> 0x42944 -> RpWorldAddClump 0x1E72A0 on the CZone's first world): <see cref="DrawnClasses" />. The
///         loader calls the +0x40 interface (attach +0x20, activation +0x10), whose entries are those slots for every drawn
///         class (correction C7). AreaTriggerBox, ZoneTrigger, CPatrolPoint and CZone have the frame-only 0x4343C: their
///         CLUMP is data (<see cref="DataOnlyClasses" />). CSkyDome is drawn by the sky path, camera-centered, first, with
///         depth writes off (claim 18), not as a placed object: <see cref="OblivionPspPlacedObjectSet.SkyDomes" />.
///     </para>
///     <para>
///         <b>Model</b> (claim 1, READ): 0x42A74 attaches once; with no clump it takes 0x185ADC = the FIRST command-0
///         attachment whose type is <c>rwID_CLUMP</c> (0x182FA0 stops at the first match, 0x183078), cloned; else the RWS path
///         0x17134 = the first <c>rwID_RWS</c> attachment and its first CLUMP entry; else nothing. Later attachments of the
///         same type are ignored.
///     </para>
///     <para>
///         <b>Hidden at load</b> (claim 4 and correction C1, READ and EMULATED): system command 4 is read by 0x42C3C case 4
///         as its first data word, visible = (value == 0) (sltiu 0x42CF8), and 0x42BE4 clears rpATOMICRENDER on every atomic
///         when not visible. Classes whose slot-13 reader reaches 0x42C3C honor it; CDoor, CRotator and CPathFollower read
///         their commands with 0x4C518, which never calls 0x42C3C, so command 4 does NOT hide them
///         (<see cref="HideCommandIgnoredClasses" />). A CSceneObject also hides when its own command 0 is 0 (0x45E00:
///         1 or -1 read as 1, 0 as 0; activation 0x4600C hides when +0xD4 is 0). Assumed: commands are applied in stream
///         order, so the last occurrence decides; retail carries one of each, so no retail count depends on it (the
///         verifier's enumeration tests any occurrence).
///     </para>
///     <para>
///         <b>Transform</b> (claims 7 and 8, READ and EMULATED): attach stores the CLONE's root frame as the object's frame
///         (SetFrame 0x43434) and resets it to the identity (RwFrameSetIdentity 0x2143A0 at 0x42B4C); command 1 copies the 16
///         stored words into that root's modeling matrix (0x183554 -> 0x183570). The node body loads each atomic's LTM into
///         the GE model matrix as is (0x1F205C..0x1F20AC). So for an atomic, with row vectors,
///         <c>world(v) = [v, 1] x Lc x E</c>: <c>Lc</c> = M(atomic frame) x M(parent) x ... x M(child of the root), stopping
///         BEFORE the root, whose stored matrix is discarded (<see cref="BelowRoot" />); <c>E</c> = the command-1 rows with
///         the fourth column forced to (0, 0, 0, 1) (<see cref="Placement" />). Scale and shear in E are kept; no transpose,
///         no axis change. Emulated end to end: the game rule within 1e-6, root kept 3.75 away, hierarchy ignored 3.00,
///         order swapped 30.95, E transposed 2.82.
///     </para>
/// </remarks>
internal static class OblivionPspPlacementRules
{
    /// <summary>The declared type of an RWS resource.</summary>
    public const string RwsType = "rwID_RWS";

    /// <summary>The system command whose non-zero first word hides a placement at load.</summary>
    public const uint HideCommand = 4;

    /// <summary>The class whose own section carries a second visibility word.</summary>
    public const string SceneObjectClass = "CSceneObject";

    /// <summary>The <c>CSceneObject</c> command whose zero hides the placement.</summary>
    public const uint SceneObjectVisibleCommand = 0;

    /// <summary>The sky dome class.</summary>
    public const string SkyDomeClass = "CSkyDome";

    /// <summary>The frame the clump's root is (RenderWare's clump frame: the frame list's first frame).</summary>
    public const int RootFrame = 0;

    /// <summary>
    ///     rpATOMICRENDER, the stored atomic flag the world render draws by (0x1E43DC; the hide helper 0x15457C clears it).
    /// </summary>
    public const uint AtomicRenderFlag = 0x04;

    /// <summary>The classes that draw the model they attach (see the type remarks).</summary>
    public static FrozenSet<string> DrawnClasses { get; } = new[]
    {
        "CSceneObject", "CStaticObject", "CContainerBehaviour", "CDoor", "CRotator", "CPathFollower",
        "CStyledSceneObject", "CPhysicsObject", "CSolidObject", "CAnimatedStaticObject", "CSmashableObject",
        "CFogEffect", "CFogEffectGround"
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>The classes whose attached model is data (see the type remarks).</summary>
    public static FrozenSet<string> DataOnlyClasses { get; } =
        new[] { "AreaTriggerBox", "ZoneTrigger", "CPatrolPoint", "CZone" }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>The drawn classes whose command reader ignores system command 4 (0x4C518; correction C1).</summary>
    public static FrozenSet<string> HideCommandIgnoredClasses { get; } =
        new[] { "CDoor", "CRotator", "CPathFollower" }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>The fog-volume classes, whose clone is drawn but whose layer atomics are not decoded (verdict A6).</summary>
    public static FrozenSet<string> FogEffectClasses { get; } =
        new[] { "CFogEffect", "CFogEffectGround" }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>What a class does with a model it attaches (see the type remarks).</summary>
    /// <param name="className">The entity's class.</param>
    /// <returns>The role.</returns>
    public static OblivionPspPlacementRole RoleOf(string className)
    {
        ArgumentNullException.ThrowIfNull(className);
        if (DrawnClasses.Contains(className))
        {
            return OblivionPspPlacementRole.Drawn;
        }

        if (DataOnlyClasses.Contains(className))
        {
            return OblivionPspPlacementRole.DataOnly;
        }

        return string.Equals(className, SkyDomeClass, StringComparison.Ordinal)
            ? OblivionPspPlacementRole.SkyDome
            : OblivionPspPlacementRole.None;
    }

    /// <summary>
    ///     The model an entity attaches (see the type remarks): its first <c>rwID_CLUMP</c> attachment in stored order, else
    ///     its first <c>rwID_RWS</c> attachment, else null.
    /// </summary>
    /// <param name="entity">The entity.</param>
    /// <param name="find">Resolves an attached GUID to the entry's first resource with it, or null.</param>
    /// <returns>The model, or null.</returns>
    public static OblivionPspModelChoice? ChooseModel(OblivionPspEntity entity,
        Func<Guid, OblivionPspResourceWrapper?> find)
    {
        ArgumentNullException.ThrowIfNull(entity);
        ArgumentNullException.ThrowIfNull(find);
        OblivionPspResourceWrapper? rws = null;
        foreach (var guid in entity.Attachments)
        {
            if (find(guid) is not { } resource)
            {
                continue;
            }

            if (string.Equals(resource.TypeName, OblivionPspResourceWrapper.ClumpType, StringComparison.Ordinal))
            {
                return new OblivionPspModelChoice(OblivionPspPlacedModelKind.Clump, resource);
            }

            if (rws is null && string.Equals(resource.TypeName, RwsType, StringComparison.Ordinal))
            {
                rws = resource;
            }
        }

        return rws is null ? null : new OblivionPspModelChoice(OblivionPspPlacedModelKind.Rws, rws);
    }

    /// <summary>Why the game hides a drawn placement at load, or null when it shows it (see the type remarks).</summary>
    /// <param name="entity">The entity, of a drawn class.</param>
    /// <returns>The reason, or null.</returns>
    public static string? HiddenReason(OblivionPspEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        var culture = CultureInfo.InvariantCulture;
        var hide = LastWord(entity, OblivionPspEntity.SystemCommandsSection, HideCommand);
        if (hide is { } word && word != 0 && !HideCommandIgnoredClasses.Contains(entity.ClassName))
        {
            return string.Create(culture,
                $"system command 4 is 0x{word:X8} (0x42C3C case 4: a non-zero word hides the clone at load)");
        }

        if (string.Equals(entity.ClassName, SceneObjectClass, StringComparison.Ordinal) &&
            LastWord(entity, SceneObjectClass, SceneObjectVisibleCommand) is 0u)
        {
            return "CSceneObject command 0 is 0 (0x45E00; the activation 0x4600C hides the clone)";
        }

        return null;
    }

    /// <summary>
    ///     E: the entity's command-1 rows (right, up, at, position) with the fourth column (0, 0, 0, 1); the identity for an
    ///     entity without command 1 (none in retail).
    /// </summary>
    /// <param name="entity">The entity.</param>
    /// <returns>The placement.</returns>
    public static Matrix4x4 Placement(OblivionPspEntity entity)
    {
        ArgumentNullException.ThrowIfNull(entity);
        return entity.Matrix?.ToMatrix4x4() ?? Matrix4x4.Identity;
    }

    /// <summary>
    ///     Lc: the modeling matrices from a frame up to, NOT including, the clump's root (frame 0), multiplied child first
    ///     (row vectors); the identity for the root itself. Null when the parent chain does not reach the root.
    /// </summary>
    /// <param name="frames">The clump's frames.</param>
    /// <param name="frameIndex">The atomic's frame.</param>
    /// <returns>Lc, or null.</returns>
    public static Matrix4x4? BelowRoot(IReadOnlyList<RwClumpFrame> frames, int frameIndex)
    {
        ArgumentNullException.ThrowIfNull(frames);
        var result = Matrix4x4.Identity;
        var frame = frameIndex;
        var steps = 0;
        while (frame != RootFrame)
        {
            if (frame < 0 || frame >= frames.Count || steps >= frames.Count)
            {
                return null;
            }

            result *= frames[frame].LocalTransform;
            frame = frames[frame].ParentIndex;
            steps++;
        }

        return result;
    }

    /// <summary>An atomic's world matrix: Lc x E (row vectors).</summary>
    /// <param name="belowRoot">Lc (<see cref="BelowRoot" />).</param>
    /// <param name="placement">E (<see cref="Placement" />).</param>
    /// <returns>The matrix.</returns>
    public static Matrix4x4 World(Matrix4x4 belowRoot, Matrix4x4 placement)
    {
        return belowRoot * placement;
    }

    /// <summary>
    ///     An atomic's world bounding sphere as the game computes it (0x1D72E4): the geometry's morph-0 sphere center
    ///     transformed by the world matrix, its radius times the square root of the largest squared row length.
    /// </summary>
    /// <remarks>
    ///     The game leaves the radius unscaled when the LTM's type bits are 3 (orthonormal; VERDICT claim 13). That branch
    ///     is not modeled: for a truly orthonormal matrix both give the same radius, and no retail decision depends on it
    ///     (measured 2026-10-19, <c>TestOutput/psp-placed-objects-20261019/receipts/s16_review_checks.py</c>: with every
    ///     lit-capable atomic's radius left unscaled, no point-light tie and no lit decision changes in any of the six
    ///     builds).
    /// </remarks>
    /// <param name="sphere">The geometry's sphere: center in x, y, z and radius in w.</param>
    /// <param name="world">The atomic's world matrix.</param>
    /// <returns>The center and the radius.</returns>
    public static (Vector3 Center, float Radius) WorldSphere(Vector4 sphere, Matrix4x4 world)
    {
        var center = Vector3.Transform(new Vector3(sphere.X, sphere.Y, sphere.Z), world);
        var right = new Vector3(world.M11, world.M12, world.M13).LengthSquared();
        var up = new Vector3(world.M21, world.M22, world.M23).LengthSquared();
        var at = new Vector3(world.M31, world.M32, world.M33).LengthSquared();
        return (center, sphere.W * MathF.Sqrt(MathF.Max(right, MathF.Max(up, at))));
    }

    /// <summary>The last first-word of a command in the sections of a name, or null when absent.</summary>
    private static uint? LastWord(OblivionPspEntity entity, string section, uint index)
    {
        var last = entity.Sections
            .Where(candidate => string.Equals(candidate.ClassName, section, StringComparison.Ordinal))
            .SelectMany(static candidate => candidate.Commands)
            .LastOrDefault(command => command.Index == index && command.Data.Length >= sizeof(uint));
        return last is null ? null : BinaryPrimitives.ReadUInt32LittleEndian(last.Data.Span);
    }
}

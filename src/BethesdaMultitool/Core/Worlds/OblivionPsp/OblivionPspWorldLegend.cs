using System.Numerics;
using BethesdaMultitool.Core.Formats;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     The marker categories of every Oblivion PSP zone map, and the element identities its markers and scene instance
///     carry.
/// </summary>
/// <remarks>
///     <para>
///         Categories, in legend order (their ordinals are the constants below), by the entity's class (the census's
///         placement classes, section 5.3): entrances (<c>CPlayerSpawner</c>, named by the tags <c>ZoneTrigger</c>s use),
///         exits (<c>ZoneTrigger</c>), patrol points, spawners (<c>CLootableSpawner</c>, <c>CGenericSpawner</c>; no NPC is
///         spawned), containers, doors, scene objects (<c>CSceneObject</c>, <c>CStaticObject</c>, <c>CSolidObject</c>,
///         <c>CSmashableObject</c>, <c>CRotator</c>, <c>CPathFollower</c>: their models are placed in the 3D view since the
///         placed-objects package, <see cref="OblivionPspPlacedObjectSet" />),
///         sky and fog (<c>CSkyDome</c>, <c>CFogEffect</c>, <c>CFogEffectGround</c>; off by default), trigger volumes and
///         nodes (<c>AreaTriggerBox</c>, <c>CRuleTrigger</c>, <c>CScreenShakeTrigger</c>, <c>DataTrigger</c>,
///         <c>CTeleportNode</c>, <c>CMoverNode</c>), lights (<c>CColorLight</c>, <c>CFastLightSource</c>; off by default:
///         not drawn in 3D, and most color lights lie outside the zone, consistent with directional lights) and every other
///         placed class (zone, camera, relay and configuration entities, mostly at the origin; off by default). Swatches
///         follow the World tab's category palette: OKLCH lightness 0.72 and chroma 0.22 on spaced hues.
///     </para>
///     <para>
///         Element identities name the entity, not the category: the top byte is the family (<see cref="EntityFamily" />),
///         the low 56 bits the entity's ordinal among its entry's <c>0x0704</c> chunks. The scene's instance 0 (the render
///         world and the sky domes) is <see cref="GeometryElement" />; each drawn placement's instance carries its entity's
///         identity, so a marker and its 3D element are one selection.
///     </para>
/// </remarks>
internal static class OblivionPspWorldLegend
{
    /// <summary>Entrances: <c>CPlayerSpawner</c>.</summary>
    public const int Entrance = 0;

    /// <summary>Exits: <c>ZoneTrigger</c>.</summary>
    public const int Exit = 1;

    /// <summary>Patrol points.</summary>
    public const int PatrolPoint = 2;

    /// <summary>Spawners.</summary>
    public const int Spawner = 3;

    /// <summary>Containers.</summary>
    public const int Container = 4;

    /// <summary>Doors.</summary>
    public const int Door = 5;

    /// <summary>Scene objects.</summary>
    public const int SceneObject = 6;

    /// <summary>Sky domes and fog volumes.</summary>
    public const int SkyAndFog = 7;

    /// <summary>Trigger volumes and nodes.</summary>
    public const int Trigger = 8;

    /// <summary>Lights.</summary>
    public const int Light = 9;

    /// <summary>Any other placed class.</summary>
    public const int Other = 10;

    /// <summary>The family of an entity.</summary>
    public const int EntityFamily = 1;

    /// <summary>The element identity of a zone's render world and sky domes, its scene's instance 0.</summary>
    public const ulong GeometryElement = 0x4000_0000_0000_0000UL;

    private const ulong OrdinalMask = 0x00FF_FFFF_FFFF_FFFFUL;

    /// <summary>The legend.</summary>
    public static MapLegend Legend { get; } = new(
    [
        new MapCategory("oblivion-psp.entrance", "Entrances (CPlayerSpawner)", Swatch(145)),
        new MapCategory("oblivion-psp.exit", "Exits (ZoneTrigger)", Swatch(25)),
        new MapCategory("oblivion-psp.patrol", "Patrol points", Swatch(250)),
        new MapCategory("oblivion-psp.spawner", "Spawners (no NPC is placed)", Swatch(0)),
        new MapCategory("oblivion-psp.container", "Containers", Swatch(60)),
        new MapCategory("oblivion-psp.door", "Doors", Swatch(200)),
        new MapCategory("oblivion-psp.object", "Scene objects", Swatch(320)),
        new MapCategory("oblivion-psp.sky", "Sky and fog", Swatch(285), visibleByDefault: false),
        new MapCategory("oblivion-psp.trigger", "Trigger volumes and nodes", Swatch(85)),
        new MapCategory("oblivion-psp.light", "Lights", Swatch(100), visibleByDefault: false),
        new MapCategory("oblivion-psp.other", "Other entities", Swatch(170), visibleByDefault: false)
    ]);

    /// <summary>The legend category of an entity class (see the type remarks).</summary>
    /// <param name="className">The class.</param>
    /// <returns>The legend ordinal.</returns>
    public static int Category(string className)
    {
        ArgumentNullException.ThrowIfNull(className);
        return className switch
        {
            "CPlayerSpawner" => Entrance,
            "ZoneTrigger" => Exit,
            "CPatrolPoint" => PatrolPoint,
            "CLootableSpawner" or "CGenericSpawner" => Spawner,
            "CContainerBehaviour" => Container,
            "CDoor" => Door,
            "CSceneObject" or "CStaticObject" or "CSolidObject" or "CSmashableObject" or "CRotator" or "CPathFollower" =>
                SceneObject,
            "CSkyDome" or "CFogEffect" or "CFogEffectGround" => SkyAndFog,
            "AreaTriggerBox" or "CRuleTrigger" or "CScreenShakeTrigger" or "DataTrigger" or "CTeleportNode" or "CMoverNode"
                => Trigger,
            "CColorLight" or "CFastLightSource" => Light,
            _ => Other
        };
    }

    /// <summary>The element identity of an entity.</summary>
    /// <param name="ordinal">The entity's ordinal in its entry.</param>
    /// <returns>The identity.</returns>
    public static ulong Element(int ordinal)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ordinal);
        return ((ulong)EntityFamily << 56) | (uint)ordinal;
    }

    /// <summary>The entity ordinal an identity carries, or false for one no marker of this legend carries.</summary>
    /// <param name="elementId">The identity.</param>
    /// <param name="ordinal">The ordinal on success.</param>
    /// <returns>True for an entity identity.</returns>
    public static bool TryDecode(ulong elementId, out int ordinal)
    {
        ordinal = -1;
        if (elementId >> 56 != EntityFamily || (elementId & OrdinalMask) > int.MaxValue)
        {
            return false;
        }

        ordinal = (int)(elementId & OrdinalMask);
        return true;
    }

    /// <summary>A straight-alpha swatch at the World tab's category lightness and chroma.</summary>
    private static Vector4 Swatch(double hue)
    {
        var argb = FormatRegistry.OklchToArgb(0.72, 0.22, hue);
        return new Vector4(((argb >> 16) & 0xFF) / 255f, ((argb >> 8) & 0xFF) / 255f, (argb & 0xFF) / 255f, 1f);
    }
}

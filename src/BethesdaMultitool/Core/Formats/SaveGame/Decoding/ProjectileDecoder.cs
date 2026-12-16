using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Formats.SaveGame.Reading;

namespace BethesdaMultitool.Core.Formats.SaveGame.Decoding;

/// <summary>
///     Decodes the projectiles that exist when the game saves: PMIS (3), PGRE (4, also placed mines), PBEA (5) and PFLA
///     (6). Projectile::SaveGame writes its fields behind those of everything that moves.
/// </summary>
internal static class ProjectileDecoder
{
    private const byte Missile = 3;
    private const byte Flame = 6;

    private static readonly FieldLayout Flight = new("",
        """
        PROJECTILE_FLAGS:x PROJECTILE_POWER:f PROJECTILE_RANGE:f PROJECTILE_SPEED_MULT:f PROJECTILE_AGE:f
        PROJECTILE_DAMAGE:f PROJECTILE_ALPHA:f PROJECTILE_EXPLOSION_TIMER:f PROJECTILE_BLINK_TIMER:f
        PROJECTILE_WEAPON:r PROJECTILE_SHOOTER:r PROJECTILE_TARGET:r PROJECTILE_DIRECTION:v
        PROJECTILE_DISTANCE_MOVED:f PROJECTILE_SEND_ALARM:b PROJECTILE_DECAL_SIZE:f
        """);

    private static readonly FieldLayout Following = new("",
        """
        PROJECTILE_FOLLOW_OFFSET:v PROJECTILE_FOLLOW_SCALE:f PROJECTILE_SPREAD_HEADING:f PROJECTILE_SPREAD_LOOKING:f
        PROJECTILE_WEAPON_CONDITION:f PROJECTILE_ACTOR_CAUSE:n
        """);

    private static readonly FieldLayout HasItem = new("", "PROJECTILE_HAS_ITEM:b");
    private static readonly FieldLayout End = new("", "PROJECTILE_IMPACT_PROCESSED:b");
    private static readonly FieldLayout MissileEnd = new("", "PROJECTILE_IMPACT_RESULT:n");
    private static readonly FieldLayout FlameEnd = new("", "PROJECTILE_EXPIRATION_TIMER:f PROJECTILE_CONE_ANGLE:f");

    internal static void Decode(ref FormDataReader r, byte type, uint flags, DecodedFormData result,
        int initialDataType)
    {
        RefrDecoder.DecodeRefrInitialData(ref r, flags, result, initialDataType);
        var processLevel = ActorDecoder.DecodeProcessLevel(ref r, result);
        RefrDecoder.DecodeBody(ref r, flags, result);
        ActorDecoder.DecodeMobileObjectFields(ref r, result);
        if (processLevel != ActorDecoder.NoProcess
            && !ProcessDecoder.DecodeProcessState(ref r, result, processLevel, flags))
        {
            return;
        }

        Flight.Read(ref r, result);
        ReadFollowRotation(ref r, result);
        Following.Read(ref r, result);
        HasItem.Read(ref r, result);
        if (result.Fields[^1] is { Name: "PROJECTILE_HAS_ITEM", Value: byte and not 0 } && r.HasData(3))
        {
            result.Fields.Add(SharedFieldDecoder.DecodeItem(ref r, "PROJECTILE_ITEM"));
        }

        FieldLayout.ReadList(ref r, result, "PROJECTILE_IMPACTS", "vvnnbhhr");
        End.Read(ref r, result);
        if (type == Missile)
        {
            MissileEnd.Read(ref r, result);
        }
        else if (type == Flame)
        {
            FlameEnd.Read(ref r, result);
        }
    }

    /// <summary>
    ///     The rotation is written as the platform keeps it in memory: a quaternion (16 bytes) on PC, three rows of four
    ///     decimals (48 bytes) on Xbox 360. The pipe behind it and behind the next value tell which.
    /// </summary>
    private static void ReadFollowRotation(ref FormDataReader r, DecodedFormData result)
    {
        var start = r.Position;
        var size = r.IsPipeAt(16) && r.IsPipeAt(29) ? 16 : 48;
        if (!r.HasData(size))
        {
            return;
        }

        var rotation = r.ReadBytes(size);
        r.TrySkipPipe();
        result.Fields.Add(new DecodedField
        {
            Name = "PROJECTILE_FOLLOW_ROTATION",
            Value = rotation,
            DisplayValue = size == 16 ? "Quaternion" : "Matrix",
            DataOffset = start,
            DataLength = r.Position - start
        });
    }
}

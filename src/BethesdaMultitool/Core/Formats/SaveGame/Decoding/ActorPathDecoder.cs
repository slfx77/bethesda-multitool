using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Formats.SaveGame.Reading;

namespace BethesdaMultitool.Core.Formats.SaveGame.Decoding;

/// <summary>
///     Decodes the path that an actor is on: the request it made, the path that was found and the state of following
///     it (the optional parts of ActorMover::SaveGame).
/// </summary>
internal static class ActorPathDecoder
{
    private const string Location = "POSITION:v NAVMESH:r CELL:r WORLDSPACE:r CELL_KEY:x TRIANGLE:h FLAGS:b TYPE:b";
    private const string LocationKinds = "vrrrxhbb";
    private const string AvoidNode = "bffv";
    private const string AvoidLine = "bffvv";

    private static readonly FieldLayout RequestType = new("PATH_REQUEST_", "TYPE:b");
    private static readonly FieldLayout Origin = new("PATH_ORIGIN_", Location);
    private static readonly FieldLayout Destination = new("PATH_DESTINATION_", Location);
    private static readonly FieldLayout Threat = new("PATH_THREAT_", Location);

    private static readonly FieldLayout Request = new("PATH_REQUEST_",
        """
        ACTOR_RADIUS:f ACTOR_HEIGHT:f GOAL_Z_DELTA:f TARGET_RADIUS:f CENTER_RADIUS:f SMOOTHING_RANDOMNESS:f
        GOAL_ANGLE:f FACE_TARGET_AT_GOAL:b CANT_OPEN_DOORS:b DRAW_DEBUG:b ALLOW_INCOMPLETE:b SOFT_GOAL_RADIUS:b
        CAN_SWIM:b WAIT_IF_PLAYER_WAITS:b INITIAL_HEADING:f FIRST_TANGENT_USES_HEADING:b GO_DIRECT_IF_FAILED:b
        CENTER:v TRY_CURVED:b IGNORE_SMOOTHING_IF_FAILED:b IGNORE_LOCKS:b RETRY_COUNT:n CAN_FLY:b
        FAIL_IF_GOAL_OCCUPIED:b
        """);

    private static readonly FieldLayout DistanceRange = new("PATH_REQUEST_", "MIN_DISTANCE:f MAX_DISTANCE:f");
    private static readonly FieldLayout FleeDistance = new("PATH_REQUEST_", "MIN_FLEE_DISTANCE:f");
    private static readonly FieldLayout HideDistance = new("PATH_REQUEST_", "MIN_HIDE_DISTANCE:f");

    private static readonly FieldLayout SearchArea = new("PATH_REQUEST_",
        "IGNORE_RADIUS:f SEARCH_CENTER:v SEARCH_RADIUS:f");

    private static readonly FieldLayout CoveredMove = new("PATH_REQUEST_",
        """
        ATTACKER_RADIUS:f ATTACKER_SPEED:f ATTACKER_HEIGHT:f ATTACKER_SNEAK_HEIGHT:f ATTACKER_HEALTH:f
        LOCATION_INDEX:n COVER:v TARGET:v HAS_TARGET:b
        """);

    private static readonly FieldLayout Solution = new("PATH_",
        "INCOMPLETE:b FIRST_LOADED_NODE:n LAST_LOADED_NODE:n");

    private static readonly FieldLayout DetailedHandler = new("PATH_HANDLER_",
        """
        MOVE_DELTA:v BLOCKED_TARGET:v TETHER_TARGET:v LAST_LOCATION:v LAST_TETHER:v MOVE_MODE:x NODE_INDEX:n
        ROTATE_GOAL:f PATH_LENGTH:f SPLINE_T:f AVOIDANCE_TIMER:f AVOIDANCE_VALUE:f UNBLOCK_DIRECTION:n
        FACING_ANGLE:f BLOCKED_START_ANGLE:f BLOCK_TIME:f TIME_IN_ANIMATION:f RUN_WALK_TIME:f MIN_ROTATE_TIME:f
        WAIT_TIME:f LAST_MIN_MOVE:f GOAL_RADIUS_SQUARED:f FALL_TIME:f DISTANCE_TRAVELED:f LOOK_AT_TIMER:f
        TETHER_MIN_MOVE:f TETHER_DISTANCE:f STATE:n BLEND_RUNNING:n AVOID_STATE:n DOOR_STATE:n ROTATE_MODE:b
        ROTATE_CCW:b MOVEMENT_BLOCKED:b END_UPDATE:b WAITING:b DELTA_COMPUTED:b IGNORE_LOOK_AT:b
        IGNORE_INITIAL_ROTATION:b KEEP_HEADING:b INITIAL_ROTATION_TETHER:f LAST_MIN_MOVE_DELTA:v LAST_ROTATION:f
        DOOR:r
        """);

    private static readonly FieldLayout VirtualHandler = new("PATH_HANDLER_",
        "NODE_INDEX:n DISTANCE_TRAVELED:f PATH_LENGTH:f");

    /// <summary>Reads the parts that the byte states: 1 the request, 2 the path, 4 or 8 how it is followed.</summary>
    internal static void Read(ref FormDataReader r, DecodedFormData result, byte parts)
    {
        if ((parts & 1) != 0)
        {
            ReadRequest(ref r, result);
        }

        if ((parts & 2) != 0)
        {
            Solution.Read(ref r, result);
            FieldLayout.ReadList(ref r, result, "PATH_DISTANT_NODES", "xr" + LocationKinds);
            FieldLayout.ReadList(ref r, result, "PATH_NODES", "xvr" + LocationKinds);
            FieldLayout.ReadList(ref r, result, "PATH_AVOID_NODES", AvoidNode, AvoidLine);
            FieldLayout.ReadList(ref r, result, "PATH_DOORS", "r");
        }

        if ((parts & 8) != 0)
        {
            DetailedHandler.Read(ref r, result);
            FieldLayout.ReadList(ref r, result, "PATH_HANDLER_AVOID_ACTORS", "r");
        }
        else if ((parts & 4) != 0)
        {
            VirtualHandler.Read(ref r, result);
        }
    }

    private static void ReadRequest(ref FormDataReader r, DecodedFormData result)
    {
        var type = r.HasData(1) ? r.PeekByte() : (byte)0;
        RequestType.Read(ref r, result);
        Origin.Read(ref r, result);
        Destination.Read(ref r, result);
        Request.Read(ref r, result);
        FieldLayout.ReadList(ref r, result, "PATH_REQUEST_AVOID_NODES", AvoidNode, AvoidLine);

        // The numbers of PathingRequest::CreatePathingRequest. 0 (plain) and 1 (cover) add nothing.
        switch (type)
        {
            case 2 or 7: // close point, optimal location
                DistanceRange.Read(ref r, result);
                break;
            case 3:
                FleeDistance.Read(ref r, result);
                break;
            case 4:
                Threat.Read(ref r, result);
                HideDistance.Read(ref r, result);
                break;
            case 5: // line of sight
                FieldLayout.ReadList(ref r, result, "PATH_REQUEST_IGNORED", "v");
                SearchArea.Read(ref r, result);
                break;
            case 8:
                CoveredMove.Read(ref r, result);
                FieldLayout.ReadList(ref r, result, "PATH_REQUEST_UNREACHABLE", "n");
                FieldLayout.ReadList(ref r, result, "PATH_REQUEST_TARGETS", "v");
                break;
        }
    }
}

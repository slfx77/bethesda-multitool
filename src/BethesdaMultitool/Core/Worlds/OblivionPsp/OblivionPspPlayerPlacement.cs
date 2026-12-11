using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>The estimated first-person eye and the original floor input used to place it.</summary>
internal readonly record struct OblivionPspNominalEye(Vector3 Position, float FloorY, string FloorSource);

/// <summary>The archived default player capsule and head used for nominal scene entry.</summary>
internal sealed class OblivionPspPlayerPlacement(float capsuleBottom, float capsuleHeight, Vector3 headOffset)
{
    public const float IdlePitchDegrees = -5f;

    public static bool SupportsBuild(string? build)
    {
        // These two builds have the verified default head setup and five-degree idle tilt.
        return build is "2007-1-31" or "2007-2-1";
    }

    public static OblivionPspPlayerPlacement? Read(OblivionPspWorldInstall install, CancellationToken cancellationToken)
    {
        var player = install.Archive.Find("CPlayerBehaviour.Oblivion");
        var armour = install.Archive.Find("Armour");
        if (player is null || armour is null)
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var playerBytes = install.Read(player);
        var playerContent = OblivionPspEntryContent.TryRead(playerBytes, out _);
        if (playerContent is null)
        {
            return null;
        }

        var capsules = playerContent.OfClass("CPlayerBehaviour")
            .SelectMany(static actor => actor.Attachments)
            .Distinct()
            .Select(playerContent.FindResource)
            .Where(static resource => resource is { TypeName: "rwpID_BODYDEF", Name: "CapsuleUpright.rws" })
            .ToArray();
        if (capsules is not [{ } capsule] ||
            ReadCapsule(playerBytes.AsSpan(capsule.PayloadOffset, capsule.PayloadLength)) is not { } shape)
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var armourBytes = install.Read(armour);
        var armourContent = OblivionPspEntryContent.TryRead(armourBytes, out _);
        var models = armourContent?.Resources.Where(static resource =>
            resource is { TypeName: OblivionPspResourceWrapper.ClumpType, Name: "ARM_NONE" }).ToArray();
        if (models is not [{ } model])
        {
            return null;
        }

        var frames = RwClumpReader.TryReadFrames(armourBytes.AsSpan(model.PayloadOffset, model.PayloadLength));
        return frames is not null && ReadHeadOffset(frames) is { } head
            ? new OblivionPspPlayerPlacement(shape.Bottom, shape.Height, head)
            : null;
    }

    public OblivionPspNominalEye? Place(OblivionPspMatrix spawner, float floorY, string floorSource)
    {
        // A floor more than one standing capsule below the spawner needs a fall replay rather than a ground fit.
        if (spawner.Position.Y - floorY > capsuleHeight)
        {
            return null;
        }

        var right = Vector3.Normalize(spawner.Right);
        var up = Vector3.Normalize(spawner.Up);
        var at = Vector3.Normalize(spawner.At);
        var eye = new Vector3(spawner.Position.X, floorY - capsuleBottom, spawner.Position.Z)
                  + headOffset.X * right + headOffset.Y * up + headOffset.Z * at;
        return IsFinite(eye) && eye.Y > floorY ? new OblivionPspNominalEye(eye, floorY, floorSource) : null;
    }

    private static (float Bottom, float Height)? ReadCapsule(ReadOnlySpan<byte> body)
    {
        // The player body holds a single capsule with its half-axis, shape transform, then radius.
        if (body.Length != 256 || UInt32(body, 0) != 0x907 ||
            UInt32(body, 0x18) != 0x18 || UInt32(body, 0x1c) != 0x10017 ||
            UInt32(body, 0x20) != 0xB || UInt32(body, 0x24) != 3 ||
            UInt32(body, 0x28) != 0xF || UInt32(body, 0x2c) != 0xF ||
            UInt32(body, 0x30) != 5 || UInt32(body, 0x38) != 8 || UInt32(body, 0x6c) != 5)
        {
            return null;
        }

        var halfAxis = BinaryPrimitives.ReadSingleLittleEndian(body[0x34..]);
        var axisY = BinaryPrimitives.ReadSingleLittleEndian(body[0x58..]);
        var centerY = BinaryPrimitives.ReadSingleLittleEndian(body[0x64..]);
        var radius = BinaryPrimitives.ReadSingleLittleEndian(body[0x70..]);
        var extent = MathF.Abs(axisY) * halfAxis + radius;
        var bottom = centerY - extent;
        var height = 2 * extent;
        return halfAxis > 0 && radius > 0 && float.IsFinite(bottom) && float.IsFinite(height)
            ? (bottom, height)
            : null;
    }

    private static Vector3? ReadHeadOffset(IReadOnlyList<RwClumpFrame> frames)
    {
        var head = -1;
        for (var i = 0; i < frames.Count; i++)
        {
            var extensions = frames[i].Extensions;
            if (extensions.Any(static item => item.Type == 0x11e && item.Payload.Length >= 12 &&
                    UInt32(item.Payload.Span, 4) == 4) &&
                extensions.Any(static item => item.Type == 0x11f && HasHeadName(item.Payload.Span)))
            {
                if (head >= 0)
                {
                    return null;
                }

                head = i;
            }
        }

        if (head < 0)
        {
            return null;
        }

        // The original rotates the local head offset around +X before applying the player frame.
        var position = Vector3.Transform(frames[head].LocalTransform.Translation,
            Matrix4x4.CreateRotationX(-IdlePitchDegrees * MathF.PI / 180f));
        for (var parent = frames[head].ParentIndex; parent >= 0; parent = frames[parent].ParentIndex)
        {
            position = Vector3.Transform(position, frames[parent].LocalTransform);
        }

        return IsFinite(position) ? position : null;
    }

    private static bool HasHeadName(ReadOnlySpan<byte> userData)
    {
        return userData.Length == 30 && UInt32(userData, 0) == 1 && UInt32(userData, 4) == 5 &&
               userData.Slice(8, 5).SequenceEqual("name\0"u8) && UInt32(userData, 13) == 3 &&
               UInt32(userData, 17) == 1 && UInt32(userData, 21) == 5 &&
               userData[25..].SequenceEqual("head\0"u8);
    }

    private static uint UInt32(ReadOnlySpan<byte> source, int offset)
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(source[offset..]);
    }

    private static bool IsFinite(Vector3 value)
    {
        return float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
    }
}

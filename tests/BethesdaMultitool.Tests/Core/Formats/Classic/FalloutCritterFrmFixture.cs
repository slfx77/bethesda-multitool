using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Synthetic Fallout critter art for the actor-view tests: a loose install whose COLOR.PAL lights palette index 3
///     alone (red), a CRITTERS.LST, and FRM files whose direction d holds palette index d + 1, so only the south-east
///     direction (2) draws red and a wrong direction mapping shows.
/// </summary>
internal static class FalloutCritterFrmFixture
{
    /// <summary>Writes the install's palette and critter list; returns the ART/CRITTERS folder.</summary>
    /// <param name="root">The install root.</param>
    /// <param name="game">Fallout or Fallout 2 (picks the loose root).</param>
    /// <param name="listLines">The lines of CRITTERS.LST.</param>
    /// <returns>The critter art folder.</returns>
    internal static string WriteInstall(string root, BethesdaGame game, params string[] listLines)
    {
        var data = Directory.CreateDirectory(Path.Combine(root, GameProfiles.For(game).ClassicLooseRoot)).FullName;
        var art = Directory.CreateDirectory(Path.Combine(data, "ART", "CRITTERS")).FullName;
        File.WriteAllText(Path.Combine(art, "CRITTERS.LST"), string.Join("\n", listLines) + "\n");
        var palette = new byte[768];
        palette[3 * 3] = 63;
        File.WriteAllBytes(Path.Combine(data, "COLOR.PAL"), palette);
        return art;
    }

    /// <summary>Six directions of <paramref name="frames" /> 1 x 1 frames; direction d holds index d + 1.</summary>
    /// <param name="frames">Frames per direction, 1 or more.</param>
    /// <param name="framesPerSecond">The stored rate word (0 is the game's default of 10).</param>
    /// <param name="actionFrame">The stored action frame word.</param>
    /// <returns>The FRM bytes.</returns>
    internal static byte[] SixDirections(int frames, ushort framesPerSecond, ushort actionFrame)
    {
        const int frameBytes = FalloutFrmFile.FrameHeaderLength + 1;
        var directionBytes = frames * frameBytes;
        var bytes = new byte[FalloutFrmFile.HeaderLength + FalloutFrmFile.DirectionCount * directionBytes];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, FalloutFrmFile.RetailVersion);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(4), framesPerSecond);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(6), actionFrame);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(8), (ushort)frames);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(FalloutFrmFile.FrameAreaSizePosition),
            (uint)(FalloutFrmFile.DirectionCount * directionBytes));
        for (var direction = 0; direction < FalloutFrmFile.DirectionCount; direction++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(
                bytes.AsSpan(FalloutFrmFile.DirectionOffsetsPosition + 4 * direction), (uint)(direction * directionBytes));
            for (var index = 0; index < frames; index++)
            {
                var frame = bytes.AsSpan(FalloutFrmFile.HeaderLength + direction * directionBytes + index * frameBytes);
                BinaryPrimitives.WriteUInt16BigEndian(frame, 1);
                BinaryPrimitives.WriteUInt16BigEndian(frame[2..], 1);
                BinaryPrimitives.WriteUInt32BigEndian(frame[4..], 1);
                frame[FalloutFrmFile.FrameHeaderLength] = (byte)(direction + 1);
            }
        }

        return bytes;
    }

    /// <summary>A split direction file: one 1 x 1 frame of the given palette index, every direction offset zero.</summary>
    /// <param name="paletteIndex">The frame's one index.</param>
    /// <returns>The FRM bytes.</returns>
    internal static byte[] OneDirection(byte paletteIndex)
    {
        var bytes = new byte[FalloutFrmFile.HeaderLength + FalloutFrmFile.FrameHeaderLength + 1];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, FalloutFrmFile.RetailVersion);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(8), 1);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(FalloutFrmFile.FrameAreaSizePosition),
            FalloutFrmFile.FrameHeaderLength + 1);
        var frame = bytes.AsSpan(FalloutFrmFile.HeaderLength);
        BinaryPrimitives.WriteUInt16BigEndian(frame, 1);
        BinaryPrimitives.WriteUInt16BigEndian(frame[2..], 1);
        BinaryPrimitives.WriteUInt32BigEndian(frame[4..], 1);
        frame[^1] = paletteIndex;
        return bytes;
    }
}

using System.Buffers.Binary;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Esm.Models.Records.World;

/// <summary>
///     The DATA block of a light (LIGH). Its first six fields are the same in every game; what follows is not.
/// </summary>
/// <remarks>
///     <list type="bullet">
///         <item>Oblivion: 24 bytes, or 32 with value and weight.</item>
///         <item>Fallout 3 and New Vegas: always 32.</item>
///         <item>Skyrim: 48. Near distance, three flicker numbers, then value and weight.</item>
///         <item>
///             Fallout 4: up to 64. After the flicker numbers come four more fields, then value and weight; older
///             records stop early.
///         </item>
///     </list>
///     The flicker numbers' places are the ones the games' <c>TESObjectLIGH::Update</c> reads: Skyrim Special Edition
///     RVA <c>0x274BF0</c> and Fallout 4 RVA <c>0x3216A0</c>, each 28, 32 and 36 bytes after the block's start.
/// </remarks>
internal readonly record struct LightData(
    int Duration,
    uint Radius,
    uint Color,
    uint Flags,
    float FalloffExponent,
    float Fov) : IReflectedEsmModel
{
    internal const int SmallestLength = 24;
    private const int LengthWithValue = 32;
    private const int LengthWithFlicker = 40;

    internal int Value { get; init; }

    internal float Weight { get; init; }

    internal float NearDistance { get; init; }

    internal float FlickerSpeed { get; init; }

    internal float FlickerAmount { get; init; }

    internal float FlickerMovement { get; init; }

    /// <summary>Reads the block.</summary>
    /// <param name="data">At least <see cref="SmallestLength" /> bytes.</param>
    /// <param name="bigEndian">Whether the numbers are stored with the high byte first.</param>
    /// <param name="game">The game, which decides where value and weight stand in a long block.</param>
    internal static LightData Read(ReadOnlySpan<byte> data, bool bigEndian, BethesdaGame game = BethesdaGame.Unknown)
    {
        var light = new LightData(
            Integer(data, 0, bigEndian),
            (uint)Integer(data, 4, bigEndian),
            (uint)Integer(data, 8, bigEndian),
            (uint)Integer(data, 12, bigEndian),
            Number(data, 16, bigEndian),
            Number(data, 20, bigEndian));
        if (data.Length < LengthWithFlicker)
        {
            return data.Length < LengthWithValue ? light : WithValue(light, data, 24, bigEndian);
        }

        light = light with
        {
            NearDistance = Number(data, 24, bigEndian),
            FlickerSpeed = Number(data, 28, bigEndian),
            FlickerAmount = Number(data, 32, bigEndian),
            FlickerMovement = Number(data, 36, bigEndian)
        };
        return game switch
        {
            BethesdaGame.Skyrim => WithValue(light, data, 40, bigEndian),
            BethesdaGame.Fallout4 => WithValue(light, data, 56, bigEndian),
            _ => light
        };
    }

    private static LightData WithValue(LightData light, ReadOnlySpan<byte> data, int at, bool bigEndian)
    {
        return data.Length < at + 8
            ? light
            : light with { Value = Integer(data, at, bigEndian), Weight = Number(data, at + 4, bigEndian) };
    }

    private static int Integer(ReadOnlySpan<byte> data, int at, bool bigEndian)
    {
        return bigEndian
            ? BinaryPrimitives.ReadInt32BigEndian(data[at..])
            : BinaryPrimitives.ReadInt32LittleEndian(data[at..]);
    }

    private static float Number(ReadOnlySpan<byte> data, int at, bool bigEndian)
    {
        return BitConverter.Int32BitsToSingle(Integer(data, at, bigEndian));
    }
}

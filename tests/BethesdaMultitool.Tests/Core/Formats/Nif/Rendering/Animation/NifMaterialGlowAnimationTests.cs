using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Animation;

/// <summary>
///     Which Fallout 3 / New Vegas materials play their emission by themselves, and its value over time. The rules are
///     the engine's (X360 MemDebug 2010-8-22), each with its near miss.
/// </summary>
public sealed class NifMaterialGlowAnimationTests
{
    private const ushort Active = 0x0008;
    private const ushort PlayOnce = 0x0004;
    private const ushort ManagerControlled = 0x0020;

    [Fact]
    public void AnActiveControllerOnItsOwnPlaysAndAnInactiveOneDoesNot()
    {
        var playing = Assert.Single(new Model(Active).Collect()).Value;
        Assert.Equal(0.5f, playing.Sample(1, true).Color.X, 5);
        Assert.Equal(1f, playing.Sample(1, false).Color.X, 5); // animations off: a play-once controller's last key

        Assert.Empty(new Model(0).Collect());
        Assert.Empty(new Model(Active | ManagerControlled).Collect()); // waits for a sequence that is not there
    }

    [Theory]
    [InlineData("Idle", 0, true)]
    [InlineData("Idle", 2, false)] // the engine refuses an Idle that does not loop
    [InlineData("SpecialIdle", 0, true)]
    [InlineData("SpecialIdle", 2, true)]
    [InlineData("SpecialIdle_AreaEffect", 0, false)]
    [InlineData("Forward", 0, false)]
    public void OnlyTheSequencesTheEngineStartsPlay(string name, int cycle, bool plays)
    {
        // Stored inactive, as the mainframes' lights are: under a sequence the active flag does not count.
        var glow = new Model(ManagerControlled, name, cycle).Collect();
        Assert.Equal(plays ? 1 : 0, glow.Count);
    }

    [Fact]
    public void ASequenceGivesTheTimeAndTheControllersOwnWindowDoesNotCount()
    {
        // Controller window 0..0.5, sequence window 0..2: at 1 second the sequence's time counts.
        var glow = Assert.Single(new Model(ManagerControlled, "Idle", 0, controllerStop: 0.5f).Collect()).Value;
        Assert.Equal(0.5f, glow.Sample(1, true).Color.X, 5);
        Assert.Equal(0.5f, glow.Sample(3, true).Color.X, 5); // loops after 2 seconds
    }

    [Fact]
    public void OnlyTheEmissionColorPlaysAndAnUnanimatedModelStaysStill()
    {
        Assert.Empty(new Model(Active, targetColor: 1).Collect());
        Assert.Empty(new Model(Active, targetColor: 2).Collect());
        Assert.Empty(new Model(Active, bsxFlags: 2).Collect());
        Assert.Single(new Model(Active, bsxFlags: 1).Collect());
    }

    [Fact]
    public void ColorsAreLimitedToOneAndZeroAndTheStoredMultiplierStays()
    {
        var glow = Assert.Single(new Model(Active, low: -1f, high: 3f).Collect()).Value;
        Assert.Equal(new NifMaterialGlow(Vector3.Zero, 2f), glow.Sample(0, true));
        Assert.Equal(Vector3.One, glow.Sample(1.9, true).Color);
    }

    [Theory]
    [InlineData(0f, 2f, 5f, 2f)] // play once: holds the stop time
    [InlineData(0f, 0f, 5f, 0f)] // no length: holds that moment
    [InlineData(-0.5f, 0f, 5f, 0f)]
    [InlineData(1f, 2f, 0f, 1f)]
    public void APlayOnceClockHoldsItsWindow(float start, float stop, float time, float expected)
    {
        Assert.Equal(expected, new NifControllerClock(1f, 0f, start, stop, NifCycleType.Clamp).Map(time), 5);
    }

    [Theory]
    [InlineData(2, 1f, 0f, 2f, 2f)] // play once: the stop time, where the game leaves it
    [InlineData(2, 1f, 0f, float.MaxValue, float.MaxValue)] // no end set: past every key
    [InlineData(2, 0f, 0f, 2f, 0f)] // never runs forward: where it starts
    [InlineData(0, 1f, 0f, 2f, 0f)] // a loop never rests: its first moment
    [InlineData(1, 1f, 0f, 2f, 0f)]
    public void AClockRestsOnItsStopTimeOnlyWhenItPlaysOnce(int cycle, float frequency, float start, float stop,
        float expected)
    {
        Assert.Equal(expected, new NifControllerClock(frequency, 0f, start, stop, (NifCycleType)cycle).RestTime);
    }

    [Theory]
    [InlineData("SpecialIdle", 2, 1f)] // plays once: the last key
    [InlineData("SpecialIdle", 0, 0f)] // loops: the first moment
    [InlineData("Idle", 0, 0f)]
    public void WithAnimationsOffAPlayOnceGlowRestsOnItsLastKeyAndALoopOnItsFirst(string name, int cycle,
        float expected)
    {
        var glow = Assert.Single(new Model(ManagerControlled, name, cycle).Collect()).Value;
        Assert.Equal(expected, glow.Sample(0.5, false).Color.X, 5);
        Assert.Equal(expected, glow.Sample(7, false).Color.X, 5); // the clock does not count while nothing moves
        Assert.Equal(0.25f, glow.Sample(0.5, true).Color.X, 5); // and the running clock is as before
    }

    [Fact]
    public void WithAnimationsOffTheMultiplierRestsLikeTheColor()
    {
        var curve = new NifMorphScalarCurve(
            NifKeyInterpolation.Linear, 0f, [new NifMorphScalarKey(0f, 0.2f), new NifMorphScalarKey(1f, 0.9f)]);
        var once = new NifMaterialGlowAnimation(Vector3.One, 3f, null,
            new NifGlowMultiplierTrack(curve, new NifControllerClock(1f, 0f, 0f, 1f, NifCycleType.Clamp)));
        var loop = new NifMaterialGlowAnimation(Vector3.One, 3f, null,
            new NifGlowMultiplierTrack(curve, new NifControllerClock(1f, 0f, 0f, 1f, NifCycleType.Loop)));

        Assert.Equal(new NifMaterialGlow(Vector3.One, 0.9f), once.Sample(0.5, false));
        Assert.Equal(new NifMaterialGlow(Vector3.One, 0.2f), loop.Sample(0.5, false));
        Assert.Equal(0.55f, once.Sample(0.5, true).Multiplier, 5);
    }

    [Fact]
    public void LoopAndReverseClocksFoldIntoTheWindow()
    {
        Assert.Equal(1.5f, new NifControllerClock(1f, 0f, 1f, 3f, NifCycleType.Loop).Map(3.5f), 5);
        Assert.Equal(1f, new NifControllerClock(2f, 0f, 0f, 3f, NifCycleType.Loop).Map(2f), 5);
        Assert.Equal(2f, new NifControllerClock(1f, 0f, 0f, 3f, NifCycleType.Reverse).Map(4f), 5);
    }

    [Fact]
    public void QuadraticColorsFollowTheirTangents()
    {
        var track = new NifGlowColorTrack(
            NifKeyInterpolation.Quadratic,
            [
                new NifVec3Key(0f, Vector3.Zero, default, default, true),
                new NifVec3Key(1f, Vector3.One, default, default, true)
            ],
            default,
            new NifControllerClock(1f, 0f, 0f, 1f, NifCycleType.Clamp));
        Assert.Equal(0.15625f, track.Sample(0.25f).X, 5); // flat tangents ease in: 3/16 - 2/64
        Assert.Equal(0.5f, track.Sample(0.5f).X, 5);
    }

    /// <summary>One material, one color controller with a 2 second linear ramp, and at most one sequence.</summary>
    private sealed class Model
    {
        private readonly byte[] _data = new byte[512];
        private readonly NifInfo _nif = new() { BinaryVersion = NifVersions.Gamebryo202007, BsVersion = 34 };
        private int _next;

        internal Model(
            int flags,
            string? sequence = null,
            int cycle = 0,
            ushort targetColor = 3,
            uint? bsxFlags = null,
            float controllerStop = 2f,
            float low = 0f,
            float high = 1f)
        {
            // Name, extra data and controller refs, then specular, emission, glossiness, alpha and multiplier.
            var material = Add("NiMaterialProperty", 12 + 12 + 12 + 12);
            Write(material, 0, -1);
            Write(material, 4, 0);
            Write(material, 8, -1);
            Write(material, 24, 0.25f);
            Write(material, 28, 0.25f);
            Write(material, 32, 0.25f);
            Write(material, 40, 1f);
            Write(material, 44, 2f);

            var controller = Add("NiMaterialColorController", 32);
            Write(controller, 0, -1);
            BinaryPrimitives.WriteUInt16LittleEndian(
                _data.AsSpan(controller.DataOffset + 4), (ushort)(flags | PlayOnce));
            Write(controller, 6, 1f);
            Write(controller, 18, controllerStop);
            Write(controller, 22, material.Index);
            BinaryPrimitives.WriteUInt16LittleEndian(_data.AsSpan(controller.DataOffset + 30), targetColor);

            var interpolator = Add("NiPoint3Interpolator", 16);
            Write(controller, 26, interpolator.Index);
            for (var component = 0; component < 3; component++)
            {
                Write(interpolator, component * 4, -float.MaxValue);
            }

            var keys = Add("NiPosData", 8 + 2 * 16);
            Write(interpolator, 12, keys.Index);
            Write(keys, 0, 2);
            Write(keys, 4, 1);
            Write(keys, 24, 2f);
            for (var component = 0; component < 3; component++)
            {
                Write(keys, 12 + component * 4, low);
                Write(keys, 28 + component * 4, high);
            }

            if (sequence is not null)
            {
                _nif.Strings.Add(sequence);
                var block = Add("NiControllerSequence", 12 + 29 + 32);
                Write(block, 4, 1);
                Write(block, 12, interpolator.Index);
                Write(block, 16, controller.Index);
                Write(block, 41 + 8, cycle);
                Write(block, 41 + 12, 1f);
                Write(block, 41 + 20, 2f);
            }

            if (bsxFlags is { } value)
            {
                Write(Add("BSXFlags", 8), 4, (int)value);
            }

            _nif.BlockCount = _nif.Blocks.Count;
        }

        internal IReadOnlyDictionary<int, NifMaterialGlowAnimation> Collect() =>
            NifMaterialGlowCollector.Collect(_data, _nif);

        private BlockInfo Add(string type, int size)
        {
            var block = new BlockInfo
            {
                Index = _nif.Blocks.Count, TypeName = type, DataOffset = _next, Size = size
            };
            _nif.Blocks.Add(block);
            _next += size;
            return block;
        }

        private void Write(BlockInfo block, int offset, int value) =>
            BinaryPrimitives.WriteInt32LittleEndian(_data.AsSpan(block.DataOffset + offset), value);

        private void Write(BlockInfo block, int offset, float value) =>
            BinaryPrimitives.WriteSingleLittleEndian(_data.AsSpan(block.DataOffset + offset), value);
    }
}

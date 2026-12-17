namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Lighting;

/// <summary>
///     The random part of a flickering lamp: three phases that the games push forward every frame by a random step.
/// </summary>
/// <remarks>
///     <para>
///         The games draw three even random numbers per lamp and frame and keep the phases in the light's three
///         attenuation fields. Those numbers are plain noise with no meaning of their own, so here they come from one
///         list that repeats after 68 seconds, read by each lamp from its own place. That makes a phase a function of
///         the time alone: no lamp needs a state, and the same time always gives the same picture.
///     </para>
///     <para>
///         The list holds 60 steps a second, the rate the PC games run at. The rate matters a little, because more
///         and smaller steps even each other out.
///     </para>
/// </remarks>
internal static class LampDrift
{
    internal const int StepsPerSecond = 60;
    internal const int Steps = 4096;
    private const int Phases = 3;

    /// <summary>Per phase the sum of the first n random numbers, for n from 0 to <see cref="Steps" />.</summary>
    private static readonly float[][] Sums = BuildSums();

    /// <summary>The phase of one wave in radians, from 0 up to one full turn.</summary>
    /// <param name="phase">Which of the three phases, from 0 to 2.</param>
    /// <param name="slowest">The smallest step, in radians a second.</param>
    /// <param name="spread">What an even random number from 0 to 1 is multiplied with on top, in radians a second.</param>
    /// <param name="speed">The lamp's speed.</param>
    /// <param name="seed">A number of the lamp's own, such as its FormID, so that no two lamps flicker alike.</param>
    /// <param name="seconds">The time.</param>
    internal static float Phase(int phase, float slowest, float spread, float speed, uint seed, double seconds)
    {
        var steps = Math.Max(seconds, 0d) * StepsPerSecond + (Mix(seed) & 0xFFFF);
        var whole = Math.Floor(steps);
        var loops = Math.Floor(whole / Steps);
        var at = (int)(whole - loops * Steps);
        var sums = Sums[phase];
        var sum = loops * sums[Steps] + sums[at] + (steps - whole) * (sums[at + 1] - sums[at]);
        return (float)(speed * (slowest * steps + spread * sum) / StepsPerSecond % Math.Tau);
    }

    private static float[][] BuildSums()
    {
        var sums = new float[Phases][];
        for (var phase = 0; phase < Phases; phase++)
        {
            sums[phase] = new float[Steps + 1];
            var sum = 0d;
            for (var step = 0; step < Steps; step++)
            {
                sum += (Mix((ulong)(phase * Steps + step)) >> 11) * (1d / (1UL << 53));
                sums[phase][step + 1] = (float)sum;
            }
        }

        return sums;
    }

    /// <summary>The SplitMix64 generator's output for one counter value.</summary>
    private static ulong Mix(ulong counter)
    {
        var mixed = (counter + 1) * 0x9E3779B97F4A7C15UL;
        mixed = (mixed ^ (mixed >> 30)) * 0xBF58476D1CE4E5B9UL;
        mixed = (mixed ^ (mixed >> 27)) * 0x94D049BB133111EBUL;
        return mixed ^ (mixed >> 31);
    }
}

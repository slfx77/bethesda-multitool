namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;

/// <summary>
///     The time rule of NiControllerSequence::ComputeScaledTime (0x82D83178) and NiTimeController::ComputeScaledTime
///     (0x82E47950) in the X360 MemDebug 2010-8-22: the cycle folds the scaled time into the window, then the result is
///     limited to the stop time, else to the start time. So a play-once controller holds its stop time, and a window of
///     no length holds one moment instead of letting the time run on.
/// </summary>
internal readonly record struct NifControllerClock(
    float Frequency, float Phase, float StartTime, float StopTime, NifCycleType Cycle)
{
    internal float Map(float timeSeconds)
    {
        var time = timeSeconds * Frequency + Phase;
        var length = StopTime - StartTime;
        // The engine leaves a window with an unset end (plus or minus FLT_MAX) unfolded; the difference then is not
        // finite or not positive.
        if (float.IsFinite(length) && length > 0f)
        {
            if (Cycle == NifCycleType.Loop)
            {
                time = StartTime + PositiveModulo(time - StartTime, length);
            }
            else if (Cycle == NifCycleType.Reverse)
            {
                var offset = PositiveModulo(time - StartTime, length * 2f);
                time = offset <= length ? StartTime + offset : StopTime - (offset - length);
            }
        }

        if (time > StopTime)
        {
            return StopTime;
        }

        return time < StartTime ? StartTime : time;
    }

    /// <summary>
    ///     The time a view with its animations switched off holds. A play-once controller rests on its stop time, where
    ///     the running game leaves it once the window has passed (seen on the signs of the Tops casino, 2026-12-17). A
    ///     repeating one never rests, so its first moment stands, and so does a play-once one that does not run forward.
    /// </summary>
    internal float RestTime => Cycle == NifCycleType.Clamp && Frequency > 0f ? StopTime : Map(0f);

    /// <summary>This clock long after it started: a play-once one stands at <see cref="RestTime" /> at any time.</summary>
    internal NifControllerClock Settled()
    {
        return Cycle == NifCycleType.Clamp ? this with { Frequency = 0f, Phase = RestTime } : this;
    }

    private static float PositiveModulo(float value, float modulus)
    {
        var result = value % modulus;
        return result < 0f ? result + modulus : result;
    }
}

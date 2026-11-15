// SPDX-License-Identifier: 0BSD
namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Advances one freshly activated, unsynchronized Skyrim looping clip with explicit executable arithmetic.</summary>
/// <remarks>
/// The admitted profile has mode 1, unit speed, zero start time and no enforced duration.
/// TESV hkbClipGenerator::update (0xD89C90) writes the control's local time directly; it
/// does not call hkaDefaultAnimationControl::update or accumulate that control's cycle counters.
/// Its getFutureTime (0xF438B0), with the activation's maximum-cycle value 2, preserves
/// the exact end point and clamps a single update crossing two cycles. Repeated smaller
/// updates therefore cannot be replaced by elapsed-time modulo. Addresses refer to the
/// image identified by <see cref="Havok2010PoseMixer"/>.
/// SkyrimSE 0x140BF61F0 instead rounds each scalar arithmetic operation to Float32.
/// That profile follows a static original-instruction trace, not a measured runtime history;
/// choosing its arithmetic does not qualify a behavior graph's activation, transitions or events.
/// </remarks>
internal sealed class OriginalSkyrimLoopingClipClock
{
    private readonly float _cropStart;
    private readonly float _length;
    private readonly SkyrimClipClockProfile _profile;

    /// <summary>Starts at the source crop boundary without advancing an animation sample.</summary>
    /// <param name="duration">Finite positive source duration.</param>
    /// <param name="cropStart">Finite nonnegative amount removed from the beginning.</param>
    /// <param name="cropEnd">Finite nonnegative amount removed from the end.</param>
    /// <param name="profile">Executable arithmetic; existing callers retain original Skyrim by default.</param>
    /// <exception cref="InvalidDataException">The source has no finite positive cropped interval.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The arithmetic profile is unknown.</exception>
    internal OriginalSkyrimLoopingClipClock(float duration, float cropStart, float cropEnd,
        SkyrimClipClockProfile profile = SkyrimClipClockProfile.OriginalSkyrim)
    {
        if (!float.IsFinite(duration) || duration <= 0 || !float.IsFinite(cropStart) || cropStart < 0 ||
            !float.IsFinite(cropEnd) || cropEnd < 0)
        {
            throw new InvalidDataException("The Skyrim clip clock requires a finite positive duration and nonnegative crops.");
        }

        _length = GetLength(duration, cropStart, cropEnd, profile);
        if (!float.IsFinite(_length) || _length <= 0)
        {
            throw new InvalidDataException("The Skyrim clip clock requires a positive cropped interval.");
        }
        _cropStart = cropStart;
        _profile = profile;
        LocalTime = cropStart;
    }

    /// <summary>Calculates the cropped interval using the selected executable's operation order and precision.</summary>
    /// <param name="duration">Authored source duration.</param>
    /// <param name="cropStart">Authored start crop.</param>
    /// <param name="cropEnd">Authored end crop.</param>
    /// <param name="profile">Executable arithmetic, independent of behavior qualification.</param>
    /// <returns>The cropped interval; construction separately requires a finite positive result.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The arithmetic profile is unknown.</exception>
    internal static float GetLength(float duration, float cropStart, float cropEnd, SkyrimClipClockProfile profile) =>
        profile switch
        {
            // LE F438C6 stores once; SSE BF620D/BF6215 round after each subtraction.
            SkyrimClipClockProfile.OriginalSkyrim => (float)((double)duration - cropEnd - cropStart),
            SkyrimClipClockProfile.SkyrimSpecialEdition => (duration - cropEnd) - cropStart,
            _ => throw new ArgumentOutOfRangeException(nameof(profile))
        };

    /// <summary>Gets the current time in the original animation, including its start crop.</summary>
    internal float LocalTime { get; private set; }

    /// <summary>Returns the next local time without changing this clock.</summary>
    /// <param name="deltaSeconds">One finite nonnegative source update, not total elapsed time.</param>
    /// <returns>The next local time after the source control's float32 stores and cycle handling.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The update is negative, nonfinite or overflows source time.</exception>
    /// <exception cref="NotSupportedException">The source cycle count would exceed its signed integer range.</exception>
    internal float PreviewAdvance(float deltaSeconds)
    {
        if (!float.IsFinite(deltaSeconds) || deltaSeconds < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(deltaSeconds), "A Skyrim clip update must be finite and nonnegative.");
        }

        // LE F4390E stores once; SSE BF6232/BF6236 round the subtract and add separately.
        var relativeTime = _profile == SkyrimClipClockProfile.SkyrimSpecialEdition
            ? (LocalTime - _cropStart) + deltaSeconds
            : (float)((double)LocalTime - _cropStart + deltaSeconds);
        if (!float.IsFinite(relativeTime))
        {
            throw new ArgumentOutOfRangeException(nameof(deltaSeconds), "The Skyrim clip update overflows its source clock.");
        }
        if (relativeTime > _length)
        {
            // SSE BF624C rounds DIVSS before BF6250 converts to a signed integer.
            // Retain that float quotient when widening for the shared range check.
            var cycles = _profile == SkyrimClipClockProfile.SkyrimSpecialEdition
                ? (double)(relativeTime / _length)
                : (double)relativeTime / _length;
            var exceedsCycleRange = _profile == SkyrimClipClockProfile.SkyrimSpecialEdition
                ? cycles >= 2147483648d
                : cycles > int.MaxValue;
            if (exceedsCycleRange)
            {
                throw new NotSupportedException("The Skyrim clip update exceeds the qualified source cycle-counter range.");
            }
            // Native maxCycles=2 with zero accumulated control counters: one wrap or clamp.
            if (cycles >= 2)
            {
                relativeTime = _length;
            }
            else
            {
                relativeTime = _profile == SkyrimClipClockProfile.SkyrimSpecialEdition
                    ? relativeTime - _length
                    : (float)((double)relativeTime - _length);
            }
        }

        var sampleTime = _profile == SkyrimClipClockProfile.SkyrimSpecialEdition
            ? relativeTime + _cropStart
            : (float)((double)relativeTime + _cropStart);
        if (!float.IsFinite(sampleTime))
        {
            throw new ArgumentOutOfRangeException(nameof(deltaSeconds), "The Skyrim clip update overflows its source sample time.");
        }
        return sampleTime;
    }

    /// <summary>Commits one validated source update; invalid input leaves this clock unchanged.</summary>
    /// <param name="deltaSeconds">One finite nonnegative source update.</param>
    internal void Advance(float deltaSeconds) => LocalTime = PreviewAdvance(deltaSeconds);

    /// <summary>Restores a fresh activation at the original start crop.</summary>
    internal void Reset() => LocalTime = _cropStart;
}

/// <summary>Selects executable clock arithmetic without admitting behavior activation or event handling.</summary>
internal enum SkyrimClipClockProfile
{
    /// <summary>Original Skyrim's stored extended-precision expressions.</summary>
    OriginalSkyrim,

    /// <summary>Skyrim Special Edition's scalar Float32 instruction sequence.</summary>
    SkyrimSpecialEdition
}

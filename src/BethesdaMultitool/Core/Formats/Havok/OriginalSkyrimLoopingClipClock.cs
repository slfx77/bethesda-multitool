// SPDX-License-Identifier: 0BSD
namespace BethesdaMultitool.Core.Formats.Havok;

/// <summary>Advances one freshly activated, unsynchronized original Skyrim looping clip.</summary>
/// <remarks>
/// The admitted profile has mode 1, unit speed, zero start time and no enforced duration.
/// TESV hkbClipGenerator::update (0xD89C90) writes the control's local time directly; it
/// does not call hkaDefaultAnimationControl::update or accumulate that control's cycle counters.
/// Its getFutureTime (0xF438B0), with the activation's maximum-cycle value 2, preserves
/// the exact end point and clamps a single update crossing two cycles. Repeated smaller
/// updates therefore cannot be replaced by elapsed-time modulo. Addresses refer to the
/// image identified by <see cref="Havok2010PoseMixer"/>.
/// </remarks>
internal sealed class OriginalSkyrimLoopingClipClock
{
    private readonly float _cropStart;
    private readonly float _length;

    /// <summary>Starts at the source crop boundary without advancing an animation sample.</summary>
    /// <param name="duration">Finite positive source duration.</param>
    /// <param name="cropStart">Finite nonnegative amount removed from the beginning.</param>
    /// <param name="cropEnd">Finite nonnegative amount removed from the end.</param>
    /// <exception cref="InvalidDataException">The source has no finite positive cropped interval.</exception>
    internal OriginalSkyrimLoopingClipClock(float duration, float cropStart, float cropEnd)
    {
        if (!float.IsFinite(duration) || duration <= 0 || !float.IsFinite(cropStart) || cropStart < 0 ||
            !float.IsFinite(cropEnd) || cropEnd < 0)
        {
            throw new InvalidDataException("The Skyrim clip clock requires a finite positive duration and nonnegative crops.");
        }

        // Preserve the source operation order and its explicit float32 store at F438C6.
        _length = (float)((double)duration - cropEnd - cropStart);
        if (!float.IsFinite(_length) || _length <= 0)
        {
            throw new InvalidDataException("The Skyrim clip clock requires a positive cropped interval.");
        }
        _cropStart = cropStart;
        LocalTime = cropStart;
    }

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

        // F4390E stores this expression before comparing it with the cropped length.
        var relativeTime = (float)((double)LocalTime - _cropStart + deltaSeconds);
        if (!float.IsFinite(relativeTime))
        {
            throw new ArgumentOutOfRangeException(nameof(deltaSeconds), "The Skyrim clip update overflows its source clock.");
        }
        if (relativeTime > _length)
        {
            var cycles = (double)relativeTime / _length;
            if (cycles > int.MaxValue)
            {
                throw new NotSupportedException("The Skyrim clip update exceeds the qualified source cycle-counter range.");
            }
            // Native maxCycles=2 with zero accumulated control counters: one wrap or clamp.
            relativeTime = cycles >= 2 ? _length : (float)((double)relativeTime - _length);
        }

        var sampleTime = (float)((double)relativeTime + _cropStart);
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

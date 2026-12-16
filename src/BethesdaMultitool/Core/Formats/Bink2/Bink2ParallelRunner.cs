// ORIGINAL CLEAN-ROOM IMPLEMENTATION.
//
// Written from docs/formats/bink2.md, sections 3 and 13.
// The specification is our own reading of the decoder library the games ship (bink2w64.dll of
// Fallout 76). No FFmpeg, libav or other third-party Bink code was consulted.

using System.Runtime.ExceptionServices;

namespace BethesdaMultitool.Core.Formats.Bink2;

/// <summary>
///     Runs the numbered parts of a job on the calling thread and on threads of the pool. A run allocates
///     nothing. It ends when every part has ended, also when one failed.
/// </summary>
internal sealed class Bink2ParallelRunner : IThreadPoolWorkItem
{
    private readonly object _gate = new();
    private Action<int>? _part;
    private int _count;
    private int _next;
    private int _running;
    private int _failedPart;
    private Exception? _failure;

    /// <summary>Called by a thread of the pool: helps with the job that runs then, if there is one.</summary>
    void IThreadPoolWorkItem.Execute() => RunParts();

    /// <summary>Runs the parts 0 to <paramref name="count" /> - 1.</summary>
    /// <param name="count">Number of parts.</param>
    /// <param name="part">Runs one part by its number; parts run in any order and at the same time.</param>
    /// <remarks>When parts fail, the failure of the one with the lowest number is thrown again.</remarks>
    internal void Run(int count, Action<int> part)
    {
        lock (_gate)
        {
            _part = part;
            _count = count;
            _next = 0;
            _failedPart = int.MaxValue;
            _failure = null;
        }

        // A helper that starts late finds no part left, or helps with the next job of this runner.
        var helpers = Math.Min(count, Environment.ProcessorCount) - 1;
        for (var i = 0; i < helpers; i++)
        {
            ThreadPool.UnsafeQueueUserWorkItem(this, preferLocal: false);
        }

        Exception? failure;
        try
        {
            RunParts();
        }
        finally
        {
            failure = Finish();
        }

        if (failure is not null)
        {
            ExceptionDispatchInfo.Throw(failure);
        }
    }

    /// <summary>
    ///     Tells whether a failure is handed to the thread that called <see cref="Run" />. The first two are
    ///     how a part reports a damaged picture and a stop. The others would be a defect of the decoder, which
    ///     must not end the process from a thread of the pool.
    /// </summary>
    private static bool IsHandedOver(Exception exception) => exception
        is InvalidDataException
        or OperationCanceledException
        or IndexOutOfRangeException
        or ArgumentException;

    /// <summary>Waits for the parts that still run, and gives the failure to report, if there is one.</summary>
    private Exception? Finish()
    {
        lock (_gate)
        {
            // Nothing is left to take when all parts ran; after an unexpected failure the rest is dropped.
            _part = null;
            while (_running > 0)
            {
                Monitor.Wait(_gate);
            }

            var failure = _failure;
            _failure = null;
            return failure;
        }
    }

    private void RunParts()
    {
        while (true)
        {
            Action<int> part;
            int number;
            lock (_gate)
            {
                if (_part is null || _next >= _count)
                {
                    return;
                }

                part = _part;
                number = _next++;
                _running++;
            }

            try
            {
                part(number);
            }
            catch (Exception exception) when (IsHandedOver(exception))
            {
                KeepFailure(number, exception);
            }
            finally
            {
                EndPart();
            }
        }
    }

    private void KeepFailure(int number, Exception failure)
    {
        lock (_gate)
        {
            if (number < _failedPart)
            {
                _failedPart = number;
                _failure = failure;
            }
        }
    }

    private void EndPart()
    {
        lock (_gate)
        {
            _running--;
            if (_running == 0)
            {
                Monitor.PulseAll(_gate);
            }
        }
    }
}

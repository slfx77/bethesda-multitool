namespace BethesdaMultitool.Core.Resources;

/// <summary>
///     Keeps the requested full-detail radius separate from a temporary, unsaved memory limit.
///     Only a completed census of the current demand revision can reduce the effective radius.
///     Existing cache ceilings and VRAM signal thresholds remain the source of pressure.
/// </summary>
internal sealed class FullDetailMemoryPolicy
{
    private readonly float _minimumCells;
    private readonly float _step;
    private float _limitCells = float.PositiveInfinity;
    private VramPressureZone _pressure;
    private int _samplesSinceReduction = VramBudgetSignal.MinimumSamplesInZone;
    private int _heldSamples;

    /// <summary>Creates an unsaved radius policy with the viewer's existing floor and step.</summary>
    /// <param name="requestedCells">Initial requested radius in this world's cells.</param>
    /// <param name="minimumCells">Existing interactive radius floor.</param>
    /// <param name="step">Existing Page Up/Down multiplicative step, greater than one.</param>
    internal FullDetailMemoryPolicy(float requestedCells, float minimumCells, float step)
    {
        if (!float.IsFinite(minimumCells) || minimumCells <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(minimumCells));
        }
        if (!float.IsFinite(step) || step <= 1f)
        {
            throw new ArgumentOutOfRangeException(nameof(step));
        }
        _minimumCells = minimumCells;
        _step = step;
        Request(requestedCells);
    }

    /// <summary>Gets the requested radius; memory feedback never overwrites it.</summary>
    internal float RequestedCells { get; private set; }

    /// <summary>Gets the radius the live frame may actually draw.</summary>
    internal float EffectiveCells { get; private set; }

    /// <summary>Identifies the current radius/world demand; same-size world replacement also advances it.</summary>
    internal long DemandRevision { get; private set; }

    /// <summary>Whether the request currently exceeds the temporary per-world limit.</summary>
    internal bool IsLimited => EffectiveCells < RequestedCells;

    /// <summary>Whether the latest usable pressure zone forbids additional memory growth.</summary>
    internal bool GrowthBlocked => _pressure >= VramPressureZone.Watch;

    /// <summary>Applies an explicit request while retaining an existing temporary memory limit.</summary>
    /// <param name="cells">Finite requested radius at or above the interactive floor.</param>
    /// <param name="blockGrowth">Fresh direct Watch signal, which may precede the next scheduled policy observation.</param>
    internal void Request(float cells, bool blockGrowth = false)
    {
        if (!float.IsFinite(cells) || cells < _minimumCells)
        {
            throw new ArgumentOutOfRangeException(nameof(cells));
        }
        RequestedCells = cells;
        if (GrowthBlocked || blockGrowth)
        {
            _limitCells = MathF.Min(_limitCells, EffectiveCells);
        }
        SetEffective(MathF.Min(cells, _limitCells));
    }

    /// <summary>Starts a new world from the retained request, clearing only the temporary limit.</summary>
    internal void ResetForWorld()
    {
        _limitCells = float.PositiveInfinity;
        _pressure = VramPressureZone.Inert;
        _samplesSinceReduction = VramBudgetSignal.MinimumSamplesInZone;
        _heldSamples = 0;
        EffectiveCells = RequestedCells;
        DemandRevision++;
    }

    /// <summary>
    ///     Consumes one live-frame observation. Failed DXGI readings do not suppress an independently
    ///     proven cache limit. Pending retirement or an incomplete/stale demand census cannot authorize
    ///     another step. Repeated DXGI pressure uses the signal's existing sample dwell; a newly
    ///     established impossible cache demand does not need a speculative timing delay.
    /// </summary>
    /// <param name="local">Existing device-local pressure zone.</param>
    /// <param name="nonLocal">Existing non-local pressure zone, including upload-heap geometry.</param>
    /// <param name="observedRevision">Revision whose complete live demand was observed.</param>
    /// <param name="demandComplete">Whether every active model/cell identity was considered.</param>
    /// <param name="budgetUnreachable">Whether known admission limits cannot fit the active demand.</param>
    /// <param name="retirementPending">Whether native uploads or prior victims can still complete and release charges.</param>
    /// <param name="admissionHeld">Current demanded, prepared work is stopped by the live growth hold.</param>
    /// <param name="censusOverflowed">A reference census or protection set overflowed at the observed radius: a
    /// separate reason worth one reduction once retirement is not pending, never a complete census.</param>
    /// <returns>True only when the effective radius changed.</returns>
    internal bool Observe(VramPressureZone local, VramPressureZone nonLocal, long observedRevision,
        bool demandComplete, bool budgetUnreachable, bool retirementPending, bool admissionHeld = false,
        bool censusOverflowed = false)
    {
        _pressure = local > nonLocal ? local : nonLocal;
        if (_pressure != VramPressureZone.Inert &&
            _samplesSinceReduction < VramBudgetSignal.MinimumSamplesInZone)
        {
            _samplesSinceReduction++;
        }
        if (observedRevision != DemandRevision || retirementPending)
        {
            _heldSamples = 0;
            return false;
        }
        if (censusOverflowed)
        {
            // The step increments DemandRevision, so one observation authorizes at most one reduction.
            _heldSamples = 0;
            return TryStepDown();
        }
        if (!demandComplete)
        {
            _heldSamples = 0;
            return false;
        }
        // Watch must not strand a resolved current-demand upload indefinitely: the hold itself
        // prevents usage from ever rising to Shed. Mere queue activity is not this witness.
        _heldSamples = _pressure >= VramPressureZone.Watch && admissionHeld
            ? Math.Min(_heldSamples + 1, VramBudgetSignal.MinimumSamplesInZone)
            : 0;
        var pressureAfterDwell = _pressure >= VramPressureZone.Shed &&
                                _samplesSinceReduction >= VramBudgetSignal.MinimumSamplesInZone;
        var heldAfterDwell = _heldSamples >= VramBudgetSignal.MinimumSamplesInZone;
        if (!budgetUnreachable && !pressureAfterDwell && !heldAfterDwell)
        {
            return false;
        }
        return TryStepDown();
    }

    /// <summary>Steps the effective radius down by one step, never below the floor.</summary>
    /// <returns>True only when the effective radius changed; false at the floor.</returns>
    private bool TryStepDown()
    {
        var next = MathF.Max(_minimumCells, EffectiveCells / _step);
        if (next >= EffectiveCells)
        {
            return false;
        }
        _limitCells = MathF.Min(_limitCells, next);
        SetEffective(next);
        _samplesSinceReduction = 0;
        return true;
    }

    /// <summary>Changes the effective demand identity only when its radius actually changes.</summary>
    /// <param name="cells">Already validated effective radius.</param>
    private void SetEffective(float cells)
    {
        if (EffectiveCells.Equals(cells))
        {
            return;
        }
        EffectiveCells = cells;
        _heldSamples = 0;
        DemandRevision++;
    }
}

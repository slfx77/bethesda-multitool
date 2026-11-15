using BethesdaMultitool.Core.Resources;

namespace BethesdaMultitool;

public sealed partial class WorldView3DControl
{
    private readonly FullDetailMemoryPolicy _fullDetailMemoryPolicy =
        new(DefaultRenderDistanceCells, MinRenderDistanceCells, RenderDistanceStep);
    private bool _memoryDistanceAdaptationEnabled = true;
    private long _memoryObservedRevision = -1;
    private bool _memoryDemandComplete;
    private bool _memoryBudgetUnreachable;
    private bool _memoryReferencesObserved;
    private bool _memoryTrimRequested;
    private bool _memoryWasShedding;
    private bool _memoryAdmissionHeld;
    private bool _memoryWasHeld;

    /// <summary>Uses both existing heap-segment signals without treating an unavailable reading as pressure.</summary>
    private bool LiveMemoryGrowthBlocked => _gpu12 is { } gpu &&
        (gpu.VideoMemory.Local.Zone >= VramPressureZone.Watch ||
         gpu.VideoMemory.NonLocal.Zone >= VramPressureZone.Watch);

    /// <summary>Applies prior completed live demand before this frame snapshots its immutable inputs.</summary>
    private void ApplyLiveMemoryPressure()
    {
        if (!_memoryDistanceAdaptationEnabled || ProjectionActive || _gpu12 is null)
        {
            return;
        }
        var retirementPending =
            (_memoryReferencesObserved && _references?.ReferenceMemoryDemand.RetirementPending == true) ||
            _terrain?.MemoryRetirementPending == true ||
            _terrainLod?.MemoryRetirementPending == true ||
            _referenceTextureCache12?.StreamedRetirementPending == true ||
            _textureResolver12?.StreamedRetirementPending == true ||
            _referenceTextureCache12?.LiveUploadProgressPending == true ||
            _textureResolver12?.LiveUploadProgressPending == true;
        if (_fullDetailMemoryPolicy.Observe(_gpu12.VideoMemory.Local.Zone, _gpu12.VideoMemory.NonLocal.Zone,
                _memoryObservedRevision, _memoryDemandComplete, _memoryBudgetUnreachable, retirementPending,
                _memoryAdmissionHeld))
        {
            _memoryTrimRequested = true;
            ApplyEffectiveRenderDistance();
        }
    }

    /// <summary>Publishes live pressure before any texture dispatch, including shadow and mirror passes.</summary>
    /// <param name="exactPass">True while an explicit capture/export owns the shared texture caches.</param>
    private void UpdateTextureMemoryAdmission(bool exactPass = false)
    {
        var enabled = !exactPass && _memoryDistanceAdaptationEnabled && !ProjectionActive;
        var blocked = enabled && LiveMemoryGrowthBlocked;
        _referenceTextureCache12?.SetLiveMemoryAdmission(enabled, blocked);
        _textureResolver12?.SetLiveMemoryAdmission(enabled, blocked);
    }

    /// <summary>Copies only a successfully presented live census; offscreen passes never publish policy evidence.</summary>
    /// <param name="radius">World-unit radius actually rendered by this immutable live frame.</param>
    /// <param name="showReferences">Whether this frame included the reference pass.</param>
    /// <param name="showTerrain">Whether this frame included terrain.</param>
    /// <param name="projectionActive">Whether a projection, rather than the perspective radius, owned the extent.</param>
    private void RecordLiveMemoryDemand(float radius, bool showReferences, bool showTerrain, bool projectionActive)
    {
        if (!_memoryDistanceAdaptationEnabled || projectionActive)
        {
            _memoryDemandComplete = false;
            _memoryAdmissionHeld = false;
            return;
        }
        var reference = _references?.ReferenceMemoryDemand;
        var referencesComplete = !showReferences || reference is { IsComplete: true } demand &&
            demand.Radius.Equals(radius);
        var terrainComplete = !showTerrain || _terrain is { MemoryDemandComplete: true } terrain &&
            terrain.MemoryDemandRadius.Equals(radius);
        _memoryDemandComplete = referencesComplete && terrainComplete;
        _memoryObservedRevision = _fullDetailMemoryPolicy.DemandRevision;
        _memoryReferencesObserved = showReferences;
        _memoryBudgetUnreachable = (showReferences && reference?.BudgetUnreachable == true) ||
                                   (showTerrain && _terrain?.MemoryBudgetUnreachable == true);
        _memoryAdmissionHeld = _memoryDemandComplete &&
            ((showReferences && reference?.AdmissionHeld == true) ||
             (showTerrain && _terrain?.MemoryAdmissionHeld == true));
        var shedding = _gpu12 is { } gpu &&
            (gpu.VideoMemory.Local.Zone >= VramPressureZone.Shed ||
             gpu.VideoMemory.NonLocal.Zone >= VramPressureZone.Shed);
        _memoryTrimRequested |= shedding && !_memoryWasShedding;
        // Give existing inactive residents a chance to retire before sustained Watch can
        // reduce coverage. Held queued payloads are not themselves a pending retirement.
        _memoryTrimRequested |= _memoryAdmissionHeld && !_memoryWasHeld;
        _memoryWasShedding = shedding;
        _memoryWasHeld = _memoryAdmissionHeld;
        if (_memoryDemandComplete && _memoryTrimRequested)
        {
            if (showReferences)
            {
                _references?.RetireInactiveMemoryDemand();
            }
            if (showTerrain)
            {
                _terrain?.RetireInactiveMemoryDemand();
            }
            _memoryTrimRequested = false;
        }
    }

    /// <summary>Restores this world's requested cells without changing any persisted View rows.</summary>
    private void ResetLiveMemoryPressure()
    {
        _fullDetailMemoryPolicy.ResetForWorld();
        _memoryObservedRevision = -1;
        _memoryDemandComplete = false;
        _memoryBudgetUnreachable = false;
        _memoryTrimRequested = false;
        _memoryWasShedding = false;
        _memoryAdmissionHeld = false;
        _memoryWasHeld = false;
        ApplyEffectiveRenderDistance();
    }

    /// <summary>Updates the effective field, camera and readout without reclassifying fallback as a user request.</summary>
    private void ApplyEffectiveRenderDistance()
    {
        _renderDistance = _fullDetailMemoryPolicy.EffectiveCells * _cellSize;
        _camera.FarPlane = _renderDistance;
        SyncDrawDistanceSlider();
    }

    /// <summary>Selects explicit live-profile adaptation; false keeps deterministic profiler scopes exact.</summary>
    /// <param name="enabled">True only for the profiler's explicit adaptive live option.</param>
    internal void Profiler_SetAdaptiveRenderDistance(bool enabled) => _memoryDistanceAdaptationEnabled = enabled;

    /// <summary>Gets the requested world-unit radius separately from the actual rendered camera radius.</summary>
    internal float Profiler_RequestedRenderDistance => _fullDetailMemoryPolicy.RequestedCells * _cellSize;
}

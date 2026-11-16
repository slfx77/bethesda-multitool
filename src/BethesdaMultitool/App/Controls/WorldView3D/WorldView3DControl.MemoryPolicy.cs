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
    // When the inactive trim is requested, passed on, and requested again after a cancellation (FB-2).
    private readonly InactiveTrimRequestPolicy _memoryTrimRequest = new();
    private bool _memoryAdmissionHeld;
    // A reference census or protection overflow reported at the radius this frame drew (FO76-REFS-MOTION C.8).
    private bool _memoryOverflowReported;

    // The Fallout 76 ground's full detail (addendum B10, part B C5): level 0's width in cells of 256 texels, from the
    // game's 4 (1,024 texels) to 64, halving under memory pressure. Its own revision, census and reset: it shares none
    // with the radius policy above.
    private readonly FullDetailMemoryPolicy _groundDetailMemoryPolicy =
        new(requestedCells: 4, minimumCells: 4, step: 2);
    private long _groundObservedRevision = -1;
    private long _groundClipmapRevision = -1;
    private bool _groundDemandComplete;
    private bool _groundAdmissionHeld;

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
            _terrainClipmap?.MemoryChargeRetirementPending == true ||
            _referenceTextureCache12?.StreamedRetirementPending == true ||
            _textureResolver12?.StreamedRetirementPending == true ||
            _referenceTextureCache12?.LiveUploadProgressPending == true ||
            _textureResolver12?.LiveUploadProgressPending == true;
        if (_fullDetailMemoryPolicy.Observe(_gpu12.VideoMemory.Local.Zone, _gpu12.VideoMemory.NonLocal.Zone,
                _memoryObservedRevision, _memoryDemandComplete, _memoryBudgetUnreachable, retirementPending,
                _memoryAdmissionHeld, censusOverflowed: _memoryOverflowReported))
        {
            _memoryTrimRequest.Request();
            ApplyEffectiveRenderDistance();
        }

        // The ground's own step, from its own census (part B C5). After a frame that did not draw the grids that
        // census is incomplete, so Observe then only refreshes the pressure reading and its dwell (review K25-2).
        // Its retirement: the grids' charged resources (not the ring's band copies, which return no charge) and the
        // shared texture resolver that loads their land textures (review BEH-4, K25-1). Their budget is never
        // unreachable: the set is fixed by its width (addendum B7).
        if (_terrainClipmap is { } clipmap &&
            _groundDetailMemoryPolicy.Observe(_gpu12.VideoMemory.Local.Zone, _gpu12.VideoMemory.NonLocal.Zone,
                _groundObservedRevision, _groundDemandComplete, budgetUnreachable: false,
                retirementPending: clipmap.MemoryChargeRetirementPending ||
                    _textureResolver12?.StreamedRetirementPending == true ||
                    _textureResolver12?.LiveUploadProgressPending == true,
                admissionHeld: _groundAdmissionHeld))
        {
            ApplyEffectiveGroundWidth();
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
        _terrainClipmap?.SetLiveMemoryAdmission(enabled, blocked);
    }

    /// <summary>Copies only a successfully presented live census; offscreen passes never publish policy evidence.</summary>
    /// <param name="radius">World-unit radius actually rendered by this immutable live frame.</param>
    /// <param name="showReferences">Whether this frame included the reference pass.</param>
    /// <param name="showTerrain">Whether this frame included terrain.</param>
    /// <param name="projectionActive">Whether a projection, rather than the perspective radius, owned the extent.</param>
    /// <param name="clipmapDrawn">
    ///     Whether this frame drew the Fallout 76 ground grids in place of the near terrain, whose demand flags are
    ///     then stale: the radius policy then takes terrain as complete, not held and reachable (the references alone
    ///     can say otherwise), and the grids' own census goes to the ground policy alone (addendum B10, part B C5).
    /// </param>
    private void RecordLiveMemoryDemand(float radius, bool showReferences, bool showTerrain, bool projectionActive,
        bool clipmapDrawn)
    {
        if (!_memoryDistanceAdaptationEnabled || projectionActive)
        {
            _memoryDemandComplete = false;
            _memoryAdmissionHeld = false;
            _memoryOverflowReported = false;
            RecordGroundMemoryDemand(clipmapDrawn: false);
            return;
        }
        var nearTerrain = showTerrain && !clipmapDrawn;
        var reference = _references?.ReferenceMemoryDemand;
        // A separate reason for one reduction; it never sets _memoryDemandComplete, so it authorizes no trim (C.8).
        _memoryOverflowReported = showReferences && reference is { CensusOverflowed: true } overflowed &&
            overflowed.OverflowRadius.Equals(radius);
        var referencesComplete = !showReferences || reference is { IsComplete: true } demand &&
            demand.Radius.Equals(radius);
        var terrainComplete = !nearTerrain || _terrain is { MemoryDemandComplete: true } terrain &&
            terrain.MemoryDemandRadius.Equals(radius);
        _memoryDemandComplete = referencesComplete && terrainComplete;
        _memoryObservedRevision = _fullDetailMemoryPolicy.DemandRevision;
        _memoryReferencesObserved = showReferences;
        _memoryBudgetUnreachable = (showReferences && reference?.BudgetUnreachable == true) ||
                                   (nearTerrain && _terrain?.MemoryBudgetUnreachable == true);
        _memoryAdmissionHeld = _memoryDemandComplete &&
            ((showReferences && reference?.AdmissionHeld == true) ||
             (nearTerrain && _terrain?.MemoryAdmissionHeld == true));
        RecordGroundMemoryDemand(showTerrain && clipmapDrawn);
        var shedding = _gpu12 is { } gpu &&
            (gpu.VideoMemory.Local.Zone >= VramPressureZone.Shed ||
             gpu.VideoMemory.NonLocal.Zone >= VramPressureZone.Shed);
        // The edges, the pass-on and the request after a cancelled trim are the pure policy's decision (FB-2).
        var overflowLatched = showReferences && reference is { CensusOverflowed: true };
        if (_memoryTrimRequest.Observe(shedding, _memoryAdmissionHeld, _memoryDemandComplete, overflowLatched,
                showReferences ? reference?.TrimCancellations : null))
        {
            if (showReferences)
            {
                _references?.RetireInactiveMemoryDemand();
            }
            if (nearTerrain)
            {
                _terrain?.RetireInactiveMemoryDemand();
            }
        }
    }

    /// <summary>
    ///     Copies the Fallout 76 ground grids' own census for the ground policy (part B C5). The policy compares the
    ///     observed revision with its OWN demand revision, so the grids' <c>MemoryDemandRevision</c> cannot stand in
    ///     for it: the ground demand counts as complete only in a frame where the grids drew, planned their whole
    ///     demand (<c>MemoryDemandComplete</c>) at the width this policy gives them, and kept the demand revision they
    ///     reported in the previous such frame; only then is this policy's own revision recorded as observed.
    /// </summary>
    /// <param name="clipmapDrawn">Whether this live perspective frame drew the grids.</param>
    private void RecordGroundMemoryDemand(bool clipmapDrawn)
    {
        if (!clipmapDrawn || _terrainClipmap is not { } clipmap)
        {
            _groundObservedRevision = -1;
            _groundClipmapRevision = -1;
            _groundDemandComplete = false;
            _groundAdmissionHeld = false;
            return;
        }
        var revision = clipmap.MemoryDemandRevision;
        var widthCurrent = clipmap.RequestedLevel0Width ==
            Core.WorldData.TerrainClipmap.TerrainClipmapMemoryPlan.Level0WidthFromCells(
                _groundDetailMemoryPolicy.EffectiveCells);
        _groundDemandComplete = clipmap.MemoryDemandComplete && widthCurrent && revision == _groundClipmapRevision;
        _groundClipmapRevision = revision;
        _groundObservedRevision = _groundDemandComplete ? _groundDetailMemoryPolicy.DemandRevision : -1;
        _groundAdmissionHeld = _groundDemandComplete && clipmap.MemoryAdmissionHeld;
    }

    /// <summary>Restores this world's requested cells without changing any persisted View rows.</summary>
    private void ResetLiveMemoryPressure()
    {
        _fullDetailMemoryPolicy.ResetForWorld();
        _memoryObservedRevision = -1;
        _memoryDemandComplete = false;
        _memoryBudgetUnreachable = false;
        _memoryTrimRequest.Reset();
        _memoryAdmissionHeld = false;
        _memoryOverflowReported = false;
        _groundDetailMemoryPolicy.ResetForWorld();
        _groundObservedRevision = -1;
        _groundClipmapRevision = -1;
        _groundDemandComplete = false;
        _groundAdmissionHeld = false;
        ApplyEffectiveRenderDistance();
        ApplyEffectiveGroundWidth();
    }

    /// <summary>Updates the effective field, camera and readout without reclassifying fallback as a user request.</summary>
    private void ApplyEffectiveRenderDistance()
    {
        _renderDistance = _fullDetailMemoryPolicy.EffectiveCells * _cellSize;
        _camera.FarPlane = _renderDistance;
        SyncDrawDistanceSlider();
    }

    /// <summary>
    ///     Hands the ground policy's effective width to the grids: its cells x 256 texels (4 cells: the game's 1,024),
    ///     through the same conversion as the window's other callers (review C-5). Never saved: the card keeps
    ///     showing the saved row (addendum B10).
    /// </summary>
    private void ApplyEffectiveGroundWidth()
    {
        _terrainClipmap?.SetLevel0Width(
            Core.WorldData.TerrainClipmap.TerrainClipmapMemoryPlan.Level0WidthFromCells(
                _groundDetailMemoryPolicy.EffectiveCells));
    }

    /// <summary>Selects explicit live-profile adaptation; false keeps deterministic profiler scopes exact.</summary>
    /// <param name="enabled">True only for the profiler's explicit adaptive live option.</param>
    internal void Profiler_SetAdaptiveRenderDistance(bool enabled) => _memoryDistanceAdaptationEnabled = enabled;

    /// <summary>Gets the requested world-unit radius separately from the actual rendered camera radius.</summary>
    internal float Profiler_RequestedRenderDistance => _fullDetailMemoryPolicy.RequestedCells * _cellSize;
}

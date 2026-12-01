using System.Buffers;
using System.Collections.ObjectModel;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Lifetime;

namespace BethesdaMultitool.Core.Rendering.TopDown;

/// <summary>What a top view's tiles paint (bos-map-layers, design 3.A.3).</summary>
internal enum TopDownPaint
{
    /// <summary>The surfaces' colors (<see cref="TopDownRasterizer.RenderInto" />), the default.</summary>
    Surface,

    /// <summary>The first pass's heights through a ramp (<see cref="TopDownRasterizer.RenderHeightsInto" />).</summary>
    Height
}

/// <summary>
///     A lazy top view, rendered as independent tiles on the requesting workers; immutable but for a height source's look.
/// </summary>
/// <remarks>
///     The entry and owner lifetimes cancel construction. A tile's cancellation cancels only that waiter and its
///     render. The source retains no tile arrays; Shared owns the tile cache. A new source is needed after retirement.
///     A source paints the surfaces' colors or, with <see cref="TopDownPaint.Height" />, the heights through the ramp its
///     function computes once from the built set; two sources may share one build function, so one set feeds both.
///     A height source's look may change (<see cref="SetHeightLook" />); the generation then moves and the view discards
///     every cached tile of the old look. A surface source may carry a display ramp (<see cref="TopDownDisplayRamp" />),
///     a game's DAC transform applied to every finished tile after the render and its reductions, never to a surface.
/// </remarks>
internal sealed class TopDownTileSource : IMapRasterTileLeaseSource, IMapTileSourceStatus, IDisposable, IAsyncDisposable
{
    private readonly Lock _sync = new();
    private readonly HashSet<Task> _loads = [];
    private readonly RetainedAsyncDisposal _buildInputs = new();
    private readonly Func<IAsyncDisposable> _acquireSourceLease;
    private Lazy<Task<TopDownSurfaceSet>>? _build;
    private readonly RegionalMapRasterTileSource?[] _producers;
    private readonly CancellationToken _entryLifetime;
    private readonly CancellationToken _ownerLifetime;
    private readonly CancellationTokenSource _retirement = new();
    private readonly CancellationToken _retirementToken;
    private readonly CancellationTokenSource _renderLifetime;
    private readonly CancellationToken _renderToken;
    private readonly TopDownLevelLadder _ladder;
    private readonly ReadOnlyCollection<MapTileLevel> _coarserLevels;
    private readonly double _finestMinimumViewDensity;
    private readonly TopDownPaint _paint;
    private readonly Func<TopDownSurfaceSet, TopDownHeightRamp>? _ramp;
    private readonly TopDownDisplayRamp? _display;
    private TopDownHeightRamp? _heightRamp;
    private TopDownHeightLook? _heightLook;
    private long _generation;
    private CancellationTokenRegistration _entryRegistration;
    private Action<TopDownTileSource>? _onRetired;
    private bool _entryOwnerRegistered;
    private bool _cleanupComplete;
    private Task? _disposal;
    private int _disposed;
    private string? _message;
    private int _state = (int)MapTileSourceState.Building;

    /// <summary>Creates a source without reading a model, constructing surfaces or rendering pixels.</summary>
    /// <param name="ladder">The immutable resolution and tile geometry.</param>
    /// <param name="build">The shared surface construction, called once on first use.</param>
    /// <param name="generation">The content generation at construction; <see cref="SetHeightLook" /> moves it.</param>
    /// <param name="finestMinimumViewDensity">
    ///     Below this density, omit the finest level from covering selection. Arena uses 1 so its 128-pixel voxel
    ///     level is never shrunk; zero uses ordinary covering selection.
    /// </param>
    /// <param name="acquireSourceLease">
    ///     A distinct lease on the original inputs for construction and each render. Null denotes an already independent
    ///     immutable surface builder; Arena always supplies its actual input owner's factory.
    /// </param>
    /// <param name="entryLifetime">The map entry lifetime, never a tile worker's token.</param>
    /// <param name="ownerLifetime">The world source lifetime.</param>
    /// <param name="paint">What the tiles paint: the surfaces (the default) or their heights.</param>
    /// <param name="ramp">The height ramp of a built set, called once; required with <see cref="TopDownPaint.Height" />.</param>
    /// <param name="heightLook">
    ///     A height source's first look (<see cref="TopDownHeightLook" />), <see cref="TopDownHeightLook.Gray" /> when null;
    ///     a surface source takes none.
    /// </param>
    /// <param name="display">
    ///     A surface source's display ramp, applied to every finished tile (<see cref="TopDownDisplayRamp.ApplyPremultiplied" />),
    ///     or null for none; a height source takes none (its codes are data, not a picture).
    /// </param>
    /// <exception cref="ArgumentException">
    ///     A height source has no ramp, a surface source has one, a surface source is given a look, or a height source is
    ///     given a display ramp.
    /// </exception>
    public TopDownTileSource(TopDownLevelLadder ladder, Func<CancellationToken, Task<TopDownSurfaceSet>> build,
        long generation = 0, double finestMinimumViewDensity = 0, Func<IAsyncDisposable>? acquireSourceLease = null,
        CancellationToken entryLifetime = default, CancellationToken ownerLifetime = default,
        TopDownPaint paint = TopDownPaint.Surface, Func<TopDownSurfaceSet, TopDownHeightRamp>? ramp = null,
        TopDownHeightLook? heightLook = null, TopDownDisplayRamp? display = null)
    {
        ArgumentNullException.ThrowIfNull(ladder);
        ArgumentNullException.ThrowIfNull(build);
        ArgumentOutOfRangeException.ThrowIfNegative(generation);
        if (!double.IsFinite(finestMinimumViewDensity) || finestMinimumViewDensity < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(finestMinimumViewDensity));
        }

        if ((paint == TopDownPaint.Height) != (ramp is not null) || !Enum.IsDefined(paint))
        {
            throw new ArgumentException("A height top view takes a ramp, and only a height top view does.",
                nameof(ramp));
        }

        if (heightLook is not null && paint != TopDownPaint.Height)
        {
            throw new ArgumentException("Only a height top view takes a look.", nameof(heightLook));
        }

        if (display is not null && paint != TopDownPaint.Surface)
        {
            throw new ArgumentException("Only a surface top view takes a display ramp.", nameof(display));
        }

        _paint = paint;
        _ramp = ramp;
        _display = display;
        _heightLook = paint == TopDownPaint.Height ? heightLook ?? TopDownHeightLook.Gray : null;

        _ladder = ladder;
        _acquireSourceLease = acquireSourceLease ?? (static () => MediaInputLease.Own());
        _producers = new RegionalMapRasterTileSource[ladder.LevelCount];
        _retirementToken = _retirement.Token;
        _entryLifetime = entryLifetime;
        _ownerLifetime = ownerLifetime;

        _finestMinimumViewDensity = finestMinimumViewDensity;
        _generation = generation;
        var levels = new MapTileLevel[ladder.LevelCount];
        for (var index = 0; index < levels.Length; index++)
        {
            var pixels = ladder.TilePixels(index);
            var span = pixels / ladder.PixelsPerUnit(index);
            levels[index] = new MapTileLevel(ladder.Origin, span, span, pixels, pixels, 0, 0,
                ladder.TileColumns(index), ladder.TileRows(index));
        }

        _renderLifetime = CancellationTokenSource.CreateLinkedTokenSource(entryLifetime, ownerLifetime, _retirementToken);
        _renderToken = _renderLifetime.Token;
        Levels = Array.AsReadOnly(levels);
        _coarserLevels = Array.AsReadOnly(levels.Skip(1).ToArray());
        _build = new Lazy<Task<TopDownSurfaceSet>>(() => BuildAsync(build),
            LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <inheritdoc />
    public long Generation => Interlocked.Read(ref _generation);

    /// <summary>What the tiles paint.</summary>
    public TopDownPaint Paint => _paint;

    /// <summary>The display ramp every finished surface tile passes through, or null.</summary>
    public TopDownDisplayRamp? Display => _display;

    /// <summary>A height source's current look; null for a surface source.</summary>
    public TopDownHeightLook? HeightLook => _paint == TopDownPaint.Height ? Volatile.Read(ref _heightLook) : null;

    /// <summary>
    ///     Repaints the height tiles with another look: the generation moves, so views drop the old look's tiles
    ///     (<see cref="IMapRasterTileSource.Generation" />), and <see cref="StatusChanged" /> asks them to redraw. The look
    ///     is written before the generation and read per tile, so a tile requested at the new generation renders the new
    ///     look.
    /// </summary>
    /// <param name="look">The look.</param>
    /// <returns>False when the look is already set or the source is retired.</returns>
    /// <exception cref="InvalidOperationException">A surface source.</exception>
    public bool SetHeightLook(TopDownHeightLook look)
    {
        ArgumentNullException.ThrowIfNull(look);
        if (_paint != TopDownPaint.Height)
        {
            throw new InvalidOperationException("Only a height top view takes a look.");
        }

        lock (_sync)
        {
            if (IsRetired || ReferenceEquals(Volatile.Read(ref _heightLook), look))
            {
                return false;
            }

            Volatile.Write(ref _heightLook, look);
            Interlocked.Increment(ref _generation);
        }

        StatusChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <inheritdoc />
    public IReadOnlyList<MapTileLevel> Levels { get; }

    /// <inheritdoc />
    public MapTileSourceState State => IsRetired ? MapTileSourceState.Ready :
        (MapTileSourceState)Volatile.Read(ref _state);

    /// <inheritdoc />
    public string? Message => IsRetired ? null : Volatile.Read(ref _message);

    /// <inheritdoc />
    public event EventHandler? StatusChanged;

    private bool IsRetired => Volatile.Read(ref _disposed) != 0 || _entryLifetime.IsCancellationRequested ||
                              _ownerLifetime.IsCancellationRequested;

    /// <inheritdoc />
    public int SelectLevel(double pixelsPerMapUnit)
    {
        if (double.IsNaN(pixelsPerMapUnit) || pixelsPerMapUnit < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(pixelsPerMapUnit));
        }

        return pixelsPerMapUnit < _finestMinimumViewDensity && _coarserLevels.Count > 0
            ? 1 + MapTileLevel.SelectCoveringLevel(_coarserLevels, pixelsPerMapUnit)
            : MapTileLevel.SelectCoveringLevel(Levels, pixelsPerMapUnit);
    }

    /// <inheritdoc />
    public async ValueTask<MapRaster?> LoadTileAsync(MapTileKey key, CancellationToken cancellationToken = default)
    {
        RequireActive(cancellationToken);
        if (!Contains(key)) return null;
        return await AdmitAsync(async () =>
        {
            var producer = await PrepareAsync(key.Level, cancellationToken).ConfigureAwait(false);
            RequireActive(cancellationToken);
            return await producer.LoadTileAsync(new MapTileKey(0, key.Column, key.Row), cancellationToken)
                .ConfigureAwait(false);
        }).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async ValueTask<MapRasterTileLease?> LoadTileLeaseAsync(MapTileKey key, MemoryPool<byte> buffers,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(buffers);
        RequireActive(cancellationToken);
        if (!Contains(key)) return null;
        return await AdmitAsync(async () =>
        {
            var producer = await PrepareAsync(key.Level, cancellationToken).ConfigureAwait(false);
            RequireActive(cancellationToken);
            return await producer.LoadTileLeaseAsync(new MapTileKey(0, key.Column, key.Row), buffers, cancellationToken)
                .ConfigureAwait(false);
        }).ConfigureAwait(false);
    }

    private bool Contains(MapTileKey key) => key.Level >= 0 && key.Level < Levels.Count &&
                                           Levels[key.Level].Contains(key.Column, key.Row);

    // This registry covers the outer lazy wait as well as the Shared producer, which cannot track that earlier wait.
    private Task<T> AdmitAsync<T>(Func<Task<T>> action)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_sync)
        {
            // This admission recheck checks entry/owner lifetimes; the request checks its own token separately.
            RequireActive(CancellationToken.None);
            _loads.Add(completion.Task);
        }
        _ = CompleteLoadAsync(action, completion);
        return completion.Task;
    }

    private async Task CompleteLoadAsync<T>(Func<Task<T>> action, TaskCompletionSource<T> completion)
    {
        try { completion.TrySetResult(await action().ConfigureAwait(false)); }
        catch (OperationCanceledException canceled) { completion.TrySetCanceled(canceled.CancellationToken); }
        catch (Exception failure) { completion.TrySetException(failure); }
        finally { lock (_sync) _loads.Remove(completion.Task); }
    }

    private async Task<RegionalMapRasterTileSource> PrepareAsync(int index, CancellationToken token)
    {
        Lazy<Task<TopDownSurfaceSet>> build;
        lock (_sync)
        {
            RequireActive(token);
            build = _build!;
        }
        // No callback blocks on a task. The complete request was registered before Lazy.Value or its lease factory.
        var set = await build.Value.WaitAsync(token).ConfigureAwait(false);
        lock (_sync)
        {
            RequireActive(token);
            TopDownHeightRamp? heights = null;
            if (_paint == TopDownPaint.Height)
            {
                _heightRamp ??= _ramp!(set);
                heights = _heightRamp;
            }

            return _producers[index] ??= new RegionalMapRasterTileSource(_ladder.PixelWidth(index),
                _ladder.PixelHeight(index), Generation, Levels[index], MapRasterAlpha.Premultiplied,
                (left, top, width, height, pixels, renderToken) =>
                {
                    if (heights is { } ramp)
                    {
                        // The look is read per tile, not captured with the producer, so a new look reaches every
                        // tile the view requests after the generation moved.
                        TopDownRasterizer.RenderHeightsInto(set, index, left, top, width, height, pixels,
                            ramp with { Look = Volatile.Read(ref _heightLook) }, renderToken);
                    }
                    else
                    {
                        TopDownRasterizer.RenderInto(set, index, left, top, width, height, pixels, renderToken);
                        _display?.ApplyPremultiplied(pixels.Span);
                    }

                    for (var offset = 3; offset < pixels.Length; offset += 4)
                    {
                        if (pixels.Span[offset] != 0) return true;
                    }
                    return false;
                }, _acquireSourceLease, _renderToken);
        }
    }

    /// <summary>After owner registration, retires this entry on cancellation and forgets it only after successful drainage.</summary>
    internal void RetireWithEntry(Action<TopDownTileSource> onRetired)
    {
        ArgumentNullException.ThrowIfNull(onRetired);
        bool alreadyRetired;
        lock (_sync)
        {
            if (_entryOwnerRegistered) throw new InvalidOperationException("The entry already has a retirement owner.");
            _entryOwnerRegistered = true;
            alreadyRetired = _cleanupComplete;
            if (!alreadyRetired) _onRetired = onRetired;
        }
        if (alreadyRetired)
        {
            onRetired(this);
            return;
        }
        var registration = _entryLifetime.UnsafeRegister(static state => ((TopDownTileSource)state!).Dispose(), this);
        lock (_sync)
        {
            if (_disposal is null) _entryRegistration = registration;
            else registration.Unregister();
        }
    }

    /// <summary>Stops admission immediately. The owning world awaits DisposeAsync and retains failed cleanup for retry.</summary>
    public void Dispose() => _ = ObserveRetirementAsync();

    private async Task ObserveRetirementAsync()
    {
        // Observe completion; the faulted attempt and its owners remain reachable by explicit DisposeAsync retry.
        await DisposeAsync().AsTask().ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }

    /// <summary>Drains every outer wait and lazy build, then retires each Shared producer before the input root may release.</summary>
    public ValueTask DisposeAsync()
    {
        TaskCompletionSource completion;
        Task[] loads;
        lock (_sync)
        {
            if (_disposal is { IsFaulted: false, IsCanceled: false }) return new ValueTask(_disposal);
            Volatile.Write(ref _disposed, 1);
            loads = [.. _loads];
            completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _disposal = completion.Task;
        }
        _ = CompleteRetirementAsync(loads, completion);
        return new ValueTask(completion.Task);
    }

    private async Task CompleteRetirementAsync(Task[] loads, TaskCompletionSource completion)
    {
        try
        {
            List<Exception> failures = [];
            try { await _retirement.CancelAsync().ConfigureAwait(false); }
            catch (Exception failure) { failures.Add(failure); }
            // Drain without reclassifying original request errors as cleanup failures; their tasks retain the faults.
            await Task.WhenAll(loads).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            if (_build is { IsValueCreated: true } build)
            {
                // A canceled waiter cannot end construction; await the actual build and retain its original outcome.
                await ((Task)build.Value).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
            for (var index = 0; index < _producers.Length; index++)
            {
                if (_producers[index] is not { } producer) continue;
                try
                {
                    await producer.DisposeAsync().ConfigureAwait(false);
                    _producers[index] = null;
                }
                catch (Exception failure) { failures.Add(failure); }
            }
            try { await _buildInputs.RetryFailedAsync().ConfigureAwait(false); }
            catch (Exception failure) { failures.Add(failure); }
            if (_buildInputs.HasPending && failures.Count == 0)
                failures.Add(new InvalidOperationException("Top-view construction input retirement remains incomplete."));
            if (failures.Count != 0) throw new AggregateException("Top-view retirement failed.", failures);
            _entryRegistration.Unregister();
            _renderLifetime.Dispose();
            Action<TopDownTileSource>? retired;
            lock (_sync)
            {
                _build = null;
                _cleanupComplete = true;
                retired = _onRetired;
                _onRetired = null;
            }
            retired?.Invoke(this);
            _retirement.Dispose();
            completion.TrySetResult();
        }
        catch (Exception failure) { completion.TrySetException(failure); }
    }

    private async Task<TopDownSurfaceSet> BuildAsync(Func<CancellationToken, Task<TopDownSurfaceSet>> build)
    {
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(_entryLifetime, _ownerLifetime,
            _retirementToken);
        try
        {
            RequireActive(lifetime.Token);
            TopDownSurfaceSet? built = null;
            // Acquire before the world source can queue its worker; retained cleanup never repeats the build.
            var input = _acquireSourceLease() ??
                throw new InvalidOperationException("The top-view input factory supplied no lease.");
            await _buildInputs.RunOwnedAsync(async () =>
            {
                built = await build(lifetime.Token).ConfigureAwait(false);
            }, input).ConfigureAwait(false);
            var set = built ?? throw new InvalidDataException("The top-view builder returned no surface set.");
            RequireActive(lifetime.Token);
            // Both ladders validate finite geometry. These values identify the exact tile grid, not an approximation.
            if (set.Ladder.Origin != _ladder.Origin || set.Ladder.Width.CompareTo(_ladder.Width) != 0 ||
                set.Ladder.Height.CompareTo(_ladder.Height) != 0 ||
                set.Ladder.FinestPixelsPerUnit.CompareTo(_ladder.FinestPixelsPerUnit) != 0 ||
                set.Ladder.LevelCount != _ladder.LevelCount)
            {
                throw new InvalidDataException("The built top view does not match its declared tile ladder.");
            }

            if (set.Census.FailedInstances.Count > 0)
            {
                throw new InvalidDataException(string.Join("; ",
                    set.Census.FailedInstances.Select(static failure => failure.Reason)));
            }

            Volatile.Write(ref _state, (int)MapTileSourceState.Ready);
            StatusChanged?.Invoke(this, EventArgs.Empty);
            return set;
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested || IsRetired)
        {
            throw;
        }
        catch (Exception error)
        {
            Volatile.Write(ref _message, error.Message);
            Volatile.Write(ref _state, (int)MapTileSourceState.Failed);
            if (!IsRetired)
            {
                StatusChanged?.Invoke(this, EventArgs.Empty);
            }

            throw;
        }
    }

    private void RequireActive(CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        token.ThrowIfCancellationRequested();
        _entryLifetime.ThrowIfCancellationRequested();
        _ownerLifetime.ThrowIfCancellationRequested();
    }
}

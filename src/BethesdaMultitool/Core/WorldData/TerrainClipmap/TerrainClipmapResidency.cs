using System.Globalization;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

namespace BethesdaMultitool.Core.WorldData.TerrainClipmap;

/// <summary>
///     One staging band of a level's refill: a rectangle of the level's ABSOLUTE texels (the space of
///     <c>BtdFile.ReadLevelWindow</c> and <see cref="TerrainClipmapFrame.TexelOrigin" />), never crossing the texture's
///     wrap, with the texture position its first texel lands on (texel g lives at g &amp; (W - 1), design 3.1).
/// </summary>
/// <param name="Level">The level, 0 to 4.</param>
/// <param name="TexelX">The first texel on X (absolute; negative past the file's west edge).</param>
/// <param name="TexelY">The first texel on Y (absolute).</param>
/// <param name="Width">The texels on X.</param>
/// <param name="Height">The rows (texels on Y).</param>
/// <param name="TextureX">The texture column of <paramref name="TexelX" />: TexelX &amp; (W - 1).</param>
/// <param name="TextureY">The texture row of <paramref name="TexelY" />: TexelY &amp; (W - 1).</param>
internal readonly record struct TerrainClipmapBand(
    int Level,
    int TexelX,
    int TexelY,
    int Width,
    int Height,
    int TextureX,
    int TextureY)
{
    /// <summary>The band's staging reservation (<see cref="TerrainClipmapMemoryPlan.BandStagingBytes" />).</summary>
    public long StagingBytes => TerrainClipmapMemoryPlan.BandStagingBytes(Width, Height);
}

/// <summary>
///     The residency of one set of Fallout 76's terrain grids (one level-0 width): per level a DRAWN center and a
///     TARGET center, the strip planner that turns a step into staging bands, the release rule that keeps a drawn
///     level from ever showing a torn texture, and the nest-checked switch (design r2 3.1, 5.3, D8, D13; addendum of
///     November 15, B3.2 and B8). Pure: no file, no device.
///     <para>
///         Refill (design 3.1): when a level's target center differs from its drawn one, the texels of the new window
///         that the old did not hold are planned (a column strip |dx| wide over the whole new window, and a row strip
///         |dy| high over the columns both windows hold), each split at the texture's wrap (at most four rectangles)
///         and cut into row bands of at most <see cref="TerrainClipmapMemoryPlan.RowsPerBand" /> rows, so every band
///         fits the store's ring (B3.2). A step larger than half a window on either axis (|d| &gt; W / 2), the first
///         plan and a new set refill the whole level. A strip past the file is planned like any other: the reader
///         zero-fills it (design D13 and 5.8: no freeze; the level switches).
///     </para>
///     <para>
///         Why a release rule (Inferred from wrap addressing): a copied band overwrites the texture positions of the
///         old window's texels that leave it (texel g + W replaces g). A level drawn at its old center after one of
///         its bands was copied would show a torn strip at its trailing edge. So no drawn level is ever torn:
///     </para>
///     <para>
///         STRIP levels (an ordinary step whose bands total at most the ring's capacity) are released whole or not at
///         all: <see cref="Release" /> hands a strip level's bands to <see cref="TryPeekBand" /> only when ALL of them
///         fit the bytes the caller can still reserve this frame AND the level's switch would pass the nest check once
///         they are copied (the levels released before it in the same call counted at their targets). Levels are
///         tried COARSEST FIRST: a finer level's new window must lie inside the next coarser level's window, so the
///         coarser level switching first (or in the same frame) is what lets the finer one switch; the reverse order
///         would offer a finer level whose switch must wait. The caller copies every released band in that frame and
///         calls <see cref="TrySwitch" /> before drawing, which switches them. A strip level released but not wholly
///         copied by <see cref="TrySwitch" />, or copied but refused by the nest check, is HIDDEN until it switches.
///         When a call releases nothing although the coarsest waiting strip level fits the bytes given, that level is
///         blocked by a finer drawn window (never by a coarser one, which is at its target or hidden): it is turned
///         into a progressive level, so the generation always progresses. When it does NOT fit them, the calls are
///         counted: after <see cref="GpuTerrainStagingRing12.GenerationsHeld" /> consecutive calls that released
///         nothing and in which the coarsest waiting strip level did not fit, it is turned progressive too (fix pass
///         A2-1 and BEH-5: a strip whose bytes stay above every frame's share, a diagonal level-0 step or a level-4
///         step while a wider set's fill keeps the ring full, would otherwise wait for ever). A level turned
///         progressive is hidden in that call, before its first band is handed out. The bytes given to a strip level
///         are those left after the bands still pending for every coarser released level, which
///         <see cref="TryPeekBand" /> serves first (fix pass BEH-9).
///     </para>
///     <para>
///         PROGRESSIVE levels (a full refill: a step past W / 2, a teleport, a new set's first fill; or a strip whose
///         bands exceed the ring's capacity, at a level 0 of 8,192 texels and more) are released at once, copied as
///         the ring allows, and HIDDEN from the frame their refill starts until they switch: the frame of the drawn
///         centers leaves them out (<see cref="TerrainClipmapFrame.FromCenters" />' hidden mask), so the next drawn
///         coarser level cuts no hole for them and draws their ground with its own texels; a hidden level 4 leaves its
///         ring undrawn (the ground then ends at level 3's window, 120,832 to 145,408 units out at the cameras of
///         design 5.5). Hidden levels are left out of every nest check.
///     </para>
///     <para>
///         Generations (Ours; the design does not say what a level does when the camera moves again during a
///         refill): <see cref="Plan" /> adopts the targets of ONE camera for every level, and only when nothing is in
///         flight; until that generation has switched completely, later cameras are not adopted (the gate's
///         <see cref="LevelsPendingFor" /> counts them). So the targets always come from one camera, and once every
///         level is ready they switch together: every level at its target is allowed even where the windows do not
///         nest (a level 0 of 16,384 texels, design 5.6), so the switch cannot deadlock. The first generation of a set
///         (nothing drawn before) switches all its levels at once and is unaffected by the release rule.
///     </para>
///     <para>
///         Per frame: <see cref="Plan" />, <see cref="Release" /> with the bytes the ring can still serve, copy
///         bands from <see cref="TryPeekBand" /> with <see cref="CompleteBand" /> after each recorded copy,
///         <see cref="TrySwitch" />, then cut and draw from <see cref="DrawnFrame" />. At the game's width a frame's
///         share of the minimum ring (<see cref="TerrainClipmapMemoryPlan.RingBytesPerFrame" />, 1,398,101 bytes)
///         holds a one-cell level-0 step on one axis (five bands, 788,987 bytes); a diagonal step (1,480,181 bytes at
///         the third camera of design 5.5 moved one cell north too) or a level-4 step (256 texels, 1,577,974 bytes) is
///         released whole only in a frame whose caller can reserve that much, up to the ring's 4,194,304 bytes, and
///         else turns progressive after <see cref="GpuTerrainStagingRing12.GenerationsHeld" /> such frames.
///     </para>
/// </summary>
internal sealed class TerrainClipmapResidency
{
    private const int LevelCount = TerrainClipmapLayout.LevelCount;

    private const int CoarsestLevel = TerrainClipmapLayout.CoarsestLevel;

    // Fix pass A2-1 (FIX-LIST.md, the main session's decision): the consecutive starved Release calls after which the
    // coarsest waiting strip level turns progressive, the generations the ring holds (a ring left idle has drained).
    private const int StarvedReleasesBeforeProgressive = GpuTerrainStagingRing12.GenerationsHeld;

    private readonly int[] _bandEnd = new int[LevelCount];

    private readonly List<TerrainClipmapBand> _bands = [];

    private readonly int[] _bandStart = new int[LevelCount];

    private readonly int[] _cursor = new int[LevelCount];

    private readonly int[] _drawnX = new int[LevelCount];

    private readonly int[] _drawnY = new int[LevelCount];

    private readonly bool[] _full = new bool[LevelCount];

    private readonly bool[] _hidden = new bool[LevelCount];

    private readonly bool[] _kept = new bool[LevelCount];

    private readonly int[] _keptLevels;

    private readonly long[] _levelBytes = new long[LevelCount];

    private readonly bool[] _moving = new bool[LevelCount];

    private readonly bool[] _progressive = new bool[LevelCount];

    private readonly bool[] _released = new bool[LevelCount];

    private readonly int[] _targetX = new int[LevelCount];

    private readonly int[] _targetY = new int[LevelCount];

    private double _generationCameraX;

    private double _generationCameraY;

    private bool _hasTarget;

    private int _starvedReleases;

    /// <summary>Creates the residency of one set: nothing drawn, nothing planned.</summary>
    /// <param name="layout">The world's grid layout.</param>
    /// <param name="level0Width">Level 0's width: 1,024 as the game, or a power of two up to 16,384.</param>
    /// <exception cref="ArgumentNullException">The layout is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The width is not a power of two from 1,024 to 16,384.</exception>
    public TerrainClipmapResidency(TerrainClipmapLayout layout, int level0Width = TerrainClipmapFrame.GameLevel0Width)
    {
        var probe = new TerrainClipmapFrame(layout, 0.0, 0.0, level0Width);
        Layout = layout;
        Level0Width = level0Width;
        _keptLevels = [.. probe.DrawnLevels];
        foreach (var level in _keptLevels)
        {
            _kept[level] = true;
        }
    }

    /// <summary>The world's grid layout.</summary>
    public TerrainClipmapLayout Layout { get; }

    /// <summary>Level 0's width of this set.</summary>
    public int Level0Width { get; }

    /// <summary>The levels this set holds (drawn at its width, design 5.6), finest first.</summary>
    public IReadOnlyList<int> Levels => _keptLevels;

    /// <summary>
    ///     True once the set's first generation has switched: from then on every level has a drawn center.
    /// </summary>
    public bool HasDrawn { get; private set; }

    /// <summary>True from <see cref="Plan" /> adopting a generation until every level has switched to it.</summary>
    public bool RefillInFlight { get; private set; }

    /// <summary>Advanced on every switch (the sun shadow key's content version, design 11).</summary>
    public int ContentVersion { get; private set; }

    /// <summary>The bands of the generation not yet copied, released or not.</summary>
    public int PendingBandCount
    {
        get
        {
            var pending = 0;
            for (var level = 0; level < LevelCount; level++)
            {
                pending += _moving[level] ? _bandEnd[level] - _cursor[level] : 0;
            }

            return pending;
        }
    }

    /// <summary>The levels the drawn frame leaves out (bit L for level L): progressive or torn levels.</summary>
    public int HiddenLevels
    {
        get
        {
            var mask = 0;
            for (var level = 0; level < LevelCount; level++)
            {
                mask |= _hidden[level] ? 1 << level : 0;
            }

            return mask;
        }
    }

    /// <summary>A level's texture side: 1,024, level 0 <see cref="Level0Width" />.</summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <returns>W.</returns>
    public int WindowTexels(int level)
    {
        TerrainClipmapLayout.ValidateLevel(level);
        return level == 0 ? Level0Width : TerrainClipmapLayout.WindowTexels;
    }

    /// <summary>
    ///     Adopts the targets of a camera for every level when no generation is in flight and some held level's
    ///     target differs from its drawn center (always before the first switch), and plans its bands. Progressive
    ///     levels are released at once and, once something is drawn, hidden.
    /// </summary>
    /// <param name="cameraX">The live camera's world X.</param>
    /// <param name="cameraY">The live camera's world Y.</param>
    /// <returns>True when a generation was adopted.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A coordinate is not finite or beyond 2^28 world units.</exception>
    public bool Plan(double cameraX, double cameraY)
    {
        ValidateCamera(cameraX, nameof(cameraX));
        ValidateCamera(cameraY, nameof(cameraY));
        if (RefillInFlight)
        {
            return false;
        }

        var changed = !HasDrawn;
        for (var level = 0; level < LevelCount; level++)
        {
            var x = Layout.Snap(level, TerrainClipmapAxis.X, cameraX);
            var y = Layout.Snap(level, TerrainClipmapAxis.Y, cameraY);
            if (_kept[level] && HasDrawn && (x != _drawnX[level] || y != _drawnY[level]))
            {
                changed = true;
            }

            _targetX[level] = x;
            _targetY[level] = y;
        }

        _hasTarget = true;
        if (!changed)
        {
            return false;
        }

        _bands.Clear();
        for (var level = 0; level < LevelCount; level++)
        {
            _bandStart[level] = 0;
            _bandEnd[level] = 0;
            _cursor[level] = 0;
            _levelBytes[level] = 0;
            _full[level] = false;
            _moving[level] = false;
            _progressive[level] = false;
            _released[level] = false;
            _hidden[level] = false;
        }

        foreach (var level in _keptLevels)
        {
            var start = _bands.Count;
            _bandStart[level] = start;
            _cursor[level] = start;
            _bandEnd[level] = start;
            if (HasDrawn && _targetX[level] == _drawnX[level] && _targetY[level] == _drawnY[level])
            {
                continue;
            }

            var side = WindowTexels(level);
            _full[level] = AppendLevelBands(level, side,
                HasDrawn ? TexelOrigin(level, _drawnX[level], TerrainClipmapAxis.X) : 0,
                HasDrawn ? TexelOrigin(level, _drawnY[level], TerrainClipmapAxis.Y) : 0,
                TexelOrigin(level, _targetX[level], TerrainClipmapAxis.X),
                TexelOrigin(level, _targetY[level], TerrainClipmapAxis.Y), !HasDrawn, _bands);
            _bandEnd[level] = _bands.Count;
            for (var i = start; i < _bands.Count; i++)
            {
                _levelBytes[level] += _bands[i].StagingBytes;
            }

            _moving[level] = true;
            _progressive[level] = _full[level] || _levelBytes[level] > TerrainClipmapMemoryPlan.RingCapacityBytes;
            _released[level] = _progressive[level];
            _hidden[level] = HasDrawn && _progressive[level];
        }

        _generationCameraX = cameraX;
        _generationCameraY = cameraY;
        _starvedReleases = 0;
        RefillInFlight = true;
        return true;
    }

    /// <summary>
    ///     Releases, coarsest first, every waiting strip level whose bands all fit <paramref name="bytesAvailable" />
    ///     (less the bands still pending for every coarser released level, served first, and less the levels released
    ///     before it in this call) and whose switch would then pass the nest check. When none is released, the
    ///     coarsest waiting strip level turns progressive (hidden at once): in this call when it fits but cannot
    ///     switch, or in the <see cref="GpuTerrainStagingRing12.GenerationsHeld" />-th consecutive such call in which
    ///     it did not fit (see the class summary). Call once a frame after <see cref="Plan" />, before copying.
    /// </summary>
    /// <param name="bytesAvailable">The staging bytes the caller can still reserve this frame.</param>
    /// <returns>The levels released or turned progressive by this call.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The bytes are negative.</exception>
    public int Release(long bytesAvailable)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bytesAvailable);
        if (!RefillInFlight)
        {
            return 0;
        }

        var budget = bytesAvailable;
        var released = 0;
        var coarsestWaiting = -1;
        var coarsestWaitingFits = false;
        for (var level = CoarsestLevel; level >= 0; level--)
        {
            if (!_moving[level])
            {
                continue;
            }

            if (_released[level])
            {
                // Released in an earlier call: TryPeekBand serves its pending bands before any finer level's.
                budget = Math.Max(0, budget - PendingStagingBytes(level));
                continue;
            }

            var fits = _levelBytes[level] <= budget;
            if (coarsestWaiting < 0)
            {
                coarsestWaiting = level;
                coarsestWaitingFits = fits;
            }

            if (!fits || !SwitchPasses(level))
            {
                continue;
            }

            _released[level] = true;
            budget -= _levelBytes[level];
            released++;
        }

        if (released > 0 || coarsestWaiting < 0)
        {
            _starvedReleases = 0;
            return released;
        }

        if (!coarsestWaitingFits && ++_starvedReleases < StarvedReleasesBeforeProgressive)
        {
            return 0;
        }

        _starvedReleases = 0;
        _progressive[coarsestWaiting] = true;
        _released[coarsestWaiting] = true;
        _hidden[coarsestWaiting] = true;
        return 1;
    }

    /// <summary>The next released band to copy: levels coarsest first, plan order within a level.</summary>
    /// <param name="band">The band.</param>
    /// <returns>False when no released band is pending.</returns>
    public bool TryPeekBand(out TerrainClipmapBand band)
    {
        var level = NextServedLevel();
        if (level >= 0)
        {
            band = _bands[_cursor[level]];
            return true;
        }

        band = default;
        return false;
    }

    /// <summary>Marks the band <see cref="TryPeekBand" /> returned as copied (its copy is recorded).</summary>
    /// <exception cref="InvalidOperationException">No released band is pending.</exception>
    public void CompleteBand()
    {
        var level = NextServedLevel();
        if (level < 0)
        {
            throw new InvalidOperationException("no released terrain grid band is pending");
        }

        _cursor[level]++;
    }

    /// <summary>
    ///     True when none of a level's bands is pending (always for a level the generation does not move).
    /// </summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <returns>Whether the level is ready.</returns>
    public bool IsReady(int level)
    {
        TerrainClipmapLayout.ValidateLevel(level);
        return !_moving[level] || _cursor[level] == _bandEnd[level];
    }

    /// <summary>
    ///     True when the generation in flight refills the whole level (first plan, or a step past W / 2).
    /// </summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <returns>Whether the level is refilled whole.</returns>
    public bool IsFullRefill(int level)
    {
        TerrainClipmapLayout.ValidateLevel(level);
        return _full[level];
    }

    /// <summary>
    ///     True when the level is copied as the ring allows and hidden meanwhile (see the class summary).
    /// </summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <returns>Whether the level is progressive in the generation in flight.</returns>
    public bool IsProgressive(int level)
    {
        TerrainClipmapLayout.ValidateLevel(level);
        return _moving[level] && _progressive[level];
    }

    /// <summary>True when the level's bands are handed out (<see cref="Release" />, or progressive).</summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <returns>Whether the level is released.</returns>
    public bool IsReleased(int level)
    {
        TerrainClipmapLayout.ValidateLevel(level);
        return _moving[level] && _released[level];
    }

    /// <summary>True when the drawn frame leaves the level out.</summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <returns>Whether the level is hidden.</returns>
    public bool IsHidden(int level)
    {
        TerrainClipmapLayout.ValidateLevel(level);
        return _hidden[level];
    }

    /// <summary>
    ///     The staging bytes of all of a level's bands in the generation in flight (0 when it does not move).
    /// </summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <returns>The sum of the bands' <see cref="TerrainClipmapBand.StagingBytes" />.</returns>
    public long LevelStagingBytes(int level)
    {
        TerrainClipmapLayout.ValidateLevel(level);
        return _moving[level] ? _levelBytes[level] : 0;
    }

    /// <summary>
    ///     Switches the ready levels of the generation in flight to their targets together, when the drawn windows
    ///     then nest (hidden levels left out) or every level is at its target; the first generation only when every
    ///     level is ready. A level whose texture was touched and that does not switch is hidden. When the nest check
    ///     fails with a READY progressive level at its target, it is tried again with those levels kept hidden at
    ///     their drawn centers (as <see cref="Release" /> counted them, fix pass A2-2): the other ready levels then
    ///     switch, and the held ones switch with the generation's last levels.
    /// </summary>
    /// <returns>True when a level switched.</returns>
    public bool TrySwitch()
    {
        if (!RefillInFlight)
        {
            return false;
        }

        Span<int> postX = stackalloc int[LevelCount];
        Span<int> postY = stackalloc int[LevelCount];
        var hiddenAfter = 0;
        var any = false;
        var allAtTarget = true;
        var ready = 0;
        var readyProgressive = 0;
        for (var level = 0; level < LevelCount; level++)
        {
            postX[level] = _targetX[level];
            postY[level] = _targetY[level];
            if (!_moving[level])
            {
                continue;
            }

            if (IsReady(level))
            {
                any = true;
                ready |= 1 << level;
                readyProgressive |= _progressive[level] ? 1 << level : 0;
                continue;
            }

            allAtTarget = false;
            if (HasDrawn)
            {
                postX[level] = _drawnX[level];
                postY[level] = _drawnY[level];
            }

            if (_progressive[level] || _hidden[level] || _cursor[level] > _bandStart[level])
            {
                hiddenAfter |= 1 << level;
            }
        }

        var held = 0;
        if (!HasDrawn)
        {
            if (!allAtTarget)
            {
                return false;
            }
        }
        else if (!any || (!allAtTarget && !Nests(postX, postY, hiddenAfter)))
        {
            if (!any || readyProgressive == 0 || (ready & ~readyProgressive) == 0 ||
                !NestsHolding(postX, postY, hiddenAfter, readyProgressive))
            {
                // Nothing switches: every level whose texture was touched is now torn at its old center.
                for (var level = 0; level < LevelCount; level++)
                {
                    _hidden[level] |= _moving[level] && _cursor[level] > _bandStart[level];
                }

                return false;
            }

            // A2-2: the ready progressive levels stay hidden (and moving) until the generation's last levels.
            held = readyProgressive;
            hiddenAfter |= readyProgressive;
        }

        for (var level = 0; level < LevelCount; level++)
        {
            if (_moving[level] && IsReady(level) && (held & (1 << level)) == 0)
            {
                _drawnX[level] = _targetX[level];
                _drawnY[level] = _targetY[level];
                _moving[level] = false;
                _hidden[level] = false;
            }
            else if ((hiddenAfter & (1 << level)) != 0)
            {
                _hidden[level] = true;
            }
        }

        HasDrawn = true;
        ContentVersion++;
        if (allAtTarget)
        {
            RefillInFlight = false;
        }

        return true;
    }

    /// <summary>A held level's drawn center in snap units.</summary>
    /// <param name="level">A level this set holds.</param>
    /// <param name="axis">The axis.</param>
    /// <returns>The drawn center.</returns>
    /// <exception cref="InvalidOperationException">Nothing has been drawn yet.</exception>
    /// <exception cref="ArgumentException">The set does not hold the level.</exception>
    public int DrawnCenter(int level, TerrainClipmapAxis axis)
    {
        RequireKept(level);
        if (!HasDrawn)
        {
            throw new InvalidOperationException("no terrain grid level has been drawn yet");
        }

        return axis == TerrainClipmapAxis.X ? _drawnX[level] : _drawnY[level];
    }

    /// <summary>A level's target center of the last <see cref="Plan" /> in snap units.</summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <param name="axis">The axis.</param>
    /// <returns>The target center.</returns>
    /// <exception cref="InvalidOperationException">Nothing has been planned yet.</exception>
    public int TargetCenter(int level, TerrainClipmapAxis axis)
    {
        TerrainClipmapLayout.ValidateLevel(level);
        if (!_hasTarget)
        {
            throw new InvalidOperationException("no terrain grid target has been planned yet");
        }

        return axis == TerrainClipmapAxis.X ? _targetX[level] : _targetY[level];
    }

    /// <summary>
    ///     The frame of the DRAWN centers for a pass's camera (addendum E1), hidden levels left out: the ring holes,
    ///     the cut and the reach come from it. A level the set does not hold takes the camera's snap.
    /// </summary>
    /// <param name="cameraX">The pass's camera X.</param>
    /// <param name="cameraY">The pass's camera Y.</param>
    /// <returns>The drawn frame.</returns>
    /// <exception cref="InvalidOperationException">Nothing has been drawn yet.</exception>
    public TerrainClipmapFrame DrawnFrame(double cameraX, double cameraY)
    {
        if (!HasDrawn)
        {
            throw new InvalidOperationException("no terrain grid level has been drawn yet");
        }

        Span<int> centersX = stackalloc int[LevelCount];
        Span<int> centersY = stackalloc int[LevelCount];
        for (var level = 0; level < LevelCount; level++)
        {
            centersX[level] = _kept[level] ? _drawnX[level] : Layout.Snap(level, TerrainClipmapAxis.X, cameraX);
            centersY[level] = _kept[level] ? _drawnY[level] : Layout.Snap(level, TerrainClipmapAxis.Y, cameraY);
        }

        return TerrainClipmapFrame.FromCenters(Layout, centersX, centersY, cameraX, cameraY, Level0Width,
            HiddenLevels);
    }

    /// <summary>
    ///     The held levels whose drawn center differs from the target a camera would give (design 4.1,
    ///     <c>LevelsPendingFor</c>; addendum B8), and those the drawn frame does not show as that camera wants
    ///     (fix pass BEH-2): every held level before the first switch, every hidden level, and every level the
    ///     generation in flight moves (its texture is being overwritten for that generation's camera, whatever camera
    ///     is asked). Each level counts once. Pure arithmetic, no allocation. The store's own term (levels whose
    ///     textures do not exist yet) is the renderer's.
    /// </summary>
    /// <param name="cameraX">The camera X (the capture's, for the gate).</param>
    /// <param name="cameraY">The camera Y.</param>
    /// <returns>0 to the number of held levels.</returns>
    public int LevelsPendingFor(double cameraX, double cameraY)
    {
        var pending = 0;
        foreach (var level in _keptLevels)
        {
            if (!HasDrawn || _hidden[level] || (RefillInFlight && _moving[level]) ||
                Layout.Snap(level, TerrainClipmapAxis.X, cameraX) != _drawnX[level] ||
                Layout.Snap(level, TerrainClipmapAxis.Y, cameraY) != _drawnY[level])
            {
                pending++;
            }
        }

        return pending;
    }

    /// <summary>
    ///     The strip planner of one level (design 3.1, Ours where noted in the class summary): appends the bands that
    ///     take the level's texture from the window at texel origin (fromX, fromY) to the one at (toX, toY).
    /// </summary>
    /// <param name="level">The level, 0 to 4.</param>
    /// <param name="side">The texture side W, a power of two.</param>
    /// <param name="fromX">The drawn window's first texel on X.</param>
    /// <param name="fromY">The drawn window's first texel on Y.</param>
    /// <param name="toX">The target window's first texel on X.</param>
    /// <param name="toY">The target window's first texel on Y.</param>
    /// <param name="full">True to refill the whole target window whatever the step.</param>
    /// <param name="bands">The list the bands are appended to.</param>
    /// <returns>True when the whole window was planned (asked, or a step past W / 2 on an axis).</returns>
    /// <exception cref="ArgumentOutOfRangeException">The level or the side is out of range.</exception>
    internal static bool AppendLevelBands(int level, int side, int fromX, int fromY, int toX, int toY, bool full,
        List<TerrainClipmapBand> bands)
    {
        TerrainClipmapLayout.ValidateLevel(level);
        ArgumentNullException.ThrowIfNull(bands);
        if (side is < TerrainClipmapLayout.PatchTexels or > TerrainClipmapFrame.LargestLevel0Width ||
            (side & (side - 1)) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(side), side,
                string.Create(CultureInfo.InvariantCulture,
                    $"a texture side is a power of two up to {TerrainClipmapFrame.LargestLevel0Width}"));
        }

        var dx = (long)toX - fromX;
        var dy = (long)toY - fromY;
        if (full || Math.Abs(dx) > side / 2 || Math.Abs(dy) > side / 2)
        {
            AppendRectangle(level, side, toX, toX + side, toY, toY + side, bands);
            return true;
        }

        if (dx != 0)
        {
            // The new columns over the whole new window.
            var x0 = dx > 0 ? fromX + side : toX;
            var x1 = dx > 0 ? toX + side : fromX;
            AppendRectangle(level, side, x0, x1, toY, toY + side, bands);
        }

        if (dy != 0)
        {
            // The new rows over the columns both windows hold.
            var y0 = dy > 0 ? fromY + side : toY;
            var y1 = dy > 0 ? toY + side : fromY;
            AppendRectangle(level, side, Math.Max(toX, fromX), Math.Min(toX, fromX) + side, y0, y1, bands);
        }

        return false;
    }

    private static void AppendRectangle(int level, int side, int x0, int x1, int y0, int y1,
        List<TerrainClipmapBand> bands)
    {
        var mask = side - 1;
        for (var ys = y0; ys < y1;)
        {
            var ye = Math.Min(y1, ys - (ys & mask) + side);
            for (var xs = x0; xs < x1;)
            {
                var xe = Math.Min(x1, xs - (xs & mask) + side);
                var width = xe - xs;
                var rowsPerBand = TerrainClipmapMemoryPlan.RowsPerBand(width);
                for (var by = ys; by < ye; by += rowsPerBand)
                {
                    bands.Add(new TerrainClipmapBand(level, xs, by, width, Math.Min(rowsPerBand, ye - by), xs & mask,
                        by & mask));
                }

                xs = xe;
            }

            ys = ye;
        }
    }

    private static void ValidateCamera(double coordinate, string name)
    {
        if (!double.IsFinite(coordinate) || Math.Abs(coordinate) > TerrainClipmapFrame.LargestCameraCoordinate)
        {
            throw new ArgumentOutOfRangeException(name, coordinate,
                "a camera coordinate must be finite and at most 2^28 world units from the world's origin");
        }
    }

    private int NextServedLevel()
    {
        for (var level = CoarsestLevel; level >= 0; level--)
        {
            if (_moving[level] && _released[level] && _cursor[level] < _bandEnd[level])
            {
                return level;
            }
        }

        return -1;
    }

    private bool SwitchPasses(int candidate)
    {
        Span<int> postX = stackalloc int[LevelCount];
        Span<int> postY = stackalloc int[LevelCount];
        var hidden = 0;
        var allAtTarget = true;
        for (var level = 0; level < LevelCount; level++)
        {
            postX[level] = _targetX[level];
            postY[level] = _targetY[level];
            if (!_moving[level] || level == candidate || (_released[level] && !_progressive[level]))
            {
                continue;
            }

            allAtTarget = false;
            postX[level] = _drawnX[level];
            postY[level] = _drawnY[level];
            if (_progressive[level] || _hidden[level])
            {
                hidden |= 1 << level;
            }
        }

        return allAtTarget || TerrainClipmapFrame.FromCenters(Layout, postX, postY, _generationCameraX,
            _generationCameraY, Level0Width, hidden).WindowsNest;
    }

    private bool Nests(ReadOnlySpan<int> postX, ReadOnlySpan<int> postY, int hidden)
    {
        return TerrainClipmapFrame.FromCenters(Layout, postX, postY, _generationCameraX, _generationCameraY,
            Level0Width, hidden).WindowsNest;
    }

    // The nest check with the held levels at their drawn centers and hidden (A2-2; SwitchPasses counts them so).
    private bool NestsHolding(Span<int> postX, Span<int> postY, int hidden, int held)
    {
        for (var level = 0; level < LevelCount; level++)
        {
            if ((held & (1 << level)) != 0)
            {
                postX[level] = _drawnX[level];
                postY[level] = _drawnY[level];
            }
        }

        return Nests(postX, postY, hidden | held);
    }

    // The staging bytes of a level's bands not yet copied (BEH-9).
    private long PendingStagingBytes(int level)
    {
        long bytes = 0;
        for (var i = _cursor[level]; i < _bandEnd[level]; i++)
        {
            bytes += _bands[i].StagingBytes;
        }

        return bytes;
    }

    private int TexelOrigin(int level, int center, TerrainClipmapAxis axis)
    {
        // g0_L = (16 C_L + res/2 - W/2 x 2^L) / 2^L (design 5.1; exact, TerrainClipmapFrame.TexelOrigin).
        var start = (center * TerrainClipmapLayout.SamplesPerSnapUnit) + Layout.HalfResolution(axis) -
                    ((WindowTexels(level) / 2) << level);
        return start >> level;
    }

    private void RequireKept(int level)
    {
        TerrainClipmapLayout.ValidateLevel(level);
        if (!_kept[level])
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture,
                    $"level {level} is not held at a level-0 width of {Level0Width} texels"), nameof(level));
        }
    }
}

/// <summary>Where the change of the ground's level-0 width stands (part B, C3; Ours).</summary>
internal enum TerrainClipmapWidthStage
{
    /// <summary>The game-width set is drawn and is the width wanted.</summary>
    GameWidth,

    /// <summary>A wider set at the width wanted is drawn.</summary>
    Wider,

    /// <summary>Step down (1): the wider set stays drawn while the game-width set is refilled for the camera.</summary>
    RefillingGameWidth,

    /// <summary>
    ///     A set at the width wanted is not created because admission refuses it (step down (3), or growth): the
    ///     drawn set stays, the level is pending, nothing failed.
    /// </summary>
    AwaitingAdmission,

    /// <summary>The set at the width wanted exists and fills; the drawn set stays drawn.</summary>
    Filling
}

/// <summary>What <see cref="TerrainClipmapWidthPlan.Advance" /> asks the renderer to do this frame.</summary>
[Flags]
internal enum TerrainClipmapWidthActions
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>Refill the (not drawn) game-width set for the camera, from the ring's existing capacity only.</summary>
    RefillGameWidthSet = 1,

    /// <summary>Draw the game-width set from this frame on.</summary>
    SwitchToGameWidthSet = 2,

    /// <summary>Retire the wider set that was drawn (deletion queue; charges kept until each release).</summary>
    RetireDrawnWiderSet = 4,

    /// <summary>Create the set at the width wanted: admission passed (<c>CanAdmit</c>) this frame.</summary>
    CreateRequestedSet = 8,

    /// <summary>Draw the set at the width wanted from this frame on.</summary>
    SwitchToRequestedSet = 16,

    /// <summary>Retire a set created for a width no longer wanted, never drawn.</summary>
    RetireCandidateSet = 32
}

/// <summary>
///     The order in which the ground's level-0 width changes (part B, C2 and C3; Ours, from the integrator's words
///     "Keep a usable game-width fallback while retiring a larger set; smaller replacement allocation must reuse
///     backing or wait for actual reclamation within the held ceiling, never bypass admission as a disguised
///     shrink"). The game-width set is the floor and is never retired while the world is loaded; a wider set is extra.
///     <para>
///         A step DOWN from a drawn wider set: (1) the wider set stays drawn while the game-width set is refilled for
///         the camera; (2) once that set is current the draw switches to it and the wider set retires, in the same
///         frame; (3) a set at the new, smaller width above the game's is a NEW allocation, created only in a later
///         frame in which admission passes, meanwhile the game-width set is drawn and the level pending. Growth is (3)
///         from whatever is drawn, then the switch when the new set is current, retiring a wider set that was drawn. No
///         state creates a set because it is smaller than what it replaces; at the game's width step (3) does not
///         exist. Pure: the renderer passes what its residencies and the store's admission say.
///     </para>
/// </summary>
internal sealed class TerrainClipmapWidthPlan
{
    private const int GameWidth = TerrainClipmapFrame.GameLevel0Width;

    /// <summary>The width wanted (the row's, or the memory step's effective width).</summary>
    public int RequestedWidth { get; private set; } = GameWidth;

    /// <summary>The width of the drawn set: 1,024 (the game-width set) or a wider set's.</summary>
    public int DrawnWidth { get; private set; } = GameWidth;

    /// <summary>The width of a set created and filling but not drawn yet; 0 when there is none.</summary>
    public int CandidateWidth { get; private set; }

    /// <summary>Where the change stands after the last <see cref="Advance" />.</summary>
    public TerrainClipmapWidthStage Stage { get; private set; } = TerrainClipmapWidthStage.GameWidth;

    /// <summary>
    ///     True while the width wanted is not the drawn one (the ground's levels are pending, never failed).
    /// </summary>
    public bool IsPending => RequestedWidth != DrawnWidth;

    /// <summary>Sets the width wanted.</summary>
    /// <param name="level0Width">A power of two from 1,024 to 16,384.</param>
    /// <exception cref="ArgumentOutOfRangeException">The width is out of range.</exception>
    public void Request(int level0Width)
    {
        _ = TerrainClipmapMemoryPlan.CellsFromLevel0Width(level0Width);
        RequestedWidth = level0Width;
    }

    /// <summary>
    ///     Drops a candidate whose set was not created (the device refused it, or the renderer held it after
    ///     <c>CanAdmitSet</c> passed; fix pass, the stagers' K2-3 section 8): the drawn set and the width wanted stay
    ///     as they are, so that a later <see cref="Advance" /> asks for the candidate again once admission passes.
    ///     Nothing happens without a candidate.
    /// </summary>
    public void AbandonCandidate()
    {
        if (CandidateWidth == 0)
        {
            return;
        }

        CandidateWidth = 0;
        if (IsPending)
        {
            Stage = TerrainClipmapWidthStage.AwaitingAdmission;
        }
        else
        {
            Stage = DrawnWidth == GameWidth ? TerrainClipmapWidthStage.GameWidth : TerrainClipmapWidthStage.Wider;
        }
    }

    /// <summary>One frame of the order above.</summary>
    /// <param name="gameWidthSetCurrent">
    ///     The game-width residency has drawn and has no level pending for the camera.
    /// </param>
    /// <param name="candidateSetCurrent">The candidate set's residency likewise (ignored without a candidate).</param>
    /// <param name="canAdmitRequestedSet">The store's <c>CanAdmit</c> passes for the requested set now.</param>
    /// <returns>The actions for this frame.</returns>
    public TerrainClipmapWidthActions Advance(bool gameWidthSetCurrent, bool candidateSetCurrent,
        bool canAdmitRequestedSet)
    {
        var actions = TerrainClipmapWidthActions.None;
        if (CandidateWidth != 0 && CandidateWidth != RequestedWidth)
        {
            actions |= TerrainClipmapWidthActions.RetireCandidateSet;
            CandidateWidth = 0;
        }

        if (RequestedWidth == DrawnWidth)
        {
            Stage = DrawnWidth == GameWidth ? TerrainClipmapWidthStage.GameWidth : TerrainClipmapWidthStage.Wider;
            return actions;
        }

        if (RequestedWidth < DrawnWidth)
        {
            if (!gameWidthSetCurrent)
            {
                Stage = TerrainClipmapWidthStage.RefillingGameWidth;
                return actions | TerrainClipmapWidthActions.RefillGameWidthSet;
            }

            DrawnWidth = GameWidth;
            Stage = RequestedWidth == GameWidth
                ? TerrainClipmapWidthStage.GameWidth
                : TerrainClipmapWidthStage.AwaitingAdmission;
            return actions | TerrainClipmapWidthActions.SwitchToGameWidthSet |
                   TerrainClipmapWidthActions.RetireDrawnWiderSet;
        }

        if (CandidateWidth == 0)
        {
            if (!canAdmitRequestedSet)
            {
                Stage = TerrainClipmapWidthStage.AwaitingAdmission;
                return actions;
            }

            CandidateWidth = RequestedWidth;
            Stage = TerrainClipmapWidthStage.Filling;
            return actions | TerrainClipmapWidthActions.CreateRequestedSet;
        }

        if (!candidateSetCurrent)
        {
            Stage = TerrainClipmapWidthStage.Filling;
            return actions;
        }

        if (DrawnWidth != GameWidth)
        {
            actions |= TerrainClipmapWidthActions.RetireDrawnWiderSet;
        }

        DrawnWidth = CandidateWidth;
        CandidateWidth = 0;
        Stage = TerrainClipmapWidthStage.Wider;
        return actions | TerrainClipmapWidthActions.SwitchToRequestedSet;
    }
}

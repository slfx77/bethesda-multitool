#if WINDOWS_GUI
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using Slfx77.Multitool.Core.Lifetime;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>Owns staged or published draw lists and one residency borrow per resolved mesh identity.</summary>
internal sealed class ReferenceBatchSet : IDisposable
{
    private readonly RetiredResourceDisposal _snapshots = new();
    private GpuMeshResidencyCohort12? _cohort;
    public OpaqueBatchRegistry12 OpaqueBatches { get; } = new();
    public List<BlendedReferenceDraw> BlendedDraws { get; } = new(256);
    public List<BlendedReferenceDraw> DepthWritingBlendDraws { get; } = new(64);
    public List<int> MovingBlendedDraws { get; } = [];
    public List<int> MovingDepthWritingDraws { get; } = [];
    public long BlendedBoundsVersion { get; set; }
    public Vector3 BlendedRenderOrigin { get; set; }
    // MeshId includes the case-insensitive model path and alternate-texture variant.
    public Dictionary<uint, BatchMeshSnapshot> MeshSnapshots { get; } = new(512);
    /// <summary>The placements whose textures follow the viewer's distance; borrowed with the mesh snapshots.</summary>
    public List<ReferenceTexturePlacement> TexturePlacements { get; } = [];
    public List<string> MissingPaths { get; } = new(32);
    public HashSet<string> MissingPathSet { get; } = new(StringComparer.OrdinalIgnoreCase);
    public (Vector3 Anchor, Vector3 SunDirection, float[] Radii, float[] Snaps, float SceneZSpan)? CascadeFit { get; set; }
    public float[] CascadeCasterReaches { get; } = new float[ShadowMapRenderer12.CascadeCount];

    /// <summary>
    ///     The persistent constant slot of each entry of <see cref="BlendedDraws" />, indexed like the list, or
    ///     <see cref="BlendedStaticConstantSlots.NoSlot" /> for a draw that is drawn the dynamic way. Only the
    ///     first <c>BlendedDraws.Count</c> entries are meaningful, and only while
    ///     <see cref="BlendedStaticPublication" /> matches the renderer's publication ordinal.
    /// </summary>
    public int[] BlendedStaticSlots { get; private set; } = [];

    /// <summary>
    ///     The static material entry of each entry of <see cref="BlendedDraws" />, indexed like the list, or
    ///     <see cref="BlendedStaticMaterialTable.NoMaterial" />; valid under the same rule as the slots.
    /// </summary>
    public int[] BlendedStaticMaterials { get; private set; } = [];

    /// <summary>
    ///     The renderer's publication ordinal at which the static slots of these draws were assigned; 0 means
    ///     not assigned, so a cleared or refilled list is always assigned again before its slots are trusted.
    /// </summary>
    public ulong BlendedStaticPublication { get; set; }

    /// <summary>
    ///     When the static slots of these draws were assigned: the assignment's number, the tables' clear
    ///     generation and the length of the list. The default means not assigned. The next published set's first
    ///     pass copies slots from this set only while the stamp still describes it
    ///     (<see cref="BlendedStaticConstantsPolicy.CanHintFrom" />).
    /// </summary>
    public BlendedStaticAssignmentStamp BlendedStaticAssignedAt { get; set; }

    /// <summary>
    ///     Where each static slot sits in <see cref="BlendedDraws" />, indexed by slot and written at this set's
    ///     assignment, so the next set's assignment finds its place in this list again after a lookup. An entry
    ///     is trusted only when <see cref="BlendedStaticSlots" /> at that index names the same slot; entries of
    ///     slots this set does not hold are left from earlier assignments.
    /// </summary>
    public int[] BlendedStaticIndexBySlot { get; private set; } = [];

    /// <summary>Grows the static assignment arrays so they can be indexed like the whole blended list.</summary>
    public void EnsureBlendedStaticCapacity(int count)
    {
        if (BlendedStaticSlots.Length >= count)
        {
            return;
        }
        var capacity = Math.Max(count, Math.Max(256, BlendedStaticSlots.Length * 2));
        BlendedStaticSlots = new int[capacity];
        BlendedStaticMaterials = new int[capacity];
    }

    /// <summary>Grows the slot-to-index array so it can be indexed by every slot the assignment can hand out.</summary>
    public void EnsureBlendedStaticIndexCapacity(int count)
    {
        if (BlendedStaticIndexBySlot.Length >= count)
        {
            return;
        }
        var capacity = Math.Max(count, Math.Max(256, BlendedStaticIndexBySlot.Length * 2));
        BlendedStaticIndexBySlot = new int[capacity];
    }

    /// <summary>Retains the original draw order and indexes placements whose transforms can change between frames.</summary>
    public void AddBlendedDraw(in BlendedReferenceDraw draw, bool depthWriting)
    {
        var draws = depthWriting ? DepthWritingBlendDraws : BlendedDraws;
        var submesh = draw.Submesh;
        if (submesh.IsBillboard || submesh.RigidNodeAnimation is not null || submesh.PhysicsLiteSway is not null)
        {
            var moving = depthWriting ? MovingDepthWritingDraws : MovingBlendedDraws;
            moving.Add(draws.Count);
        }
        draws.Add(draw);
    }

    /// <summary>Clears draw indices with their owning lists on reuse, eviction or retirement.</summary>
    public void ClearBlendedDraws()
    {
        BlendedDraws.Clear();
        DepthWritingBlendDraws.Clear();
        MovingBlendedDraws.Clear();
        MovingDepthWritingDraws.Clear();
        BlendedStaticPublication = 0;
        BlendedStaticAssignedAt = default;
    }

    /// <summary>Transfers a new snapshot before exposing it to batch construction.</summary>
    /// <param name="key">Unique resolved mesh identity for this sweep.</param>
    /// <param name="snapshot">Caller-owned snapshot; retained here after successful transfer.</param>
    public void AddSnapshot(uint key, BatchMeshSnapshot snapshot)
    {
        if (_cohort is not null) { throw new InvalidOperationException("A recorded batch cannot accept mesh snapshots."); }
        MeshSnapshots.EnsureCapacity(MeshSnapshots.Count + 1);
        if (MeshSnapshots.ContainsKey(key)) { throw new InvalidOperationException("Duplicate batch mesh identity."); }
        _snapshots.Add(snapshot, "reference batch mesh residency");
        MeshSnapshots.Add(key, snapshot);
    }

    /// <summary>Releases independent borrows and retains failed returns before clearing their lookup.</summary>
    public void ReleaseMeshSnapshots()
    {
        TexturePlacements.Clear();
        _cohort?.Dispose();
        _snapshots.Dispose();
        MeshSnapshots.Clear();
        _cohort = null;
    }

    /// <summary>Builds once, then reuses this publication's exact mesh ownership across recordings.</summary>
    public GpuMeshResidencyCohort12 GetResidencyCohort()
    {
        _cohort ??= new GpuMeshResidencyCohort12();
        if (!_cohort.IsSealed)
        {
            foreach (var snapshot in MeshSnapshots.Values)
            {
                if (snapshot.Mesh is not { IsDisposed: true } && snapshot.ResidencyPin is { } pin)
                {
                    _cohort.Include(pin);
                }
            }
            _cohort.Seal();
        }
        return _cohort;
    }

    /// <summary>Returns owned snapshot borrows, retaining any failed returns for a later disposal attempt.</summary>
    public void Dispose() => ReleaseMeshSnapshots();

    /// <summary>Retires the preceding sweep before beginning incremental batch storage reset.</summary>
    public void StartReset()
    {
        ReleaseMeshSnapshots();
        ClearBlendedDraws();
        MissingPaths.Clear();
        MissingPathSet.Clear();
        CascadeFit = null;
        OpaqueBatches.StartBegin();
    }
}
#endif

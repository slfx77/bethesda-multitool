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
    public List<string> MissingPaths { get; } = new(32);
    public HashSet<string> MissingPathSet { get; } = new(StringComparer.OrdinalIgnoreCase);
    public (Vector3 Anchor, Vector3 SunDirection, float[] Radii, float[] Snaps, float SceneZSpan)? CascadeFit { get; set; }
    public float[] CascadeCasterReaches { get; } = new float[ShadowMapRenderer12.CascadeCount];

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

using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Builds separately textured, discrete poses for just one selected RAGR group.</summary>
internal static class RedguardActorGroupScene
{
    // The map archive is resident in RedguardRobMeshArchive. Actor sources have their own combined limit.
    internal const int MaximumArchiveBytes = 64 * 1024 * 1024;
    private const int MaximumSourceBytes = ClassicMeshPreviewSource.AnimatedMeshProbeBudget;
    private const long MaximumTextureBytes = 64L * 1024 * 1024;
    // A pose retains per-corner source planes and decomposed vertices, viewer position/normal/UV arrays
    // and indices. Bound their combined source cardinality before any MeshAt or triangle conversion.
    private const int MaximumPoseElements = 512 * 1024;
    private const int MaximumOccurrences = (ushort.MaxValue - 8) / 3; // one sized RAGR record

    private readonly record struct Pose(string Stem, int Frame)
    {
        public bool Equals(Pose other) => Frame == other.Frame && StringComparer.OrdinalIgnoreCase.Equals(Stem, other.Stem);
        public override int GetHashCode() => HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(Stem), Frame);
    }

    internal static BethesdaViewerScene Build(string root, string archive, RedguardMeshLibrary library, string restStem,
        int restFrame, RedguardActorGroupSequence group, int ticksPerSecond, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(group);
        token.ThrowIfCancellationRequested();
        if (ticksPerSecond <= 0 || group.TicksPerFrame <= 0 || group.Frames.Count is < 1 or > MaximumOccurrences ||
            group.LoopStartFrame is { } loop && (uint)loop >= (uint)group.Frames.Count)
            throw new InvalidDataException("The Redguard animation group has invalid timing or frame occurrences.");

        var rest = new Pose(restStem, restFrame);
        var poses = new List<Pose> { rest };
        var known = new HashSet<Pose> { rest };
        foreach (var frame in group.Frames)
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrEmpty(frame.Stem) || frame.Frame < 0) throw new InvalidDataException("Invalid Redguard pose.");
            var pose = new Pose(frame.Stem, frame.Frame);
            if (known.Add(pose)) poses.Add(pose);
        }
        Admit(library, poses, token);

        var instances = new List<XnGineMeshInstance>(poses.Count);
        var ranges = new Dictionary<Pose, (int First, int Count)>();
        var nextPart = 0;
        foreach (var pose in poses)
        {
            token.ThrowIfCancellationRequested();
            var mesh = RedguardActorPreviewSource.Resolve(library, pose.Stem, pose.Frame);
            var name = string.Create(CultureInfo.InvariantCulture, $"{pose.Stem}@{pose.Frame}");
            var count = 0;
            foreach (var part in mesh.SubMeshes)
            {
                if (part.Vertices.Count > XnGineViewerSceneAdapter.MaximumVerticesPerSubMesh)
                    throw new NotSupportedException($"Redguard mesh {name} exceeds the viewer's per-part index range.");
                if (part.Vertices.Count != 0 && part.Indices.Count >= 3) count++;
            }
            if (count == 0) throw new InvalidDataException($"Redguard mesh {name} has no drawable parts.");
            ranges.Add(pose, (nextPart, count));
            nextPart += count;
            instances.Add(new XnGineMeshInstance(mesh, Matrix4x4.Identity, name));
        }

        var scene = Assemble(root, archive, restStem, instances, token);
        scene.RestMeshPartCount = ranges[rest].Count;
        var steps = new BethesdaViewerMeshFrame[group.Frames.Count];
        for (var i = 0; i < steps.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var frame = group.Frames[i];
            var (first, count) = ranges[new Pose(frame.Stem, frame.Frame)];
            steps[i] = new BethesdaViewerMeshFrame(TimeAt(i), first, count);
        }
        var clipName = string.Create(CultureInfo.InvariantCulture, $"Group {group.GroupId}");
        scene.AnimationClips.Add(new BethesdaViewerAnimationClip(clipName, 0f, TimeAt(steps.Length),
            group.LoopStartFrame.HasValue, [], [], []) { MeshFrames = new(steps, group.LoopStartFrame) });
        return scene;

        float TimeAt(int occurrence) => (float)((double)occurrence * group.TicksPerFrame / ticksPerSecond);
    }

    private static void Admit(RedguardMeshLibrary library, List<Pose> poses, CancellationToken token)
    {
        var remainingBytes = MaximumSourceBytes;
        long elements = 0;
        foreach (var stem in poses.GroupBy(p => p.Stem, StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            var (bytes, poseElements) = library.MeasureFrameSource(stem.Key, stem.Max(p => p.Frame), remainingBytes);
            remainingBytes -= bytes;
            elements += poseElements * stem.LongCount();
            if (elements > MaximumPoseElements)
                throw new NotSupportedException("The selected Redguard poses exceed the actor viewer's geometry budget.");
        }
    }

    private static BethesdaViewerScene Assemble(string root, string archive, string restStem,
        List<XnGineMeshInstance> instances, CancellationToken token)
    {
        var notes = new List<string>();
        var palette = ClassicMeshPreviewSource.TryChoosePalette(() => RedguardLevelLoader.ResolveArchivePalette(root, archive), notes);
        var generated = new Dictionary<string, DecodedTexture>(StringComparer.OrdinalIgnoreCase);
        Func<int, int, XnGineViewerTexture?>? textureFor = null;
        if (palette is not null)
        {
            textureFor = ClassicLevelPreviewSource.ResolveRedguardTextures(instances.Select(i => i.Mesh),
                RedguardLevelLoader.OpenTextures(root, palette), generated, token, MaximumTextureBytes);
            notes.Add(ClassicMeshPreviewSource.PaletteNote(palette));
        }
        var frameScenes = XnGineViewerSceneAdapter.ToViewerScene(restStem, CancellableInstances(), textureFor);
        var scene = BethesdaViewerSceneGlbAdapter.FromGlbScene(frameScenes, restStem, BethesdaViewerScenePurpose.ClassicMesh);
        foreach (var (path, texture) in generated) scene.AddGeneratedTexture(path, texture);
        scene.SourceNotes.AddRange(notes);
        token.ThrowIfCancellationRequested();
        return scene;

        IEnumerable<XnGineMeshInstance> CancellableInstances()
        {
            foreach (var instance in instances)
            {
                token.ThrowIfCancellationRequested();
                yield return instance;
            }
        }
    }
}

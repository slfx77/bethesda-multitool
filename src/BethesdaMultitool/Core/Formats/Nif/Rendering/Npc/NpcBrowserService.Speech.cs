using System.Numerics;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;
using BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;

internal sealed partial class NpcBrowserService
{
    /// <summary>Composes the selected actor through the ordinary full appearance/equipment/skeleton pipeline and
    /// captures exact source-bound speech destinations. Preparation owns no archive lease or audio clock.</summary>
    internal ActorSpeechScenePreparation? BuildSpeechViewerScene(uint npcFormId, long sourceGeneration,
        FaceGenMorphNamePolicy policy, ushort? previewPlayerLevel = null, ActorInventoryGeneration? generation = null,
        CancellationToken cancellationToken = default, LoadOrderSelectionView? selectedSources = null) =>
        BuildSpeechScene(npcFormId, sourceGeneration, policy, previewPlayerLevel, generation, false, cancellationToken,
            selectedSources);

    /// <summary>Prepares original Skyrim authored expression children on the complete baked actor.
    /// A caller must still admit the exact response's complete timeline before live attachment.</summary>
    internal ActorSpeechScenePreparation? BuildSkyrimSpeechBinding(uint npcFormId, long sourceGeneration,
        CancellationToken cancellationToken = default) =>
        BuildSpeechScene(npcFormId, sourceGeneration, FaceGenMorphNamePolicy.ExactSource, null, null, true, cancellationToken);

    private ActorSpeechScenePreparation? BuildSpeechScene(uint npcFormId, long sourceGeneration,
        FaceGenMorphNamePolicy policy, ushort? previewPlayerLevel, ActorInventoryGeneration? generation,
        bool skyrimSourceBinding, CancellationToken cancellationToken, LoadOrderSelectionView? selectedSources = null)
    {
        ArgumentNullException.ThrowIfNull(policy);
        using var operation = _operationGate.Enter();
        cancellationToken.ThrowIfCancellationRequested();
        if ((skyrimSourceBinding ? _game != BethesdaGame.Skyrim
                : _game is not (BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas or BethesdaGame.Skyrim)) || _dmpAppearances is not null)
        {
            throw new NotSupportedException(skyrimSourceBinding
                ? "Baked expression source binding requires selected original Skyrim plugin sources."
                : "Actor speech preparation requires selected supported plugin sources.");
        }
        // A speech preparation captures this generation's complete shape inputs, including legacy archive services
        // whose ordinary preview path keeps parsed plans warm across actors.
        _compositionCaches.EgmFiles.Clear();
        _compositionCaches.EgtFiles.Clear();
        _compositionCaches.SkeletonPlans.Clear();
        using var meshReads = _meshArchives.Selection.CaptureReads();
        using var meshObservations = _meshArchives.CaptureObservations();
        using var textureReads = _textureResolver.AssetSelection?.CaptureReads();
        var appearance = ResolveAppearance(npcFormId, previewPlayerLevel, generation);
        if (appearance is null)
        {
            return null;
        }
        try
        {
            var options = new NpcCompositionOptions
            {
                HeadOnly = false, IncludeEquipment = true, IncludeWeapon = _game != BethesdaGame.Skyrim
            };
            var plan = NpcCompositionPlanner.CreatePlan(appearance, _meshArchives, _textureResolver,
                _compositionCaches, options);
            cancellationToken.ThrowIfCancellationRequested();
            var capture = new ActorSpeechSceneCapture();
            var export = NpcCompositionExportAdapter.BuildNpc(plan, _meshArchives, _textureResolver,
                _compositionCaches, capture);
            cancellationToken.ThrowIfCancellationRequested();
            if (export is null || export.MeshParts.Count == 0)
            {
                return null;
            }
            var issues = new List<string>();
            var sources = LoadSpeechSources(appearance, plan, issues, cancellationToken);
            if (_game == BethesdaGame.Skyrim && !sources.Any(source => source.Source.Kind == ActorSpeechPartKind.Head))
            {
                throw new NotSupportedException("The selected original Skyrim baked face/TRI sources are unavailable: " +
                    string.Join("; ", issues));
            }
            var rig = _game == BethesdaGame.Skyrim
                ? ActorSpeechRig.CreateBakedParts(sources.Select(source => source.Source).ToArray(), cancellationToken)
                : ActorSpeechRig.Create(sources.Select(source => source.Source).ToArray(), policy, cancellationToken);
            var scene = BethesdaViewerSceneGlbAdapter.FromGlbScene(export,
                BuildNpcSourceLabel(appearance, generation), BethesdaViewerScenePurpose.NpcAppearance,
                game: _game, textureSourcePaths: _textureSourcePaths);
            scene.TexturePlan = _textureResolver.AssetSelection?.Plan;
            scene.AssetReadReceipts = meshReads.Receipts.Concat(textureReads?.Receipts ?? []).Distinct().ToArray();
            scene.AssetUses = SceneAssetUses.WithResolvedTextureReads(scene.AssetUses, _textureResolver,
                scene.AssetReadReceipts).Bind(scene.AssetReadReceipts);
            scene.ActorPortrait = BethesdaActorPortraitPolicy.Bind(scene, appearance);
            CaptureReferencedGeneratedTextures(scene, appearance);
            NpcBoundaryVertexStitcher.PopulateViewerSceneBoundaryGroups(scene);
            VerifySpeechReads(sources, meshReads.Receipts, meshObservations.Observations);
            // Fallout 3 and New Vegas speech turns Bip01 Head and its node descendants (BethesdaViewerSpeechPose12).
            // The assembler hangs hair, eyes, mouth parts and head gear rigidly at the root with that follow bone, so
            // they are re-hung under it here as the Actors idle does; the static picture is unchanged.
            if (BethesdaViewerActorIdleAnimation.AppliesTo(_game))
            {
                BethesdaViewerActorIdleAnimation.ApplyRigidFollow(scene);
            }
            ActorSpeechHeadTarget? headTarget = null;
            if (selectedSources is not null)
            {
                var identity = ActorSourceIdentity.FromSelectedView(selectedSources);
                headTarget = _game switch
                {
                    BethesdaGame.FalloutNewVegas => ActorSpeechHeadTarget.ResolveNewVegasPc14(selectedSources.Records,
                        identity, npcFormId, sourceGeneration, scene, ActorSpeechHeadContext.NonPlayerPreview, cancellationToken),
                    BethesdaGame.Fallout3 => ActorSpeechHeadTarget.ResolveFallout3Pc1704(selectedSources.Records,
                        identity, npcFormId, sourceGeneration, scene, ActorSpeechHeadContext.NonPlayerPreview, cancellationToken),
                    _ => null
                };
            }
            return ActorSpeechScenePreparation.Create(scene, rig, sourceGeneration, sources, capture, issues,
                cancellationToken, headTarget);
        }
        finally
        {
            EvictNpcGeneratedTextures(appearance);
        }
    }

    private List<ActorSpeechSceneSource> LoadSpeechSources(NpcAppearance appearance, NpcCompositionPlan composition,
        List<string> issues, CancellationToken cancellationToken)
    {
        var result = new List<ActorSpeechSceneSource>();
        var partPlan = ActorSpeechPartPlanner.Plan(appearance);
        issues.AddRange(partPlan.Absent.Select(kind => $"{kind}: the selected appearance names no mesh."));
        if (appearance.Game == BethesdaGame.Skyrim)
            return LoadOriginalSkyrimSpeechSources(partPlan, issues, cancellationToken);
        foreach (var request in partPlan.Requests)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (request.TriPath is null ||
                !_meshArchives.TryExtractFileBounded(request.NifPath, TriNifBinding.MaximumNifBytes,
                    out var nif, out var nifArchive, out var nifPath) ||
                !_meshArchives.TryExtractFileBounded(request.TriPath, TriReader.MaximumEncodedBytes,
                    out var tri, out var triArchive, out var triPath))
            {
                issues.Add($"{request.Kind}: the selected original NIF/TRI source is unavailable.");
                continue;
            }
            var document = TriReader.Read(tri, cancellationToken);
            var fullCount = checked(document.Header.VertexCount + document.Header.StatisticalVertexCount);
            var egmPath = Path.ChangeExtension(request.NifPath, ".egm");
            _compositionCaches.EgmFiles.TryGetValue(egmPath, out var egmSource);
            var egm = egmSource?.RequireDocument();
            float[]? deltas = null;
            if (request.Kind == ActorSpeechPartKind.Head)
            {
                deltas = composition.Head.HeadPreSkinMorphDeltas;
            }
            else if (egm is not null)
            {
                deltas = EgmLegacyRenderAdapter.ComputeAccumulatedDeltas(egm,
                    appearance.FaceGenSymmetricCoeffs, appearance.FaceGenAsymmetricCoeffs,
                    egm.VertexCount, cancellationToken);
            }
            if ((egm is not null && egm.VertexCount != fullCount) ||
                (deltas is not null && deltas.Length != checked(fullCount * 3)))
            {
                issues.Add($"{request.Kind}: existing FaceGen displacement domain differs from the complete TRI V+K.");
                continue;
            }
            ActorSpeechShape? shape = null;
            if (egm is not null)
            {
                var vectors = deltas is null ? new Vector3[fullCount] : ActorSpeechScenePreparation.Positions(deltas);
                shape = new ActorSpeechShape(vectors,
                    $"NPC 0x{appearance.NpcFormId:X8}; original EGM {egmSource!.SourceLocator}; SHA256 {egm.SourceHash}; " +
                    "complete V+K; existing composition coefficient/epsilon policy; coefficient basis unverified");
            }
            var source = new ActorSpeechPartSource(request.Kind, nif, nifArchive + "::" + nifPath,
                tri, triArchive + "::" + triPath, shape: shape);
            result.Add(new ActorSpeechSceneSource(request.NifPath, source, request.TriPath));
        }
        return result;
    }

    /// <summary>Reads one bounded baked actor and only the expression TRIs of its actual authored children.</summary>
    private List<ActorSpeechSceneSource> LoadOriginalSkyrimSpeechSources(ActorSpeechPartPlan plan,
        List<string> issues, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (plan.Requests.Count == 0 || plan.Requests.Count > ActorSpeechRig.MaximumAuthoredParts)
            throw new NotSupportedException("Original Skyrim expression carriers exceed the supported source-count limit.");
        var bakedNifPath = plan.Requests[0].NifPath;
        if (!_meshArchives.TryExtractFileBounded(bakedNifPath, TriNifBinding.MaximumNifBytes,
                out var baked, out var bakedArchive, out var bakedPath))
            throw new NotSupportedException("The selected original baked actor NIF is unavailable.");
        var parsed = BethesdaMultitool.Core.Formats.Nif.Parser.NifParser.Parse(baked);
        long retainedBytes = ActorSpeechRig.ChargeAuthoredBytes(0, baked.Length);
        var result = new List<ActorSpeechSceneSource>();
        foreach (var request in plan.Requests)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var authored = request.HeadPart ?? throw new NotSupportedException("The expression carrier has no selected HDPT owner.");
            if (!ActorSpeechScenePreparation.SamePath(request.NifPath, bakedNifPath))
                throw new NotSupportedException("Expression carriers do not belong to the same selected baked actor.");
            var geometry = ActorSpeechPartPlanner.ResolveBakedCarrier(request, baked, cancellationToken, parsed);
            if (geometry is null)
            {
                issues.Add($"HDPT {authored.FormId:X8}: retained RACE default has no active baked EDID child.");
                continue;
            }
            if (!_meshArchives.TryExtractFileBounded(request.TriPath!, TriReader.MaximumEncodedBytes,
                    out var expression, out var expressionArchive, out var expressionPath))
                throw new NotSupportedException($"Declared expression HDPT {authored.FormId:X8} lacks an exact owner, baked child or authored role-1 TRI.");
            retainedBytes = ActorSpeechRig.ChargeAuthoredBytes(retainedBytes, expression.Length);
            var source = ActorSpeechPartSource.CreateAuthoredBaked(request.Kind, baked, bakedArchive + "::" + bakedPath,
                expression, expressionArchive + "::" + expressionPath, authored, geometry.Value.Shape, geometry.Value.Data);
            result.Add(new ActorSpeechSceneSource(request.NifPath, source, request.TriPath));
        }
        return result;
    }

    /// <summary>Rejects a changed/fuzzy-selected source rather than attaching newly read bytes to an older scene.</summary>
    private static void VerifySpeechReads(IReadOnlyList<ActorSpeechSceneSource> sources,
        IReadOnlyList<AssetSelectionReceipt> receipts,
        IReadOnlyList<MeshArchiveObservation> observations)
    {
        foreach (var source in sources)
        {
            var split = source.Source.NifLocator.LastIndexOf("::", StringComparison.Ordinal);
            var archive = source.Source.NifLocator[..split];
            var path = source.Source.NifLocator[(split + 2)..];
            var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(source.Source.NifBytes.Span));
            var reads = receipts.Where(receipt => receipt.Selected is { } selected &&
                ActorSpeechScenePreparation.SamePath(selected.VirtualPath, path)).ToArray();
            if (reads.Length == 0 || reads.Any(receipt =>
                    !string.Equals(receipt.Selected!.SourcePath, archive, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(receipt.PayloadSha256, hash, StringComparison.OrdinalIgnoreCase)) ||
                observations.Any(observation => ActorSpeechScenePreparation.SamePath(observation.RequestedPath,
                        source.MeshPath) && observation.PayloadSha256 is { } observed &&
                    !string.Equals(observed, hash, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidDataException("Original speech NIF source differs from the actor composition read.");
            }
            var triHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(source.Source.TriBytes.Span));
            if (source.TriPath is { } triPath && observations.Any(observation =>
                    ActorSpeechScenePreparation.SamePath(observation.RequestedPath, triPath) &&
                    observation.PayloadSha256 is { } observed &&
                    !string.Equals(observed, triHash, StringComparison.OrdinalIgnoreCase)))
            {
                throw new InvalidDataException("Original speech TRI changed during actor preparation.");
            }
        }
    }
}

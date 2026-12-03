using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool;

/// <summary>
///     What the Dialogue tab's Oblivion speaker preview reads: the opened plugin's records, for the speaker choice, and
///     the Actors tab's own way of composing one of its actors. Oblivion has no load-order selection view
///     (LoadOrder.GetSelectedViewAsync), so the speaker comes from the opened plugin alone: an actor stored only in a
///     master the session did not open is not found, and the choice says no actor fits.
/// </summary>
/// <param name="Records">The session's records: Oblivion's schema-decoded NPC_, RACE and INFO.</param>
/// <param name="CreateActorService">Opens the session's actor appearance index and archives, on a worker, the way the
/// Actors tab does (SingleFileTab.NpcBrowser); null when no archive holds meshes. The caller owns the service.</param>
internal sealed record DialogueOblivionSpeechSource(RecordCollection Records,
    Func<CancellationToken, NpcBrowserService?> CreateActorService)
{
    /// <summary>Captures the session's Oblivion plugin, mapping and archive place on the UI thread; null for another game.</summary>
    internal static DialogueOblivionSpeechSource? FromSession(AnalysisSessionState session, Core.Vfs.InstallerPluginSource? mounted = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        if (session.EffectiveRecords is not { Game: BethesdaGame.Oblivion } records || session.FilePath is not { } esmPath)
        {
            return null;
        }

        var scan = session.AnalysisResult?.EsmRecords;
        var bytes = session.AnalysisResult?.MountedPluginBytes;
        var accessor = session.Accessor;
        var fileSize = session.FileSize;
        var dataDirectory = session.NpcBsaDirectory;
        return new DialogueOblivionSpeechSource(records, token =>
        {
            // The Actors tab's discovery and its two non-selection routes, unchanged (SingleFileTab.NpcBrowser).
            var assets = mounted is not null ? AssetSourceDiscovery.FromInstaller(mounted) : AssetSourceDiscovery.Discover(
                dataDirectory is null ? esmPath : Path.Combine(dataDirectory, Path.GetFileName(esmPath)), null,
                includeLooseFiles: true, cancellationToken: token);
            if (!assets.HasMeshes)
            {
                return null;
            }

            var bigEndian = scan?.BigEndianRecords > 0;
            if (mounted is not null)
            {
                return bytes is not null && scan is { MainRecords.Count: > 0 }
                    ? NpcBrowserService.TryCreateFromAnalyzedEsm(new ByteArrayMemoryAccessor(bytes), bytes.LongLength,
                        scan, bigEndian, esmPath, assets, cancellationToken: token, useExternalStrings: false)
                    : null;
            }
            return accessor is not null && scan is { MainRecords.Count: > 0 }
                ? NpcBrowserService.TryCreateFromAnalyzedEsm(new MmfMemoryAccessor(accessor), fileSize, scan, bigEndian,
                    esmPath, assets, cancellationToken: token)
                : NpcBrowserService.TryCreate(File.ReadAllBytes(esmPath), bigEndian, esmPath, assets, null, token);
        });
    }

    /// <summary>
    ///     Composes the chosen actor on a worker as the Actors tab shows it: body, head, hair, equipment and weapon in
    ///     the pose the idle was sampled from. No LIP is read and no facial morph is applied. The caller retires the
    ///     returned service; a failure disposes it here.
    /// </summary>
    /// <param name="speaker">The chosen actor's FormID in the session's records.</param>
    /// <param name="cancellationToken">Cancels the composition.</param>
    /// <returns>The opened service (null without meshes) and the scene (null when the actor cannot be composed).</returns>
    internal (NpcBrowserService? Service, BethesdaViewerScene? Scene) Compose(uint speaker,
        CancellationToken cancellationToken)
    {
        var service = CreateActorService(cancellationToken);
        if (service is null)
        {
            return (null, null);
        }

        try
        {
            var scene = service.BuildViewerScene(speaker, headOnly: false, noEquip: false, noWeapon: false,
                cancellationToken: cancellationToken);
            return (service, scene);
        }
        catch
        {
            service.Dispose();
            throw;
        }
    }
}

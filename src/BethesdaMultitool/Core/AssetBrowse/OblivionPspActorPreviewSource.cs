using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Modeling.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     The preview scene of an Oblivion PSP character: its body model and the head its template names, moved by the
///     character's clips (<see cref="OblivionPspActorMotion" />), or as stored when none fits its body.
/// </summary>
/// <remarks>
///     The program holds the head at node 9999 (0x270F) of the body and poses both (Read in the 2007-1-31 program:
///     docs/formats/reference/oblivion-psp.md, "Bodies and heads"). A named head has the 30-node
///     bone tree of the body that names it and is stored at that body's head height (Measured, the same note), so here
///     both hang from the body's skeleton.
/// </remarks>
internal static class OblivionPspActorPreviewSource
{
    /// <summary>Loads a character's scene.</summary>
    /// <param name="installPath">The pack's file, tree or disc image.</param>
    /// <param name="name">The scene's name.</param>
    /// <param name="actor">What the character is drawn from.</param>
    /// <param name="token">Cancels the reads and the build.</param>
    /// <returns>The scene.</returns>
    /// <exception cref="InvalidDataException">The character has no body, the path holds no pack, or a model does not read.</exception>
    /// <exception cref="NotSupportedException">A model is over a bound of the reader.</exception>
    internal static async Task<BethesdaViewerScene> LoadAsync(string installPath, string name,
        OblivionPspActorModel actor, CancellationToken token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installPath);
        ArgumentNullException.ThrowIfNull(actor);
        if (actor.Body is null)
        {
            throw new InvalidDataException(actor.UnavailableReason ?? "This character has no body.");
        }

        var source = OblivionPspMemberSource.TryOpen(installPath) ??
                     throw new InvalidDataException("No Oblivion PSP pack is at " + installPath + ".");
        await using (source.ConfigureAwait(false))
        {
            return Compose(source, name, actor, token);
        }
    }

    /// <summary>Builds a character's scene from an open pack.</summary>
    /// <param name="source">The pack's models.</param>
    /// <param name="name">The scene's name.</param>
    /// <param name="actor">What the character is drawn from, with a body.</param>
    /// <param name="token">Cancels the reads and the build.</param>
    /// <returns>The scene.</returns>
    internal static BethesdaViewerScene Compose(OblivionPspMemberSource source, string name,
        OblivionPspActorModel actor, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentException.ThrowIfNullOrWhiteSpace(actor.Body);
        List<OblivionPspMemberModelRead> reads = [source.BuildModel(actor.Body, token, false)];
        if (actor.Head is { } head)
        {
            reads.Add(source.BuildModel(head, token, false));
        }

        var motion = OblivionPspActorMotion.Read(source, actor, reads[0].Skeleton, token);
        var scene = OblivionPspModelPreview.Scene(name, reads, token, motion, true);
        if (actor.HeadPart is { } part)
        {
            scene.SourceNotes.Insert(0, actor.Head is null
                ? "drawn without its head: the part " + part + " is not in this pack's set " +
                  OblivionPspActorBody.HeadSet
                : "head " + part + HeadNote(reads) + (scene.AnimationClips.Count > 0
                    ? string.Empty
                    : ", drawn where it is stored; the game holds it at the body's head bone"));
        }

        return scene;
    }

    /// <summary>
    ///     States the two guards of 2006-11-21 whose head numbers its bones otherwise than their body: how the game poses
    ///     such a head is not read.
    /// </summary>
    private static string HeadNote(List<OblivionPspMemberModelRead> reads)
    {
        return reads is [{ Skeleton: { } body }, { Skeleton: { } head }] &&
               !body.Nodes.Select(static node => node.Id).SequenceEqual(head.Nodes.Select(static node => node.Id))
            ? ", made for another skeleton; here it follows the body's bones"
            : string.Empty;
    }
}

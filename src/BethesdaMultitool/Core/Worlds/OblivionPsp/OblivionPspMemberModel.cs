using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>One model of a GR.ARC member read alone (<see cref="OblivionPspMemberModel" />).</summary>
/// <param name="Document">The model's document.</param>
/// <param name="Model">The catalog's model it was built from.</param>
/// <param name="Textures">The texture context its names bound through.</param>
/// <param name="Atomics">Its placed atomics, in clump order (an atomic whose frame chain misses the root is absent).</param>
/// <param name="Problem">Why an atomic is not placed, or null.</param>
internal sealed record OblivionPspMemberModelRead(
    ModelDocument Document,
    OblivionPspMemberResource Model,
    OblivionPspMemberTextures Textures,
    IReadOnlyList<OblivionPspPlacedAtomic> Atomics,
    string? Problem)
{
    /// <summary>The hierarchy its skinned atomics are joined to, or null when it has no such atomic or hierarchy.</summary>
    public OblivionPspSkeleton? Skeleton { get; init; }
}

/// <summary>
///     One model of an Oblivion PSP GR.ARC member (a CLUMP resource, or the first CLUMP of an RWS resource) as a
///     <c>ModelDocument</c> of its own, format <see cref="FormatId" />: the zone path's emission of one placement
///     (<see cref="OblivionPspPlacedObjectModel.AppendClump" />) at the identity.
/// </summary>
/// <remarks>
///     <para>
///         <b>Read</b> as the zone path reads a placed model (<see cref="OblivionPspPlacedObjectSet.ReadClumpBytes" />,
///         <see cref="OblivionPspPlacedObjectSet.PlaceAtomics" />): the clump's root frame matrix discarded (Lc stops before
///         the root, as the placing attach does), every atomic placed at Lc, materials, draw classes, blend table and
///         vertex colors as a placement's. Before any raster is decoded the model's triangles (summed per atomic over every
///         atomic, as the Oblivion PSP member census counts them) and the decoding admission of its distinct texture names
///         (eight RGBA bytes per stored raster byte, the decoder's own admission, for each name's first candidate) are
///         checked against <see cref="MaximumTriangles" /> and <see cref="MaximumDecodedTextureBytes" />.
///     </para>
///     <para>
///         <b>Information rows</b>, each saying what the game does where it is read and what this view does: the texture
///         context (<see cref="OblivionPspMemberTextureContext" />, <see cref="TextureContextCode" />; its note also says
///         that in play a held model's root follows its holder's bone, read in the 2007-1-31 program); no light: a model
///         read alone is in no world, and the game lights a geometry carrying 0x20 only with the world of the camera
///         being drawn, so it is drawn unlit (<see cref="UnlitCode" />, which also says how the game lights such a model
///         in play and the inventory paper doll); clump order, the order of a clone, which every model the game shows
///         is (the inventory paper doll's body Inferred), when two or more atomics are drawn
///         (<see cref="CloneOrderCode" />); an emitter-only model, or
///         one whose drawn atomics hold no triangle with three distinct corners, draws no mesh (<see cref="NoMeshCode" />).
///         These rows come first: Shared's export keeps the first 16 rows of a document. Skinned atomics keep their bind
///         pose (the zone path's row) and are joined to the clump's hierarchy (<see cref="OblivionPspSkeleton" />), so
///         that an exported model can be posed; no clip is written. An atomic whose frame chain misses the root is counted as the zone path counts a
///         placement's problem (its model-unread warning), and the document is still built. No native rows.
///     </para>
/// </remarks>
internal static class OblivionPspMemberModel
{
    /// <summary>The document's source format.</summary>
    public const string FormatId = "bmt.oblivionpsp.clump";

    /// <summary>The texture context of the model (information, once per document).</summary>
    public const string TextureContextCode = "bmt.oblivionpsp.member.texture-context";

    /// <summary>Atomics whose geometry carries 0x20, drawn unlit (information).</summary>
    public const string UnlitCode = "bmt.oblivionpsp.member.unlit";

    /// <summary>Two or more drawn atomics in clump order, the order of a clone (information).</summary>
    public const string CloneOrderCode = "bmt.oblivionpsp.member.clone-order";

    /// <summary>A model that draws no mesh: all its atomics are emitters, or none holds a drawable triangle (information).</summary>
    public const string NoMeshCode = "bmt.oblivionpsp.member.no-mesh";

    /// <summary>
    ///     The most triangles a model's atomics may hold together, counted per atomic: 16.8 times the census maximum of
    ///     3,896 (the Oblivion PSP member census of 2007-4-27, line M8, maxTriangles;
    ///     docs/formats/reference/oblivion-psp.md).
    /// </summary>
    public const int MaximumTriangles = 65536;

    /// <summary>
    ///     The most decoding admission a model's texture names may ask: 6.1 times the census maximum of 688,448 bytes (the
    ///     Oblivion PSP member census of 2007-1-31, line M8, maxTextureAdmissionBytes, also 2007-1-11, 2007-2-1 and
    ///     2007-4-27; docs/formats/reference/oblivion-psp.md).
    /// </summary>
    public const long MaximumDecodedTextureBytes = 4L * 1024 * 1024;

    /// <summary>A model document's source identity: the pack's path, the member's name and the resource ordinal.</summary>
    /// <param name="install">The install.</param>
    /// <param name="entry">The member's pack entry.</param>
    /// <param name="ordinal">The model's resource ordinal.</param>
    /// <returns>The identity.</returns>
    public static string SourceIdentity(OblivionPspWorldInstall install, OblivionPspArchiveEntry entry, int ordinal)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(entry);
        return string.Create(CultureInfo.InvariantCulture, $"{install.PackPath}|{entry.Name}|resource {ordinal}");
    }

    /// <summary>Builds one model's document (see the type remarks) under the reader's bounds.</summary>
    /// <param name="install">The install.</param>
    /// <param name="entry">The member's pack entry.</param>
    /// <param name="entryBytes">The member's bytes, which <paramref name="catalog" /> was read from.</param>
    /// <param name="catalog">The member's catalog.</param>
    /// <param name="model">One of <paramref name="catalog" />'s models.</param>
    /// <param name="persistent">The pack's persistent dictionaries.</param>
    /// <param name="elsewhere">For a missing name, the other entries that hold it; null when they are not searched.</param>
    /// <param name="cancellationToken">Observed between steps.</param>
    /// <returns>The read.</returns>
    /// <exception cref="InvalidDataException">The model does not read.</exception>
    /// <exception cref="NotSupportedException">The model is over a bound.</exception>
    public static OblivionPspMemberModelRead Build(OblivionPspWorldInstall install, OblivionPspArchiveEntry entry,
        byte[] entryBytes, OblivionPspMemberCatalog catalog, OblivionPspMemberResource model,
        OblivionPspPersistentDictionaries persistent, Func<string, IReadOnlyList<string>>? elsewhere,
        CancellationToken cancellationToken)
    {
        return Build(install, entry, entryBytes, catalog, model, persistent, elsewhere, MaximumTriangles,
            MaximumDecodedTextureBytes, cancellationToken);
    }

    /// <summary>Builds one model's document (see the type remarks) under the given bounds.</summary>
    /// <param name="install">The install.</param>
    /// <param name="entry">The member's pack entry.</param>
    /// <param name="entryBytes">The member's bytes, which <paramref name="catalog" /> was read from.</param>
    /// <param name="catalog">The member's catalog.</param>
    /// <param name="model">One of <paramref name="catalog" />'s models.</param>
    /// <param name="persistent">The pack's persistent dictionaries.</param>
    /// <param name="elsewhere">For a missing name, the other entries that hold it; null when they are not searched.</param>
    /// <param name="maximumTriangles">The triangle bound.</param>
    /// <param name="maximumDecodedTextureBytes">The texture admission bound.</param>
    /// <param name="cancellationToken">Observed between steps.</param>
    /// <returns>The read.</returns>
    /// <exception cref="InvalidDataException">The model does not read.</exception>
    /// <exception cref="NotSupportedException">The model is over a bound.</exception>
    internal static OblivionPspMemberModelRead Build(OblivionPspWorldInstall install, OblivionPspArchiveEntry entry,
        byte[] entryBytes, OblivionPspMemberCatalog catalog, OblivionPspMemberResource model,
        OblivionPspPersistentDictionaries persistent, Func<string, IReadOnlyList<string>>? elsewhere,
        int maximumTriangles, long maximumDecodedTextureBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(install);
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(entryBytes);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(persistent);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumTriangles);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumDecodedTextureBytes);
        if (!catalog.Models.Any(candidate => ReferenceEquals(candidate, model)))
        {
            throw new ArgumentException("The model is not one of the catalog's models.", nameof(model));
        }

        if (!string.Equals(catalog.EntryName, entry.Name, StringComparison.Ordinal))
        {
            throw new ArgumentException("The catalog was read from another member than " + entry.Name + ".",
                nameof(catalog));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var textures = OblivionPspMemberTextureContext.Build(install, entry, entryBytes, catalog, model, persistent,
            elsewhere);
        cancellationToken.ThrowIfCancellationRequested();
        var read = OblivionPspPlacedObjectSet.ReadClumpBytes(new OblivionPspModelChoice(model.ModelKind, model.Wrapper),
            entryBytes);
        if (read.Clump is not { } clump)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"The model {model.Address} does not read: {read.Refusal}"));
        }

        CheckBounds(model, clump, textures.Chain, maximumTriangles, maximumDecodedTextureBytes);
        cancellationToken.ThrowIfCancellationRequested();
        var (atomics, problem) = OblivionPspPlacedObjectSet.PlaceAtomics(clump, Matrix4x4.Identity, textures.Resolver,
            null, read.Stream);
        var label = string.IsNullOrWhiteSpace(model.Label) ? model.RowText : model.Label;
        var rules = OblivionPspBlendTableRules.For(persistent.List);
        var tally = new OblivionPspPlacedObjectModel.Tally(rules);
        tally.CountModel(label, problem, hidden: false, fogVolume: false, atomics: atomics);
        var content = new OblivionPspModelContent();
        var skeleton = atomics.Any(static atomic => atomic.IsSkinned && atomic.DrawClass.DrawsMesh)
            ? OblivionPspSkeleton.TryRead(clump, out _)
            : null;
        var emission = OblivionPspPlacedObjectModel.AppendClump(label, Matrix4x4.Identity, atomics, false, content,
            new Dictionary<OblivionPspPlacedObjectModel.MaterialKey, int>(), rules, tally, skeleton);
        // The model's own rows first: Shared's export keeps the first 16 rows of a document, and a model with many
        // unresolved names must keep the rows that state its approximations.
        var diagnostics = Rows(textures, atomics, emission);
        diagnostics.AddRange(tally.Diagnostics());
        var document = new ModelDocument(FormatId, label, [new SceneDefinition(label, [emission.Root])],
            content.Nodes, content.Meshes, content.Materials, content.Images, content.Samplers, skins: content.Skins,
            animations: content.Animations, sourceIdentity: SourceIdentity(install, entry, model.Ordinal),
            diagnostics: diagnostics,
            units: OblivionPspWorldFrame.DocumentUnits, sourceBasis: OblivionPspWorldFrame.DocumentBasis,
            layerSets: OblivionPspWorldModelBuilder.LayerSets(emission.HiddenNodes));
        return new OblivionPspMemberModelRead(document, model, textures, atomics, problem) { Skeleton = skeleton };
    }

    /// <summary>
    ///     The bounds, checked before any raster is decoded: the triangles of every atomic with a valid geometry index, and
    ///     the admission of the first candidate of each distinct texture name its geometries' materials give.
    /// </summary>
    private static void CheckBounds(OblivionPspMemberResource model, RwClump clump, OblivionPspTextureChain chain,
        int maximumTriangles, long maximumDecodedTextureBytes)
    {
        long triangles = 0;
        var names = new List<string>();
        var seen = new HashSet<string>(OblivionPspTextureNameComparer.Instance);
        foreach (var atomic in clump.Atomics)
        {
            if (atomic.GeometryIndex < 0 || atomic.GeometryIndex >= clump.Geometries.Count)
            {
                continue;
            }

            var geometry = clump.Geometries[atomic.GeometryIndex];
            triangles += geometry.Geometry.Triangles.Length;
            foreach (var material in geometry.Materials)
            {
                if (material.Texture is { } texture && seen.Add(texture.Name))
                {
                    names.Add(texture.Name);
                }
            }
        }

        if (triangles > maximumTriangles)
        {
            throw new NotSupportedException(
                string.Create(CultureInfo.InvariantCulture,
                    $"The model {model.Address} has {triangles} triangles over its atomics, ") +
                string.Create(CultureInfo.InvariantCulture, $"more than the reader's {maximumTriangles}."));
        }

        long admission = 0;
        foreach (var name in names)
        {
            var candidates = chain.Candidates(name);
            if (candidates.Count > 0)
            {
                admission += (long)candidates[0].Raster.Structure.Payload.Length * 8;
            }
        }

        if (admission > maximumDecodedTextureBytes)
        {
            throw new NotSupportedException(
                string.Create(CultureInfo.InvariantCulture,
                    $"The model {model.Address} binds {admission} bytes of texture admission, ") +
                string.Create(CultureInfo.InvariantCulture, $"more than the reader's {maximumDecodedTextureBytes}."));
        }
    }

    /// <summary>The model's own information rows, before the zone path's (see the type remarks).</summary>
    private static List<SceneDiagnostic> Rows(OblivionPspMemberTextures textures,
        IReadOnlyList<OblivionPspPlacedAtomic> atomics, OblivionPspPlacementEmission emission)
    {
        var culture = CultureInfo.InvariantCulture;
        var rows = new List<SceneDiagnostic> { Information(TextureContextCode, textures.Note) };
        var lit = atomics.Count(static atomic =>
            atomic.DrawClass.DrawsMesh && (atomic.Geometry.Geometry.Flags & RwWorldFlags.Light) != 0);
        if (lit > 0)
        {
            rows.Add(Information(UnlitCode, string.Create(culture,
                    $"This model is in no world, so its {lit} atomic(s) whose geometry carries 0x20 are ") +
                "drawn unlit (material color times prelit), as the game draws such a geometry with no world " +
                "light. Read in the 2007-1-31 program: the game lights such a geometry only with the world of the " +
                "camera being drawn (its global lights whose flags carry 1, its local lights through the sectors the " +
                "model was added to); a model worn or held in play is lit by its zone's world, and the inventory " +
                "paper doll (CEnemyBehaviourLoot.PaperDoll, spawned while the menu is open) by the zone's lights " +
                "plus an added ambient of (0.75, 0.75, 0.75). This view applies neither."));
        }

        if (emission.Atomics.Count >= 2)
        {
            rows.Add(Information(CloneOrderCode,
                "The atomics are drawn in clump (stream) order, the order of a clone: every model the game shows is a " +
                "clone (the inventory paper doll's body Inferred). It draws a clump straight from its stream, which " +
                "walks the reverse order, only for a character's offscreen shadow; a CZone would add a clump it " +
                "attaches the same way, and none attaches one in the six retail packs (measured). Read in the " +
                "2007-1-31 program, which holds no indirect reference to these draws; an atomic drawn alone, outside " +
                "a clump draw, is not checked."));
        }

        if (atomics.Count > 0 && atomics.All(static atomic => !atomic.DrawClass.DrawsMesh))
        {
            rows.Add(Information(NoMeshCode, string.Create(culture,
                    $"This model draws no mesh: its {atomics.Count} atomic(s) are particle emitters (0xA07 index of 0 ") +
                "or more), whose particles are not drawn."));
        }
        else if (emission.Atomics.Count > 0 && emission.Atomics.All(static landed => landed.Node.Mesh is null))
        {
            rows.Add(Information(NoMeshCode,
                "This model draws no mesh: none of its drawn atomics holds a triangle with three distinct corners."));
        }

        return rows;
    }

    private static SceneDiagnostic Information(string code, string text)
    {
        return new SceneDiagnostic(code, DocumentText.Raw(text), SceneDiagnosticSeverity.Information);
    }
}

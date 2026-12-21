using System.ComponentModel;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Formats.Daggerfall;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     One node of the asset-browser tree: a virtual folder, or a classified leaf from an
///     <see cref="Vfs.IGameFileSystem" /> enumeration. Identity members (<see cref="Name" />,
///     <see cref="VirtualPath" />, <see cref="Kind" />, <see cref="Size" />, <see cref="Source" />,
///     <see cref="LastWriteTimeUtc" />, the tree shape) are
///     immutable once <see cref="AssetTreeBuilder" /> finishes; the only mutable state is the
///     tristate <see cref="IsChecked" /> display mirror updated by <see cref="AssetTreeSelection" />.
///     Shared checks own propagation and export selection. Not thread-safe: use the GUI dispatcher.
///     <para>
///         An <see cref="AssetNodeKind.Actor" /> node is not part of that tree. <see cref="CreateActor" /> gives it its
///         plugin as <see cref="Parent" /> but never adds it to the plugin's <see cref="Children" />, so the fixed tree,
///         its export checks and every walk over it are unchanged; <see cref="AssetActorBranch" /> is the overlay that
///         lists it (plan slice A9).
///     </para>
/// </summary>
public sealed class AssetNode : INotifyPropertyChanged
{
    private static readonly PropertyChangedEventArgs IsCheckedChangedArgs = new(nameof(IsChecked));

    private List<AssetNode>? _children;
    private bool? _isChecked = false;

    /// <summary>Creates one builder-owned immutable identity with an initially unchecked display value.</summary>
    /// <param name="name">The display name.</param>
    /// <param name="virtualPath">The normalized VFS path; empty for the root.</param>
    /// <param name="kind">The classification.</param>
    /// <param name="size">The size the VFS reports; 0 for folders.</param>
    /// <param name="source">The VFS label of the layer that supplies a leaf; empty for folders.</param>
    /// <param name="lastWriteTimeUtc">A leaf's last write time when its source states one; otherwise null.</param>
    internal AssetNode(string name, string virtualPath, AssetNodeKind kind, long size, string source = "",
        DateTime? lastWriteTimeUtc = null)
    {
        Name = name;
        VirtualPath = virtualPath;
        Kind = kind;
        Size = size;
        Source = source;
        LastWriteTimeUtc = lastWriteTimeUtc;
    }

    /// <summary>Display name (file or folder segment; the builder's label for the root).</summary>
    public string Name { get; }

    /// <summary>
    ///     The decoded picture's full size and frame count, published by the thumbnail worker once it has
    ///     decoded this node, or null before that (and for nodes that are not pictures). Written before the
    ///     worker hands its artwork to the dispatcher and read by the presenting thread after that artwork
    ///     arrives, so no change notification is raised for it.
    /// </summary>
    public AssetImageInfo? ImageInfo { get; internal set; }

    /// <summary>Normalized VFS path (backslash separators); empty for the root.</summary>
    public string VirtualPath { get; }

    /// <summary>Classification driving the capability predicates and the GUI's icon/preview choice.</summary>
    public AssetNodeKind Kind { get; }

    /// <summary>The same kind glyph used by the Assets gallery and Details when no artwork is present.</summary>
    public string DisplayGlyph => AssetKindGlyphs.For(Kind) ?? AssetKindGlyphs.SharedPending;

    /// <summary>This GLB represents geometry reconstructed from runtime arrays in the open dump.</summary>
    internal bool IsRecoveredRuntimeMesh { get; init; }

    /// <summary>
    ///     A sound no name announces, which the tree's content sniff found to be a RIFF WAVE the player reads
    ///     (<see cref="AssetTreeBuilder.CreateLeaf" />): a <c>.wav</c> of a Van Buren <c>.grp</c>, or a member listed
    ///     <c>NNNNN.RIFF</c> (that backend's name without <c>resource.rht</c>), whose first <c>fmt </c> chunk declares
    ///     PCM, a numbered sound of Battlespire's <c>SPIRE.SND</c> (all 370 are PCM), or a Brotherhood of Steel clump
    ///     section with the
    ///     canonical header the Xbox loader reads. Only <see cref="AssetNodeKind.Audio" /> leaves carry it;
    ///     <see cref="AssetAudioSource.CanPlay" /> offers them, and no other entry of those containers.
    /// </summary>
    internal bool IsPlayableRiffWave { get; init; }

    /// <summary>
    ///     A numbered sound of Daggerfall's <c>DAGGER.SND</c>: samples with no header, so the archive's name says what
    ///     they are (<see cref="DaggerfallSoundFile" />: 11,025 Hz, 8 bits, mono). Only
    ///     <see cref="AssetNodeKind.Audio" /> leaves with samples carry it; <see cref="AssetAudioSource.CanPlay" />
    ///     offers them.
    /// </summary>
    internal bool IsDaggerfallSound { get; init; }

    /// <summary>
    ///     A section of a Brotherhood of Steel clump whose opening is that of a sound with no RIFF header
    ///     (<see cref="BosClumpSound.IsHead" />): the PS2 disc's <c>VAGp</c> files and streams and the Xbox disc's
    ///     streams, whatever the section is listed as. Only <see cref="AssetNodeKind.Audio" /> leaves carry it;
    ///     <see cref="AssetAudioSource.CanPlay" /> offers them.
    /// </summary>
    internal bool IsClumpSound { get; init; }

    /// <summary>
    ///     A section of a Brotherhood of Steel clump whose opening is that of a texture, PS2 or Xbox
    ///     (<see cref="AssetTreeBuilder.CreateLeaf" />). Only <see cref="AssetNodeKind.Texture" /> leaves carry it.
    ///     Most have no extension, which everywhere else means a DDS: the flag keeps them on the sprite decode
    ///     (<see cref="AssetImageDecoding.TakesTextureDecode" />).
    /// </summary>
    internal bool IsClumpTexture { get; init; }

    /// <summary>
    ///     A section of a Brotherhood of Steel clump whose opening is that of an object mesh, PS2 or Xbox. Only
    ///     <see cref="AssetNodeKind.Model" /> leaves carry it; <see cref="BosClumpMeshPreview" /> draws them.
    /// </summary>
    internal bool IsClumpMesh { get; init; }

    /// <summary>
    ///     The address of a model inside a member of an Oblivion PSP pack
    ///     (<see cref="Vfs.GameFileEntry.ModelAddress" />), which <see cref="OblivionPspModelPreview" /> draws and the
    ///     export names; null for every other node.
    /// </summary>
    internal string? ModelAddress { get; init; }

    /// <summary>Leaf size as reported by the VFS (see <see cref="Vfs.GameFileEntry.Size" />); 0 for folders.</summary>
    public long Size { get; }

    /// <summary>
    ///     Where a leaf's winning copy lives, as the VFS labels it (<see cref="Vfs.GameFileEntry.Source" />): the
    ///     archive path for an archive entry, the loose root for a loose file; empty for folders. The gallery's Details
    ///     view names the layer from it when a source has more than one.
    /// </summary>
    public string Source { get; }

    /// <summary>
    ///     The winning copy's last write time in UTC when its source states one
    ///     (<see cref="Vfs.GameFileEntry.LastWriteTimeUtc" />; a loose file's does), or null for an archive entry and
    ///     for folders.
    /// </summary>
    public DateTime? LastWriteTimeUtc { get; }

    /// <summary>The containing folder node; null for the root. An actor's is the plugin that lists it.</summary>
    public AssetNode? Parent { get; private set; }

    /// <summary>Children ordered folders-first, then by name (ordinal, ignore case).</summary>
    public IReadOnlyList<AssetNode> Children => _children is null ? Array.Empty<AssetNode>() : _children;

    /// <summary>
    ///     Whether the GUI may show an expander: folders; archive leaves once nested browsing lands; a plugin, whose
    ///     actors the Assets pane lists under it when the Data pane's record source can list them (plan slice A9).
    /// </summary>
    public bool IsExpandable => Kind is AssetNodeKind.Folder or AssetNodeKind.Archive or AssetNodeKind.Plugin;

    /// <summary>Whether a preview pane can render this kind.</summary>
    public bool IsPreviewable => Kind is AssetNodeKind.Texture or AssetNodeKind.Model or AssetNodeKind.Audio
        or AssetNodeKind.Video or AssetNodeKind.Sprite or AssetNodeKind.Text or AssetNodeKind.Map
        or AssetNodeKind.Actor;

    /// <summary>Whether the node has payload bytes to extract: everything except folders and actors, which are records.</summary>
    public bool IsExtractable => Kind is not (AssetNodeKind.Folder or AssetNodeKind.Actor);

    /// <summary>
    ///     Whether the tree offers this node an export check: every node of the fixed tree; never an actor, which has no
    ///     payload and no place in the export selection (<see cref="AssetTreeSelection" />).
    /// </summary>
    public bool IsCheckable => Kind != AssetNodeKind.Actor;

    /// <summary>The shared controller's last committed display state; null means mixed.</summary>
    public bool? IsChecked => _isChecked;

    /// <summary>Raised for changed check-state display values only.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    ///     Makes one actor node for <see cref="AssetActorBranch" />: its plugin is its <see cref="Parent" />, but it is
    ///     not added to the plugin's <see cref="Children" />, so the tree the builder froze is unchanged.
    /// </summary>
    /// <param name="plugin">The plugin node whose record source lists the actor.</param>
    /// <param name="name">The name the Actors tab shows for the actor.</param>
    /// <param name="virtualPath">The plugin's path, the record type and the FormID.</param>
    /// <returns>The actor node, with no size, the plugin's source label and no write time.</returns>
    /// <exception cref="ArgumentException">The parent is not a plugin node.</exception>
    internal static AssetNode CreateActor(AssetNode plugin, string name, string virtualPath)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentException.ThrowIfNullOrEmpty(virtualPath);
        if (plugin.Kind != AssetNodeKind.Plugin)
        {
            throw new ArgumentException("An actor node is listed under a plugin node.", nameof(plugin));
        }

        return new AssetNode(name, virtualPath, AssetNodeKind.Actor, 0, plugin.Source) { Parent = plugin };
    }

    /// <summary>Attaches a child (builder only; the tree shape is frozen after the build).</summary>
    internal void AddChild(AssetNode child)
    {
        child.Parent = this;
        (_children ??= []).Add(child);
    }

    /// <summary>Sorts the direct children folders-first, then ordinal-ignore-case by name (builder only).</summary>
    internal void SortChildren()
    {
        _children?.Sort(CompareChildren);
    }

    /// <summary>Orders folders before leaves, then names deterministically with a case-sensitive tie break.</summary>
    private static int CompareChildren(AssetNode a, AssetNode b)
    {
        var aIsFolder = a.Kind == AssetNodeKind.Folder;
        if (aIsFolder != (b.Kind == AssetNodeKind.Folder))
        {
            return aIsFolder ? -1 : 1;
        }

        var byName = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
        return byName != 0 ? byName : string.CompareOrdinal(a.Name, b.Name);
    }

    /// <summary>Copies a final shared state without recursive propagation or a second selection owner.</summary>
    /// <param name="value">The shared controller's committed state.</param>
    internal void SetCheckState(bool? value)
    {
        if (_isChecked == value) return;
        _isChecked = value;
        PropertyChanged?.Invoke(this, IsCheckedChangedArgs);
    }
}

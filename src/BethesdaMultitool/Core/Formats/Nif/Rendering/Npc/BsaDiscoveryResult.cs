using BethesdaMultitool.Core.Assets;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     BSAs discovered in a Data folder, classified by content rather than filename. A single archive
///     can provide both meshes and textures (e.g. a mod's <c>&lt;Mod&gt; - Main.bsa</c>), so the same
///     path may appear in both <see cref="MeshesBsaPaths" /> and <see cref="TexturesBsaPaths" />.
/// </summary>
internal sealed record BsaDiscoveryResult(
    string[] MeshesBsaPaths,
    string[] TexturesBsaPaths,
    bool AutoDetected)
{
    public static readonly BsaDiscoveryResult Empty = new([], [], false);

    public bool HasMeshes => MeshesBsaPaths.Length > 0 || MeshPlan is { Mounts.Length: > 0 };
    internal AssetSourcePlan? MeshPlan { get; init; }
    internal AssetSourcePlan? TexturePlan { get; init; }
    /// <summary>
    ///     The folder discovery settled on: the one whose top level holds the archives, the <c>Data</c> child it
    ///     descended into, or the Data folder an Xbox 360 <c>Oblivion.ini</c> archive list was read for (whose archives
    ///     sit one folder below it). The loose root of the same install; null on <see cref="Empty" />.
    /// </summary>
    internal string? DataDirectory { get; init; }

    /// <summary>
    ///     The folders an Xbox 360 <c>Oblivion.ini</c> pairs with <see cref="DataDirectory" /> (<c>Data2</c> on the
    ///     retail disc, Inferred: <see cref="Vfs.ConsoleArchiveList.AlternateDataFolders" />), whose loose files come
    ///     after its own; empty everywhere else.
    /// </summary>
    internal string[] AlternateDataDirectories { get; init; } = [];
}

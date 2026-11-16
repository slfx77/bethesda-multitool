namespace BethesdaMultitool.Core.Games;

/// <summary>
///     A file a classic install may ship only inside another container (the Daggerfall 1.0 CD's ARENA2\PACKED.DAT,
///     which holds ARCH3D.BSA and DAGGER.SND imploded): <see cref="Container" /> is the container's root-relative
///     engine path and <see cref="EntryPath" /> the entry's path as the container's reader lists it. A loose file of
///     the entry's name in the container's directory always wins; the container is read only when it is absent.
/// </summary>
/// <param name="Container">Root-relative engine path of the container, e.g. <c>ARENA2\PACKED.DAT</c>.</param>
/// <param name="EntryPath">The entry's listed path, e.g. <c>ARENA2/ARCH3D.BSA</c> (forward slash, as listed).</param>
public sealed record ClassicPackedFile(string Container, string EntryPath);

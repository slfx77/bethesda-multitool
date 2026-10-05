namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     The skeleton a <c>kf</c> row of the cut-2 slice K1 cover manifest (<see cref="Cut2NifK1CoverManifest" />) binds
///     to: the 20.0.0.4 <c>skeleton.nif</c> of the nearest ancestor folder of the <c>.kf</c>, pinned by entry and
///     SHA-256. The skeleton is itself a row of the same manifest, so it resolves through
///     <see cref="Cut1aFixtureResolver" /> like any other row, verified against the same digest.
/// </summary>
/// <param name="Entry">The skeleton's entry in Oblivion's Meshes archive (forward slashes, lower case).</param>
/// <param name="Sha256">The skeleton's pinned lowercase SHA-256.</param>
internal sealed record Cut2NifK1SkeletonPin(string Entry, string Sha256);
